-- Headless golden capture (see capture.ps1): writes a .nscap (with SNAP) at
-- each emulated frame listed in NSW_CAPTURE_FRAMES, then exits MAME.
-- Uses the capture module of the nsworkshop plugin of this repository
-- (required from NSW_PLUGINS_DIR, the plugin itself is not started).
--   NSW_PLUGINS_DIR     <repo>/mame/plugins
--   NSW_CAPTURE_DIR     output folder (files named by the plugin)
--   NSW_CAPTURE_FRAMES  "1200,1800": screen frame numbers (screen:frame_number())
--   NSW_CAPTURE_INPUTS  "frame:field:frames;..." e.g. "300:Coin 1:5;400:1 Player Start:5"
--                       (field names as in MAME's input menu)
--   NSW_CAPTURE_TRACE   "1": also prints, for each captured frame, the VRAM
--                       writes made while lines were displayed (diagnosis of
--                       raster effects: MAME draws each line with the VRAM of
--                       that moment, a capture holds the VRAM of the frame end)
-- The script runs again on each machine reset: the globals are kept.
if not nsw_frames then
  lfs = lfs or require("lfs") -- global set by plugins/boot.lua, absent with -noplugins
  local plugins = os.getenv("NSW_PLUGINS_DIR")
  package.path = plugins .. "/?.lua;" .. plugins .. "/?/init.lua;" .. package.path
  nsw_capture = require("nsworkshop.capture")
  nsw_dir = os.getenv("NSW_CAPTURE_DIR")
  nsw_frames = {}
  for f in string.gmatch(os.getenv("NSW_CAPTURE_FRAMES") or "", "[^,]+") do
    table.insert(nsw_frames, tonumber(f))
  end
  table.sort(nsw_frames)
  nsw_presses = {}
  for f, name, d in string.gmatch(os.getenv("NSW_CAPTURE_INPUTS") or "", "([^:;]+):([^:;]+):([^:;]+)") do
    local field
    for _, port in pairs(manager.machine.ioport.ports) do
      field = field or port.fields[name]
    end
    if not field then print("nsw: unknown input " .. name) end
    table.insert(nsw_presses, { start = tonumber(f), stop = tonumber(f) + tonumber(d), name = name, field = field })
  end
  nsw_next = 1
  if os.getenv("NSW_CAPTURE_TRACE") == "1" then
    local sg = manager.machine.devices[":spritegen"]
    local offset_item = emu.item(sg.items["0/m_vram_offset"])
    local screen = manager.machine.screens[":screen"]
    local period = 1 / screen.refresh
    nsw_trace = {}
    nsw_tap = manager.machine.devices[":maincpu"].spaces["program"]:install_write_tap(0x3c0000, 0x3dffff, "nsw_trace", function(offset, data, mask)
      if offset & 0xe == 2 then
        local line = math.floor((period - screen:time_until_pos(0, 0)) / period * 264) % 264
        if line >= 16 and line < 240 then
          local addr = offset_item:read(0)
          local region = addr < 0x7000 and "SCB1" or addr < 0x8000 and "FIX" or addr < 0x8200 and "SCB2"
            or addr < 0x8400 and "SCB3" or addr < 0x8600 and "SCB4" or "other"
          local t = nsw_trace[region] or { n = 0, first = line, last = line }
          t.n, t.first, t.last = t.n + 1, math.min(t.first, line), math.max(t.last, line)
          nsw_trace[region] = t
        end
      end
      return data
    end)
  end
  nsw_sub = emu.add_machine_frame_notifier(function()
    local screen = manager.machine.screens[":screen"]
    local frame = screen:frame_number()
    local values, fields = {}, {}
    for _, p in ipairs(nsw_presses) do
      if p.field then
        fields[p.name] = p.field
        values[p.name] = (values[p.name] or 0) | ((frame >= p.start and frame < p.stop) and 1 or 0)
      end
    end
    for name, v in pairs(values) do fields[name]:set_value(v) end
    local trace = nsw_trace
    while nsw_next <= #nsw_frames and frame >= nsw_frames[nsw_next] do
      nsw_capture.reset_cache()
      local ok, path = pcall(nsw_capture.write, nsw_dir, true)
      if not ok then
        print("nsw: error " .. tostring(path))
        manager.machine:exit()
        return
      end
      print(string.format("nsw: frame %d -> %s", frame, path))
      for region, t in pairs(nsw_trace or {}) do
        print(string.format("nsw: frame %d: %d writes to %s while lines %d-%d were displayed", frame, t.n, region, t.first, t.last))
      end
      nsw_next = nsw_next + 1
    end
    if trace then nsw_trace = {} end -- one frame at a time
    if nsw_next > #nsw_frames then
      manager.machine:exit()
    end
  end)
end
