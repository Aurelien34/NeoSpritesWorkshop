#!/bin/sh
# Q6: behaviour of two plugins with the same name ("neosprites"). Generates a
# throwaway plugin in .run/dup (it must not live under mame/spike: MAME scans
# every pluginspath directory recursively) and runs pbobblen with both orders
# of pluginspath, with/without -plugin/-noplugin. plugin.ini (copy) enables
# neosprites, like C:\MameNew\plugin.ini.
set -e
spike=$(cd "$(dirname "$0")/.." && pwd -W 2>/dev/null || pwd)
mame_plugins=${NSW_MAME_DIR:-C:/MameNew}/plugins
dup="$spike/.run/dup"
mkdir -p "$dup/neosprites"
cat > "$dup/neosprites/plugin.json" <<'JSON'
{ "plugin": { "name": "neosprites", "description": "duplicate-name test", "version": "0", "author": "spike", "type": "plugin", "start": "false" } }
JSON
cat > "$dup/neosprites/init.lua" <<'LUA'
local exports = { name = "neosprites" }
local starts = 0
function exports.set_folder(path) print("[dup-test] set_folder " .. path) end
function exports.startplugin()
  starts = starts + 1
  print("[dup-test] NEW neosprites startplugin #" .. starts)
  for k, p in pairs(manager.plugins) do
    if p.name == "neosprites" then
      print(string.format("[dup-test] manager.plugins[%s] dir=%s start=%s", tostring(k), p.directory, tostring(p.start)))
    end
  end
  exports.sub = emu.add_machine_reset_notifier(function() manager.machine:exit() end)
end
return exports
LUA
for order in "$dup;$mame_plugins" "$mame_plugins;$dup"; do
  for extra in "" "-plugin neosprites" "-noplugin neosprites"; do
    echo "=== pluginspath=$order $extra"
    SPIKE_PLUGINSPATH="$order" "$spike/run.sh" pbobblen 3 -video none -sound none $extra 2>&1 \
      | grep -E "dup-test|NeoSprites Plugin: (Loading|Ready)|Fatal" || true
  done
done
rm -rf "$dup"
