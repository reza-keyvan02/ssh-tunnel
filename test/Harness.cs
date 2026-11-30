using System;
using System.Reflection;
using System.Windows.Forms;

static class Harness
{
    [STAThread]
    static void Main(string[] a)
    {
        var t = typeof(MainForm);
        var bf = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        t.GetField("InboundOverride", bf).SetValue(null, "{\"type\":\"mixed\",\"tag\":\"in\",\"listen\":\"127.0.0.1\",\"listen_port\":" + a[0] + "}");
        var f = (Form)Activator.CreateInstance(t, true);
        Action<string, string> set = (n, v) => ((TextBox)t.GetField(n, bf).GetValue(f)).Text = v;
        set("host", "127.0.0.1"); set("port", "2222"); set("user", "reza"); set("pass", ""); set("key", a[1]); set("refresh", a[2]);
        set("direct", "*.example.com\r\nip-api.com\r\nfoo*.org");
        if (a.Length < 4) f.Shown += delegate { t.GetMethod("Connect", bf).Invoke(f, null); };
        else if (a[3] == "disconnect")
        {
            var timer = new Timer { Interval = 8000 };
            timer.Tick += delegate { timer.Stop(); t.GetMethod("Disconnect", bf).Invoke(f, null); };
            timer.Start();
        }
        Application.Run(f);
    }
}
