-- Calls the old plugin's neogeo_memory.get_full_frame_data() (read-only, from
-- C:MameNewplugins) on mslug at 40 s and identifies what it returns.
-- Run: ./run.sh mslug 60 -video none -sound none -noplugin neosprites -autoboot_script ../checks/old_plugin_memory.lua
package.path = "C:/MameNew/plugins/?.lua;C:/MameNew/plugins/?/init.lua;" .. package.path
local done = false
sub = emu.add_machine_frame_notifier(function()
  if done or manager.machine.time:as_double() < 40 then return end
  done = true
  local m = require("neosprites.neogeo_memory")
  local data = m.get_full_frame_data()
  print("[oldmem] length", data and #data)
  local z = manager.machine.memory.regions
  for _, tag in ipairs({":spritegen:zoomy", ":audiobios", ":cslot1:fixed", ":fixedbios"}) do
    local r = z[tag]
    local same = true
    for i = 0, 15 do if string.unpack("<I2", data, i * 2 + 1) ~= r:read_u16(i * 2) then same = false end end
    print("[oldmem] first 16 words equal to " .. tag .. " read_u16:", same)
  end
  manager.machine:exit()
end)
