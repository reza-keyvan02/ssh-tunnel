param([int]$Port)
$req = New-Object byte[] 48
$req[0] = 0x1b
$u = New-Object Net.Sockets.UdpClient
$u.Client.ReceiveTimeout = 5000
[void]$u.Send($req, $req.Length, "127.0.0.1", $Port)
$ep = New-Object Net.IPEndPoint([Net.IPAddress]::Any, 0)
try {
    $r = $u.Receive([ref]$ep)
    $secs = [uint32]$r[40] * 16777216 + [uint32]$r[41] * 65536 + [uint32]$r[42] * 256 + [uint32]$r[43]
    "NTP reply $($r.Length) bytes, server time " + ([datetime]'1900-01-01').AddSeconds($secs).ToString("u")
} catch { "no UDP reply" }
