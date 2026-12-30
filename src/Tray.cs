// The cross hides MusicBee in the tray instead of closing it. Optional: see Preferences > Plugins > Plainsong.
// Only a real mouse click on the cross is caught. Exit in the menu, Alt+F4, Windows shutting down and updates all close MusicBee as usual.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MusicBeePlugin
{
  internal class Tray : NativeWindow, IMessageFilter
  {
    private const int WmShow = 0x18, WmClose = 0x10, WmSysCommand = 0x112, ScClose = 0xF060;
    private readonly Plugin plugin;
    private readonly Form main;
    internal Form Main { get { return main; } }
    private NotifyIcon icon;
    private ContextMenuStrip menu;
    private Timer watch; private int clickedAt, hiddenAt; private bool clicked, quitting, ended;
    internal bool Hidden { get; private set; }

    // Windows calls sit here so the rules can be tested without MusicBee.
    internal static Func<IntPtr, IntPtr> Root = h => GetAncestor(h, 2);
    internal static Func<Point> Where = () => { int p = GetMessagePos(); return new Point((short)(p & 0xFFFF), (short)(p >> 16)); };
    internal static Action<IntPtr, bool> Display = (h, on) => { ShowWindow(h, on ? 5 : 0); if (on) SetForegroundWindow(h); };
    internal static Func<IntPtr, bool> Usable = h => IsWindowEnabled(h);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint how);
    [DllImport("user32.dll")] private static extern int GetMessagePos();
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr h);

    // Must be made on the thread that owns MusicBee's window.
    public Tray(Plugin plugin, Form main)
    {
      this.plugin = plugin; this.main = main;
      main.HandleCreated += Attach;
      if (main.IsHandleCreated) AssignHandle(main.Handle);
      Application.AddMessageFilter(this);
    }

    private void Attach(object s, EventArgs e) { if (!ended && Handle != main.Handle) { if (Handle != IntPtr.Zero) ReleaseHandle(); AssignHandle(main.Handle); } }

    // Remembers whether the last thing the person did was click the cross. Never blocks a message.
    public bool PreFilterMessage(ref Message m)
    {
      switch (m.Msg)
      {
        case 0x201: case 0x202: case 0xA1: case 0xA2: // left button down or up, inside the window or on its frame
          bool on = false;
          try { on = main.IsHandleCreated && Root(m.HWnd) == main.Handle && Corner().Contains(Where()); } catch (Exception e) { plugin.Log(e); }
          clicked = on; clickedAt = Environment.TickCount; break;
        case 0x100: case 0x104: case 0x204: case 0xA4: clicked = false; break; // a key or the right button
      }
      return false;
    }

    private Rectangle Corner()
    {
      Rectangle b = main.Bounds; int h = Math.Max(48, SystemInformation.CaptionHeight * 2), w = h * 5 / 2;
      return new Rectangle(b.Right - w, b.Top, w, h);
    }

    protected override void WndProc(ref Message m)
    {
      bool close = m.Msg == WmClose || (m.Msg == WmSysCommand && ((int)m.WParam.ToInt64() & 0xFFF0) == ScClose);
      if (close && ByCross())
      {
        clicked = false;
        try { Hide(); m.Result = IntPtr.Zero; return; } catch (Exception e) { plugin.Log(e); } // if hiding fails, close as usual
      }
      if (Hidden && unchecked(Environment.TickCount - hiddenAt) > 1500 && Calling(ref m)) { try { Show(); } catch (Exception e) { plugin.Log(e); } }
      base.WndProc(ref m);
      if (m.Msg == WmShow && m.WParam != IntPtr.Zero && Hidden) Shown(); // MusicBee, or a second start of it, brought the window back
    }

    // Something asked for this window while it is hidden.
    private static bool Calling(ref Message m)
    {
      return (m.Msg == 0x06 && ((int)m.WParam.ToInt64() & 0xFFFF) != 0) || m.Msg == 0x4A
        || (m.Msg == WmSysCommand && ((int)m.WParam.ToInt64() & 0xFFF0) == 0xF120);
    }

    private bool ByCross() { return clicked && !quitting && !ended && !Hidden && unchecked(Environment.TickCount - clickedAt) < 5000 && Usable(main.Handle); }

    // Starting MusicBee again while it is hidden only runs a second copy that notices the first and leaves.
    // MusicBee never hears of it, so while hidden, and only then, look for that second copy twice a second.
    internal static Func<bool> Again = delegate
    {
      bool other = false;
      using (System.Diagnostics.Process me = System.Diagnostics.Process.GetCurrentProcess())
        foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcessesByName(me.ProcessName))
          using (p) if (p.Id != me.Id && p.SessionId == me.SessionId) other = true;
      return other;
    };
    internal void Look() { try { if (Hidden && Again()) Show(); } catch (Exception e) { plugin.Log(e); } }

    private void Hide()
    {
      hiddenAt = Environment.TickCount;
      menu = new ContextMenuStrip();
      menu.Items.Add("Show MusicBee", null, delegate { Show(); });
      menu.Items.Add("Play or pause", null, delegate { plugin.mb.Player_PlayPause(); });
      menu.Items.Add("Next song", null, delegate { plugin.mb.Player_PlayNextTrack(); });
      menu.Items.Add(new ToolStripSeparator());
      menu.Items.Add("Quit MusicBee", null, delegate { Quit(); });
      icon = new NotifyIcon { Icon = main.Icon, Text = "MusicBee", ContextMenuStrip = menu };
      icon.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Show(); };
      icon.BalloonTipClicked += delegate { Show(); };
      try { icon.Visible = true; Hidden = true; Display(main.Handle, false); } catch { Hidden = false; Clear(); throw; }
      watch = new Timer { Interval = 500 }; watch.Tick += delegate { Look(); }; watch.Start();
      Playing();
      if (!plugin.store.TrayTip)
      {
        plugin.store.SetTrayTip();
        icon.ShowBalloonTip(6000, "MusicBee is still running", "Click its icon to bring it back. Right-click the icon to quit.", ToolTipIcon.None);
      }
    }

    internal void Show()
    {
      if (!Hidden) return;
      Display(main.Handle, true);
      Shown();
    }
    private void Shown() { Hidden = false; Clear(); }

    internal void Quit()
    {
      Show(); quitting = true; // shown first, so MusicBee saves its window the way it always does
      try { main.Close(); } finally { quitting = false; }
    }

    // The song's name when the mouse rests on the icon.
    internal void Playing()
    {
      if (icon == null) return;
      string t = plugin.mb.NowPlaying_GetFileTag(Plugin.MetaDataType.TrackTitle), a = plugin.mb.NowPlaying_GetFileTag(Plugin.MetaDataType.Artist);
      string s = string.IsNullOrEmpty(t) ? "MusicBee" : string.IsNullOrEmpty(a) ? t : t + ", " + a;
      icon.Text = s.Length > 63 ? s.Substring(0, 60) + "..." : s;
    }

    private void Clear()
    {
      NotifyIcon i = icon; ContextMenuStrip m = menu; Timer w = watch; icon = null; menu = null; watch = null;
      if (w != null) { w.Stop(); w.Dispose(); }
      if (i != null) { i.Visible = false; i.Dispose(); }
      if (m != null)
      {
        // the menu may be the thing that was just clicked, so let the click finish first
        if (!ended && main.IsHandleCreated) main.BeginInvoke((Action)delegate { m.Dispose(); }); else m.Dispose();
      }
    }

    // Puts everything back as it was before Plainsong.
    public void End(bool closing)
    {
      if (ended) return;
      if (!closing) Show();
      ended = true;
      Clear(); Hidden = false;
      Application.RemoveMessageFilter(this);
      main.HandleCreated -= Attach;
      if (!closing && Handle != IntPtr.Zero) ReleaseHandle();
    }
  }

  public partial class Plugin
  {
    internal Tray tray;
    private CheckBox trayBox;

    internal void ApplyTray()
    {
      if (store == null || store.Tray == (tray != null)) return;
      IntPtr h = mb.MB_GetWindowHandle();
      Form main = tray != null ? tray.Main : h == IntPtr.Zero ? null : Control.FromHandle(h) as Form;
      if (main == null) return;
      if (main.InvokeRequired) { main.BeginInvoke((Action)delegate { try { ApplyTray(main); } catch (Exception e) { Log(e); } }); return; }
      ApplyTray(main);
    }
    private void ApplyTray(Form main)
    {
      if (store.Tray && tray == null) tray = new Tray(this, main);
      else if (!store.Tray && tray != null) { tray.End(false); tray = null; }
    }

    private void EndTray(bool closing)
    {
      Tray t = tray; tray = null; if (t == null) return;
      if (!closing && t.Main.IsHandleCreated && t.Main.InvokeRequired) t.Main.Invoke((Action)delegate { t.End(false); }); else t.End(closing);
    }

    private static int SettingsHeight { get { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return (int)(62 * g.DpiY / 96f); } }
    private void ShowSettings(IntPtr panelHandle)
    {
      if (panelHandle == IntPtr.Zero) return;
      Control panel = Control.FromHandle(panelHandle); if (panel == null) return;
      Start();
      trayBox = new CheckBox { AutoSize = true, Location = new Point(0, 4), Text = "Clicking the cross hides MusicBee in the tray and keeps the music playing", Checked = store.Tray };
      Label l = new Label { AutoSize = true, Location = new Point(0, 32), Text = "To quit, right-click its tray icon and choose Quit MusicBee, or use Exit in MusicBee's own menu." };
      panel.Controls.Add(trayBox); panel.Controls.Add(l);
      l.Top = trayBox.Top + trayBox.PreferredSize.Height + 6;
    }
    private void KeepSettings()
    {
      if (trayBox == null || trayBox.IsDisposed || trayBox.Checked == store.Tray) return;
      store.SetTray(trayBox.Checked); ApplyTray();
    }
  }
}
