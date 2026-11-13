#!/bin/sh
# Registers NeoSprites Workshop in the desktop menu of the current user (no root needed).
# Run it from the extracted folder; run it again if the folder moves.
set -e
here="$(cd "$(dirname "$0")" && pwd)"
apps="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
mkdir -p "$apps"
sed -e "s|@EXEC@|\"$here/NeoSpritesWorkshop\"|" -e "s|@ICON@|$here/NeoSpritesWorkshop.png|" \
    "$here/NeoSpritesWorkshop.desktop" > "$apps/NeoSpritesWorkshop.desktop"
chmod +x "$apps/NeoSpritesWorkshop.desktop"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$apps" || true
echo "Installed $apps/NeoSpritesWorkshop.desktop"
