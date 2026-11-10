-- NeoSprites Workshop - T02 spike plugin (throwaway prototype).
-- Environment variables:
--   NEOSPRITES_EXCHANGE_DIR   exchange folder (default: <homepath>/neosprites_spike)
--   NEOSPRITES_CAPTURE_KEY    MAME input tokens of the capture hotkey (default: KEYCODE_BACKSLASH)
--   NEOSPRITES_SPIKE_CAPTURE_AT  emulated seconds of automatic captures, e.g. "5,8"
--   NEOSPRITES_SPIKE_DUMP_AT     emulated second of a region dump (all 4 regions)
--   NEOSPRITES_SPIKE_INJECT_AT   emulated second of the write test (Q3)
--   NEOSPRITES_SPIKE_EXIT_AT     emulated second of manager.machine:exit()
-- Commands: <exchange>/command.json, polled every 10 UI frames ("capture", "dumpRoms",
-- "pause", "resume", "exit").
local exports = {
  name = "neosprites_spike",
  version = "0.0.1",
  description = "NeoSprites Workshop - T02 spike",
  license = "BSD-3-Clause",
  author = "NeoSprites Workshop",
}

local plugin_dir

function exports.set_folder(path)
  plugin_dir = path
end

local function log(fmt, ...)
  print("[neosprites_spike] " .. string.format(fmt, ...))
end

local function times(var)
  local list = {}
  for v in string.gmatch(os.getenv(var) or "", "[^,]+") do list[#list + 1] = tonumber(v) end
  return list
end

function exports.startplugin()
  local nscap = require("neosprites_spike.nscap")
  local exchange = os.getenv("NEOSPRITES_EXCHANGE_DIR")
      or (manager.options.entries.homepath:value() .. "/neosprites_spike")
  local capture_times = times("NEOSPRITES_SPIKE_CAPTURE_AT")
  local dump_at = tonumber(os.getenv("NEOSPRITES_SPIKE_DUMP_AT") or "")
  local inject_at = tonumber(os.getenv("NEOSPRITES_SPIKE_INJECT_AT") or "")
  local exit_at = tonumber(os.getenv("NEOSPRITES_SPIKE_EXIT_AT") or "")
  local key_tokens = os.getenv("NEOSPRITES_CAPTURE_KEY") or "KEYCODE_BACKSLASH"
  log("started, folder=%s exchange=%s", tostring(plugin_dir), exchange)

  local counts = { frame = 0, frame_done = 0 }
  local machine_ok = false
  local key_seq, key_was_down
  local inject_state
  -- add_machine_*_notifier return subscriptions that unsubscribe when garbage
  -- collected: keep them referenced for the plugin lifetime (a local table
  -- of startplugin is not enough).
  local subscriptions = {}
  exports.subscriptions = subscriptions -- the module table stays in package.loaded

  local function is_neogeo()
    return manager.machine.devices[":spritegen"] ~= nil
  end

  local function do_capture(why)
    lfs.mkdir(exchange)
    lfs.mkdir(exchange .. "/captures")
    local path, info = nscap.capture(exchange .. "/captures", true)
    log("capture (%s) -> %s %s", why, path, nscap.json(info))
    return path
  end

  local function do_dump()
    local dir = exchange .. "/roms"
    lfs.mkdir(exchange)
    lfs.mkdir(dir)
    local manifest = { game = manager.machine.system.name, mameVersion = emu.app_version(), regions = {} }
    local regions = nscap.find_regions()
    for leaf, r in pairs(regions) do
      local seconds, size = nscap.dump_region(r.region, dir .. "/" .. leaf .. ".bin")
      manifest.regions[leaf] = { tag = r.tag, size = size, endianness = tostring(r.region.endianness), dumpSeconds = seconds }
      log("dump %s (%s) %d bytes in %.3f s (%.0f MiB/s)", leaf, r.tag, size, seconds, size / 1048576 / math.max(seconds, 1e-6))
    end
    if regions.sprites then
      local n = math.min(0x400000, regions.sprites.region.size)
      local s, bytes = nscap.time_read_u32(regions.sprites.region, n)
      manifest.readU32Loop = { bytes = bytes, seconds = s }
      log("read_u32 loop: %d bytes in %.3f s (%.1f MiB/s)", bytes, s, bytes / 1048576 / s)
    end
    local f = assert(io.open(dir .. "/manifest.json", "wb"))
    f:write(nscap.json(manifest))
    f:close()
  end

  -- Q3: write test, on consecutive frames (pixels compared with the previous
  -- frame). The game rewrites VRAM/palettes on every vblank, so its video
  -- writes are first neutralised by write taps that substitute the current
  -- value (REG_VRAMRW at $3C0002 and mirrors, palette RAM $400000-$7FFFFF):
  --   0. install the taps;      1. baseline frame;
  --   2. hide every sprite (SCB3 height = 0) through the m_videoram item;
  --   3. paint the whole active palette bank red through the m_paletteram item;
  --   4. paint it green through the 68000 bus ($400000, active bank only);
  --   5. restore the palette and SCB3, remove the taps.
  local function pixels()
    return (manager.machine.screens[":screen"]:pixels())
  end
  local function diff(a, b)
    local n = 0
    for i = 1, #a, 4 do
      if string.unpack("<I4", a, i) ~= string.unpack("<I4", b, i) then n = n + 1 end
    end
    return n
  end

  local function inject_step()
    local vram = nscap.find_item(":spritegen", "0/m_videoram").item
    local offset_item = nscap.find_item(":spritegen", "0/m_vram_offset").item
    local pal = nscap.find_item(":", "0/m_paletteram", 2, 0x2000).item
    local cpu = manager.machine.devices[":maincpu"].spaces["program"]
    local base = nscap.read_registers().paletteBank * 0x1000
    local st = inject_state
    local px = pixels()
    local changed = st.prev and diff(st.prev, px) or -1
    st.prev = px
    -- one action every 3 frames; the screen is compared on every frame (the
    -- screen bitmap seen from the frame notifier lags by one frame)
    st.tick = (st.tick or -1) + 1
    if st.tick % 3 ~= 0 then
      log("inject:   frame +%d after step %d: %d pixels changed", st.tick % 3, st.step - 1, changed)
      return
    end
    if st.step == 0 then
      st.blocked = { vram = 0, palette = 0 }
      st.vram_tap = cpu:install_write_tap(0x3C0000, 0x3DFFFF, "nsw_freeze_vram", function(offset, data, mask)
        if offset & 0xE == 2 then
          st.blocked.vram = st.blocked.vram + 1
          return vram:read(offset_item:read(0))
        end
      end)
      st.palette_tap = cpu:install_write_tap(0x400000, 0x7FFFFF, "nsw_freeze_palette", function(offset, data, mask)
        if st.own_write then return end
        st.blocked.palette = st.blocked.palette + 1
        return pal:read(base + ((offset & 0x1FFF) >> 1))
      end)
      st.saved_vram = vram:read_block(0, 0x8800 * 2)
      st.saved_pal = pal:read_block(0, 0x4000)
    elseif st.step == 1 then
      log("inject: game video writes frozen; baseline change %d of %d pixels", changed, #px // 4)
    elseif st.step == 2 then
      log("inject: baseline frame-to-frame change: %d pixels (blocked writes so far: vram %d, palette %d)",
        changed, st.blocked.vram, st.blocked.palette)
      for s = 0, 0x1FF do vram:write(0x8200 + s, vram:read(0x8200 + s) & ~0x3F) end
    elseif st.step == 3 then
      local hidden = 0
      for s = 0, 0x1FF do if vram:read(0x8200 + s) & 0x3F == 0 then hidden = hidden + 1 end end
      log("inject: SCB3 heights cleared via item:write -> %d pixels changed; still hidden: %d/512", changed, hidden)
      for i = 0, 0xFFF do pal:write(base + i, 0x0F00) end
    elseif st.step == 4 then
      log("inject: active bank set red via item:write -> %d pixels changed; item[%X]=%04X, bus read=%04X",
        changed, base + 0xFFF, pal:read(base + 0xFFF), cpu:read_u16(0x401FFE))
      st.own_write = true
      for i = 0, 0xFFF do cpu:write_u16(0x400000 + i * 2, 0x00F0) end
      st.own_write = false
    elseif st.step == 5 then
      log("inject: active bank set green via write_u16 -> %d pixels changed; first pixel %08X",
        changed, string.unpack("<I4", px, 1))
      st.own_write = true
      for i = 0, 0xFFF do cpu:write_u16(0x400000 + i * 2, string.unpack("<I2", st.saved_pal, (base + i) * 2 + 1)) end
      st.own_write = false
      for i = 0, 0x87FF do vram:write(i, string.unpack("<I2", st.saved_vram, i * 2 + 1)) end
    elseif st.step == 6 then
      log("inject: restored -> %d pixels changed; blocked writes: vram %d, palette %d",
        changed, st.blocked.vram, st.blocked.palette)
      st.vram_tap:remove()
      st.palette_tap:remove()
      inject_state = nil
      return
    end
    st.step = st.step + 1
  end

  local function poll_commands()
    local path = exchange .. "/command.json"
    local f = io.open(path, "rb")
    if not f then return end
    local text = f:read("a")
    f:close()
    os.remove(path)
    local cmd = text:match('"command"%s*:%s*"([^"]+)"')
    local id = text:match('"id"%s*:%s*"([^"]*)"') or ""
    log("command %s (%s) at frame %d", tostring(cmd), id, counts.frame)
    local result
    if cmd == "capture" then result = do_capture("command")
    elseif cmd == "dumpRoms" then do_dump(); result = "ok"
    elseif cmd == "pause" then emu.pause(); result = "paused"
    elseif cmd == "resume" then emu.unpause(); result = "resumed"
    elseif cmd == "exit" then manager.machine:exit() end
    local status = { alive = true, game = manager.machine.system.name, frame = counts.frame,
      frameDone = counts.frame_done, paused = manager.machine.paused,
      mameVersion = emu.app_version(), lastCommandId = id, lastResult = result }
    local sp = exchange .. "/status.json"
    local sf = assert(io.open(sp .. ".tmp", "wb"))
    sf:write(nscap.json(status))
    sf:close()
    -- os.rename does not replace an existing file on Windows: remove first
    local ok = os.rename(sp .. ".tmp", sp)
    if not ok then os.remove(sp); os.rename(sp .. ".tmp", sp) end
  end

  subscriptions.reset = emu.add_machine_reset_notifier(function()
    machine_ok = is_neogeo()
    log("machine reset: %s (%s), neogeo=%s", manager.machine.system.name, manager.machine.system.description, tostring(machine_ok))
    if machine_ok then
      key_seq = manager.machine.input:seq_from_tokens(key_tokens)
      log("capture key: %s", manager.machine.input:seq_name(key_seq))
    end
  end)

  subscriptions.stop = emu.add_machine_stop_notifier(function()
    log("machine stop: frame notifier calls %d, frame_done calls %d", counts.frame, counts.frame_done)
  end)

  subscriptions.frame = emu.add_machine_frame_notifier(function()
    if not machine_ok then return end
    counts.frame = counts.frame + 1
    local t = manager.machine.time:as_double()
    if capture_times[1] and t >= capture_times[1] then
      table.remove(capture_times, 1)
      do_capture("timer")
    end
    if dump_at and t >= dump_at then dump_at = nil; do_dump() end
    if inject_at and t >= inject_at then inject_at = nil; inject_state = { step = 0 } end
    if inject_state then inject_step() end
    if exit_at and t >= exit_at then exit_at = nil; manager.machine:exit() end
  end)

  -- Called on every UI frame, also while the machine is paused.
  emu.register_frame_done(function()
    if not machine_ok then return end
    counts.frame_done = counts.frame_done + 1
    if counts.frame_done % 10 == 0 then poll_commands() end
    local down = key_seq and manager.machine.input:seq_pressed(key_seq)
    if down and not key_was_down then do_capture("hotkey") end
    key_was_down = down
  end)

  -- Plugin menu entry (Main menu > Plugin options > NeoSprites spike).
  local function menu_populate()
    -- entries: { text, subtext, flags } (flags is a string: "", "off", "on"...)
    return { { "Capture now", "", "" }, { "Dump ROM regions", "", "" }, { "Exchange folder", exchange, "off" } }
  end
  local function menu_callback(index, event)
    if event == "select" then
      if index == 1 then do_capture("menu") elseif index == 2 then do_dump() end
      return true
    end
    return false
  end
  emu.register_menu(menu_callback, menu_populate, "NeoSprites spike")
end

return exports
