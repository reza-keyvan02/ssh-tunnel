static class MakeIcon
{
    static void Main(string[] args)
    {
        Logo.SaveIco(args[0]);
        if (args.Length > 1)
            using (var bmp = Logo.Render(256)) bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
    }
}
