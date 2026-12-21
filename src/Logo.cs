using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class Logo
{
    public static readonly Color From = Color.FromArgb(99, 102, 241), To = Color.FromArgb(34, 211, 238);

    public static void Draw(Graphics g, RectangleF r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float s = r.Width;
        using (var path = RoundRect(r, s * 0.24f))
        using (var bg = new LinearGradientBrush(r, From, To, 45f))
            g.FillPath(bg, path);

        float cx = r.X + s / 2, baseY = r.Y + s * 0.78f;
        using (var pen = new Pen(Color.White, s < 24 ? s * 0.13f : s * 0.095f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            DrawArch(g, pen, cx, baseY, s * 0.27f, s * 0.46f);
        if (s >= 24)
            using (var pen = new Pen(Color.FromArgb(140, Color.White), s * 0.06f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                DrawArch(g, pen, cx, baseY, s * 0.14f, s * 0.24f);
        float d = Math.Max(2f, s * 0.12f);
        using (var dot = new SolidBrush(Color.White))
            g.FillEllipse(dot, cx - d / 2, baseY - d * 0.9f, d, d);
    }

    static void DrawArch(Graphics g, Pen pen, float cx, float baseY, float radius, float height)
    {
        float top = baseY - height;
        using (var p = new GraphicsPath())
        {
            p.AddLine(cx - radius, baseY, cx - radius, top + radius);
            p.AddArc(cx - radius, top, radius * 2, radius * 2, 180, 180);
            p.AddLine(cx + radius, top + radius, cx + radius, baseY);
            g.DrawPath(pen, p);
        }
    }

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var p = new GraphicsPath();
        if (d <= 0.5f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Bitmap Render(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            Draw(g, new RectangleF(size * 0.03f, size * 0.03f, size * 0.94f, size * 0.94f));
        }
        return bmp;
    }

    public static void SaveIco(string path)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        var images = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
            using (var bmp = Render(sizes[i]))
                images[i] = sizes[i] >= 256 ? Png(bmp) : Dib(bmp);
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write((short)0);
            w.Write((short)1);
            w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0);
                w.Write((byte)0);
                w.Write((short)1);
                w.Write((short)32);
                w.Write(images[i].Length);
                w.Write(offset);
                offset += images[i].Length;
            }
            foreach (var img in images) w.Write(img);
        }
    }

    static byte[] Png(Bitmap bmp)
    {
        using (var ms = new MemoryStream())
        {
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }

    static byte[] Dib(Bitmap bmp)
    {
        int n = bmp.Width, maskStride = ((n + 31) / 32) * 4;
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            w.Write(40); w.Write(n); w.Write(n * 2); w.Write((short)1); w.Write((short)32);
            w.Write(0); w.Write(n * n * 4 + maskStride * n); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
            for (int y = n - 1; y >= 0; y--)
                for (int x = 0; x < n; x++)
                {
                    var c = bmp.GetPixel(x, y);
                    w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A);
                }
            w.Write(new byte[maskStride * n]);
            return ms.ToArray();
        }
    }
}
