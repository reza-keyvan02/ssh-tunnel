using System;
using System.Reflection;
using System.Windows.Forms;

static class Harness
{
    // Harness <mixedPort> <udpTestPort> <host> <sshPort> <user> <key> <refresh> <udpPort> [adopt|disconnect]
    // udpTestPort forwards raw UDP to time.google.com:123 through the tunnel.
    [STAThread]
    static void Main(string[] a)
    {
        var t = typeof(MainForm);
        var bf = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        t.GetField("InboundOverride", bf).SetValue(null,
            "{\"type\":\"mixed\",\"tag\":\"in\",\"listen\":\"127.0.0.1\",\"listen_port\":" + a[0] + "}," +
            "{\"type\":\"direct\",\"tag\":\"udp-test\",\"listen\":\"127.0.0.1\",\"listen_port\":" + a[1] + ",\"network\":\"udp\",\"override_address\":\"216.239.35.0\",\"override_port\":123}");
        var f = (Form)Activator.CreateInstance(t, true);
        Action<string, string> set = (n, v) => ((TextBox)t.GetField(n, bf).GetValue(f)).Text = v;
        set("host", a[2]); set("port", a[3]); set("user", a[4]); set("pass", ""); set("key", a[5]); set("refresh", a[6]); set("udp", a[7]);
        set("direct", "*.example.com\r\nip-api.com\r\nfoo*.org");
        string mode = a.Length > 8 ? a[8] : "";
        if (mode == "") f.Shown += delegate { t.GetMethod("Connect", bf).Invoke(f, null); };
        else if (mode == "shot")
        {
            string dir = a[9];
            var tabs = t.GetField("tabs", bf).GetValue(f);
            var sel = tabs.GetType().GetProperty("Selected");
            Action<string> shot = name =>
            {
                using (var bmp = new System.Drawing.Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                {
                    using (var g = System.Drawing.Graphics.FromImage(bmp)) g.Clear(f.BackColor);
                    for (int i = f.Controls.Count - 1; i >= 0; i--)
                        if (f.Controls[i].Visible) f.Controls[i].DrawToBitmap(bmp, f.Controls[i].Bounds);
                    bmp.Save(System.IO.Path.Combine(dir, name + ".png"));
                }
            };
            var steps = new Action[] {
                () => shot("off"),
                () => t.GetMethod("Connect", bf).Invoke(f, null),
                null, null, null, null, null, null,
                () => shot("on"),
                () => sel.SetValue(tabs, 1, null),
                () => shot("domains"),
                () => sel.SetValue(tabs, 2, null),
                () => shot("log"),
                () => { t.GetMethod("Disconnect", bf).Invoke(f, null); Application.Exit(); }
            };
            int step = 0;
            var timer = new Timer { Interval = 2000 };
            timer.Tick += delegate { if (step < steps.Length) { if (steps[step] != null) steps[step](); step++; } };
            timer.Start();
        }
        else if (mode == "disconnect")
        {
            var timer = new Timer { Interval = 8000 };
            timer.Tick += delegate { timer.Stop(); t.GetMethod("Disconnect", bf).Invoke(f, null); };
            timer.Start();
        }
        Application.Run(f);
    }
}
