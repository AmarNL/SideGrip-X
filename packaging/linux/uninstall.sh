#!/bin/sh
# Removes SideGrip-X. Your settings in ~/.config/sidegrip-x are kept.
set -e
if [ "$(id -u)" -ne 0 ]; then exec sudo sh "$0" "$@"; fi
rm -rf /opt/sidegrip-x
rm -f /usr/local/bin/sidegrip-x /usr/share/applications/sidegrip-x.desktop /usr/share/icons/hicolor/512x512/apps/sidegrip-x.png
rm -f /etc/udev/rules.d/70-sidegrip-x.rules /etc/modules-load.d/sidegrip-x.conf
udevadm control --reload-rules || true
echo "SideGrip-X is removed. To stop it opening at login, also delete ~/.config/autostart/sidegrip-x.desktop"
