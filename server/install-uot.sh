#!/usr/bin/env bash
# Installs sing-box as a user service with a SOCKS listener on 127.0.0.1 (UDP over TCP for the app).
# Needs systemd user lingering (loginctl enable-linger $USER) to survive reboots.
set -e
V=1.14.6
PORT=${1:-10800}
mkdir -p ~/.local/bin ~/.config/sing-box ~/.config/systemd/user
cd /tmp
curl -fsSL -o sb.tgz "https://github.com/SagerNet/sing-box/releases/download/v$V/sing-box-$V-linux-amd64.tar.gz"
tar xzf sb.tgz
install -m 755 "sing-box-$V-linux-amd64/sing-box" ~/.local/bin/sing-box
rm -rf sb.tgz "sing-box-$V-linux-amd64"
cat > ~/.config/sing-box/uot.json <<EOF
{
  "log": {"level": "warn"},
  "inbounds": [{"type": "socks", "tag": "uot-in", "listen": "127.0.0.1", "listen_port": $PORT}],
  "outbounds": [{"type": "direct", "tag": "direct"}]
}
EOF
~/.local/bin/sing-box check -c ~/.config/sing-box/uot.json
cat > ~/.config/systemd/user/sing-box-uot.service <<'EOF'
[Unit]
Description=sing-box SOCKS (UDP over TCP) for SSH tunnel
After=network-online.target

[Service]
ExecStart=%h/.local/bin/sing-box run -c %h/.config/sing-box/uot.json
Restart=always
RestartSec=3

[Install]
WantedBy=default.target
EOF
systemctl --user daemon-reload
systemctl --user enable --now sing-box-uot.service
systemctl --user is-active sing-box-uot.service
