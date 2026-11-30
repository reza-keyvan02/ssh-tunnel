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

Uses the .NET Framework 4 compiler that ships with Windows. Run `SshTunnel.exe` with `sing-box.exe` next to it (needs admin).

## Limits

- UDP is not tunneled (SSH carries TCP only); it is blocked, except to direct domains.
- SSH host key is not verified; encrypted private keys are not supported.
