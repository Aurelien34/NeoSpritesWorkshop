-- Reads the NeoGeo video state through MAME save items and writes .nscap
-- files (docs/plan/reference/capture-format.md). Throwaway spike code.
local nscap = {}

-- Wall clock in seconds (high resolution).
function nscap.now() return emu.osd_ticks() / emu.osd_ticks_per_second() end

local VRAM_WORDS = 0x8800
local PALETTE_WORDS = 0x2000

-- Minimal JSON encoder (strings, numbers, booleans, arrays, objects).
local function json(v)
  local t = type(v)
  if t == "table" then
    if #v > 0 or next(v) == nil and v.__array then
      local parts = {}
      for _, e in ipairs(v) do parts[#parts + 1] = json(e) end
      return "[" .. table.concat(parts, ",") .. "]"
    end
    local keys = {}
    for k, _ in pairs(v) do if k ~= "__array" then keys[#keys + 1] = k end end
    table.sort(keys)
    local parts = {}
    for _, k in ipairs(keys) do parts[#parts + 1] = json(tostring(k)) .. ":" .. json(v[k]) end
    return "{" .. table.concat(parts, ",") .. "}"
  elseif t == "string" then
    return '"' .. v:gsub('[%c"\\]', function(c)
      return string.format("\\u%04x", c:byte())
    end) .. '"'
  elseif t == "boolean" then
    return v and "true" or "false"
  elseif v == nil then
    return "null"
  elseif math.type(v) == "integer" then
    return string.format("%d", v)
  else
    -- MAME sets the C locale from the user settings: tostring/format may use
    -- a decimal comma (seen on a French Windows), invalid in JSON.
    return (string.format("%.17g", v):gsub(",", "."))
  end
end
nscap.json = json

-- Save item of a device by name. device.items misses the items of the root
-- driver when the system description contains a '/' (MAME 0.276 splits the
-- full item name "<device name()>/<tag>/<index>/<name>" at the first '/'), so
-- the caller can pass a fallback predicate on (size, count) that must match
-- exactly one item of the whole machine.
local item_cache = {}
function nscap.find_item(tag, name, size, count)
  local key = tag .. "|" .. name
  if item_cache[key] then return item_cache[key] end
  local dev = manager.machine.devices[tag]
  local index = dev and dev.items[name]
  local how = "device.items"
  if not index and size then
    local found = {}
    for i = 0, 100000 do
      local it = emu.item(i)
      if it.size == 0 then break end
      if it.size == size and it.count == count then found[#found + 1] = i end
    end
    if #found == 1 then index = found[1]; how = "scan(size,count)" end
  end
  if not index then return nil end
  local entry = { item = emu.item(index), index = index, how = how }
  item_cache[key] = entry
  return entry
end

-- Raw little-endian bytes of the whole VRAM (m_videoram, 0x8800 words).
function nscap.read_vram()
  local e = assert(nscap.find_item(":spritegen", "0/m_videoram"), "m_videoram not found")
  assert(e.item.count == VRAM_WORDS and e.item.size == 2, "unexpected m_videoram shape")
  return e.item:read_block(0, VRAM_WORDS * 2)
end

-- Palette RAM, both banks (driver m_paletteram, 0x2000 words). The active
-- bank is cross-checked against the 68000 view at $400000 (plain reads, no
-- side effect).
function nscap.read_palettes(bank)
  local e = assert(nscap.find_item(":", "0/m_paletteram", 2, PALETTE_WORDS), "m_paletteram not found")
  local data = e.item:read_block(0, PALETTE_WORDS * 2)
  local cpu = manager.machine.devices[":maincpu"].spaces["program"]
  local active = cpu:read_range(0x400000, 0x401FFF, 16, 2) -- width in bits, step in bytes
  local half = data:sub(bank * 0x2000 + 1, bank * 0x2000 + 0x2000)
  return data, (half == active), e.how
end

local function item_value(tag, name)
  local e = nscap.find_item(tag, name)
  return e and e.item:read(0)
end

-- LSPC and board registers that matter for rendering.
function nscap.read_registers()
  local q = item_value(":systemlatch", "0/m_q") or 0  -- HC259 outputs: bit 0 shadow, bit 7 palette bank
  local regs = {
    paletteBank = (q >> 7) & 1,
    screenShadow = q & 1,
    autoAnimSpeed = item_value(":spritegen", "0/m_auto_animation_speed"),
    autoAnimDisabled = item_value(":spritegen", "0/m_auto_animation_disabled"),
    autoAnimCounter = item_value(":spritegen", "0/m_auto_animation_counter"),
    autoAnimFrameCounter = item_value(":spritegen", "0/m_auto_animation_frame_counter"),
    fixedLayerSource = item_value(":spritegen", "0/m_fixed_layer_source"),
    vramModulo = item_value(":spritegen", "0/m_vram_modulo"),
    vramOffset = item_value(":spritegen", "0/m_vram_offset"),
  }
  local pb = nscap.find_item(":", "0/m_palette_bank")
  if pb then regs.driverPaletteBank = pb.item:read(0) end
  return regs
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

-- Writes <dir>/<name>.nscap atomically (.tmp then os.rename). Returns the
-- path and a table of diagnostics.
function nscap.capture(dir, with_snapshot)
  local machine = manager.machine
  local screen = machine.screens[":screen"]
  local t0 = nscap.now()
  local regs = nscap.read_registers()
  local vram = nscap.read_vram()
  local palr, bank_ok, pal_how = nscap.read_palettes(regs.paletteBank)
  local frame = screen:frame_number()
  local stamp = os.date("!%Y%m%d-%H%M%S")
  local base = string.format("%s_%s_%d", machine.system.name, stamp, frame)
  local meta = {
    game = machine.system.name,
    mameVersion = emu.app_version(),
    frame = frame,
    emulatedTime = machine.time:as_double(),
    timestampUtc = os.date("!%Y-%m-%dT%H:%M:%SZ"),
    screen = { width = screen.width, height = screen.height },
  }
  local chunks = { chunk("META", json(meta)), chunk("VRAM", vram), chunk("PALR", palr), chunk("REGS", json(regs)) }
  local snap_path
  if with_snapshot then
    snap_path = dir .. "/" .. base .. ".png"
    local err = screen:snapshot(snap_path)
    local png = read_file(snap_path)
    if png then chunks[#chunks + 1] = chunk("SNAP", png); os.remove(snap_path) end
  end
  local body = table.concat(chunks)
  local header = string.pack("<c8I2I2I4", "NSCAP\0\0\0", 1, 0, #chunks)
  local final = dir .. "/" .. base .. ".nscap"
  local tmp = final .. ".tmp"
  local f = assert(io.open(tmp, "wb"))
  f:write(header, body)
  f:close()
  local ok, rename_err = os.rename(tmp, final)
  return final, {
    ok = ok, renameError = rename_err, seconds = nscap.now() - t0, bytes = #header + #body,
    paletteActiveBankMatches68k = bank_ok, paletteItemLookup = pal_how,
  }
end

-- Memory regions useful to the renderer. Tags depend on the machine
-- (cartridge slot: ":cslot1:sprites", ":cslot1:fixed"; ":spritegen:zoomy";
-- ":fixedbios"), so they are looked up by their last tag component.
function nscap.find_regions()
  local found = {}
  for tag, region in pairs(manager.machine.memory.regions) do
    local leaf = tag:match("([^:]+)$")
    if leaf == "sprites" or leaf == "fixed" or leaf == "fixedbios" or leaf == "zoomy" then
      found[leaf] = { tag = tag, region = region }
    end
  end
  return found
end

-- Dumps one region with region:read (memcpy into a Lua string), in blocks.
function nscap.dump_region(region, path, block)
  block = block or 0x800000
  local t0 = nscap.now()
  local f = assert(io.open(path .. ".tmp", "wb"))
  local size = region.size
  for offset = 0, size - 1, block do
    f:write(region:read(offset, math.min(block, size - offset)))
  end
  f:close()
  os.remove(path)
  assert(os.rename(path .. ".tmp", path))
  return nscap.now() - t0, size
end

-- Same with read_u32 in a loop (for comparison, on the first `bytes` bytes).
function nscap.time_read_u32(region, bytes)
  local t0 = nscap.now()
  local t = {}
  local pack = string.pack
  for offset = 0, bytes - 4, 4 do
    t[#t + 1] = pack("<I4", region:read_u32(offset))
  end
  local s = table.concat(t)
  return nscap.now() - t0, #s
end

return nscap
