using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Theme
{
    public static readonly Color Bg = Color.FromArgb(14, 17, 22), Surface = Color.FromArgb(22, 27, 34),
        Surface2 = Color.FromArgb(31, 38, 48), Border = Color.FromArgb(44, 53, 66), Text = Color.FromArgb(230, 237, 243),
        Muted = Color.FromArgb(139, 148, 158), Accent = Color.FromArgb(34, 211, 238), Green = Color.FromArgb(52, 211, 153),
        Amber = Color.FromArgb(251, 191, 36), Red = Color.FromArgb(248, 113, 113);
    public static float K = 1f;
    public static int S(float v) { return (int)Math.Round(v * K); }

    static readonly System.Collections.Generic.Dictionary<string, Font> fonts = new System.Collections.Generic.Dictionary<string, Font>();

    static Font Cached(string family, float size)
    {
        string id = family + size;
        Font f;
        if (!fonts.TryGetValue(id, out f)) fonts[id] = f = new Font(family, size);
        return f;
    }

    public static Font Ui(float size) { return Cached("Segoe UI", size); }
    public static Font Semibold(float size) { return Cached("Segoe UI Semibold", size); }

    public static Color Lerp(Color a, Color b, float t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    public static void Smooth(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void DarkTitleBar(IntPtr hwnd)
    {
        int on = 1, caption = Bg.R | (Bg.G << 8) | (Bg.B << 16);
        try
        {
            DwmSetWindowAttribute(hwnd, 20, ref on, 4);
            DwmSetWindowAttribute(hwnd, 35, ref caption, 4);
        }
        catch { }
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

    public static void DarkScrollbars(Control c)
    {
        EventHandler apply = delegate { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } };
        c.HandleCreated += apply;
        if (c.IsHandleCreated) apply(c, EventArgs.Empty);
    }
}

class Smooth : Control
{
    public Smooth()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
    }
}

class Field : Smooth
{
    public readonly TextBox Box;
    public string Caption;
    readonly Control extra;

    public Field(string caption, TextBox box, Control extra = null)
    {
        Caption = caption;
        Box = box;
        this.extra = extra;
        box.BorderStyle = BorderStyle.None;
        box.BackColor = Theme.Surface2;
        box.ForeColor = Theme.Text;
        box.Font = Theme.Ui(10);
        if (box.Multiline) Theme.DarkScrollbars(box);
        Controls.Add(box);
        if (extra != null) Controls.Add(extra);
        box.GotFocus += delegate { Invalidate(); };
        box.LostFocus += delegate { Invalidate(); };
        Click += delegate { box.Focus(); };
    }

    int Top0 { get { return Caption == "" ? 0 : Theme.S(20); } }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int pad = Theme.S(10), ex = extra == null ? 0 : Theme.S(34);
        var r = new Rectangle(0, Top0, Width, Height - Top0);
        if (Box.Multiline) Box.SetBounds(pad, r.Y + Theme.S(8), r.Width - pad * 2, r.Height - Theme.S(16));
        else Box.SetBounds(pad, r.Y + (r.Height - Box.PreferredHeight) / 2 + 1, r.Width - pad * 2 - ex, Box.PreferredHeight);
        if (extra != null) extra.SetBounds(r.Right - Theme.S(34), r.Y + Theme.S(4), Theme.S(30), r.Height - Theme.S(8));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Smooth(g);
        if (Caption != "")
            TextRenderer.DrawText(g, Caption.ToUpperInvariant(), Theme.Semibold(7.5f), new Point(Theme.S(2), 0), Theme.Muted);
        var r = new RectangleF(0.5f, Top0 + 0.5f, Width - 1.5f, Height - Top0 - 1.5f);
        using (var path = Logo.RoundRect(r, Theme.S(8)))
        using (var fill = new SolidBrush(Theme.Surface2))
        using (var pen = new Pen(Box.Focused ? Theme.Accent : Theme.Border, Box.Focused ? 1.5f : 1f))
        {
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
    }
}

class IconButton : Smooth
{
    bool hover;
    public IconButton() { Cursor = Cursors.Hand; BackColor = Theme.Surface2; }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Smooth(g);
        var r = new RectangleF(0, 0, Width - 1, Height - 1);
        using (var path = Logo.RoundRect(r, Theme.S(6)))
        using (var b = new SolidBrush(hover && Enabled ? Theme.Border : Theme.Surface2))
            g.FillPath(b, path);
        float w = Width, h = Height, k = Theme.K;
        using (var pen = new Pen(Enabled ? Theme.Text : Theme.Muted, 1.4f * k) { LineJoin = LineJoin.Round })
        {
            var f = new RectangleF(w / 2 - 7 * k, h / 2 - 5 * k, 14 * k, 10 * k);
            g.DrawLines(pen, new[] {
                new PointF(f.X, f.Bottom), new PointF(f.X, f.Y), new PointF(f.X + 5 * k, f.Y),
                new PointF(f.X + 6.5f * k, f.Y + 2 * k), new PointF(f.Right, f.Y + 2 * k), new PointF(f.Right, f.Bottom), new PointF(f.X, f.Bottom) });
        }
    }
}

class PowerButton : Smooth
{
    public enum Mode { Off, Busy, On, Down }
    Mode mode;
    Color color = Theme.Muted;
    float hover, angle, pulse, press;
    bool over, down;
    readonly Timer anim = new Timer { Interval = 16 };

    public PowerButton()
    {
        Cursor = Cursors.Hand;
        anim.Tick += delegate { Step(); };
        anim.Start();
    }

    public Mode State
    {
        get { return mode; }
        set { mode = value; }
    }

    Color Target
    {
        get { return mode == Mode.On ? Theme.Green : mode == Mode.Busy ? Theme.Amber : mode == Mode.Down ? Theme.Red : Theme.Muted; }
    }

    void Step()
    {
        var form = FindForm();
        if (!Visible || form == null || !form.Visible || form.WindowState == FormWindowState.Minimized) return;
        float h = over ? 1f : 0f, p = down ? 1f : 0f;
        var t = Target;
        bool settled = mode != Mode.Busy && mode != Mode.On && Math.Abs(h - hover) < 0.01f && Math.Abs(p - press) < 0.01f &&
            Math.Abs(color.R - t.R) + Math.Abs(color.G - t.G) + Math.Abs(color.B - t.B) < 3;
        if (settled) return;
        hover += (h - hover) * 0.2f;
        press += (p - press) * 0.35f;
        color = Theme.Lerp(color, t, 0.12f);
        if (Math.Abs(color.R - t.R) + Math.Abs(color.G - t.G) + Math.Abs(color.B - t.B) < 3) color = t;
        angle = (angle + 5f) % 360f;
        pulse = (pulse + 0.012f) % 1f;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { over = false; down = false; base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Smooth(g);
        float k = Theme.K, cx = Width / 2f, cy = Height / 2f;
        float r = Math.Min(Width, Height) / 2f - 22 * k;
        r *= 1f - press * 0.03f;

        if (mode == Mode.On)
            for (int i = 0; i < 2; i++)
            {
                float p = (pulse + i * 0.5f) % 1f, rr = r + 4 * k + p * 18 * k;
                using (var pen = new Pen(Color.FromArgb((int)(70 * (1 - p)), color), 2f * k))
                    g.DrawEllipse(pen, cx - rr, cy - rr, rr * 2, rr * 2);
            }

        for (int i = 6; i >= 1; i--)
        {
            float rr = r + i * 2.2f * k;
            int a = (int)((mode == Mode.Off ? 4 : 10) * (7 - i) * (0.6f + hover * 0.4f));
            using (var b = new SolidBrush(Color.FromArgb(a, color)))
                g.FillEllipse(b, cx - rr, cy - rr, rr * 2, rr * 2);
        }

        var disk = new RectangleF(cx - r, cy - r, r * 2, r * 2);
        using (var b = new LinearGradientBrush(disk, Theme.Lerp(Theme.Surface2, Theme.Border, hover), Theme.Surface, 90f))
            g.FillEllipse(b, disk);

        float ring = 4f * k;
        var rr2 = RectangleF.Inflate(disk, -ring / 2, -ring / 2);
        using (var track = new Pen(Theme.Lerp(Theme.Border, color, 0.25f), ring))
            g.DrawEllipse(track, rr2);
        if (mode == Mode.Busy)
            using (var arc = new Pen(color, ring) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(arc, rr2, angle, 90);
        else if (mode != Mode.Off)
            using (var arc = new Pen(color, ring))
                g.DrawEllipse(arc, rr2);

        float ir = r * 0.32f;
        using (var pen = new Pen(Theme.Lerp(Theme.Text, color, mode == Mode.Off ? 0.2f : 0.85f), 5f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawArc(pen, cx - ir, cy - ir + 3 * k, ir * 2, ir * 2, -60, 300);
            g.DrawLine(pen, cx, cy - ir - 4 * k, cx, cy + 1 * k);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) anim.Dispose();
        base.Dispose(disposing);
    }
}

class Segmented : Smooth
{
    public string[] Items = new string[0];
    public event Action<int> Changed;
    int selected, hot = -1;
    float x;
    readonly Timer anim = new Timer { Interval = 16 };

    public Segmented()
    {
        Cursor = Cursors.Hand;
        anim.Tick += delegate
        {
            float target = selected * SegW;
            x += (target - x) * 0.25f;
            if (Math.Abs(target - x) < 0.5f) { x = target; anim.Stop(); }
            Invalidate();
        };
    }

    float SegW { get { return (Width - 8f * Theme.K) / Math.Max(1, Items.Length); } }

    public int Selected
    {
        get { return selected; }
        set { selected = value; anim.Start(); if (Changed != null) Changed(value); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = (int)((e.X - 4 * Theme.K) / SegW);
        if (h != hot) { hot = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int i = (int)((e.X - 4 * Theme.K) / SegW);
        if (i >= 0 && i < Items.Length && i != selected) Selected = i;
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Smooth(g);
        float k = Theme.K, pad = 4 * k;
        using (var path = Logo.RoundRect(new RectangleF(0, 0, Width - 1, Height - 1), 10 * k))
        using (var b = new SolidBrush(Theme.Surface))
            g.FillPath(b, path);
        var pill = new RectangleF(pad + x, pad, SegW, Height - pad * 2 - 1);
        using (var path = Logo.RoundRect(pill, 7 * k))
        using (var b = new SolidBrush(Theme.Surface2))
        using (var pen = new Pen(Theme.Border))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }
        for (int i = 0; i < Items.Length; i++)
        {
            var r = new Rectangle((int)(pad + i * SegW), 0, (int)SegW, Height);
            var c = i == selected ? Theme.Text : i == hot ? Theme.Lerp(Theme.Muted, Theme.Text, 0.5f) : Theme.Muted;
            TextRenderer.DrawText(g, Items[i], Theme.Semibold(9), r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}

class Stat : Smooth
{
    public string Title = "", Value = "-";
    public Color ValueColor = Theme.Text;

    public void Set(string value, Color color)
    {
        if (value == Value && color == ValueColor) return;
        Value = value;
        ValueColor = color;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Smooth(g);
        using (var path = Logo.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 10 * Theme.K))
        using (var b = new SolidBrush(Theme.Surface))
        using (var pen = new Pen(Theme.Border))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Title.ToUpperInvariant(), Theme.Semibold(7f), new Point(Theme.S(12), Theme.S(9)), Theme.Muted);
        TextRenderer.DrawText(g, Value, Theme.Semibold(11f), new Point(Theme.S(11), Theme.S(25)), ValueColor);
    }
}

class Header : Smooth
{
    public string Title = "SSH Tunnel", Subtitle = "";
    Bitmap logo;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Smooth(g);
        int size = Theme.S(34);
        if (logo == null || logo.Width != size) logo = Logo.Render(size);
        g.DrawImage(logo, 0, (Height - size) / 2);
        TextRenderer.DrawText(g, Title, Theme.Semibold(12.5f), new Point(size + Theme.S(12), Theme.S(1)), Theme.Text);
        TextRenderer.DrawText(g, Subtitle, Theme.Ui(8.5f), new Point(size + Theme.S(12), Theme.S(23)), Theme.Muted);
    }

    public void SetSubtitle(string s)
    {
        if (s == Subtitle) return;
        Subtitle = s;
        Invalidate();
    }
}

class StatusText : Smooth
{
    public string Value = "", Sub = "";
    public Color ValueColor = Theme.Text;

    public void Set(string value, string sub, Color color)
    {
        if (value == Value && sub == Sub && color == ValueColor) return;
        Value = value;
        Sub = sub;
        ValueColor = color;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Smooth(g);
        var top = new Rectangle(0, 0, Width, Theme.S(30));
        var bottom = new Rectangle(0, Theme.S(30), Width, Theme.S(20));
        TextRenderer.DrawText(g, Value, Theme.Semibold(15f), top, ValueColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, Sub, Theme.Ui(9f), bottom, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
