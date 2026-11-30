# SSH Tunnel

Portable Windows app that routes all traffic through an SSH server (TUN, not a proxy).

- Local/private ranges and listed domains (`*.example.com`, `example.com`, `foo*.org`) go direct.
- Kill switch: traffic stays in the tunnel (blocked if SSH is down) until you click Disconnect.
- SSH runs in two worker processes; the app health-checks the active one and hot-swaps to a fresh SSH connection when it fails, gets slow, or every N minutes.

## Build

```powershell
.\build.ps1            # SshTunnel.exe, downloads sing-box.exe 1.14.6 if missing
.\build.ps1 -Harness   # also test\out\Harness.exe (non-elevated test build, mixed inbound instead of TUN)
```

Uses the .NET Framework 4 compiler that ships with Windows. The logo is drawn in code (`src/Logo.cs`); the build renders it to `obj/app.ico` and embeds it. Run `SshTunnel.exe` with `sing-box.exe` next to it (needs admin).

## UDP

SSH carries only TCP. To tunnel UDP, run `server/install-uot.sh [port]` on the server (no root needed, default port 10800): it starts sing-box with a SOCKS listener on `127.0.0.1` only. Put that port in the app's "UDP port" field; UDP then travels as UDP-over-TCP inside the SSH connection. QUIC (UDP 443) stays blocked so browsers use TCP. With "UDP port" 0, all UDP except to direct domains is blocked.

Test UDP with the harness: `test\out\Harness.exe 18080 18123 <host> 22 <user> <key> 0 10800`, then `test\udp-probe.ps1 -Port 18123` (NTP through the tunnel).

## Limits

- UDP over TCP suffers under packet loss (games, calls may stutter).
- SSH host key is not verified; encrypted private keys are not supported.
