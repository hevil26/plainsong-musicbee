// Plainsong for MusicBee, part 2: Right now, Your mixes, Add similar songs, Sort by flow, Your year.
// Offline. The only audio it reads is your own files, and only when you press Sort by flow.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace MusicBeePlugin
{
  internal class Made
  {
    public string Kind, Title, Sub;
    public List<string> Files = new List<string>();
    public List<string> Covers = new List<string>();
  }

  // ------------------------------------------------------------------ what was played and when, one line per play
  internal class History
  {
    private class Play { public DateTime At; public string File; public int Times; }

    private readonly string path;
    private readonly Plugin p;
    private readonly List<Play> plays = new List<Play>();
    private readonly Dictionary<string, int> known = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private readonly object gate = new object();

    public History(Plugin plugin, string folder)
    {
      p = plugin; path = Path.Combine(folder, "history.txt");
      if (!File.Exists(path)) return;
      foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
      {
        string[] c = line.Split(new[] { '\t' });
        DateTime at; int n;
        if (c.Length == 3 && DateTime.TryParseExact(c[0], "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out at) && int.TryParse(c[1], out n))
          plays.Add(new Play { At = at, Times = n, File = c[2] });
      }
    }

    private int CountOf(string f) { int n; int.TryParse(p.mb.Library_GetFileProperty(f, Plugin.FilePropertyType.PlayCount) ?? "", out n); return n; }

    public DateTime LastPlayed(string f)
    {
      string t = p.mb.Library_GetFileProperty(f, Plugin.FilePropertyType.LastPlayed) ?? "";
      DateTime d;
      return DateTime.TryParse(t, CultureInfo.CurrentCulture, DateTimeStyles.None, out d) || DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.MinValue;
    }

    // First run only: carry over MusicBee's own play counts, dated by when each song was last played.
    public void Begin(IEnumerable<Song> songs)
    {
      lock (gate)
      {
        if (File.Exists(path)) return;
        StringBuilder b = new StringBuilder();
        foreach (Song s in songs)
        {
          int n = CountOf(s.File); DateTime at = LastPlayed(s.File);
          known[s.File] = n;
          if (n < 1 || at == DateTime.MinValue) continue;
          Play x = new Play { At = at, File = s.File, Times = n };
          plays.Add(x); b.Append(Line(x));
        }
        File.WriteAllText(path, b.ToString(), new UTF8Encoding(false));
      }
    }

    private static string Line(Play x) { return x.At.ToString("s", CultureInfo.InvariantCulture) + "\t" + x.Times + "\t" + x.File + "\r\n"; }

    public void Started(string f) { if (!string.IsNullOrEmpty(f)) lock (gate) known[f] = CountOf(f); }

    // MusicBee decides what counts as a play. A skip changes a different counter, so it is not logged.
    public void Changed(string f)
    {
      if (string.IsNullOrEmpty(f)) return;
      lock (gate)
      {
        int before, now = CountOf(f);
        if (known.TryGetValue(f, out before) && now > before && File.Exists(path))
        {
          Play x = new Play { At = DateTime.Now, File = f, Times = 1 };
          plays.Add(x);
          File.AppendAllText(path, Line(x), new UTF8Encoding(false));
        }
        known[f] = now;
      }
    }

    public Dictionary<string, int> Total(Func<DateTime, bool> when)
    {
      Dictionary<string, int> r = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
      lock (gate) foreach (Play x in plays) if (when(x.At)) { int n; r.TryGetValue(x.File, out n); r[x.File] = n + x.Times; }
      return r;
    }

    public double[] Months(int year, Func<string, double> minutes)
    {
      double[] m = new double[12];
      lock (gate) foreach (Play x in plays) if (x.At.Year == year) m[x.At.Month - 1] += minutes(x.File) * x.Times;
      return m;
    }
  }

  internal partial class Brain
  {
    public static int Part(DateTime t) { int h = t.Hour; return h >= 5 && h < 12 ? 0 : h >= 12 && h < 17 ? 1 : h >= 17 && h < 21 ? 2 : 3; }
    private static readonly string[] PartNames = { "morning", "afternoon", "evening", "night" };

    public static double Minutes(Plugin p, string f)
    {
      double t = 0;
      foreach (string x in (p.mb.Library_GetFileProperty(f, Plugin.FilePropertyType.Duration) ?? "").Split(new[] { ':' })) { double n; double.TryParse(x, NumberStyles.Any, CultureInfo.InvariantCulture, out n); t = t * 60 + n; }
      return t / 60;
    }

    public string MadeKey(DateTime now) { return now.ToString("yyyyMMdd") + Part(now) + "/" + version; }

    // Right now first, then the mixes. The same all day (or part of the day), then refreshed.
    public List<Made> MakeForYou(DateTime now)
    {
      lock (gate)
      {
        Load();
        p.history.Begin(songs.Values);
        List<Made> r = new List<Made>();
        if (songs.Count == 0) return r;
        r.Add(RightNow(now));
        r.AddRange(Mixes(new Random(now.Year * 1000 + now.DayOfYear)));
        return r;
      }
    }

    private Made RightNow(DateTime now)
    {
      int part = Part(now);
      DateTime day = now.Hour < 5 ? now.AddDays(-1) : now;
      Random r = new Random(now.Year * 5000 + now.DayOfYear * 4 + part);
      Dictionary<string, int> here = p.history.Total(t => Part(t) == part);
      bool learned = here.Count >= 12;
      Made m = new Made { Kind = "now", Title = day.ToString("dddd", CultureInfo.InvariantCulture) + " " + PartNames[part] };
      m.Sub = learned ? "Songs you tend to play around this time." : (part == 0 ? "Easy songs to start the day." : part == 1 ? "Something livelier for the afternoon." : part == 2 ? "A lively mix for the evening." : "Softer songs for the night.") + " It learns as you listen.";
      m.Files = songs.Values.Select(s =>
      {
        int n; here.TryGetValue(s.File, out n);
        double soft = Math.Min(MoodScore(s, "Chill"), 6), loud = Math.Min(MoodScore(s, "Energy"), 6);
        double fit = part == 0 ? soft - loud * 0.5 : part == 1 ? loud * 0.8 : part == 2 ? loud * 0.7 + soft * 0.3 : soft - loud;
        return new { s, n = (fit + 2.5 * Math.Log(1 + n) + 4 * r.NextDouble()) * 1.0 - (Weight(s) < 1 ? 5 : 0) };
      }).OrderByDescending(x => x.n).Take(25).OrderBy(x => r.Next()).Select(x => x.s.File).ToList();
      return m;
    }

    // Who sings it: the credits if there are any, else the artist, unless that is a record label's or film company's channel.
    private static IEnumerable<string> Voices(Song s)
    {
      if (s.Singers.Count > 0) return s.Singers;
      string a = s.Artist;
      if (a.EndsWith("VEVO", StringComparison.Ordinal)) a = Regex.Replace(a.Substring(0, a.Length - 4), @"(\p{Ll})(\p{Lu})", "$1 $2");
      a = Regex.Replace(a, @"^\s*singer\s+|\s+official\s*$", "", RegexOptions.IgnoreCase).Trim();
      return a.Length < 2 || Regex.IsMatch(a, @"\b(t-?series|music|records?|entertainment|films?|movies|channel|songs?|studios?|company|tips|zee|yrf|saregama|shemaroo|sony|label|classics)\b", RegexOptions.IgnoreCase) ? new string[0] : new[] { a };
    }

    private List<Made> Mixes(Random r)
    {
      Dictionary<string, int> played = p.history.Total(t => true);
      Func<Song, double> worth = s => { int n; played.TryGetValue(s.File, out n); return 1 + Math.Log(1 + n); };
      List<Song> left = songs.Values.ToList();
      List<Made> mixes = new List<Made>();
      HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      while (mixes.Count < 4)
      {
        // A singer's own songs count, whether named in the credits, the artist or the title.
        var lead = left.SelectMany(s => Voices(s).Select(v => new { v, s })).GroupBy(x => x.v, StringComparer.OrdinalIgnoreCase)
          .Where(g => !used.Contains(g.Key) && g.Select(x => x.s).Distinct().Count() >= 4)
          .OrderByDescending(g => g.Sum(x => worth(x.s))).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        if (lead == null) break;
        used.Add(lead.Key);
        List<Song> own = songs.Values.Where(s => IsBy(s, lead.Key)).OrderByDescending(s => worth(s) * Weight(s) * (0.4 + r.NextDouble())).Take(18).ToList();
        List<Song> near = songs.Values.Where(s => !IsBy(s, lead.Key)).Select(s => new { s, n = own.Take(6).Average(o => Likeness(o, s)) * Weight(s) * (0.7 + 0.6 * r.NextDouble()) })
          .Where(x => x.n > 2).OrderByDescending(x => x.n).Take(Math.Min(12, 30 - own.Count)).Select(x => x.s).ToList();
        List<Song> all = own.Concat(near).OrderBy(x => r.Next()).ToList();
        Made m = new Made { Kind = "mix", Title = lead.Key + " mix", Files = all.Select(s => s.File).ToList() };
        List<string> with = all.SelectMany(Voices).Where(v => !Plugin.Same(v, lead.Key)).GroupBy(v => v, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(2).Select(g => g.Key).ToList();
        m.Sub = with.Count > 0 ? "with " + string.Join(", ", with) : Plugin.Count(m.Files.Count);
        m.Covers = own.Concat(near).Take(4).Select(s => s.File).ToList();
        mixes.Add(m);
        left = left.Where(s => !IsBy(s, lead.Key)).ToList();
      }
      List<string> old = played.Where(k => k.Value >= 3 && songs.ContainsKey(k.Key)).Where(k => { DateTime d = p.history.LastPlayed(k.Key); return d != DateTime.MinValue && d < DateTime.Now.AddYears(-1); }).Select(k => k.Key).OrderBy(x => r.Next()).Take(30).ToList();
      if (old.Count >= 5) mixes.Add(new Made { Kind = "mix", Title = "Forgotten favourites", Sub = "Not played for a year", Files = old, Covers = old.Take(4).ToList() });
      return mixes;
    }

    // Songs that suit what is coming up but are not in it, best first.
    public List<string> Extra(IList<string> coming, ICollection<string> have, int count)
    {
      lock (gate)
      {
        Load();
        HashSet<string> skip = new HashSet<string>(have, StringComparer.OrdinalIgnoreCase);
        List<Song> basis = coming.OrderBy(x => rnd.Next()).Take(12).Select(Get).ToList();
        if (basis.Count == 0) return new List<string>();
        return songs.Values.Where(s => !skip.Contains(s.File))
          .Select(s => new { s, n = basis.Select(b => Likeness(b, s)).OrderByDescending(x => x).Take(3).Average() * Weight(s) * (0.85 + 0.3 * rnd.NextDouble()) })
          .Where(x => x.n >= 1).OrderByDescending(x => x.n).Take(count).Select(x => x.s.File).ToList();
      }
    }
  }

  // ------------------------------------------------------------------ tempo, key and loudness of one song, worked out from the sound itself
  internal class Sound
  {
    public double Bpm, Energy;
    public int Key = -1; // 0-11 major from C, 12-23 minor from C

    public static Sound From(float[] x, int rate)
    {
      if (rate > 30000) { float[] h = new float[x.Length / 2]; for (int i = 0; i < h.Length; i++) h[i] = (x[2 * i] + x[2 * i + 1]) / 2; x = h; rate /= 2; }
      Sound s = new Sound();
      if (x.Length < rate * 8) return s;
      double sum = 0; foreach (float v in x) sum += v * v;
      double rms = Math.Sqrt(sum / x.Length);
      if (rms < 1e-4) return s;

      // Tempo: how strongly the attacks repeat at each spacing.
      const int N = 1024, Hop = 256;
      int frames = (x.Length - N) / Hop;
      double[] flux = new double[frames], prev = new double[N / 2], re = new double[N], im = new double[N];
      double[] win = new double[N]; for (int i = 0; i < N; i++) win[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / N);
      for (int f = 0; f < frames; f++)
      {
        for (int i = 0; i < N; i++) { re[i] = x[f * Hop + i] * win[i]; im[i] = 0; }
        Fft(re, im);
        double d = 0;
        for (int k = 1; k < N / 2; k++) { double m = Math.Log(1 + 100 * Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / rms / N * 8); if (m > prev[k]) d += m - prev[k]; prev[k] = m; }
        flux[f] = f == 0 ? 0 : d;
      }
      int w = (int)(0.4 * rate / Hop);
      double[] on = new double[frames]; double run = 0;
      for (int i = 0; i < frames; i++) { run += flux[i]; if (i >= w) run -= flux[i - w]; on[i] = Math.Max(0, flux[i] - run / Math.Min(i + 1, w)); }
      double mean = on.Average(); for (int i = 0; i < frames; i++) on[i] -= mean;
      double fps = (double)rate / Hop, best = 0;
      int lo = (int)(fps * 60 / 185), hi = (int)(fps * 60 / 62) + 1;
      double[] ac = new double[hi * 8 + 12];
      for (int lag = 0; lag < ac.Length && lag < frames - 1; lag++) { double a = 0; for (int i = lag; i < frames; i++) a += on[i] * on[i - lag]; ac[lag] = a / (frames - lag); }
      // A true beat also repeats after two, four and eight beats. An off-beat pattern (three against four) does not.
      Func<double, int, double> peak = (at, room) => { double m = double.MinValue; for (int i = (int)Math.Round(at) - room; i <= (int)Math.Round(at) + room; i++) if (i > 0 && i < ac.Length) m = Math.Max(m, ac[i]); return m; };
      for (double lag = lo; lag <= hi; lag += 0.25)
      {
        double o = Math.Log(fps * 60 / lag / 108, 2) / 0.8;
        double v = (0.7 * peak(lag, 0) + 0.7 * peak(2 * lag, 0) + peak(4 * lag, 1) + 0.7 * peak(8 * lag, 1)) * Math.Exp(-0.5 * o * o);
        if (v <= best) continue;
        best = v; s.Bpm = lag;
      }
      if (s.Bpm > 0)
      {
        // The eighth repeat gives the finest reading of the spacing.
        int at = (int)Math.Round(s.Bpm * 8), top8 = at; for (int i = at - 3; i <= at + 3; i++) if (i > 1 && i < ac.Length - 1 && ac[i] > ac[top8]) top8 = i;
        double den = ac[top8 - 1] - 2 * ac[top8] + ac[top8 + 1], shift = Math.Abs(den) < 1e-12 ? 0 : 0.5 * (ac[top8 - 1] - ac[top8 + 1]) / den;
        s.Bpm = fps * 60 * 8 / (top8 + Math.Max(-0.5, Math.Min(0.5, shift)));
      }

      // Key: which of the 24 scales the notes fit best.
      const int M = 8192;
      double[] chroma = new double[12]; re = new double[M]; im = new double[M];
      for (int at = 0; at + M <= x.Length; at += M)
      {
        for (int i = 0; i < M; i++) { re[i] = x[at + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / M)); im[i] = 0; }
        Fft(re, im);
        for (int k = 1; k < M / 2; k++)
        {
          double hz = (double)k * rate / M; if (hz < 110) continue; if (hz > 1800) break;
          double note = 69 + 12 * Math.Log(hz / 440, 2); int pc = (int)Math.Round(note);
          if (Math.Abs(note - pc) > 0.35) continue;
          chroma[(pc % 12 + 12) % 12] += Math.Sqrt(Math.Sqrt(re[k] * re[k] + im[k] * im[k]));
        }
      }
      double[] maj = { 6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88 }, min = { 6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17 };
      double top = double.MinValue;
      for (int k = 0; k < 24; k++) { double c = Corr(chroma, k < 12 ? maj : min, k % 12); if (c > top) { top = c; s.Key = k; } }
      s.Energy = Math.Max(0, Math.Min(1, (20 * Math.Log10(rms) + 30) / 24));
      return s;
    }

    private static double Corr(double[] c, double[] prof, int root)
    {
      double mc = c.Average(), mp = prof.Average(), a = 0, b = 0, d = 0;
      for (int i = 0; i < 12; i++) { double u = c[(i + root) % 12] - mc, v = prof[i] - mp; a += u * v; b += u * u; d += v * v; }
      return b == 0 ? 0 : a / Math.Sqrt(b * d);
    }

    private static void Fft(double[] re, double[] im)
    {
      int n = re.Length;
      for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; } }
      for (int len = 2; len <= n; len <<= 1)
      {
        double a = -2 * Math.PI / len, cr = Math.Cos(a), ci = Math.Sin(a); int half = len / 2;
        for (int i = 0; i < n; i += len)
        {
          double wr = 1, wi = 0;
          for (int k = i; k < i + half; k++)
          {
            double xr = re[k + half] * wr - im[k + half] * wi, xi = re[k + half] * wi + im[k + half] * wr;
            re[k + half] = re[k] - xr; im[k + half] = im[k] - xi; re[k] += xr; im[k] += xi;
            double t = wr * cr - wi * ci; wi = wr * ci + wi * cr; wr = t;
          }
        }
      }
    }

    // Steps around the circle of fifths; relative major and minor sit together.
    private static int Wheel(int key) { return key < 12 ? key * 7 % 12 : (key - 12 + 3) * 7 % 12; }

    public static double Jump(Sound a, Sound b)
    {
      double n = 0;
      if (a.Bpm > 0 && b.Bpm > 0) { double o = Math.Abs(Math.Log(a.Bpm / b.Bpm, 2)); n += 6 * Math.Min(o, Math.Abs(1 - o) + 0.12); } else n += 1.2;
      if (a.Key >= 0 && b.Key >= 0) { int d = Math.Abs(Wheel(a.Key) - Wheel(b.Key)); n += 0.3 * Math.Min(d, 12 - d) + ((a.Key < 12) != (b.Key < 12) ? 0.15 : 0); } else n += 0.8;
      return n + Math.Abs(a.Energy - b.Energy);
    }

    // Nearest next song each time, then undo crossings while that makes the whole run smoother.
    public static List<int> Order(IList<Sound> s, Sound from)
    {
      int n = s.Count; List<int> o = new List<int>(); List<int> rest = Enumerable.Range(0, n).ToList(); Sound at = from;
      while (rest.Count > 0) { int b = at == null ? rest[0] : rest.OrderBy(i => Jump(at, s[i])).First(); o.Add(b); rest.Remove(b); at = s[b]; }
      Func<int, Sound> g = i => i < 0 ? from : s[o[i]];
      Func<Sound, Sound, double> j = (a, b) => a == null || b == null ? 0 : Jump(a, b);
      bool better = true;
      for (int pass = 0; better && pass < 20 && n <= 300; pass++)
      {
        better = false;
        for (int i = from == null ? 1 : 0; i < n - 1; i++) for (int k = i + 1; k < n; k++)
        {
          Sound after = k + 1 < n ? g(k + 1) : null;
          if (j(g(i - 1), g(k)) + j(g(i), after) + 1e-9 < j(g(i - 1), g(i)) + j(g(k), after)) { o.Reverse(i, k - i + 1); better = true; }
        }
      }
      return o;
    }

    // ---- reading the file through MusicBee's own decoder
    [StructLayout(LayoutKind.Sequential)]
    private struct Info { public int Freq, Chans, Flags, Type, Orig, Plugin, Sample; public IntPtr Name; }
    [DllImport("bass.dll")] private static extern bool BASS_ChannelGetInfo(int h, out Info i);
    [DllImport("bass.dll")] private static extern long BASS_ChannelGetLength(int h, int mode);
    [DllImport("bass.dll")] private static extern bool BASS_ChannelSetPosition(int h, long pos, int mode);
    [DllImport("bass.dll")] private static extern int BASS_ChannelGetData(int h, [Out] float[] buf, int len);
    [DllImport("bass.dll")] private static extern bool BASS_StreamFree(int h);
    private const int Decode = 0x200000, Float = 0x40000000;

    public static Sound Read(Plugin p, string file)
    {
      int h = p.mb.Player_OpenStreamHandle(file, false, false, Plugin.ReplayGainMode.Off);
      if (h == 0) return new Sound();
      try
      {
        Info i;
        if (!BASS_ChannelGetInfo(h, out i) || (i.Flags & Decode) == 0 || i.Freq < 8000 || i.Chans < 1) return new Sound();
        long len = BASS_ChannelGetLength(h, 0); int unit = i.Chans * 4;
        if (len > 0) BASS_ChannelSetPosition(h, (long)(len * 0.3) / unit * unit, 0);
        float[] mono = new float[i.Freq * 40], buf = new float[8192 * i.Chans]; int at = 0;
        while (at < mono.Length)
        {
          int got = BASS_ChannelGetData(h, buf, buf.Length * 4 | Float);
          if (got <= 0) break;
          for (int f = 0; f < got / 4 / i.Chans && at < mono.Length; f++) { float v = 0; for (int c = 0; c < i.Chans; c++) v += buf[f * i.Chans + c]; mono[at++] = v / i.Chans; }
        }
        Array.Resize(ref mono, at);
        return From(mono, i.Freq);
      }
      finally { BASS_StreamFree(h); }
    }
  }

  // ------------------------------------------------------------------ working on the queue
  public partial class Plugin
  {
    internal History history;
    private readonly Dictionary<string, Sound> sounds = new Dictionary<string, Sound>(StringComparer.OrdinalIgnoreCase);
    private bool soundsRead; private int listening;
    private string SoundsFile { get { return Path.Combine(store.Folder, "tempo2.txt"); } }

    private string[] Queue(out int now)
    {
      string[] all; mb.NowPlayingList_QueryFilesEx(null, out all);
      now = mb.NowPlayingList_GetCurrentIndex();
      return all ?? new string[0];
    }

    // Swaps only what is still to come. The song that is playing carries on.
    private void SetComing(int now, int length, IList<string> next)
    {
      for (int i = length - 1; i > now; i--) mb.NowPlayingList_RemoveAt(i);
      mb.NowPlayingList_QueueFilesLast(next.ToArray());
    }

    internal void AddSimilar()
    {
      int now; string[] all = Queue(out now);
      if (all.Length == 0) { Say("Play something first, then I can add songs like it."); return; }
      List<string> coming = all.Skip(now + 1).ToList();
      List<string> extra = brain.Extra(coming.Count > 0 ? coming : all.ToList(), all, Math.Max(5, Math.Min(15, coming.Count / 3)));
      if (extra.Count == 0) { Say("No other songs in your library are close enough to add."); return; }
      List<string> next = new List<string>(); int e = 0;
      for (int i = 0; i < coming.Count; i++) { next.Add(coming[i]); if (i % 3 == 2 && e < extra.Count) next.Add(extra[e++]); }
      while (e < extra.Count) next.Add(extra[e++]);
      SetComing(now, all.Length, next);
      Say("Added " + (extra.Count == 1 ? "1 similar song" : extra.Count + " similar songs") + ". Your saved playlists are unchanged.");
    }

    internal void SortFlow()
    {
      int now; string[] all = Queue(out now);
      if (all.Length - now - 1 < 3) { Say("Line up a few songs first, then I can sort them."); return; }
      if (Interlocked.Exchange(ref listening, 1) == 1) { Say("Still listening to your songs."); return; }
      Say("Listening to the start of your queue");
      Thread t = new Thread(() =>
      {
        try
        {
          ReadSounds();
          List<string> need = all.Skip(Math.Max(now, 0)).Take(150).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !sounds.ContainsKey(f)).ToList();
          StringBuilder fresh = new StringBuilder();
          for (int i = 0; i < need.Count; i++)
          {
            Say("Listening to song " + (i + 1) + " of " + need.Count);
            Sound s; try { s = Sound.Read(this, need[i]); } catch (Exception e) { Log(e); s = new Sound(); if (e is DllNotFoundException || e is EntryPointNotFoundException) break; }
            sounds[need[i]] = s;
            if (s.Bpm > 0) fresh.Append(string.Format(CultureInfo.InvariantCulture, "{0:0.0}\t{1}\t{2:0.000}\t{3}\r\n", s.Bpm, s.Key, s.Energy, need[i]));
          }
          if (fresh.Length > 0) File.AppendAllText(SoundsFile, fresh.ToString(), new UTF8Encoding(false));
          if (board != null) board.Do(FinishFlow);
        }
        catch (Exception e) { Log(e); Say("Could not sort these songs."); }
        finally { listening = 0; }
      });
      t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start();
    }

    private void ReadSounds()
    {
      if (soundsRead) return; soundsRead = true;
      string old = Path.Combine(store.Folder, "tempo.txt"); if (File.Exists(old)) File.Delete(old); // readings from before the beat finding was improved
      if (!File.Exists(SoundsFile)) return;
      foreach (string line in File.ReadAllLines(SoundsFile, Encoding.UTF8))
      {
        string[] c = line.Split(new[] { '\t' }); double b, e; int k;
        if (c.Length == 4 && double.TryParse(c[0], NumberStyles.Any, CultureInfo.InvariantCulture, out b) && int.TryParse(c[1], out k) && double.TryParse(c[2], NumberStyles.Any, CultureInfo.InvariantCulture, out e))
          sounds[c[3]] = new Sound { Bpm = b, Key = k, Energy = e };
      }
    }

    // The queue is read again here, in case it moved on while listening.
    private void FinishFlow()
    {
      int now; string[] all = Queue(out now);
      List<string> coming = all.Skip(now + 1).ToList();
      if (coming.Count < 2) return;
      Func<string, Sound> of = f => { Sound s; return sounds.TryGetValue(f, out s) ? s : null; };
      List<string> known = coming.Where(f => of(f) != null && of(f).Bpm > 0).ToList(), rest = coming.Where(f => of(f) == null || of(f).Bpm <= 0).ToList();
      if (known.Count < 2) { Say("I could not read the tempo of these songs, so the order is unchanged."); return; }
      Sound from = now >= 0 ? of(all[now]) : null; if (from != null && from.Bpm <= 0) from = null;
      List<int> order = Sound.Order(known.Select(of).ToList(), from);
      SetComing(now, all.Length, order.Select(i => known[i]).Concat(rest).ToList());
      Say("Sorted " + Count(known.Count) + " so tempo and key change gently from one to the next.");
    }

    internal void PlayMade(Made m)
    {
      bool ok = Play(m.Files);
      if (board != null) board.SetMood(null);
      Say(ok ? "Playing " + m.Title + ", " + Count(m.Files.Count) : "Nothing to play yet");
    }

    private YearForm yearForm;
    internal void ShowYear()
    {
      if (yearForm != null && !yearForm.IsDisposed) { yearForm.Activate(); return; }
      yearForm = new YearForm(this, DateTime.Now.Year, board == null ? 1f : board.Zoom);
      IntPtr main = mb.MB_GetWindowHandle();
      yearForm.Place(main);
    }
  }

  // ------------------------------------------------------------------ Your year
  internal class YearForm : Form
  {
    private class Handle : IWin32Window { public IntPtr H; IntPtr IWin32Window.Handle { get { return H; } } }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out Box r);
    [StructLayout(LayoutKind.Sequential)] private struct Box { public int L, T, R, B; }

    private readonly float s; private readonly int year;
    private readonly Font huge, head, body, small;
    private readonly Art art;
    private readonly List<KeyValuePair<string, double>> singers;
    private readonly Dictionary<string, string> cover = new Dictionary<string, string>();
    private readonly List<KeyValuePair<string, int>> songs;
    private readonly double[] months; private readonly string line;
    private Point grab; private Rectangle close; private bool hot;

    public YearForm(Plugin p, int y, float zoom)
    {
      s = zoom; year = y;
      SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
      FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; KeyPreview = true; BackColor = Color.Black; AutoScaleMode = AutoScaleMode.None;
      StartPosition = FormStartPosition.Manual; ClientSize = new Size(S(720), S(500)); Text = "Your " + y;
      huge = new Font("Segoe UI", 18f, FontStyle.Bold); head = new Font("Segoe UI", 9f, FontStyle.Bold); body = new Font("Segoe UI", 9f); small = new Font("Segoe UI", 8.25f);
      art = new Art(p, this);
      p.brain.MakeForYou(DateTime.Now);
      Dictionary<string, int> n = p.history.Total(t => t.Year == y);
      Dictionary<string, double> mins = n.Keys.ToDictionary(f => f, f => Brain.Minutes(p, f), StringComparer.OrdinalIgnoreCase);
      months = p.history.Months(y, f => { double m; return mins.TryGetValue(f, out m) ? m : 0; });
      double total = months.Sum(); int plays = n.Values.Sum();
      songs = n.OrderByDescending(k => k.Value).ThenByDescending(k => k.Value * mins[k.Key]).Take(5).Select(k => new KeyValuePair<string, int>(p.brain.Get(k.Key).ShortTitle, k.Value)).ToList();
      // Someone heard only on the same songs as a singer already shown would repeat that picture, so they are left out.
      singers = new List<KeyValuePair<string, double>>(); HashSet<string> shown = new HashSet<string>();
      foreach (var g in n.SelectMany(k => p.brain.VoicesOf(k.Key).Select(v => new { v, f = k.Key, m = k.Value * mins[k.Key] })).GroupBy(x => x.v, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Sum(x => x.m)))
      {
        var pick = g.OrderByDescending(x => x.m).FirstOrDefault(x => !shown.Contains(x.f));
        if (pick == null) continue;
        shown.Add(pick.f); cover[g.Key] = pick.f; singers.Add(new KeyValuePair<string, double>(g.Key, g.Sum(x => x.m)));
        if (singers.Count == 5) break;
      }
      int top = Array.IndexOf(months, months.Max());
      line = plays == 0 ? "Nothing played yet this year. Come back after a few songs." :
        plays.ToString("N0", CultureInfo.InvariantCulture) + (plays == 1 ? " song played over " : " songs played over ") + Long(total) + ". " + (months.Count(m => m > 0) > 1 ? Month(top) + " was your busiest month." : "All of it in " + Month(top) + ".");
    }

    private static string Month(int m) { return CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(m + 1); }
    private static string Long(double min) { if (min < 90) { int m = Math.Max(1, (int)Math.Round(min)); return m == 1 ? "1 minute" : m + " minutes"; } int h = (int)Math.Round(min / 60); return h + " hours"; }
    private int S(double n) { return (int)Math.Round(n * s); }

    public void Place(IntPtr main)
    {
      Box b; Rectangle area = GetWindowRectSafe(main, out b) ? Rectangle.FromLTRB(b.L, b.T, b.R, b.B) : Screen.PrimaryScreen.WorkingArea;
      Rectangle scr = Screen.FromRectangle(area).WorkingArea;
      Location = new Point(Math.Max(scr.Left, Math.Min(scr.Right - Width, area.Left + (area.Width - Width) / 2)), Math.Max(scr.Top, Math.Min(scr.Bottom - Height, area.Top + (area.Height - Height) / 2)));
      if (main == IntPtr.Zero) Show(); else Show(new Handle { H = main });
    }

    private static bool GetWindowRectSafe(IntPtr h, out Box b) { b = new Box(); try { return h != IntPtr.Zero && GetWindowRect(h, out b); } catch { return false; } }

    private void Write(Graphics g, string t, Font f, Color c, Rectangle r, TextFormatFlags x = TextFormatFlags.Default) { TextRenderer.DrawText(g, t, f, r, c, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | x); }

    protected override void OnPaint(PaintEventArgs e)
    {
      Graphics g = e.Graphics; g.Clear(Color.Black); g.InterpolationMode = InterpolationMode.HighQualityBicubic;
      using (Pen pen = new Pen(Board.Line)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
      int x = S(28), w = Width - S(56), lh = TextRenderer.MeasureText("Ag", body).Height, y = S(22);
      Write(g, "Your " + year, huge, Board.Ink, new Rectangle(x, y, w - S(60), S(36)));
      int cw = TextRenderer.MeasureText(g, "Close", body, Size.Empty, TextFormatFlags.NoPadding).Width;
      close = new Rectangle(Width - S(28) - cw - S(8), y, cw + S(16), lh + S(12));
      Write(g, "Close", body, hot ? Color.White : Board.Coral, new Rectangle(Width - S(28) - cw, y + S(6), cw + S(2), lh));
      y += S(38); Write(g, line, body, Board.Soft, new Rectangle(x, y, w, lh)); y += lh + S(20);
      if (singers.Count == 0) return;

      // Most heard singers: the more hours, the bigger the picture.
      double big = singers[0].Value; int left = x, bottom = y + S(150);
      double wide = singers.Sum(k => 64 + 86 * Math.Sqrt(k.Value / Math.Max(big, 0.01))), fit = Math.Min(1, (w / s - 16 * (singers.Count - 1)) / wide);
      foreach (KeyValuePair<string, double> k in singers)
      {
        int side = S(fit * (64 + 86 * Math.Sqrt(k.Value / Math.Max(big, 0.01))));
        art.Draw(g, cover[k.Key], new Rectangle(left, bottom - side, side, side), k.Key, body);
        Write(g, k.Key, head, Board.Ink, new Rectangle(left, bottom + S(8), side + S(8), lh));
        Write(g, Long(k.Value), small, Board.Soft, new Rectangle(left, bottom + S(8) + lh, side + S(8), lh));
        left += side + S(16);
      }
      y = bottom + lh * 2 + S(32);
      int half = (w - S(40)) / 2;
      Write(g, "Most played songs", head, Board.Ink, new Rectangle(x, y, half, lh));
      for (int i = 0; i < songs.Count; i++)
      {
        int yy = y + lh + S(10) + i * (lh + S(7));
        Write(g, songs[i].Key, body, Board.Ink, new Rectangle(x, yy, half - S(70), lh));
        Write(g, songs[i].Value == 1 ? "1 play" : songs[i].Value + " plays", body, Board.Soft, new Rectangle(x + half - S(66), yy, S(66), lh), TextFormatFlags.Right);
      }
      int mx = x + half + S(40); Write(g, months.Max() >= 90 ? "Hours each month" : "Minutes each month", head, Board.Ink, new Rectangle(mx, y, half, lh));
      int barTop = y + lh + S(10), barH = 4 * (lh + S(7)), step = half / 12; double most = Math.Max(months.Max(), 0.01);
      for (int m = 0; m < 12; m++)
      {
        int hgt = Math.Max(S(2), (int)(barH * months[m] / most));
        using (Brush b = new SolidBrush(months[m] > 0 && months[m] == most ? Board.Coral : Color.FromArgb(72, 72, 72))) g.FillRectangle(b, mx + m * step, barTop + barH - hgt, step - S(4), hgt);
        Write(g, Month(m).Substring(0, 1), small, Board.Soft, new Rectangle(mx + m * step, barTop + barH + S(4), step - S(4), lh), TextFormatFlags.HorizontalCenter);
      }
    }

    protected override void OnMouseDown(MouseEventArgs e) { grab = e.Location; base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
      bool h = close.Contains(e.Location); if (h != hot) { hot = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(); }
      if (e.Button == MouseButtons.Left && !close.Contains(grab)) Location = new Point(Location.X + e.X - grab.X, Location.Y + e.Y - grab.Y);
      base.OnMouseMove(e);
    }
    protected override void OnMouseUp(MouseEventArgs e) { if (close.Contains(e.Location) && close.Contains(grab)) Close(); base.OnMouseUp(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); base.OnKeyDown(e); }
    protected override void Dispose(bool d) { if (d) { art.Clear(); huge.Dispose(); head.Dispose(); body.Dispose(); small.Dispose(); } base.Dispose(d); }
  }

  // ------------------------------------------------------------------ small square pictures, read off the drawing thread
  internal class Art
  {
    private readonly Plugin p; private readonly Control owner;
    private readonly Dictionary<string, Image> have = new Dictionary<string, Image>();
    public Art(Plugin plugin, Control c) { p = plugin; owner = c; }
    public void Clear() { foreach (Image i in have.Values) if (i != null) i.Dispose(); have.Clear(); }

    public void Draw(Graphics g, string file, Rectangle r, string label, Font f)
    {
      using (Brush b = new SolidBrush(Board.Line)) g.FillRectangle(b, r);
      Image img = null; string key = file + "|" + r.Width;
      if (!string.IsNullOrEmpty(file) && !have.TryGetValue(key, out img))
      {
        if (have.Count > 120) Clear();
        have[key] = null; Load(key, file, r.Width);
      }
      if (img != null) g.DrawImage(img, r);
      else if (label != null && label.Length > 0) TextRenderer.DrawText(g, label.Substring(0, 1).ToUpperInvariant(), f, r, Board.Soft, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private void Load(string key, string file, int size)
    {
      ThreadPool.QueueUserWorkItem(delegate
      {
        try
        {
          Plugin.PictureLocations loc; string url; byte[] data;
          if (!p.mb.Library_GetArtworkEx(file, 0, true, out loc, out url, out data) || data == null || data.Length == 0) return;
          using (MemoryStream ms = new MemoryStream(data)) using (Image full = Image.FromStream(ms))
          {
            Bitmap t = new Bitmap(size, size); int side = Math.Min(full.Width, full.Height);
            using (Graphics g = Graphics.FromImage(t))
            {
              g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
              g.DrawImage(full, new Rectangle(0, 0, size, size), new Rectangle((full.Width - side) / 2, (full.Height - side) / 2, side, side), GraphicsUnit.Pixel);
            }
            if (owner.IsHandleCreated && !owner.IsDisposed) owner.BeginInvoke((Action)delegate { have[key] = t; owner.Invalidate(); });
          }
        }
        catch (Exception e) { p.Log(e); }
      });
    }
  }
}
