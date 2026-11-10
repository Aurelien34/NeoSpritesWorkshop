#!/bin/sh
# Runs MAME headless for the spike without writing anything in the MAME folder.
# The working directory is mame/spike/.run (ignored): mame.ini/plugin.ini are
# read from copies in .run/ini, so every relative output directory of mame.ini
# (cfg, nvram, sta, snap, diff, inp, comments, homepath) lands in .run.
# Plugins: SPIKE_PLUGINSPATH (default: "<this folder>;<MAME>/plugins").
# Usage: run.sh <game> <seconds> [extra MAME args...]
set -e
here=$(cd "$(dirname "$0")" && pwd -W 2>/dev/null || pwd)
mame_dir=${NSW_MAME_DIR:-C:/MameNew}
roms_dir=${NSW_ROMS_DIR:-C:/MameNew/roms}
plugins=${SPIKE_PLUGINSPATH:-$here;$mame_dir/plugins}
game=$1; seconds=$2; shift 2
mkdir -p "$here/.run/ini"
[ -f "$here/.run/ini/mame.ini" ] || cp "$mame_dir/mame.ini" "$mame_dir/plugin.ini" "$here/.run/ini/"
cd "$here/.run"
exec timeout 300 "$mame_dir/Mame.exe" "$game" -inipath ini -rompath "$roms_dir" -pluginspath "$plugins" \
  -window -nothrottle -skip_gameinfo -seconds_to_run "$seconds" "$@"
