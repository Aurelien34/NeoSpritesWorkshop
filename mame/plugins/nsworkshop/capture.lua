-- Reads the NeoGeo video state through MAME save items (no side effect on the
-- emulated machine) and writes .nscap files.
-- Contract: docs/plan/reference/capture-format.md §3 and §5 (MAME 0.276).
local json = require("nsworkshop.json")
local fs = require("nsworkshop.fs")

local capture = {}

local VRAM_WORDS = 0x8800
local PALETTE_WORDS = 0x2000
local FORMAT_VERSION = 1

-- Save item of a device by name. device.items misses the items of the root
-- driver when the system description contains a '/' (MAME 0.276 splits the
-- full item name "<device name()>/<tag>/<index>/<name>" at the first '/'), so
-- the caller can pass a (size, count) shape that must match exactly one item
-- of the whole machine.
local item_cache = {}

function capture.reset_cache()
  item_cache = {}
end

local function find_item(tag, name, size, count)
  local key = tag .. "|" .. name
  local cached = item_cache[key]
  if cached then return cached end
  local dev = manager.machine.devices[tag]
  local index = dev and dev.items[name]
  if not index and size then
    local found
    for i = 0, 1000000 do
      local it = emu.item(i)
      if it.size == 0 then break end
      if it.size == size and it.count == count then
        if found then found = nil; break end -- ambiguous
        found = i
      end
    end
    index = found
  end
  if not index then return nil end
  local item = emu.item(index)
  item_cache[key] = item
  return item
end

local function item_value(tag, name)
  local it = find_item(tag, name)
  return it and it:read(0)
end

-- True when the running machine has the NeoGeo sprite generator.
function capture.is_neogeo()
  return manager.machine.devices[":spritegen"] ~= nil
end

-- Raw little-endian bytes of the whole VRAM (m_videoram, 0x8800 words).
function capture.read_vram()
  local it = assert(find_item(":spritegen", "0/m_videoram"), "m_videoram save item not found")
  assert(it.size == 2 and it.count == VRAM_WORDS, "unexpected m_videoram shape")
  return it:read_block(0, VRAM_WORDS * 2)
end

-- Palette RAM, both banks (driver m_paletteram, 2 x 0x1000 words), and
-- whether the active bank matches the 68000 view at $400000 (plain reads).
function capture.read_palettes(bank)
  local it = assert(find_item(":", "0/m_paletteram", 2, PALETTE_WORDS), "m_paletteram save item not found")
  local data = it:read_block(0, PALETTE_WORDS * 2)
  local cpu = manager.machine.devices[":maincpu"].spaces["program"]
  local active = cpu:read_range(0x400000, 0x401FFF, 16, 2) -- width in bits, step in bytes
  return data, data:sub(bank * 0x2000 + 1, bank * 0x2000 + 0x2000) == active
end

-- LSPC and board registers (REGS chunk).
function capture.read_registers()
  local q = item_value(":systemlatch", "0/m_q") or 0 -- HC259 outputs: Q0 shadow, Q7 palette bank
  return {
    paletteBank = (q >> 7) & 1,
    screenShadow = q & 1,
    autoAnimSpeed = item_value(":spritegen", "0/m_auto_animation_speed") or 0,
    autoAnimDisabled = item_value(":spritegen", "0/m_auto_animation_disabled") or 0,
    autoAnimCounter = item_value(":spritegen", "0/m_auto_animation_counter") or 0,
    autoAnimFrameCounter = item_value(":spritegen", "0/m_auto_animation_frame_counter") or 0,
    fixedLayerSource = item_value(":spritegen", "0/m_fixed_layer_source") or 0,
    vramModulo = item_value(":spritegen", "0/m_vram_modulo") or 1,
    vramOffset = item_value(":spritegen", "0/m_vram_offset") or 0,
  }
end

local function chunk(id, payload)
  return string.pack("<c4I4", id, #payload) .. payload
end

local function read_file(path)
  local f = io.open(path, "rb")
  if not f then return nil end
  local data = f:read("a")
  f:close()
  return data
end

-- Captures the current frame into <dir>/<game>_<YYYYMMDD-HHMMSS>_<frame>.nscap
-- (written as .tmp then renamed). Call it from the machine frame notifier:
-- the VRAM is then the one used to draw the frame that just ended.
-- Returns the path and a diagnostics table.
function capture.write(dir, with_snapshot)
  local machine = manager.machine
  local screen = machine.screens[":screen"]
  local regs = capture.read_registers()
  local vram = capture.read_vram()
  local palr, bank_ok = capture.read_palettes(regs.paletteBank)
  local frame = screen:frame_number()
  local now = os.time()
  local base = string.format("%s_%s_%d", machine.system.name, os.date("!%Y%m%d-%H%M%S", now), frame)
  local meta = {
    game = machine.system.name,
    mameVersion = emu.app_version(),
    frame = frame,
    emulatedTime = machine.time:as_double(),
    timestampUtc = os.date("!%Y-%m-%dT%H:%M:%SZ", now),
    screen = { width = screen.width, height = screen.height },
  }
  local chunks = { chunk("META", json.encode(meta)), chunk("VRAM", vram), chunk("PALR", palr), chunk("REGS", json.encode(regs)) }

  fs.mkdirs(dir)
  local final = dir .. "/" .. base .. ".nscap"
  local n = 1
  while fs.exists(final) do -- several captures in the same frame
    n = n + 1
    final = string.format("%s/%s-%d.nscap", dir, base, n)
  end

  if with_snapshot then
    -- screen:snapshot renders the last completed frame (consistent with the
    -- VRAM read here); screen:pixels() would return the previous one.
    local png_path = final .. ".png.tmp"
    screen:snapshot(png_path)
    local png = read_file(png_path)
    os.remove(png_path)
    if png and #png > 0 then chunks[#chunks + 1] = chunk("SNAP", png) end
  end

  local data = string.pack("<c8I2I2I4", "NSCAP\0\0\0", FORMAT_VERSION, 0, #chunks) .. table.concat(chunks)
  fs.write_atomic(final, data)
  return final, { bytes = #data, chunks = #chunks, paletteActiveBankMatches68k = bank_ok }
end

return capture
