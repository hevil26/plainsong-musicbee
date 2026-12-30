using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MusicBeePlugin
{
  // The panel's For you page
  internal partial class Board
  {
    private List<Made> made; private string madeKey = ""; private bool making;

    internal void Turn(int page) { if (p.store.Page != page) { p.store.SetPage(page); scroll = 0; said = ""; Invalidate(); } }

    private int Tabs(Graphics g, int x, int y, int w, int lh)
    {
      string[] names = { "For you", "My picks" };
      for (int i = 0; i < 2; i++)
      {
        int page = i, tw = TextRenderer.MeasureText(g, names[i], bold, Size.Empty, TextFormatFlags.NoPadding).Width;
        Rectangle r = new Rectangle(x - S(4), y - S(4), tw + S(8), lh + S(10));
        Write(g, names[i], bold, p.store.Page == i ? Coral : Hot(r) ? Color.White : Soft, new Rectangle(x, y, tw + S(2), lh));
        Add(r, delegate { Turn(page); }, null, "");
        x += tw + S(18);
      }
      return y + lh + S(16);
    }

    private int Said(Graphics g, int x, int y, int w)
    {
      if (said.Length == 0) return y;
      int h = TextRenderer.MeasureText(g, said, small, new Size(w, 999), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
      Write(g, said, small, Soft, new Rectangle(x, y, w, h + 2), TextFormatFlags.WordBreak);
      return y + h + S(4);
    }

    private void Prepare()
    {
      DateTime now = DateTime.Now; string key = p.brain.MadeKey(now);
      if (key == madeKey || making) return;
      making = true;
      ThreadPool.QueueUserWorkItem(delegate
      {
        List<Made> m = null;
        try { m = p.brain.MakeForYou(now); } catch (Exception e) { p.Log(e); }
        Ui(delegate { making = false; madeKey = key; if (m != null) made = m; Invalidate(); });
      });
    }

    private int ForYou(Graphics g, int x, int y, int w, int lh, int sh)
    {
      Prepare();
      if (made == null) { Write(g, "Getting your songs ready", small, Soft, new Rectangle(x, y, w, sh)); return y + sh; }
      Made now = made.FirstOrDefault(m => m.Kind == "now");
      if (now == null) { Write(g, "Add some music to MusicBee and your mixes will show here.", small, Soft, new Rectangle(x, y, w, sh * 3), TextFormatFlags.WordBreak); return y + sh * 3; }

      // Right now
      int ph = Math.Min(w * 9 / 16, S(150)), pw = Math.Min(w, ph * 16 / 9);
      Rectangle pic = new Rectangle(x, y, pw, ph);
      int subH = TextRenderer.MeasureText(g, now.Sub, small, new Size(w, 999), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
      Rectangle all = new Rectangle(x, y, w, ph + S(6) + sh + lh + subH + S(4));
      DrawSky(g, Brain.Part(DateTime.Now), pic);
      if (Hot(all)) using (Pen pen = new Pen(Coral, S(2))) g.DrawRectangle(pen, Rectangle.Inflate(pic, -S(1), -S(1)));
      Add(all, delegate { p.PlayMade(now); }, null, "Play " + now.Title);
      y += ph + S(6);
      Write(g, "Right now", small, Soft, new Rectangle(x, y, w, sh)); y += sh;
      Write(g, now.Title, bold, Ink, new Rectangle(x, y, w, lh)); y += lh;
      Write(g, now.Sub, small, Soft, new Rectangle(x, y, w, subH + 2), TextFormatFlags.WordBreak); y += subH + S(4);
      y = Said(g, x, y + S(4), w);

      // The queue
      y += S(12);
      Write(g, "Your queue", bold, Ink, new Rectangle(x, y, w, lh)); y += lh + S(4);
      y = Link(g, "Add similar songs", x, y, w, lh, p.AddSimilar, "Slips matching songs into what is coming up");
      y = Link(g, "Sort by flow", x, y, w, lh, p.SortFlow, "Orders what is coming up by tempo and key");

      // Mixes
      List<Made> mixes = made.Where(m => m.Kind == "mix").ToList();
      if (mixes.Count > 0)
      {
        y += S(14);
        Write(g, "Your mixes", bold, Ink, new Rectangle(x, y, w, lh)); y += lh + S(8);
        int gap = S(10), cols = w >= S(520) ? 4 : w >= S(380) ? 3 : 2, side = Math.Min((w - gap * (cols - 1)) / cols, S(150)), step = side + S(4) + lh + sh + S(12);
        for (int i = 0; i < mixes.Count; i++)
        {
          Made m = mixes[i];
          Rectangle c = new Rectangle(x + i % cols * (side + gap), y + i / cols * step, side, side), r = new Rectangle(c.X, c.Y, side, step - S(8));
          int half = side / 2;
          for (int k = 0; k < 4; k++) art.Draw(g, m.Covers.Count > 0 ? m.Covers[k % m.Covers.Count] : null, new Rectangle(c.X + k % 2 * half, c.Y + k / 2 * half, half, half), "", small);
          if (Hot(r)) using (Pen pen = new Pen(Coral, S(2))) g.DrawRectangle(pen, Rectangle.Inflate(c, -S(1), -S(1)));
          Write(g, m.Title, body, Ink, new Rectangle(c.X, c.Bottom + S(4), side, lh));
          Write(g, m.Sub, small, Soft, new Rectangle(c.X, c.Bottom + S(4) + lh, side, sh));
          Add(r, delegate { p.PlayMade(m); }, null, m.Title + ", " + m.Sub);
        }
        y += (mixes.Count + cols - 1) / cols * step;
      }

      // Year
      y += S(4);
      Write(g, "Your year", bold, Ink, new Rectangle(x, y, w, lh)); y += lh + S(4);
      return Link(g, "See your " + DateTime.Now.Year, x, y, w, lh, p.ShowYear, "What you played most this year");
    }

    private int Link(Graphics g, string text, int x, int y, int w, int lh, Action a, string t)
    {
      int tw = Math.Min(w, TextRenderer.MeasureText(g, text, body, Size.Empty, TextFormatFlags.NoPadding).Width);
      Rectangle r = new Rectangle(x - S(4), y, tw + S(8), lh + S(8));
      Write(g, text, body, Hot(r) ? Color.White : Coral, new Rectangle(x, y + S(4), tw + S(2), lh));
      Add(r, a, null, t);
      return y + lh + S(8);
    }

    // Hills under a sky that follows the time of day
    private static void DrawSky(Graphics g, int part, Rectangle r)
    {
      string[] sky = { "#F3D9B8", "#8FC1D9", "#B8566B", "#3B3F6B" }, orb = { "#F28B7A", "#FBE7A8", "#F7B267", "#F3E3BF" }, far = { "#B9A58C", "#5C8F7B", "#6E3650", "#262A4D" }, near = { "#6F7F6B", "#2F5D50", "#3C2038", "#14172F" };
      float[] h = { .5f, .24f, .5f, .3f };
      GraphicsState st = g.Save(); g.SetClip(r, CombineMode.Intersect);
      Fill(g, sky[part], r, false);
      Disc(g, orb[part], r.X + r.Width * .68f, r.Y + r.Height * h[part], r.Height * .13f);
      Hill(g, far[part], r, .62f, .42f, .58f, .46f, .6f); Hill(g, near[part], r, .84f, .7f, .8f, .66f, .82f);
      if (part >= 2) foreach (float f in new[] { .24f, .5f, .78f }) Fill(g, "#F5CE62", new RectangleF(r.X + r.Width * f, r.Y + r.Height * .89f, r.Height * .045f, r.Height * .045f), false);
      g.Restore(st);
    }

    private static void Hill(Graphics g, string hex, Rectangle r, params float[] tops)
    {
      List<PointF> q = tops.Select((t, i) => new PointF(r.X + r.Width * i / (float)(tops.Length - 1), r.Y + r.Height * t)).ToList();
      q.Add(new PointF(r.Right, r.Bottom)); q.Add(new PointF(r.X, r.Bottom));
      using (Brush b = new SolidBrush(ColorTranslator.FromHtml(hex))) g.FillPolygon(b, q.ToArray());
    }
  }
}
