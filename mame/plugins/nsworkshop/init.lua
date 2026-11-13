-- NeoSprites Workshop capture plugin for MAME (0.276+), NeoGeo drivers only.
-- Contract: docs/plan/reference/capture-format.md (frozen v1).
--
-- Environment variables:
--   NEOSPRITES_EXCHANGE_DIR    exchange folder (default: <MAME homepath>/nsworkshop)
--   NEOSPRITES_ROM_CACHE_DIR   ROM cache root for dumpRoms (default: <exchange>/roms)
--   NEOSPRITES_CAPTURE_KEY     MAME input tokens of the capture hotkey (default: KEYCODE_BACKSLASH,
--                              the "*" key on an AZERTY keyboard), e.g. "KEYCODE_F11" or "KEYCODE_LCONTROL KEYCODE_C"
--
-- Commands (<exchange>/command.json, polled every 10 UI frames, also while paused):
--   capture { snapshot = true }, dumpRoms { regions = [...], cacheDir = "..." }, pause, resume, exit,
--   inject { file = "inject.bin", freeze = true }, release { restore = true } (inject.lua, task T15).
-- Captures land in <exchange>/captures/<game>_<YYYYMMDD-HHMMSS>_<frame>.nscap.
local exports = {
  name = "nsworkshop",
  version = "1.0.0",
  description = "NeoSprites Workshop capture",
  license = "BSD-3-Clause",
  author = "NeoSprites Workshop",
}

local POLL_INTERVAL = 10       -- UI frames between two reads of command.json
local CAPTURE_FALLBACK = 5     -- UI frames before a queued capture runs outside the frame notifier

local plugin_dir

function exports.set_folder(path)
  plugin_dir = path
end

local function log(fmt, ...)
  print("[nsworkshop] " .. string.format(fmt, ...))
end

function exports.startplugin()
  local capture = require("nsworkshop.capture")
  local romdump = require("nsworkshop.romdump")
  local exchange = require("nsworkshop.exchange")
  local inject = require("nsworkshop.inject")

  local exchange_dir = os.getenv("NEOSPRITES_EXCHANGE_DIR")
  if not exchange_dir or exchange_dir == "" then
    exchange_dir = manager.options.entries.homepath:value() .. "/nsworkshop"
  end
  exchange_dir = exchange_dir:gsub("[/\\]+$", "")
  local cache_env = os.getenv("NEOSPRITES_ROM_CACHE_DIR")
  local default_cache = (cache_env and cache_env ~= "") and cache_env:gsub("[/\\]+$", "") or (exchange_dir .. "/roms")
  local key_tokens = os.getenv("NEOSPRITES_CAPTURE_KEY")
  if not key_tokens or key_tokens == "" then key_tokens = "KEYCODE_BACKSLASH" end

  local active = false       -- NeoGeo machine running
  local key_seq, key_name, key_was_down
  local ui_frames = 0
  local pending_capture      -- { id, snapshot, source, age }
  local dump                 -- { id, co, progress }
  local status = {}
  local status_unsaved = false -- last write of status.json failed: retried on the next polls

  -- Subscriptions unsubscribe when garbage collected: keep them in the module
  -- table, which stays in package.loaded for the plugin lifetime.
  local subscriptions = {}
  exports.subscriptions = subscriptions

  local function screen_frame()
    local screen = manager.machine.screens[":screen"]
    return screen and screen:frame_number() or 0
  end

  local function publish(fields)
    for k, v in pairs(fields or {}) do status[k] = v end
    status.alive = active
    status.game = manager.machine.system.name
    status.mameVersion = emu.app_version()
    status.pluginVersion = exports.version
    status.frame = screen_frame()
    status.paused = manager.machine.paused
    status.captureKey = key_name or key_tokens
    status.inject = inject.status()
    local ok, err = pcall(exchange.write_status, exchange_dir, status)
    if not ok and not status_unsaved then log("cannot write status.json (will retry): %s", tostring(err)) end
    -- a reader that does not share deletion (or an antivirus) can block the replacement for a moment:
    -- never lose a status, a command result in particular
    status_unsaved = not ok
  end

  -- Records the outcome of a command (or of a hotkey/menu action when id is nil).
  local function finish(id, command, result, err, extra)
    local fields = { lastResult = result, lastError = err or "" }
    if id then
      fields.lastCommandId = id
      fields.lastCommand = command
    end
    for k, v in pairs(extra or {}) do fields[k] = v end
    publish(fields)
  end

  local function notify(text)
    pcall(function() manager.machine:popmessage(text) end)
  end

  local function run_capture()
    local req = pending_capture
    pending_capture = nil
    local ok, path, info = pcall(capture.write, exchange_dir .. "/captures", req.snapshot)
    if ok then
      log("capture (%s) -> %s (%d bytes, palette bank check %s)", req.source, path, info.bytes,
        tostring(info.paletteActiveBankMatches68k))
      if req.source ~= "command" then notify("Captured " .. path:match("[^/\\]+$")) end
      finish(req.id, "capture", "ok", nil, { lastCapture = path })
    else
      log("capture failed: %s", tostring(path))
      if req.source ~= "command" then notify("Capture failed: " .. tostring(path)) end
      finish(req.id, "capture", "error", tostring(path))
    end
  end

  local function queue_capture(id, snapshot, source)
    if pending_capture then
      if id then finish(id, "capture", "error", "a capture is already pending") end
      return
    end
    pending_capture = { id = id, snapshot = snapshot ~= false, source = source, age = 0 }
  end

  local function start_dump(id, regions, cache_dir)
    if dump then
      finish(id, "dumpRoms", "error", "a ROM dump is already running")
      return
    end
    local root = (type(cache_dir) == "string" and cache_dir ~= "") and cache_dir:gsub("[/\\]+$", "") or default_cache
    local wanted = {}
    if type(regions) == "table" then
      for _, r in ipairs(regions) do if type(r) == "string" then wanted[#wanted + 1] = r end end
    end
    dump = { id = id, co = romdump.job(root, wanted), started = emu.osd_ticks() }
    log("dumpRoms -> %s/%s", root, manager.machine.system.name)
    finish(id, "dumpRoms", "running", nil, { dump = { state = "running", bytesDone = 0, bytesTotal = 0 } })
  end

  -- One block per UI frame, so that MAME stays responsive and status.json
  -- reports the progress.
  local function step_dump()
    local ok, value = coroutine.resume(dump.co)
    local id = dump.id
    if not ok then
      log("dumpRoms failed: %s", tostring(value))
      dump = nil
      if not id then notify("ROM dump failed: " .. tostring(value)) end
      finish(id, "dumpRoms", "error", tostring(value), { dump = { state = "error" } })
    elseif coroutine.status(dump.co) == "dead" then
      local seconds = (emu.osd_ticks() - dump.started) / emu.osd_ticks_per_second()
      log("dumpRoms done: %d regions, %d bytes in %.2f s -> %s", value.regions, value.bytes, seconds, value.directory)
      dump = nil
      if not id then notify("ROM regions dumped to " .. value.directory) end
      finish(id, "dumpRoms", "ok", nil, { dump = { state = "done", bytesDone = value.bytes, bytesTotal = value.bytes,
        directory = value.directory } })
    else
      publish({ dump = { state = "running", region = value.region, bytesDone = value.bytesDone, bytesTotal = value.bytesTotal } })
    end
  end

  local function run_inject(id, args)
    local file = type(args.file) == "string" and args.file ~= "" and args.file or "inject.bin"
    if not (file:match("^%a:[/\\]") or file:match("^[/\\]")) then file = exchange_dir .. "/" .. file end
    local ok, info = pcall(inject.start, file, { freeze = args.freeze })
    if ok then
      log("inject %s (%s, %d VRAM range(s), %d palette range(s))", file, info.mode, info.vramRanges, info.paletteRanges)
      finish(id, "inject", "ok")
    else
      log("inject failed: %s", tostring(info))
      finish(id, "inject", "error", tostring(info))
    end
  end

  local function run_release(id, restore)
    local ok, err = pcall(inject.release, restore)
    if ok then
      if id then log("release (restore=%s)", tostring(restore)) else notify("Injection released") end
      finish(id, "release", "ok")
    else
      log("release failed: %s", tostring(err))
      finish(id, "release", "error", tostring(err))
    end
  end

  local function handle_command(cmd)
    local id = type(cmd.id) == "string" and cmd.id or tostring(cmd.id or "")
    local name = cmd.command
    local args = type(cmd.args) == "table" and cmd.args or {}
    log("command %s (%s)", tostring(name), id)
    if name == "capture" then
      queue_capture(id, args.snapshot, "command")
    elseif name == "dumpRoms" then
      start_dump(id, args.regions, args.cacheDir)
    elseif name == "pause" then
      emu.pause()
      finish(id, name, "ok")
    elseif name == "resume" then
      emu.unpause()
      finish(id, name, "ok")
    elseif name == "exit" then
      finish(id, name, "ok")
      manager.machine:exit()
    elseif name == "inject" then
      run_inject(id, args)
    elseif name == "release" then
      run_release(id, args.restore ~= false)
    else
      finish(id, tostring(name), "error", "unknown command '" .. tostring(name) .. "'")
    end
  end

  local function poll_commands()
    local cmd, err = exchange.take_command(exchange_dir)
    if cmd == nil then return end
    if cmd == false then
      log("%s", err)
      finish("", "", "error", err)
      return
    end
    handle_command(cmd)
  end

  subscriptions.reset = emu.add_machine_reset_notifier(function()
    -- may be called several times at start-up: keep it idempotent
    capture.reset_cache()
    inject.drop()
    active = capture.is_neogeo()
    if not active then return end
    capture.start_raster_counter() -- T30: writes made during the display (raster effects)
    key_seq = manager.machine.input:seq_from_tokens(key_tokens)
    key_name = manager.machine.input:seq_name(key_seq)
    log("active for %s; exchange=%s; ROM cache=%s; capture key=%s (%s)", manager.machine.system.name,
      exchange_dir, default_cache, key_name, key_tokens)
    publish()
  end)

  subscriptions.stop = emu.add_machine_stop_notifier(function()
    if not active then return end
    active = false
    inject.drop()
    capture.stop_raster_counter()
    publish()
  end)

  -- End of an emulated frame (start of vblank): the VRAM is the one used to
  -- draw the frame that just ended.
  subscriptions.frame = emu.add_machine_frame_notifier(function()
    if not active then return end
    capture.end_raster_frame()
    inject.on_frame()
    if pending_capture then run_capture() end
  end)

  -- A one-shot injection (inject without freeze) gives the display back to the game on resume.
  subscriptions.resume = emu.add_machine_resume_notifier(function()
    if active and inject.is_active() then
      inject.on_resume()
      if not inject.is_active() then publish() end
    end
  end)

  -- Called on every UI frame, also while the machine is paused.
  emu.register_frame_done(function()
    if not active then return end
    ui_frames = ui_frames + 1
    if pending_capture then
      pending_capture.age = pending_capture.age + 1
      if pending_capture.age > CAPTURE_FALLBACK then run_capture() end
    end
    if dump then step_dump() end
    if ui_frames % POLL_INTERVAL == 0 then
      -- also republished when the pause state changed (emu.step of an injection, user pause)
      if status_unsaved or status.paused ~= manager.machine.paused then publish() end
      poll_commands()
    end
    local down = key_seq and manager.machine.input:seq_pressed(key_seq)
    if down and not key_was_down then queue_capture(nil, true, "hotkey") end
    key_was_down = down
  end)

  -- Main menu > Plugin Options > NeoSprites Workshop.
  local function menu_populate()
    if not active then return { { "Not a NeoGeo system", "", "off" } } end
    local last = status.lastCapture and status.lastCapture:match("[^/\\]+$") or "none"
    return {
      { "Capture frame", key_name or key_tokens, "" },
      { "Dump ROM regions", dump and "running" or "", "" },
      { "Release injection", inject.status().state, inject.is_active() and "" or "off" },
      { "Exchange folder", exchange_dir, "off" },
      { "Last capture", last, "off" },
    }
  end
  local function menu_callback(index, event)
    if event ~= "select" or not active then return false end
    if index == 1 then
      queue_capture(nil, true, "menu")
      return true
    elseif index == 2 then
      start_dump(nil, nil, nil)
      return true
    elseif index == 3 and inject.is_active() then
      run_release(nil, true)
      return true
    end
    return false
  end
  emu.register_menu(menu_callback, menu_populate, "NeoSprites Workshop")

  log("plugin %s loaded from %s", exports.version, tostring(plugin_dir))
end

return exports
