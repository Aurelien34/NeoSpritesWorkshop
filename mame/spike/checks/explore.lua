-- Spike exploration (autoboot script): lists what the MAME Lua API exposes
-- for a NeoGeo machine (devices, save items, regions, shares), then exits.
-- Run: ./run.sh pbobblen 10 -video none -sound none -noplugin neosprites -autoboot_script ../checks/explore.lua
local done = false
sub = emu.add_machine_frame_notifier(function()
  if done or manager.machine.time:as_double() < 2 then return end
  done = true
  print("app_version", emu.app_version(), "system", manager.machine.system.name)
  print("== devices and their save items")
  local seen = {}
  for tag, dev in pairs(manager.machine.devices) do
    local spaces = {}
    for name, _ in pairs(dev.spaces) do spaces[#spaces + 1] = name end
    print(tag, dev.shortname, "spaces=" .. table.concat(spaces, ","))
    for name, index in pairs(dev.items) do
      seen[index] = tag .. " " .. name
      local it = emu.item(index)
      print(string.format("    %-40s index=%d size=%d count=%d", name, index, it.size, it.count))
    end
  end
  print("== item indices not reached through device.items")
  for i = 0, 400 do
    if not seen[i] then
      local ok, it = pcall(emu.item, i)
      if ok and it and it.size and it.size > 0 then
        print(string.format("    index=%d size=%d count=%d", i, it.size, it.count))
      end
    end
  end
  print("== regions")
  for name, r in pairs(manager.machine.memory.regions) do
    print(name, string.format("size=0x%X", r.size), "width", tostring(r.width), "endianness", tostring(r.endianness))
  end
  print("== shares")
  for name, s in pairs(manager.machine.memory.shares) do
    print(name, string.format("size=0x%X", s.size), "bitwidth", tostring(s.bitwidth))
  end
  print("== banks")
  for name, b in pairs(manager.machine.memory.banks) do print(name, tostring(b.entry)) end
  print("== screens")
  for tag, s in pairs(manager.machine.screens) do
    print(tag, s.width, s.height, s.refresh, s.xscale, s.frame_number)
  end
  manager.machine:exit()
end)
