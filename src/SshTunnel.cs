using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

class Session
{
    public volatile bool Stop;
    public Process Outer;
    public Process[] Inner = new Process[2];
    public DateTime[] Started = new DateTime[2];
    public int[] Ports = new int[2];
    public int ApiPort, Active, Refresh, Fails, Slow, Baseline, LastMs = -2;
    public string Secret;
    public bool SelectPending = true;
    public DateTime DrainUntil, NextProbe;
}

class MainForm : Form
{
    static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string SingBox = Path.Combine(Dir, "sing-box.exe");
    static readonly string OuterPath = Path.Combine(Dir, "run.json");
    static readonly string StatePath = Path.Combine(Dir, "state.ini");
    static readonly string SettingsPath = Path.Combine(Dir, "settings.ini");
    static readonly string LogPath = Path.Combine(Dir, "SshTunnel.log");
    static string InboundOverride;

    TextBox host = new TextBox(), port = new TextBox(), user = new TextBox(), pass = new TextBox(), key = new TextBox(),
        refresh = new TextBox(), udp = new TextBox(), direct = new TextBox(), log = new TextBox();
    Button connectBtn = new Button(), browseBtn = new Button();
    Label status = new Label();
    NotifyIcon tray = new NotifyIcon();
    readonly object gate = new object();
    Session cur;
    bool exiting;

    static string InnerPath(int slot) { return Path.Combine(Dir, "slot" + slot + ".json"); }

    MainForm()
    {
        Text = "SSH Tunnel";
        ClientSize = new Size(460, 612);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        Icon = SystemIcons.Shield;

        int y = 12;
        AddRow("Host", host, ref y);
        AddRow("Port", port, ref y);
        AddRow("User", user, ref y);
        AddRow("Password", pass, ref y);
        pass.UseSystemPasswordChar = true;
        AddRow("Private key", key, ref y);
        key.Width = 230;
        browseBtn.Text = "...";
        browseBtn.SetBounds(340, y - 32, 40, 23);
        browseBtn.Click += delegate
        {
            var d = new OpenFileDialog();
            if (d.ShowDialog() == DialogResult.OK) key.Text = d.FileName;
        };
        Controls.Add(browseBtn);
        AddRow("Refresh (min)", refresh, ref y);
        refresh.Width = 50;
        Controls.Add(new Label { Text = "new SSH connection every N min, 0 = only when slow", Left = 156, Top = y - 29, Width = 300 });
        AddRow("UDP port", udp, ref y);
        udp.Width = 50;
        Controls.Add(new Label { Text = "server-side SOCKS port for UDP, 0 = block UDP", Left = 156, Top = y - 29, Width = 300 });

        Controls.Add(new Label { Text = "Direct domains (one per line, *.example.com allowed)", Left = 12, Top = y + 3, Width = 400 });
        y += 24;
        direct.Multiline = true;
        direct.ScrollBars = ScrollBars.Vertical;
        direct.SetBounds(12, y, 436, 80);
        Controls.Add(direct);
        y += 90;

        connectBtn.SetBounds(100, y, 120, 30);
        connectBtn.Click += delegate { if (cur != null) Disconnect(); else Connect(); };
        Controls.Add(connectBtn);
        status.SetBounds(232, y + 7, 220, 20);
        Controls.Add(status);
        y += 40;

        log.Multiline = true;
        log.ReadOnly = true;
        log.ScrollBars = ScrollBars.Vertical;
        log.Font = new Font("Consolas", 8);
        log.SetBounds(12, y, 436, ClientSize.Height - y - 12);
        Controls.Add(log);

        tray.Icon = Icon;
        tray.Text = "SSH Tunnel";
        tray.Visible = true;
        tray.DoubleClick += delegate { Show(); WindowState = FormWindowState.Normal; Activate(); };
        tray.ContextMenu = new ContextMenu(new[] {
            new MenuItem("Show", delegate { Show(); Activate(); }),
            new MenuItem("Disconnect and exit", delegate { Disconnect(); exiting = true; Close(); })
        });

        try { if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 2000000) File.Delete(LogPath); } catch { }
        LoadSettings();
        UpdateUi();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Adopt();
        UpdateUi();
    }

    void AddRow(string label, TextBox box, ref int y)
    {
        Controls.Add(new Label { Text = label, Left = 12, Top = y + 3, Width = 85 });
        box.SetBounds(100, y, 280, 23);
        Controls.Add(box);
        y += 32;
    }

    void UpdateUi()
    {
        if (InvokeRequired) { BeginInvoke((Action)UpdateUi); return; }
        var s = cur;
        connectBtn.Text = s != null ? "Disconnect" : "Connect";
        foreach (var c in new Control[] { host, port, user, pass, key, browseBtn, refresh, udp, direct }) c.Enabled = s == null;
        if (s == null) { status.Text = "Disconnected"; status.ForeColor = Color.Gray; }
        else if (!Running(s.Outer)) { status.Text = "Restarting (traffic blocked)"; status.ForeColor = Color.DarkOrange; }
        else if (s.LastMs == -2) { status.Text = "Connecting SSH..."; status.ForeColor = Color.DarkOrange; }
        else if (s.LastMs == -1) { status.Text = "SSH down (traffic blocked)"; status.ForeColor = Color.Red; }
        else { status.Text = "Tunnel active (" + s.LastMs + " ms)"; status.ForeColor = Color.Green; }
        tray.Text = "SSH Tunnel - " + status.Text;
    }

    void Log(string line)
    {
        if (line == null) return;
        line = DateTime.Now.ToString("HH:mm:ss ") + line;
        lock (LogPath) { try { File.AppendAllText(LogPath, line + "\r\n"); } catch { } }
        if (IsHandleCreated) BeginInvoke((Action<string>)AppendLog, line);
    }

    void AppendLog(string line)
    {
        if (log.TextLength > 100000) log.Text = log.Text.Substring(50000);
        log.AppendText(line + "\r\n");
    }

    void Connect()
    {
        int p, r, u;
        if (host.Text.Trim() == "" || user.Text.Trim() == "" || !int.TryParse(port.Text, out p))
        {
            MessageBox.Show("Host, port and user are required.");
            return;
        }
        if (pass.Text == "" && key.Text.Trim() == "")
        {
            MessageBox.Show("Enter a password or a private key.");
            return;
        }
        if (!int.TryParse(refresh.Text, out r) || r < 0)
        {
            MessageBox.Show("Refresh must be a number of minutes (0 to disable).");
            return;
        }
        if (!int.TryParse(udp.Text, out u) || u < 0 || u > 65535)
        {
            MessageBox.Show("UDP port must be 0-65535 (0 blocks UDP).");
            return;
        }
        IPAddress ip;
        try
        {
            var addrs = Dns.GetHostAddresses(host.Text.Trim());
            ip = addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addrs[0];
        }
        catch (Exception e)
        {
            MessageBox.Show("Cannot resolve host: " + e.Message);
            return;
        }
        SaveSettings();
        var s = new Session { Refresh = r, ApiPort = FreePort(), Secret = Guid.NewGuid().ToString("N") };
        s.Ports[0] = FreePort();
        s.Ports[1] = FreePort();
        string dns = LocalDns();
        File.WriteAllText(OuterPath, BuildOuter(s, ip, dns, u > 0));
        for (int i = 0; i < 2; i++) File.WriteAllText(InnerPath(i), BuildInner(s.Ports[i], ip.ToString(), p, u));
        Log("Server " + host.Text.Trim() + " -> " + ip + ", direct DNS " + dns);
        Begin(s);
    }

    void Begin(Session s)
    {
        cur = s;
        SaveState(s);
        new Thread(() => Supervise(s)) { IsBackground = true }.Start();
        UpdateUi();
    }

    void Supervise(Session s)
    {
        while (!s.Stop)
        {
            try { Tick(s); } catch (Exception e) { Log("Supervisor error: " + e.Message); }
            UpdateUi();
            Thread.Sleep(1000);
        }
    }

    void Tick(Session s)
    {
        if (!Running(s.Outer))
        {
            if (s.Outer != null) Log("sing-box exited, restarting");
            s.Outer = StartProc(s, OuterPath, "");
            s.SelectPending = true;
            SaveState(s);
        }
        if (s.SelectPending && Select(s, s.Active)) s.SelectPending = false;

        if (!Running(s.Inner[s.Active]))
        {
            if (s.Inner[s.Active] != null) Log("SSH worker exited, restarting");
            StartInner(s, s.Active);
            ResetHealth(s);
        }
        int old = 1 - s.Active;
        if (Running(s.Inner[old]) && DateTime.Now >= s.DrainUntil)
        {
            Kill(s.Inner[old]);
            s.Inner[old] = null;
        }

        if (DateTime.Now < s.NextProbe) return;
        s.NextProbe = DateTime.Now.AddSeconds(15);
        int ms = Probe(s.Ports[s.Active]);
        string reason = null;
        if (ms < 0)
        {
            s.LastMs = -1;
            if (++s.Fails >= 2) reason = "health check failed";
        }
        else
        {
            s.LastMs = ms;
            s.Fails = 0;
            s.Baseline = s.Baseline == 0 ? ms : Math.Min(s.Baseline, ms);
            s.Slow = ms > Math.Max(1500, 4 * s.Baseline) ? s.Slow + 1 : 0;
            if (s.Slow >= 3) reason = "slow (" + ms + " ms, best " + s.Baseline + " ms)";
            else if (s.Refresh > 0 && DateTime.Now - s.Started[s.Active] >= TimeSpan.FromMinutes(s.Refresh)) reason = "scheduled refresh";
        }
        if (reason != null) Rotate(s, reason, ms < 0);
    }

    void Rotate(Session s, string reason, bool oldDead)
    {
        int next = 1 - s.Active;
        Log("Opening new SSH connection: " + reason);
        Kill(s.Inner[next]);
        StartInner(s, next);
        int ms = -1;
        for (int i = 0; i < 20 && ms < 0 && !s.Stop && Running(s.Inner[next]); i++)
        {
            Thread.Sleep(1000);
            ms = Probe(s.Ports[next]);
        }
        if (ms >= 0 && Select(s, next))
        {
            s.Active = next;
            s.DrainUntil = oldDead ? DateTime.Now : DateTime.Now.AddMinutes(10);
            ResetHealth(s);
            s.LastMs = ms;
            SaveState(s);
            Log("Switched to new SSH connection (" + ms + " ms)");
        }
        else
        {
            Kill(s.Inner[next]);
            s.Inner[next] = null;
            s.Fails = 0;
            Log("New SSH connection failed, will retry");
        }
    }

    void ResetHealth(Session s)
    {
        s.Fails = s.Slow = s.Baseline = 0;
        s.LastMs = -2;
        s.NextProbe = DateTime.Now.AddSeconds(2);
    }

    void StartInner(Session s, int slot)
    {
        s.Inner[slot] = StartProc(s, InnerPath(slot), "[ssh" + slot + "] ");
        s.Started[slot] = DateTime.Now;
        SaveState(s);
    }

    Process StartProc(Session s, string config, string prefix)
    {
        lock (gate)
        {
            if (s.Stop) return null;
            var psi = new ProcessStartInfo(SingBox, "run --disable-color -c \"" + config + "\" -D \"" + Dir.TrimEnd('\\') + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Dir
            };
            var p = new Process { StartInfo = psi };
            p.OutputDataReceived += (o, e) => { if (e.Data != null) Log(prefix + e.Data); };
            p.ErrorDataReceived += (o, e) => { if (e.Data != null) Log(prefix + e.Data); };
            try
            {
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
            }
            catch (Exception e)
            {
                Log("Start failed: " + e.Message);
                return null;
            }
            return p;
        }
    }

    bool Select(Session s, int slot)
    {
        try
        {
            var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + s.ApiPort + "/proxies/proxy");
            req.Method = "PUT";
            req.Proxy = null;
            req.Timeout = 3000;
            req.ContentType = "application/json";
            req.Headers["Authorization"] = "Bearer " + s.Secret;
            var body = Encoding.UTF8.GetBytes("{\"name\":\"slot-" + slot + "\"}");
            using (var st = req.GetRequestStream()) st.Write(body, 0, body.Length);
            using (var resp = (HttpWebResponse)req.GetResponse()) return (int)resp.StatusCode < 300;
        }
        catch { return false; }
    }

    static int Probe(int socksPort)
    {
        const string target = "cp.cloudflare.com";
        var sw = Stopwatch.StartNew();
        try
        {
            using (var c = new TcpClient())
            {
                c.ReceiveTimeout = c.SendTimeout = 6000;
                c.Connect(IPAddress.Loopback, socksPort);
                var st = c.GetStream();
                st.Write(new byte[] { 5, 1, 0 }, 0, 3);
                if (ReadN(st, 2)[1] != 0) return -1;
                var req = new List<byte> { 5, 1, 0, 3, (byte)target.Length };
                req.AddRange(Encoding.ASCII.GetBytes(target));
                req.AddRange(new byte[] { 0, 80 });
                st.Write(req.ToArray(), 0, req.Count);
                var rep = ReadN(st, 4);
                if (rep[1] != 0) return -1;
                ReadN(st, rep[3] == 1 ? 6 : rep[3] == 4 ? 18 : ReadN(st, 1)[0] + 2);
                var http = Encoding.ASCII.GetBytes("GET /generate_204 HTTP/1.1\r\nHost: " + target + "\r\nConnection: close\r\n\r\n");
                st.Write(http, 0, http.Length);
                var line = Encoding.ASCII.GetString(ReadN(st, 12));
                return line.StartsWith("HTTP/1.") && line.EndsWith("204") ? (int)sw.ElapsedMilliseconds : -1;
            }
        }
        catch { return -1; }
    }

    static byte[] ReadN(Stream st, int n)
    {
        var b = new byte[n];
        for (int off = 0; off < n; )
        {
            int r = st.Read(b, off, n - off);
            if (r <= 0) throw new IOException("closed");
            off += r;
        }
        return b;
    }

    static bool Running(Process p)
    {
        try { return p != null && !p.HasExited; } catch { return false; }
    }

    static void Kill(Process p)
    {
        try { if (Running(p)) { p.Kill(); p.WaitForExit(3000); } } catch { }
    }

    void Disconnect()
    {
        var s = cur;
        if (s == null) return;
        lock (gate)
        {
            s.Stop = true;
            Kill(s.Outer);
            Kill(s.Inner[0]);
            Kill(s.Inner[1]);
        }
        foreach (var f in new[] { OuterPath, InnerPath(0), InnerPath(1), StatePath })
            try { File.Delete(f); } catch { }
        cur = null;
        Log("Disconnected");
        UpdateUi();
    }

    void SaveState(Session s)
    {
        if (s.Stop) return;
        var pids = new[] { s.Outer, s.Inner[0], s.Inner[1] }.Select(p => Running(p) ? p.Id : 0).ToArray();
        try
        {
            File.WriteAllLines(StatePath, new[] {
                "api=" + s.ApiPort, "secret=" + s.Secret, "port0=" + s.Ports[0], "port1=" + s.Ports[1],
                "active=" + s.Active, "refresh=" + s.Refresh, "outer=" + pids[0], "inner0=" + pids[1], "inner1=" + pids[2]
            });
        }
        catch { }
    }

    void Adopt()
    {
        if (!File.Exists(StatePath) || !File.Exists(OuterPath)) return;
        var kv = ReadIni(StatePath);
        Func<string, int> num = k => { int v; return kv.ContainsKey(k) && int.TryParse(kv[k], out v) ? v : 0; };
        var outer = Attach(num("outer"));
        if (outer == null) return;
        var s = new Session
        {
            Outer = outer, ApiPort = num("api"), Secret = kv.ContainsKey("secret") ? kv["secret"] : "",
            Active = num("active"), Refresh = num("refresh"), DrainUntil = DateTime.Now.AddMinutes(10)
        };
        for (int i = 0; i < 2; i++)
        {
            s.Ports[i] = num("port" + i);
            s.Inner[i] = Attach(num("inner" + i));
            s.Started[i] = DateTime.Now;
        }
        Log("Adopted running tunnel (pid " + outer.Id + ")");
        Begin(s);
    }

    static Process Attach(int pid)
    {
        if (pid == 0) return null;
        try
        {
            var p = Process.GetProcessById(pid);
            return string.Equals(p.MainModule.FileName, SingBox, StringComparison.OrdinalIgnoreCase) ? p : null;
        }
        catch { return null; }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!exiting && cur != null && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            tray.ShowBalloonTip(2000, "SSH Tunnel", "Still running. Use Disconnect to stop.", ToolTipIcon.Info);
            return;
        }
        tray.Visible = false;
        base.OnFormClosing(e);
    }

    static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    static string LocalDns()
    {
        var up = NetworkInterface.GetAllNetworkInterfaces()
            .Where(ni => ni.OperationalStatus == OperationalStatus.Up && ni.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(ni => ni.GetIPProperties()).ToList();
        var physical = up.FirstOrDefault(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)));
        var bind = physical == null ? IPAddress.Any : physical.UnicastAddresses
            .Select(u => u.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? IPAddress.Any;
        var candidates = (physical == null ? up : new[] { physical }.Concat(up))
            .SelectMany(p => p.DnsAddresses)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.ToString())
            .Concat(new[] { "1.1.1.1", "8.8.8.8" })
            .Distinct();
        foreach (var dns in candidates)
            if (DnsAnswers(dns, bind)) return dns;
        return "1.1.1.1";
    }

    static bool DnsAnswers(string server, IPAddress bind)
    {
        var query = new byte[] { 0x12, 0x34, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 7, (byte)'e', (byte)'x', (byte)'a', (byte)'m', (byte)'p', (byte)'l', (byte)'e', 3, (byte)'c', (byte)'o', (byte)'m', 0, 0, 1, 0, 1 };
        try
        {
            using (var u = new UdpClient(new IPEndPoint(bind, 0)))
            {
                u.Client.ReceiveTimeout = 1500;
                u.Send(query, query.Length, server, 53);
                var from = new IPEndPoint(IPAddress.Any, 0);
                var resp = u.Receive(ref from);
                return resp.Length > 3 && resp[0] == 0x12 && resp[1] == 0x34 && (resp[3] & 0x0f) == 0;
            }
        }
        catch { return false; }
    }

    string DomainMatch()
    {
        var exact = new List<string>();
        var suffix = new List<string>();
        var regex = new List<string>();
        foreach (var raw in direct.Lines)
        {
            var d = raw.Trim().ToLowerInvariant();
            if (d == "" || d.StartsWith("#")) continue;
            if (d.StartsWith("*.") && d.IndexOf('*', 2) < 0) suffix.Add(d.Substring(2));
            else if (d.Contains("*")) regex.Add("^" + Regex.Escape(d).Replace("\\*", ".*") + "$");
            else exact.Add(d);
        }
        var parts = new List<string>();
        if (exact.Count > 0) parts.Add("\"domain\": " + Arr(exact));
        if (suffix.Count > 0) parts.Add("\"domain_suffix\": " + Arr(suffix));
        if (regex.Count > 0) parts.Add("\"domain_regex\": " + Arr(regex));
        return string.Join(", ", parts);
    }

    string BuildOuter(Session s, IPAddress server, string dns, bool udpOn)
    {
        string match = DomainMatch();
        string serverCidr = server + (server.AddressFamily == AddressFamily.InterNetwork ? "/32" : "/128");
        string inbound = InboundOverride ?? @"{
    ""type"": ""tun"", ""tag"": ""tun-in"", ""interface_name"": ""SshTunnel"",
    ""address"": [""172.19.0.1/30"", ""fdfe:dcba:9876::1/126""],
    ""mtu"": 1500, ""auto_route"": true, ""strict_route"": true, ""stack"": ""gvisor"",
    ""route_exclude_address"": [" + Q(serverCidr) + @", ""10.0.0.0/8"", ""172.16.0.0/12"", ""192.168.0.0/16"", ""169.254.0.0/16"", ""100.64.0.0/10"", ""224.0.0.0/4"", ""255.255.255.255/32"", ""fc00::/7"", ""fe80::/10"", ""ff00::/8""]
  }";
        return @"{
  ""log"": {""level"": ""warn"", ""timestamp"": false},
  ""dns"": {
    ""servers"": [
      {""type"": ""tcp"", ""tag"": ""remote"", ""server"": ""1.1.1.1"", ""detour"": ""proxy""},
      {""type"": ""udp"", ""tag"": ""local"", ""server"": " + Q(dns) + @"}
    ],
    ""rules"": [" + (match == "" ? "" : "{" + match + @", ""server"": ""local""}") + @"],
    ""final"": ""remote"",
    ""strategy"": ""ipv4_only""
  },
  ""inbounds"": [" + inbound + @"],
  ""outbounds"": [
    {""type"": ""selector"", ""tag"": ""proxy"", ""outbounds"": [""slot-0"", ""slot-1""], ""interrupt_exist_connections"": false},
    {""type"": ""socks"", ""tag"": ""slot-0"", ""server"": ""127.0.0.1"", ""server_port"": " + s.Ports[0] + @"},
    {""type"": ""socks"", ""tag"": ""slot-1"", ""server"": ""127.0.0.1"", ""server_port"": " + s.Ports[1] + @"},
    {""type"": ""direct"", ""tag"": ""direct""}
  ],
  ""route"": {
    ""rules"": [
      {""action"": ""sniff""},
      {""protocol"": ""dns"", ""action"": ""hijack-dns""},
      {""ip_is_private"": true, ""outbound"": ""direct""},
      " + (match == "" ? "" : "{" + match + @", ""outbound"": ""direct""},
      ") + (udpOn ? @"{""network"": ""udp"", ""port"": 443, ""action"": ""reject""}" : @"{""network"": ""udp"", ""action"": ""reject""}") + @"
    ],
    ""final"": ""proxy"",
    ""auto_detect_interface"": true,
    ""default_domain_resolver"": ""local""
  },
  ""experimental"": {""clash_api"": {""external_controller"": ""127.0.0.1:" + s.ApiPort + @""", ""secret"": " + Q(s.Secret) + @"}}
}";
    }

    string BuildInner(int listenPort, string server, int serverPort, int udpPort)
    {
        var auth = key.Text.Trim() != ""
            ? "\"private_key_path\": " + Q(key.Text.Trim()) + (pass.Text != "" ? ", \"password\": " + Q(pass.Text) : "")
            : "\"password\": " + Q(pass.Text);
        string uot = udpPort == 0 ? "" : @",
    {""type"": ""socks"", ""tag"": ""uot"", ""server"": ""127.0.0.1"", ""server_port"": " + udpPort + @", ""udp_over_tcp"": true, ""detour"": ""ssh""}";
        return @"{
  ""log"": {""level"": ""warn"", ""timestamp"": false},
  ""inbounds"": [{""type"": ""socks"", ""tag"": ""in"", ""listen"": ""127.0.0.1"", ""listen_port"": " + listenPort + @"}],
  ""outbounds"": [
    {""type"": ""ssh"", ""tag"": ""ssh"", ""server"": " + Q(server) + @", ""server_port"": " + serverPort + @", ""user"": " + Q(user.Text.Trim()) + @", " + auth + @"}" + uot + @"
  ],
  ""route"": {""rules"": [" + (udpPort == 0 ? "" : @"{""network"": ""udp"", ""outbound"": ""uot""}") + @"], ""final"": ""ssh""}
}";
    }

    static string Arr(IEnumerable<string> items) { return "[" + string.Join(", ", items.Select(Q)) + "]"; }

    static string Q(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            if (c == '"' || c == '\\') sb.Append('\\').Append(c);
            else if (c < 0x20) sb.AppendFormat("\\u{0:x4}", (int)c);
            else sb.Append(c);
        }
        return sb.Append('"').ToString();
    }

    static Dictionary<string, string> ReadIni(string path)
    {
        var kv = new Dictionary<string, string>();
        foreach (var line in File.ReadAllLines(path))
        {
            int i = line.IndexOf('=');
            if (i > 0) kv[line.Substring(0, i)] = line.Substring(i + 1);
        }
        return kv;
    }

    void LoadSettings()
    {
        port.Text = "22";
        refresh.Text = "20";
        udp.Text = "0";
        if (!File.Exists(SettingsPath)) return;
        var kv = ReadIni(SettingsPath);
        string v;
        if (kv.TryGetValue("host", out v)) host.Text = v;
        if (kv.TryGetValue("port", out v)) port.Text = v;
        if (kv.TryGetValue("user", out v)) user.Text = v;
        if (kv.TryGetValue("key", out v)) key.Text = v;
        if (kv.TryGetValue("refresh", out v)) refresh.Text = v;
        if (kv.TryGetValue("udp", out v)) udp.Text = v;
        if (kv.TryGetValue("direct", out v)) direct.Text = v.Replace(",", "\r\n");
        if (kv.TryGetValue("pass", out v) && v != "")
        {
            try { pass.Text = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(v), null, DataProtectionScope.CurrentUser)); }
            catch { }
        }
    }

    void SaveSettings()
    {
        string enc = pass.Text == "" ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(pass.Text), null, DataProtectionScope.CurrentUser));
        var domains = direct.Lines.Select(l => l.Trim()).Where(l => l != "");
        File.WriteAllLines(SettingsPath, new[] {
            "host=" + host.Text.Trim(), "port=" + port.Text.Trim(), "user=" + user.Text.Trim(), "key=" + key.Text.Trim(),
            "pass=" + enc, "refresh=" + refresh.Text.Trim(), "udp=" + udp.Text.Trim(), "direct=" + string.Join(",", domains)
        });
    }

    [STAThread]
    static void Main()
    {
        bool created;
        using (new Mutex(true, "SshTunnelSingleInstance", out created))
        {
            if (!created) { MessageBox.Show("SSH Tunnel is already running (check the tray)."); return; }
            if (!File.Exists(SingBox)) { MessageBox.Show("sing-box.exe not found next to SshTunnel.exe"); return; }
            Application.EnableVisualStyles();
            Application.Run(new MainForm());
        }
    }
}
