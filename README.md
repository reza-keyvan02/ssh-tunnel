<p align="center"><img src="docs/logo.png" width="96" alt="SSH Tunnel logo"></p>

<h1 align="center">SSH Tunnel</h1>

<p align="center">A small, portable Windows app that sends <b>all</b> of your traffic through an SSH server: a real system-wide tunnel, not a proxy.</p>

![SSH Tunnel screenshot](docs/screenshot.png)

## Features

- **Full tunnel**: a virtual network adapter (TUN) captures all traffic, so every app is tunneled without proxy settings.
- **Kill switch**: traffic stays in the tunnel until you click Disconnect. If SSH drops or can't connect, traffic is blocked, never leaked.
- **Self-healing SSH**: the app health-checks the connection and switches to a fresh SSH connection when it fails, gets slow, or on a schedule. The tunnel stays up while it switches.
- **Local network stays local**: private and link-local ranges (10/8, 172.16/12, 192.168/16, 169.254/16, 100.64/10, multicast, IPv6 ULA/link-local) bypass the tunnel.
- **Direct domains**: list domains that should skip the tunnel, with wildcards (`*.example.com`).
- **UDP support** (optional): UDP over TCP inside the SSH connection, using a small listener on the server.
- **Portable**: one ~300 KB exe plus `sing-box.exe`. No installer, no services, no .NET runtime to install.

## Requirements

- Windows 10 or 11, x64. Run as administrator (the app asks via UAC).
- An SSH server you can log in to with a password or private key, with TCP forwarding allowed (the OpenSSH default).
- For UDP: the ability to run a user-level process on the server (no root needed). See [UDP](#udp).

## Quick start

1. Download or [build](#build) `SshTunnel.exe` and put `sing-box.exe` (1.14.6) in the same folder.
2. Run `SshTunnel.exe` and fill in host, port, user, and a password or private key.
3. Click the power button. It turns green ("Protected") once traffic flows through the server.

Closing the window hides it to the tray; the tunnel keeps running. Use **Disconnect**, or **Disconnect and exit** in the tray menu, to stop.

## Settings

| Setting | Meaning |
| --- | --- |
| Host / Port / User | SSH server. The host is resolved once when you connect. |
| Password / Private key | Either one. With both set, the key is tried first and the password is the fallback. Encrypted keys are not supported. |
| Refresh (min) | Open a fresh SSH connection every N minutes. `0` switches only when the connection fails or gets slow. |
| UDP port | Port of the server-side SOCKS listener for UDP. `0` blocks UDP. |
| Direct domains | One per line. `*.site.com` matches `site.com` and all subdomains, `site.com` matches only itself, and other `*` patterns are wildcards (`foo*.org`). |

Settings are saved to `settings.ini` next to the exe. The password is encrypted with Windows DPAPI for the current user.

## How it works

```
apps --> TUN adapter --> sing-box (main) --selector--> SSH worker A --SSH--> server --> internet
                              |                     \-> SSH worker B (standby / draining)
                              +-- private ranges, direct domains --> physical network
```

- The **main sing-box process** owns the TUN adapter (auto-route, strict route) and stays up for the whole session. That is the kill switch: with no working SSH connection, traffic has nowhere to go.
- Two **SSH worker processes** each hold one SSH connection. sing-box's SSH client multiplexes everything over a single connection that it never replaces, and a long-lived connection tends to degrade over time. The workers fix that:
  - every 15 s the app sends a small HTTP request through the active worker;
  - after 2 failed checks, 3 slow ones (over max(1.5 s, 4x the best time)), or the scheduled refresh, it starts the other worker, waits until it answers, and switches the selector to it;
  - the old worker keeps serving existing downloads for up to 10 minutes, or is closed right away if it failed.
- **DNS** goes over TCP to 1.1.1.1 through the tunnel. Direct domains are resolved with your local DNS server instead.
- If the app window is killed, the tunnel keeps running, and the next launch picks it up again (`state.ini`).

## UDP

SSH only carries TCP. To tunnel UDP, run sing-box on the server with a SOCKS listener bound to `127.0.0.1`. It is only reachable through SSH, so no new port is exposed:

```powershell
scp server/install-uot.sh user@server:
ssh user@server bash install-uot.sh 10800
```

The script installs sing-box to `~/.local/bin` and runs it as a systemd **user** service (no root needed). For it to start on boot, lingering must be enabled for the user (`sudo loginctl enable-linger $USER`, once). Then put `10800` in the app's **UDP port** field.

UDP then travels as UDP-over-TCP inside the SSH connection. That works well for DNS, messaging and calls, but suffers under packet loss. QUIC (UDP 443) stays blocked so browsers use TCP, which works better over SSH.

## Build

```powershell
.\build.ps1                       # SshTunnel.exe; downloads sing-box.exe 1.14.6 if missing
.\build.ps1 -Harness              # also test\out\Harness.exe
.\build.ps1 -Out SshTunnel.new.exe  # build next to a running copy
```

Uses the .NET Framework 4 C# compiler that ships with Windows; nothing to install. The logo is drawn in code (`src/Logo.cs`), and the build renders it into `obj/app.ico` and embeds it.

## Testing

`test\Harness.cs` builds a non-elevated copy of the app that uses a local proxy instead of the TUN adapter, so it can run without admin and without taking over the machine's traffic:

```powershell
# local proxy on 127.0.0.1:18080, raw UDP test port 18123 (forwards to an NTP server through the tunnel)
test\out\Harness.exe 18080 18123 <host> 22 <user> <key> 0 10800
curl.exe -x http://127.0.0.1:18080 https://ifconfig.me       # should print the server's IP
powershell -File test\udp-probe.ps1 -Port 18123                # NTP reply = UDP works

test\out\Harness.exe 1 2 x 22 x x 10 10800 demo <dir>          # screenshots with placeholder data
```

Copy `sing-box.exe` into `test\out` first.

## Files

| File | |
| --- | --- |
| `settings.ini` | Saved settings (password DPAPI-encrypted). |
| `SshTunnel.log` | Log, cleared on start once it passes 2 MB. |
| `run.json`, `slot0.json`, `slot1.json`, `state.ini` | Written while connected (they contain the credentials) and deleted on disconnect. |

## Limitations

- The SSH host key is not verified.
- Encrypted private keys are not supported.
- UDP needs the server-side listener; without it, UDP is blocked.
- Don't run another TUN-based VPN at the same time; the two will fight over routes.
- If the main sing-box process crashes, the app restarts it within about a second, and traffic may go out directly during that gap.

## License

[MIT](LICENSE). The app runs [sing-box](https://github.com/SagerNet/sing-box) (GPL-3.0) as a separate program, downloaded at build time and not included in this repository.
