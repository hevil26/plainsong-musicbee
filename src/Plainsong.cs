// Plainsong for MusicBee: Pins, Play less often, Moods, Start from a song, Credits.
// Works only from the local library. No network code, no timers, no changes to music files or playlists.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace MusicBeePlugin
{
  public partial class Plugin
  {
    internal MusicBeeApiInterface mb;
    private readonly PluginInfo about = new PluginInfo();
    internal Store store;
    internal Brain brain;
    private Board board;
    private ToolStripMenuItem menu;

    public PluginInfo Initialise(IntPtr apiPtr)
    {
      mb = new MusicBeeApiInterface();
      mb.Initialise(apiPtr);
      about.PluginInfoVersion = PluginInfoVersion;
      about.Name = "Plainsong";
      about.Description = "Mixes, moods, pins, credits, your year and more. Works offline.";
      about.Author = "hevil26";
      about.TargetApplication = "";
      about.Type = PluginType.General;
      about.VersionMajor = 1;
      about.VersionMinor = 2;
      about.Revision = 0;
      about.MinInterfaceVersion = MinInterfaceVersion;
      about.MinApiRevision = 51;
      about.ReceiveNotifications = ReceiveNotificationFlags.PlayerEvents | ReceiveNotificationFlags.TagEvents;
      about.ConfigurationPanelHeight = SettingsHeight;
      return about;
    }

    internal void Start()
    {
      lock (about)
      {
        if (brain != null) return;
        store = new Store(Path.Combine(mb.Setting_GetPersistentStoragePath(), "Plainsong"));
        history = new History(this, store.Folder);
        brain = new Brain(this);
      }
    }

    public bool Configure(IntPtr panelHandle) { try { ShowSettings(panelHandle); } catch (Exception e) { Log(e); } return false; }
    public void SaveSettings() { try { KeepSettings(); } catch (Exception e) { Log(e); } }
    public void Close(PluginCloseReason reason) { try { EndTray(reason == PluginCloseReason.MusicBeeClosing); } catch (Exception e) { Log(e); } if (board != null) { board.ClearArt(); } }
    public void Uninstall() { }

    public void ReceiveNotification(string sourceFileUrl, NotificationType type)
    {
      try
      {
        switch (type)
        {
          case NotificationType.PluginStartup: Start(); AddMenu(); ApplyTray(); break;
          case NotificationType.TrackChanged:
            if (history != null) history.Started(mb.NowPlaying_GetFileUrl());
            if (board != null) board.ShowPlaying();
            if (tray != null) tray.Playing(); else ApplyTray(); // in case the window was not ready at startup
            break;
          case NotificationType.PlayCountersChanged: if (history != null) history.Changed(sourceFileUrl); break;
          case NotificationType.TagsChanged:
          case NotificationType.FileAddedToLibrary:
          case NotificationType.FileDeleted:
          case NotificationType.LibrarySwitched:
          case NotificationType.PlaylistCreated:
          case NotificationType.PlaylistUpdated:
          case NotificationType.PlaylistDeleted:
            if (brain != null) brain.Forget();
            if (type == NotificationType.TagsChanged && board != null) board.ShowPlaying();
            break;
        }
      }
      catch (Exception e) { Log(e); }
    }

    // MusicBee calls this when it lays out its panels, at startup from a worker thread. 0 = the user can resize it.
    // Controls must be made on the thread that owns the panel, so hand the work over to that thread.
    public int OnDockablePanelCreated(Control panel)
    {
      try
      {
        Start();
        if (!panel.IsHandleCreated)
        {
          EventHandler once = null;
          once = delegate { panel.HandleCreated -= once; Build(panel); };
          panel.HandleCreated += once;
        }
        else if (panel.InvokeRequired) panel.BeginInvoke((Action)delegate { Build(panel); });
        else Build(panel);
      }
      catch (Exception e) { Log(e); }
      return 0;
    }

    private void Build(Control panel)
    {
      try
      {
        if (panel.IsDisposed) return;
        float s;
        using (Graphics g = panel.CreateGraphics()) s = g.DpiY / 96f;
        Board b = new Board(this, s);
        b.Dock = DockStyle.Fill;
        panel.BackColor = Color.Black;
        panel.Controls.Add(b);
        b.Disposed += delegate { if (board == b) board = null; };
        board = b;
      }
      catch (Exception e) { Log(e); }
    }

    internal void Log(Exception e)
    {
      try { mb.MB_Trace("Plainsong: " + e); } catch { }
    }

    // ---------------------------------------------------------------- right-click menu on songs
    private void AddMenu()
    {
      if (menu != null) return;
      menu = mb.MB_AddMenuItem("context.Main/Plainsong", null, null) as ToolStripMenuItem;
      if (menu == null) return;
      FillMenu(menu);
      menu.DropDownOpening += delegate { try { RefreshMenu(); } catch (Exception e) { Log(e); } };
    }

    private ToolStripMenuItem miStart, miPin, miPinArtist, miLess, miMood, miCredits;

    internal void FillMenu(ToolStripMenuItem root)
    {
      miStart = Item("Start from this song", delegate { string f = First(); if (f != null) StartFrom(f); });
      miPin = Item("Pin song", delegate
      {
        string f = First(); if (f == null) return;
        Song s = brain.Get(f);
        TogglePin(new Pin("song", f, s.ShortTitle));
      });
      miPinArtist = Item("Pin artist", delegate
      {
        string f = First(); if (f == null) return;
        string a = brain.Get(f).Artist; if (a.Length > 0) TogglePin(new Pin("artist", a, a));
      });
      miLess = Item("Play less often", delegate
      {
        string[] fs = Selected(); if (fs.Length == 0) return;
        bool on = !store.Less.Contains(fs[0]);
        foreach (string f in fs) store.SetLess(f, on);
        Say(on ? "Moods and song starts will pick this less" : "Back to playing normally");
      });
      miMood = new ToolStripMenuItem("Set mood");
      foreach (string m in Brain.Moods)
      {
        string mood = m;
        miMood.DropDownItems.Add(Item(mood, delegate { SetMood(mood); }));
      }
      miMood.DropDownItems.Add(new ToolStripSeparator());
      miMood.DropDownItems.Add(Item("Let Plainsong decide", delegate { SetMood(null); }));
      miCredits = Item("Show credits", delegate { string f = First(); if (f != null && board != null) board.ShowCredits(f); });
      root.DropDownItems.AddRange(new ToolStripItem[] { miStart, miPin, miPinArtist, miLess, miMood, miCredits });
    }

    private ToolStripMenuItem Item(string text, Action a)
    {
      ToolStripMenuItem i = new ToolStripMenuItem(text);
      i.Click += delegate { try { a(); } catch (Exception e) { Log(e); } };
      return i;
    }

    private void RefreshMenu()
    {
      string f = First();
      bool any = f != null;
      foreach (ToolStripItem i in menu.DropDownItems) i.Enabled = any;
      if (!any) return;
      string artist = brain.Get(f).Artist;
      miPin.Text = store.IsPinned("song", f) ? "Unpin song" : "Pin song";
      miPinArtist.Text = store.IsPinned("artist", artist) ? "Unpin artist" : "Pin artist";
      miPinArtist.Enabled = artist.Length > 0;
      miLess.Checked = store.Less.Contains(f);
      miCredits.Enabled = board != null;
      string mood; store.Mood.TryGetValue(f, out mood);
      foreach (ToolStripItem i in miMood.DropDownItems)
      {
        ToolStripMenuItem t = i as ToolStripMenuItem;
        if (t != null) t.Checked = t.Text == mood;
      }
    }

    private void SetMood(string mood)
    {
      string[] fs = Selected(); if (fs.Length == 0) return;
      foreach (string f in fs) store.SetMood(f, mood);
      Say(mood == null ? "Mood cleared" : "Added to " + mood);
    }

    private string[] Selected()
    {
      string[] files = null;
      try { mb.Library_QueryFilesEx("domain=SelectedFiles", out files); } catch (Exception e) { Log(e); }
      return files ?? new string[0];
    }
    private string First() { string[] f = Selected(); return f.Length > 0 ? f[0] : null; }
    internal void Say(string text) { if (board != null) board.Say(text); }

    // ---------------------------------------------------------------- actions
    internal void TogglePin(Pin p)
    {
      bool now = store.TogglePin(p);
      Say(now ? "Pinned " + p.Label : "Unpinned " + p.Label);
      if (board != null) board.Relayout();
    }

    internal bool Play(IList<string> files)
    {
      if (files == null || files.Count == 0) return false;
      string[] a = files.ToArray();
      mb.NowPlayingList_Clear();
      mb.NowPlayingList_QueueFilesLast(a);
      return mb.NowPlayingList_PlayNow(a[0]);
    }

    internal void PlayMood(string mood)
    {
      List<string> l = brain.ForMood(mood);
      bool guess = l.Count == 0 && (mood == "Sleep" || mood == "Focus");
      if (guess) l = brain.Softer();
      if (l.Count == 0) { Say("No songs fit " + mood + " yet. Right-click a song, then Plainsong, Set mood."); return; }
      Play(l);
      if (board != null) board.SetMood(mood);
      Say(guess ? "Nothing is marked " + mood + " yet, so here are your softer songs. Right-click a song, then Plainsong, Set mood, to choose your own." : "Playing " + mood + ", " + Count(l.Count));
    }

    internal void StartFrom(string file)
    {
      List<string> l = brain.Similar(file, 30);
      Play(l);
      if (board != null) board.SetMood(null);
      Say(l.Count > 1 ? "Started from " + brain.Get(file).ShortTitle + ", " + Count(l.Count) : "No similar songs found, so just this one");
    }

    internal void PlayPin(Pin p)
    {
      bool ok = false;
      if (p.Kind == "song") ok = Play(new[] { p.Key });
      else if (p.Kind == "artist") ok = Play(brain.All().Where(s => brain.IsBy(s, p.Key)).Select(s => s.File).ToList());
      else { string[] f; mb.Playlist_QueryFilesEx(p.Key, out f); ok = Play(f); }
      if (board != null) board.SetMood(null);
      Say(ok ? "Playing " + p.Label : p.Kind == "playlist" ? p.Label + " has no songs in it" : "Could not find " + p.Label + ". It may have been moved.");
    }

    internal static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    internal static string Count(int n) { return n == 1 ? "1 song" : n + " songs"; }
  }

  // ------------------------------------------------------------------ what the user chose, kept in one small text file
  internal class Pin
  {
    public readonly string Kind, Key, Label;
    public Pin(string kind, string key, string label) { Kind = kind; Key = key; Label = Store.Clean(label); }
  }

  internal class Store
  {
    private readonly string file;
    public readonly string Folder;
    public int Page;
    public bool Tray;        // the cross hides MusicBee in the tray; off until chosen
    public bool TrayTip;     // the first-time tip has been shown
    public readonly List<Pin> Pins = new List<Pin>();
    public readonly HashSet<string> Less = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, string> Mood = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public Store(string folder)
    {
      Directory.CreateDirectory(folder);
      Folder = folder;
      file = Path.Combine(folder, "plainsong.txt");
      if (!File.Exists(file)) return;
      foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
      {
        string[] p = line.Split(new[] { '\t' });
        if (p.Length == 4 && p[0] == "pin") Pins.Add(new Pin(p[1], p[2], p[3]));
        else if (p.Length == 2 && p[0] == "less") Less.Add(p[1]);
        else if (p.Length == 3 && p[0] == "mood") Mood[p[2]] = p[1];
        else if (p.Length == 2 && p[0] == "tray") Tray = p[1] == "1";
        else if (p.Length == 2 && p[0] == "traytip") TrayTip = p[1] == "1";
        else if (p.Length == 2 && p[0] == "page") Page = p[1] == "1" ? 1 : 0;
      }
    }

    public static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim(); }

    public bool IsPinned(string kind, string key) { return Pins.Any(p => p.Kind == kind && Plugin.Same(p.Key, key)); }

    public bool TogglePin(Pin pin)
    {
      bool had = Pins.RemoveAll(p => p.Kind == pin.Kind && Plugin.Same(p.Key, pin.Key)) > 0;
      if (!had) Pins.Add(pin);
      Save();
      return !had;
    }

    public void ToTop(Pin pin) { if (Pins.Remove(pin)) { Pins.Insert(0, pin); Save(); } }
    public void SetLess(string f, bool on) { if (on) Less.Add(f); else Less.Remove(f); Save(); }
    public void SetMood(string f, string mood) { if (mood == null) Mood.Remove(f); else Mood[f] = mood; Save(); }

    public void SetTray(bool on) { Tray = on; Save(); }
    public void SetTrayTip() { TrayTip = true; Save(); }
    public void SetPage(int n) { if (Page != n) { Page = n; Save(); } }

    private void Save()
    {
      StringBuilder b = new StringBuilder();
      b.Append("page\t").Append(Page).Append("\r\n");
      b.Append("tray\t").Append(Tray ? 1 : 0).Append("\r\n");
      if (TrayTip) b.Append("traytip\t1\r\n");
      foreach (Pin p in Pins) b.Append("pin\t").Append(p.Kind).Append('\t').Append(p.Key).Append('\t').Append(p.Label).Append("\r\n");
      foreach (string f in Less) b.Append("less\t").Append(f).Append("\r\n");
      foreach (KeyValuePair<string, string> m in Mood) b.Append("mood\t").Append(m.Value).Append('\t').Append(m.Key).Append("\r\n");
      string tmp = file + ".new";
      File.WriteAllText(tmp, b.ToString(), new UTF8Encoding(false));
      if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
    }
  }

  // ------------------------------------------------------------------ choosing songs
  internal class Song
  {
    public string File, Title, Artist, Genre, MoodTag;
    public int Bpm, Year;
    public HashSet<string> Words = new HashSet<string>();
    public HashSet<string> Singers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> People = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // singers, writers and composers from the credits
    public List<int> Lists = new List<int>();

    // "WAVY (OFFICIAL VIDEO) KARAN AUJLA | LATEST PUNJABI SONGS 2024" -> "WAVY"
    public string ShortTitle
    {
      get
      {
        string t = Regex.Replace(Title.Replace("\"", ""), @"^\s*full\s+(video|song)\s*:\s*", "", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\s*[\(\[\|].*$", "");
        t = Regex.Replace(t, @"\s*[-:\u2013]?\s*\b(full|official|lyrical?|title)\s+(hd\s+)?(video|song|audio|track)\b.*$", "", RegexOptions.IgnoreCase).Trim(' ', '-', ':');
        return t.Length > 1 ? t : Title;
      }
    }
  }

  internal partial class Brain
  {
    public static readonly string[] Moods = { "Chill", "Sleep", "Focus", "Energy" };
    private static readonly Dictionary<string, string[]> Hints = new Dictionary<string, string[]>
    {
      { "Chill", new[] { "chill", "lofi", "lo-fi", "lo fi", "acoustic", "unplugged", "slowed", "reverb", "soft", "mellow", "romantic", "love", "pyaar", "pyar", "ishq", "mohabbat", "dil", "barish", "baarish", "naina", "deewana", "mann", "sufi", "ghazal", "indie", "soul", "jazz", "r&b", "relax" } },
      { "Sleep", new[] { "sleep", "lullaby", "lori", "piano", "ambient", "calm", "peaceful", "meditation", "slowed", "rain", "classical", "soothing" } },
      { "Focus", new[] { "focus", "study", "instrumental", "lofi", "lo-fi", "lo fi", "karaoke", "bgm", "background music", "theme", "ambient", "classical", "post-rock" } },
      { "Energy", new[] { "energy", "remix", "bass", "dance", "party", "workout", "gym", "edm", "electronic", "dj", "house", "dubstep", "trap", "drum", "hip hop", "hip-hop", "rap", "rock", "metal", "bhangra", "dhol", "ncs", "club", "phonk", "hardstyle", "disco", "twist", "rock n roll", "badtameez", "nagada", "shava", "mix" } },
    };
    private static readonly string[] AutoLists = { "recently added", "recently played", "top 25", "not in a folder", "most played", "inbox" };

    private readonly Plugin p;
    private readonly Random rnd;
    private readonly object gate = new object(); // the For you page is worked out off the drawing thread
    private volatile bool stale;
    private int version;
    private Dictionary<string, Song> songs;
    private List<string> listNames;
    private List<int> listSizes;
    private Dictionary<string, int> wordCount;

    public Brain(Plugin plugin, int seed = 0) { p = plugin; rnd = seed == 0 ? new Random() : new Random(seed); }
    public void Forget() { stale = true; version++; } // can come from any thread; the list is rebuilt on next use

    public ICollection<Song> All() { lock (gate) { Load(); return songs.Values; } }
    public IEnumerable<string> VoicesOf(string file) { return Voices(Get(file)).ToList(); }

    public Song Get(string file)
    {
      Song s;
      if (songs != null && !stale && songs.TryGetValue(file, out s)) return s;
      return Read(file);
    }

    private string Tag(string f, Plugin.MetaDataType t) { return (p.mb.Library_GetFileTag(f, t) ?? "").Trim(); }

    private Song Read(string f)
    {
      Song s = new Song();
      s.File = f;
      s.Title = Tag(f, Plugin.MetaDataType.TrackTitle);
      if (s.Title.Length == 0) s.Title = Path.GetFileNameWithoutExtension(f);
      s.Artist = Tag(f, Plugin.MetaDataType.Artist);
      s.Genre = Tag(f, Plugin.MetaDataType.Genre);
      s.MoodTag = Tag(f, Plugin.MetaDataType.Mood) + " " + Tag(f, Plugin.MetaDataType.Occasion);
      double bpm; double.TryParse(Tag(f, Plugin.MetaDataType.BeatsPerMin), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out bpm);
      s.Bpm = (int)bpm;
      Match y = Regex.Match(Tag(f, Plugin.MetaDataType.Year), @"\d{4}");
      s.Year = y.Success ? int.Parse(y.Value) : 0;
      foreach (KeyValuePair<string, string> c in Credits(f))
        if (c.Key == "Sung by" || c.Key == "Written by" || c.Key == "Composed by")
          foreach (string part in Regex.Split(c.Value, @"\s*(?:,|&|/|\||\band\b|\bfeat\.?|\bft\.?)\s*", RegexOptions.IgnoreCase))
          {
            string name = Regex.Replace(part, @"[\(\[@#].*$", "").Trim(' ', '.', '-', ':', '*', '"');
            if (name.Length < 2 || name.Length > 30 || Regex.IsMatch(name, @"\d")) continue;
            if (c.Key == "Sung by" && !Plugin.Same(c.Value, Store.Clean(s.Artist))) s.Singers.Add(name); // the artist tag alone may be a label
            if (name.Length > 3 && !Plugin.Same(name, s.Artist)) s.People.Add(name);
          }
      foreach (Match m in Regex.Matches((s.Title + " " + s.Artist).ToLowerInvariant(), @"[\p{L}\p{M}\p{Nd}]{3,}"))
        if (!Regex.IsMatch(m.Value, @"^(\d+|official|video|music|lyrics?|full|songs?|latest|new|audio|feat|the|and|with|for|you|records?|visuali[sz]er)$")) s.Words.Add(m.Value);
      return s;
    }

    private void Load()
    {
      if (songs != null && !stale) return;
      stale = false;
      Dictionary<string, Song> map = new Dictionary<string, Song>(StringComparer.OrdinalIgnoreCase);
      listNames = new List<string>(); listSizes = new List<int>();
      string[] files = null;
      foreach (string q in new[] { "domain=Library", "", null })
      {
        try { p.mb.Library_QueryFilesEx(q, out files); } catch (Exception e) { p.Log(e); }
        if (files != null && files.Length > 0) break;
      }
      foreach (string f in files ?? new string[0]) if (!map.ContainsKey(f)) map[f] = Read(f);
      foreach (KeyValuePair<string, string> l in Playlists())
      {
        string low = l.Value.ToLowerInvariant();
        if (AutoLists.Any(a => low.Contains(a))) continue;
        string[] inList; p.mb.Playlist_QueryFilesEx(l.Key, out inList);
        if (inList == null || inList.Length == 0) continue;
        int id = listNames.Count; listNames.Add(low); listSizes.Add(inList.Length);
        foreach (string f in inList.Distinct(StringComparer.OrdinalIgnoreCase))
        {
          Song s; if (!map.TryGetValue(f, out s)) map[f] = s = Read(f);
          s.Lists.Add(id);
        }
      }
      wordCount = new Dictionary<string, int>();
      foreach (Song s in map.Values) foreach (string w in s.Words) { int n; wordCount.TryGetValue(w, out n); wordCount[w] = n + 1; }
      songs = map;
    }

    public List<KeyValuePair<string, string>> Playlists()
    {
      List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>();
      if (!p.mb.Playlist_QueryPlaylists()) return r;
      for (int i = 0; i < 2000; i++)
      {
        string url = p.mb.Playlist_QueryGetNextPlaylist();
        if (string.IsNullOrEmpty(url)) break;
        r.Add(new KeyValuePair<string, string>(url, p.mb.Playlist_GetName(url) ?? Path.GetFileNameWithoutExtension(url)));
      }
      return r;
    }

    private static bool Has(string text, string word)
    {
      return Regex.IsMatch(text, @"(?<![\p{L}\p{M}])" + Regex.Escape(word) + @"(?![\p{L}\p{M}])", RegexOptions.IgnoreCase);
    }

    public double MoodScore(Song s, string mood)
    {
      string mine;
      if (p.store.Mood.TryGetValue(s.File, out mine)) return mine == mood ? 100 : -100;
      double n = 0;
      if (Has(s.MoodTag, mood)) n += 10;
      foreach (string h in Hints[mood])
      {
        if (Has(s.MoodTag, h)) n += 4;
        if (Has(s.Genre, h)) n += 3;
        if (Has(s.Title, h)) n += 3;
        foreach (int l in s.Lists) if (Has(listNames[l], h)) n += 2;
      }
      if (s.Bpm > 0)
      {
        if (mood == "Chill" && s.Bpm >= 70 && s.Bpm <= 105) n += 2;
        if (mood == "Sleep") n += s.Bpm < 80 ? 2 : s.Bpm > 110 ? -4 : 0;
        if (mood == "Focus" && s.Bpm >= 80 && s.Bpm <= 125) n += 1;
        if (mood == "Energy") n += s.Bpm >= 120 ? 3 : s.Bpm < 90 ? -3 : 0;
      }
      if ((mood == "Sleep" || mood == "Focus") && n < 100)
        foreach (string h in new[] { "remix", "rap", "bass", "party", "dance" }) if (Has(s.Title + " " + s.Genre, h)) n -= 4;
      return n;
    }

    public List<string> ForMood(string mood) { lock (gate) return ForMoodNow(mood); }
    private List<string> ForMoodNow(string mood)
    {
      Load();
      Dictionary<Song, double> pick = new Dictionary<Song, double>();
      foreach (Song s in songs.Values) { double n = MoodScore(s, mood); if (n >= 2) pick[s] = n; }
      // Few matches: let the songs that do fit bring in their closest neighbours.
      if (pick.Count > 0 && pick.Count < 15)
      {
        List<Song> seeds = pick.OrderByDescending(k => k.Value).Take(8).Select(k => k.Key).ToList();
        IEnumerable<KeyValuePair<Song, double>> near = songs.Values
          .Where(s => !pick.ContainsKey(s) && MoodScore(s, mood) >= 0 && Moods.All(m => m == mood || MoodScore(s, m) < 2))
          .Select(s => new KeyValuePair<Song, double>(s, seeds.Max(x => Likeness(x, s)))).Where(k => k.Value >= 3)
          .OrderByDescending(k => k.Value).Take(15 - pick.Count).ToList();
        foreach (KeyValuePair<Song, double> k in near) pick[k.Key] = 1;
      }
      return pick.Select(k => new { k.Key, Order = Math.Pow(rnd.NextDouble(), 1.0 / (Weight(k.Key) * (1 + Math.Min(k.Value, 10) / 5))) })
        .OrderByDescending(k => k.Order).Take(40).Select(k => k.Key.File).ToList();
    }

    // Nothing in the library fits (common for Sleep and Focus): offer the softer songs instead of silence.
    public List<string> Softer() { lock (gate) return SofterNow(); }
    private List<string> SofterNow()
    {
      Load();
      return songs.Values.Where(s => !p.store.Mood.ContainsKey(s.File) && MoodScore(s, "Energy") <= 0 && MoodScore(s, "Chill") >= 2)
        .OrderByDescending(s => MoodScore(s, "Chill") * Weight(s) * (0.6 + rnd.NextDouble())).Take(25).Select(s => s.File).ToList();
    }

    public bool IsBy(Song s, string artist) { return Plugin.Same(s.Artist, artist) || Voices(s).Contains(artist, StringComparer.OrdinalIgnoreCase) || s.People.Contains(artist) || (artist.Length > 3 && Has(s.Title, artist)); }

    private double Weight(Song s) { return p.store.Less.Contains(s.File) ? 0.15 : 1; }

    public double Likeness(Song a, Song b)
    {
      double n = 0; int total = Math.Max(songs.Count, 1);
      // In downloaded music the "artist" is often a label's channel, so real names from the credits count for more.
      bool sameArtist = a.Artist.Length > 0 && Plugin.Same(a.Artist, b.Artist);
      if (sameArtist) n += a.People.Count > 0 ? 1 : 3;
      n += Math.Min(7, 3 * a.People.Count(x => b.People.Contains(x) || Plugin.Same(x, b.Artist)) + (a.Artist.Length > 0 && b.People.Contains(a.Artist) ? 3 : 0));
      double words = 0;
      foreach (string w in a.Words)
      {
        if (!b.Words.Contains(w)) continue;
        if (sameArtist && a.Artist.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) continue; // already counted above
        int c; if (!wordCount.TryGetValue(w, out c)) c = 1;
        if (c < 2 || c > total * 0.35) continue;
        words += Math.Min(2.5, Math.Log((double)total / c));
      }
      n += Math.Min(words, 6);
      foreach (int l in a.Lists) if (b.Lists.Contains(l)) n += listSizes[l] > total * 0.6 ? 0.5 : 2.5;
      if (a.Genre.Length > 0 && !Plugin.Same(a.Genre, "Music") && Plugin.Same(a.Genre, b.Genre)) n += 2;
      if (n > 0 && a.Year > 0 && b.Year > 0) n += Math.Max(0, 1 - Math.Abs(a.Year - b.Year) / 5.0);
      if (n > 0 && a.Bpm > 0 && b.Bpm > 0) n += Math.Max(0, 1.5 - Math.Abs(a.Bpm - b.Bpm) / 15.0);
      return n;
    }

    public List<string> Similar(string file, int max) { lock (gate) return SimilarNow(file, max); }
    private List<string> SimilarNow(string file, int max)
    {
      Load();
      Song seed; if (!songs.TryGetValue(file, out seed)) seed = Read(file);
      List<string> r = new List<string> { file };
      r.AddRange(songs.Values.Where(s => !Plugin.Same(s.File, file))
        .Select(s => new { s, n = Likeness(seed, s) }).Where(x => x.n >= 1)
        .Select(x => new { x.s, n = x.n * (0.85 + 0.3 * rnd.NextDouble()) * (Weight(x.s) < 1 ? 0.3 : 1) })
        .OrderByDescending(x => x.n).Take(max - 1).Select(x => x.s.File));
      return r;
    }

    // Tags first. If they are blank, look for lines like "Lyrics: Someone" in the comment, where downloaders keep the video description.
    public List<KeyValuePair<string, string>> Credits(string file)
    {
      string note = Tag(file, Plugin.MetaDataType.Comment);
      List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>();
      Add(r, "Sung by", Line(note, "singers?|vocals?|sung by|vocalist"), Tag(file, Plugin.MetaDataType.Artist));
      Add(r, "Written by", Tag(file, Plugin.MetaDataType.Lyricist), Line(note, "lyrics?|lyricist|lyrics by|written by|writer|penned by"));
      Add(r, "Composed by", Tag(file, Plugin.MetaDataType.Composer), Line(note, "music|composers?|music by|composed by|music composer|music director"));
      Add(r, "Produced by", Line(note, "producers?|produced by|music producer"), "");
      Add(r, "Released by", Tag(file, Plugin.MetaDataType.Publisher), Line(note, "label|music label|record label"));
      return r;
    }

    private static void Add(List<KeyValuePair<string, string>> r, string label, string a, string b)
    {
      string v = a.Length > 0 ? a : b;
      v = Store.Clean(v.Replace("\0", ", ").Replace(";", ","));
      if (v.Length > 0) r.Add(new KeyValuePair<string, string>(label, v));
    }

    private static string Line(string note, string names)
    {
      Match m = Regex.Match(note, @"(?:^|[\r\n])[^\p{L}\r\n]*(?:" + names + @")\s*[:\-\u2013\u2014]+\s*([^\r\n]{2,80})", RegexOptions.IgnoreCase);
      if (!m.Success) return "";
      string v = m.Groups[1].Value.Trim();
      return v.Contains("http") || v.Contains("www.") ? "" : v;
    }
  }

  // ------------------------------------------------------------------ the panel
  internal partial class Board : Control
  {
    internal static readonly Color Ink = Color.FromArgb(237, 237, 237), Soft = Color.FromArgb(168, 168, 168), Raised = Color.FromArgb(24, 24, 24),
      Line = Color.FromArgb(48, 48, 48), Coral = Color.FromArgb(242, 139, 122);

    private class Hit { public Rectangle R; public Action Click; public Action<Point> Right; public string Tip; }

    private readonly Plugin p;
    private readonly float s;
    private readonly Font body, bold, small;
    private readonly List<Hit> hits = new List<Hit>();
    private readonly Art art;
    private readonly Dictionary<string, string> pinFile = new Dictionary<string, string>();
    internal float Zoom { get { return s; } }
    internal void Do(Action a) { Ui(a); }
    private readonly ToolTip tip = new ToolTip();
    private Hit hover;
    private int scroll, contentHeight;
    private string mood, said = "";
    private List<KeyValuePair<string, string>> credits = new List<KeyValuePair<string, string>>();
    private string creditTitle = "";

    public Board(Plugin plugin, float scale)
    {
      p = plugin; s = scale; art = new Art(p, this);
      SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
      BackColor = Color.Black;
      string family = "Segoe UI";
      try { Font f = p.mb.Setting_GetDefaultFont(); if (f != null) family = f.FontFamily.Name; } catch { }
      body = new Font(family, 9f); bold = new Font(family, 9f, FontStyle.Bold); small = new Font(family, 8.25f);
      ShowPlaying();
    }

    private int S(int n) { return (int)Math.Round(n * s); }

    private void Ui(Action a)
    {
      if (IsDisposed) return;
      if (IsHandleCreated && InvokeRequired) BeginInvoke(a); else a();
    }

    public void Relayout() { Ui(delegate { pinFile.Clear(); Invalidate(); }); }
    public void Say(string t) { Ui(delegate { said = t; Invalidate(); }); }
    public void SetMood(string m) { Ui(delegate { mood = m; Invalidate(); }); }
    public void ShowPlaying() { string f = p.mb.NowPlaying_GetFileUrl(); Ui(delegate { Credit(f); }); }
    public void ShowCredits(string f) { Ui(delegate { Turn(1); Credit(f); Update(); ScrollTo(contentHeight); }); }

    private void Credit(string f)
    {
      if (string.IsNullOrEmpty(f)) { creditTitle = ""; credits.Clear(); }
      else { creditTitle = p.brain.Get(f).ShortTitle; credits = p.brain.Credits(f); }
      Invalidate();
    }

    private void ScrollTo(int y)
    {
      int max = Math.Max(0, contentHeight - Height);
      y = Math.Max(0, Math.Min(max, y));
      if (y != scroll) { scroll = y; Invalidate(); }
    }

    // ---------------------------------------------------------------- drawing
    protected override void OnPaint(PaintEventArgs e)
    {
      try { Draw(e.Graphics); } catch (Exception x) { p.Log(x); }
    }

    private void Write(Graphics g, string t, Font f, Color c, Rectangle r, TextFormatFlags extra = TextFormatFlags.Default)
    {
      TextRenderer.DrawText(g, t, f, r, c, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | extra);
    }

    private Hit Add(Rectangle r, Action click, Action<Point> right, string t)
    {
      Hit h = new Hit { R = r, Click = click, Right = right, Tip = t };
      hits.Add(h);
      return h;
    }

    private bool Hot(Rectangle r) { return hover != null && hover.R == r; }

    private void Draw(Graphics g)
    {
      g.Clear(Color.Black);
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.InterpolationMode = InterpolationMode.HighQualityBicubic;
      hits.Clear();
      int pad = S(12), w = Width - pad * 2, y = S(10) - scroll, x = pad;
      if (w < S(60)) return;
      int lh = TextRenderer.MeasureText("Ag", body).Height, sh = TextRenderer.MeasureText("Ag", small).Height;

      y = Tabs(g, x, y, w, lh);
      if (p.store.Page == 0) { Finish(g, ForYou(g, x, y, w, lh, sh)); return; }

      // Pinned
      Write(g, "Pinned", bold, Ink, new Rectangle(x, y, w, lh));
      int aw = TextRenderer.MeasureText(g, "Add", small, Size.Empty, TextFormatFlags.NoPadding).Width;
      Rectangle add = new Rectangle(x + w - aw - S(8), y - S(4), aw + S(16), lh + S(8));
      Write(g, "Add", small, Hot(add) ? Color.White : Coral, new Rectangle(x + w - aw, y + (lh - sh) / 2, aw + S(2), sh));
      Add(add, delegate { AddMenu(new Point(add.Left, add.Bottom)); }, null, "Pin a playlist or what is playing");
      y += lh + S(8);
      int thumb = S(40), rowH = thumb + S(8), cols = Math.Max(1, w / S(230)), cw = w / cols;
      if (p.store.Pins.Count == 0)
      {
        Rectangle r = new Rectangle(x, y, w, sh * 3);
        Write(g, "Nothing pinned yet. Right-click a song, or choose Add.", small, Soft, r, TextFormatFlags.WordBreak);
        y += TextRenderer.MeasureText(g, "Nothing pinned yet. Right-click a song, or choose Add.", small, new Size(w, 999), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height + S(4);
      }
      else
      {
        for (int i = 0; i < p.store.Pins.Count; i++)
        {
          Pin pin = p.store.Pins[i];
          Rectangle r = new Rectangle(x + i % cols * cw - S(4), y + i / cols * rowH, cw, rowH);
          if (Hot(r)) using (Brush b = new SolidBrush(Raised)) g.FillRectangle(b, r);
          Rectangle a = new Rectangle(r.X + S(4), r.Y + S(4), thumb, thumb);
          DrawArt(g, pin, a);
          int tx = a.Right + S(10), tw = r.Right - tx - S(4), ty = r.Y + (rowH - lh - sh) / 2;
          Write(g, pin.Label, body, Ink, new Rectangle(tx, ty, tw, lh));
          Write(g, pin.Kind == "song" ? "Song" : pin.Kind == "artist" ? "Artist" : "Playlist", small, Soft, new Rectangle(tx, ty + lh, tw, sh));
          Add(r, delegate { p.PlayPin(pin); }, delegate(Point at) { PinMenu(pin, at); }, pin.Label);
        }
        y += (p.store.Pins.Count + cols - 1) / cols * rowH;
      }

      // Moods
      y += S(16);
      Write(g, "Moods", bold, Ink, new Rectangle(x, y, w, lh));
      y += lh + S(8);
      int mc = w >= S(380) ? 4 : 2, gap = S(10), mw = Math.Min((w - gap * (mc - 1)) / mc, S(170)), mh = mw * 10 / 16;
      for (int i = 0; i < 4; i++)
      {
        string m = Brain.Moods[i];
        Rectangle r = new Rectangle(x + i % mc * (mw + gap), y + i / mc * (mh + lh + S(14)), mw, mh + lh + S(6));
        Rectangle pic = new Rectangle(r.X, r.Y, mw, mh);
        DrawMood(g, m, pic);
        if (Hot(r)) using (Pen pen = new Pen(Coral, S(2))) g.DrawRectangle(pen, Rectangle.Inflate(pic, -S(1), -S(1)));
        Write(g, m, body, m == mood ? Coral : Ink, new Rectangle(r.X, pic.Bottom + S(4), mw, lh));
        Add(r, delegate { p.PlayMood(m); }, null, "Play " + m);
      }
      y += (4 / mc) * (mh + lh + S(14));
      y = Said(g, x, y, w);

      // Credits
      y += S(14);
      Write(g, "Credits", bold, Ink, new Rectangle(x, y, w, lh));
      y += lh + S(4);
      if (creditTitle.Length == 0) { Write(g, "Play a song to see who made it.", small, Soft, new Rectangle(x, y, w, sh)); y += sh; }
      else
      {
        Write(g, creditTitle, body, Coral, new Rectangle(x, y, w, lh)); y += lh + S(6);
        foreach (KeyValuePair<string, string> c in credits)
        {
          Write(g, c.Key, small, Soft, new Rectangle(x, y, w, sh)); y += sh;
          int hgt = TextRenderer.MeasureText(g, c.Value, body, new Size(w, 999), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
          Write(g, c.Value, body, Ink, new Rectangle(x, y, w, hgt + 2), TextFormatFlags.WordBreak); y += hgt + S(6);
        }
        if (credits.Count <= 1) { Write(g, "Nothing else is saved in this song.", small, Soft, new Rectangle(x, y, w, sh * 2), TextFormatFlags.WordBreak); y += sh * 2; }
      }
      Finish(g, y);
    }

    private void Finish(Graphics g, int y)
    {
      contentHeight = y + scroll + S(12);
      if (contentHeight > Height)
      {
        int bar = Math.Max(S(24), Height * Height / contentHeight), top = (int)((long)scroll * (Height - bar) / Math.Max(1, contentHeight - Height));
        using (Brush b = new SolidBrush(Line)) g.FillRectangle(b, Width - S(4), top, S(3), bar);
      }
      else if (scroll > 0) { scroll = 0; Invalidate(); }
    }

    private void DrawArt(Graphics g, Pin pin, Rectangle r)
    {
      string key = pin.Kind + "|" + pin.Key, file;
      if (!pinFile.TryGetValue(key, out file)) pinFile[key] = file = FileFor(pin);
      GraphicsState st = g.Save();
      if (pin.Kind == "artist") using (GraphicsPath c = new GraphicsPath()) { c.AddEllipse(r); g.SetClip(c, CombineMode.Intersect); }
      art.Draw(g, file, r, pin.Label, bold);
      g.Restore(st);
    }

    private string FileFor(Pin pin)
    {
      try
      {
        if (pin.Kind == "song") return pin.Key;
        if (pin.Kind == "artist") { Song a = p.brain.All().FirstOrDefault(x => Plugin.Same(x.Artist, pin.Key)) ?? p.brain.All().FirstOrDefault(x => p.brain.IsBy(x, pin.Key)); return a == null ? null : a.File; }
        string[] f; p.mb.Playlist_QueryFilesEx(pin.Key, out f); return f != null && f.Length > 0 ? f[0] : null;
      }
      catch (Exception e) { p.Log(e); return null; }
    }

    public void ClearArt() { art.Clear(); }

    private static void Fill(Graphics g, string hex, RectangleF r, bool round)
    {
      using (Brush b = new SolidBrush(ColorTranslator.FromHtml(hex))) if (round) g.FillEllipse(b, r); else g.FillRectangle(b, r);
    }

    private static void Disc(Graphics g, string hex, float cx, float cy, float rad) { Fill(g, hex, new RectangleF(cx - rad, cy - rad, rad * 2, rad * 2), true); }

    private void DrawMood(Graphics g, string m, Rectangle r)
    {
      GraphicsState st = g.Save();
      g.SetClip(r, CombineMode.Intersect);
      float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, h = r.Height;
      if (m == "Chill")
      {
        Fill(g, "#EAC9A6", r, false);
        Disc(g, "#F28B7A", cx, r.Y + h * .56f, h * .27f);
        Fill(g, "#3B6E70", new RectangleF(r.X, r.Y + h * .6f, r.Width, h * .41f), false);
        Fill(g, "#EAC9A6", new RectangleF(cx - h * .3f, r.Y + h * .72f, h * .6f, h * .03f), false);
        Fill(g, "#EAC9A6", new RectangleF(cx - h * .17f, r.Y + h * .83f, h * .34f, h * .03f), false);
      }
      else if (m == "Sleep")
      {
        Fill(g, "#20244A", r, false);
        Disc(g, "#F3E3BF", cx, cy, h * .28f);
        Disc(g, "#20244A", cx + h * .13f, cy - h * .09f, h * .24f);
        Disc(g, "#F3E3BF", cx - h * .52f, r.Y + h * .27f, h * .025f);
        Disc(g, "#F3E3BF", cx + h * .5f, r.Y + h * .33f, h * .025f);
        Disc(g, "#F3E3BF", cx + h * .36f, r.Y + h * .77f, h * .025f);
      }
      else if (m == "Focus")
      {
        Fill(g, "#D9D6C9", r, false);
        Disc(g, "#2A4B60", cx, cy, h * .37f);
        Disc(g, "#D9D6C9", cx, cy, h * .25f);
        Disc(g, "#F28B7A", cx, cy, h * .13f);
      }
      else
      {
        Fill(g, "#D9573B", r, false);
        PointF[] bolt = { new PointF(.06f, -.40f), new PointF(-.24f, .07f), new PointF(-.03f, .07f), new PointF(-.08f, .40f), new PointF(.24f, -.10f), new PointF(.03f, -.10f) };
        using (Brush b = new SolidBrush(ColorTranslator.FromHtml("#F5CE62"))) g.FillPolygon(b, bolt.Select(q => new PointF(cx + q.X * h, cy + q.Y * h)).ToArray());
      }
      g.Restore(st);
    }

    // ---------------------------------------------------------------- mouse
    private Hit At(Point pt) { for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].R.Contains(pt)) return hits[i]; return null; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
      Hit h = At(e.Location);
      if ((h == null) != (hover == null) || (h != null && h.R != hover.R))
      {
        hover = h; Cursor = h == null ? Cursors.Default : Cursors.Hand;
        tip.SetToolTip(this, h == null ? "" : h.Tip);
        Invalidate();
      }
      base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hover = null; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseWheel(MouseEventArgs e) { ScrollTo(scroll - e.Delta * S(48) / 120); base.OnMouseWheel(e); }

    protected override void OnMouseUp(MouseEventArgs e)
    {
      Hit h = At(e.Location);
      try
      {
        if (h != null && e.Button == MouseButtons.Left && h.Click != null) h.Click();
        if (h != null && e.Button == MouseButtons.Right && h.Right != null) h.Right(e.Location);
      }
      catch (Exception x) { p.Log(x); }
      base.OnMouseUp(e);
    }

    private ContextMenuStrip NewMenu()
    {
      ContextMenuStrip m = new ContextMenuStrip();
      m.Renderer = new Dark(); m.ShowImageMargin = false; m.Font = body; m.BackColor = Raised; m.ForeColor = Ink;
      m.Closed += delegate { BeginInvoke((Action)m.Dispose); };
      return m;
    }

    private void Put(ToolStripItemCollection to, string text, Action a)
    {
      ToolStripMenuItem i = new ToolStripMenuItem(text.Replace("&", "&&"));
      i.ForeColor = Ink;
      i.Click += delegate { try { a(); } catch (Exception x) { p.Log(x); } };
      to.Add(i);
    }

    private void PinMenu(Pin pin, Point at)
    {
      ContextMenuStrip m = NewMenu();
      Put(m.Items, "Play", delegate { p.PlayPin(pin); });
      if (pin.Kind == "song") Put(m.Items, "Start from this song", delegate { p.StartFrom(pin.Key); });
      if (p.store.Pins.IndexOf(pin) > 0) Put(m.Items, "Move to top", delegate { p.store.ToTop(pin); Invalidate(); });
      Put(m.Items, "Unpin", delegate { p.TogglePin(pin); });
      m.Show(this, at);
    }

    private void AddMenu(Point at)
    {
      ContextMenuStrip m = NewMenu();
      string f = p.mb.NowPlaying_GetFileUrl();
      if (!string.IsNullOrEmpty(f))
      {
        Song now = p.brain.Get(f);
        if (!p.store.IsPinned("song", f)) Put(m.Items, "Song playing now", delegate { p.TogglePin(new Pin("song", f, now.ShortTitle)); });
        if (now.Artist.Length > 0 && !p.store.IsPinned("artist", now.Artist)) Put(m.Items, "Artist playing now", delegate { p.TogglePin(new Pin("artist", now.Artist, now.Artist)); });
        if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
      }
      foreach (KeyValuePair<string, string> l in p.brain.Playlists())
      {
        KeyValuePair<string, string> list = l;
        if (!p.store.IsPinned("playlist", list.Key)) Put(m.Items, list.Value, delegate { p.TogglePin(new Pin("playlist", list.Key, list.Value)); });
      }
      if (m.Items.Count == 0) { m.Dispose(); Say("Everything here is already pinned"); return; }
      m.Show(this, at);
    }

    protected override void Dispose(bool disposing)
    {
      if (disposing) { ClearArt(); tip.Dispose(); body.Dispose(); bold.Dispose(); small.Dispose(); }
      base.Dispose(disposing);
    }

    private class Dark : ToolStripProfessionalRenderer
    {
      public Dark() : base(new Table()) { RoundedEdges = false; }
      protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Selected ? Coral : Ink; base.OnRenderItemText(e); }
      private class Table : ProfessionalColorTable
      {
        public override Color MenuItemSelected { get { return Line; } }
        public override Color MenuItemSelectedGradientBegin { get { return Line; } }
        public override Color MenuItemSelectedGradientEnd { get { return Line; } }
        public override Color MenuItemBorder { get { return Line; } }
        public override Color MenuBorder { get { return Line; } }
        public override Color ToolStripDropDownBackground { get { return Raised; } }
        public override Color SeparatorDark { get { return Line; } }
        public override Color SeparatorLight { get { return Raised; } }
      }
    }
  }
}
