#!/bin/sh
# Installs SideGrip-X for everyone on this computer, and gives the person at the computer access to the mouse.
set -e
here=$(cd "$(dirname "$0")" && pwd)
if [ "$(id -u)" -ne 0 ]; then exec sudo sh "$0" "$@"; fi

mkdir -p /opt/sidegrip-x
cp "$here/SideGrip-X" /opt/sidegrip-x/
chmod 755 /opt/sidegrip-x/SideGrip-X
ln -sf /opt/sidegrip-x/SideGrip-X /usr/local/bin/sidegrip-x
install -Dm644 "$here/sidegrip-x.desktop" /usr/share/applications/sidegrip-x.desktop
install -Dm644 "$here/sidegrip-x.png" /usr/share/icons/hicolor/512x512/apps/sidegrip-x.png
install -Dm644 "$here/70-sidegrip-x.rules" /etc/udev/rules.d/70-sidegrip-x.rules
echo uinput > /etc/modules-load.d/sidegrip-x.conf
modprobe uinput || true
udevadm control --reload-rules
udevadm trigger --action=change --subsystem-match=misc --subsystem-match=input
gtk-update-icon-cache -q /usr/share/icons/hicolor 2>/dev/null || true

echo "SideGrip-X is installed. Open it from your apps, or run: sidegrip-x"
