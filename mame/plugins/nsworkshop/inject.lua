-- Injection of a scene (VRAM, palettes, LSPC registers) into the running
-- NeoGeo machine, for a preview on the real MAME rendering (task T15).
-- File format: docs/plan/reference/capture-format.md §7 (inject.bin).
--
-- Writes (capture-format.md §5, verified by T02 on MAME 0.276):
--   * VRAM through the m_videoram save item (taken into account by the next rendered frame);
--   * palettes through the 68000 bus at $400000 (the only way to update MAME's pens), for both
--     banks: the bank is selected with the system latch ($3A000F = bank 0, $3A001F = bank 1,
--     HC259 Q7 written by write_a3) and the game's bank is restored afterwards;
--   * auto-animation and fix source registers through the :spritegen save items.
-- The game rewrites VRAM and palettes on every vblank: while an injection is active, write taps
-- replace the data the game writes to REG_VRAMRW and to the palette RAM with the current value
-- (no effect), and the auto-animation bits of REG_LSPCMODE with the injected ones.
-- The blocked writes are recorded ("game view"): release(true) writes the state saved before the
-- first injection plus these writes, i.e. what the game believes is on screen. Many games only
-- write what changes, so restoring the old snapshot alone would leave a stale screen.
local json = require("nsworkshop.json")

local inject = {}

local MAGIC = "NSINJCT\0"
local FORMAT_VERSION = 1
local VRAM_WORDS = 0x8800
local PALETTE_WORDS = 0x2000
local BANK_WORDS = 0x1000
local BANK_SELECT = { [0] = 0x3A000F, [1] = 0x3A001F }

-- ---------------------------------------------------------------- save items

local items = {}

function inject.reset_cache()
  items = {}
end

-- Same lookup as capture.lua: device.items misses the root driver items when
-- the system description contains a '/', hence the (size, count) fallback.
local function find_item(tag, name, size, count)
  local key = tag .. "|" .. name
  if items[key] then return items[key] end
  local dev = manager.machine.devices[tag]
  local index = dev and dev.items[name]
  if not index and size then
    local found
    for i = 0, 1000000 do
      local it = emu.item(i)
      if it.size == 0 then break end
      if it.size == size and it.count == count then
        if found then found = nil; break end
        found = i
      end
    end
    index = found
  end
  if not index then return nil end
  items[key] = emu.item(index)
  return items[key]
end

local function machine_items()
  local t = {
    vram = find_item(":spritegen", "0/m_videoram"),
    vram_offset = find_item(":spritegen", "0/m_vram_offset"),
    palette = find_item(":", "0/m_paletteram", 2, PALETTE_WORDS),
    latch = find_item(":systemlatch", "0/m_q"),
    anim_speed = find_item(":spritegen", "0/m_auto_animation_speed"),
    anim_disabled = find_item(":spritegen", "0/m_auto_animation_disabled"),
    fix_source = find_item(":spritegen", "0/m_fixed_layer_source"),
  }
  assert(t.vram and t.vram.count == VRAM_WORDS, "m_videoram save item not found")
  assert(t.vram_offset, "m_vram_offset save item not found")
  assert(t.palette, "m_paletteram save item not found")
  assert(t.latch, "system latch save item not found")
  return t
end

local function program()
  return manager.machine.devices[":maincpu"].spaces["program"]
end

-- ---------------------------------------------------------------- file

-- Reads a list of ranges: { start = word index, data = little-endian bytes }.
local function parse_ranges(payload, limit, what)
  local ranges = {}
  local pos = 1
  while pos <= #payload do
    assert(pos + 3 <= #payload, what .. ": truncated range header")
    local start, count = string.unpack("<I2I2", payload, pos)
    pos = pos + 4
    assert(count > 0 and start + count <= limit, string.format("%s: range %d+%d out of bounds", what, start, count))
    assert(pos + count * 2 - 1 <= #payload, what .. ": truncated range data")
    ranges[#ranges + 1] = { start = start, data = payload:sub(pos, pos + count * 2 - 1) }
    pos = pos + count * 2
  end
  return ranges
end

-- Parses inject.bin. Returns { vram = ranges, palettes = ranges, regs = table }.
function inject.parse(data)
  assert(#data >= 16, "inject file too short")
  local magic, version, _, count = string.unpack("<c8I2I2I4", data, 1)
  assert(magic == MAGIC, "not an inject file (bad magic)")
  assert(version == FORMAT_VERSION, "unsupported inject file version " .. version)
  local result = { vram = {}, palettes = {}, regs = {} }
  local pos = 17
  for _ = 1, count do
    assert(pos + 7 <= #data, "truncated chunk header")
    local id, len = string.unpack("<c4I4", data, pos)
    pos = pos + 8
    assert(pos + len - 1 <= #data, "truncated chunk " .. id)
    local payload = data:sub(pos, pos + len - 1)
    pos = pos + len
    if id == "VRAM" then
      assert(len == VRAM_WORDS * 2, "VRAM chunk must hold 0x8800 words")
      result.vram = { { start = 0, data = payload } }
    elseif id == "VRMP" then
      result.vram = parse_ranges(payload, VRAM_WORDS, "VRMP")
    elseif id == "PALR" then
      assert(len == PALETTE_WORDS * 2, "PALR chunk must hold 2 x 4096 words")
      result.palettes = { { start = 0, data = payload } }
    elseif id == "PALP" then
      result.palettes = parse_ranges(payload, PALETTE_WORDS, "PALP")
    elseif id == "REGS" then
      local regs, err = json.decode(payload)
      assert(type(regs) == "table", "invalid REGS chunk: " .. tostring(err))
      result.regs = regs
    end -- unknown chunks are ignored
  end
  return result
end

local function read_file(path)
  local f, err = io.open(path, "rb")
  if not f then error("cannot read " .. path .. ": " .. tostring(err)) end
  local data = f:read("a")
  f:close()
  return data
end

-- ---------------------------------------------------------------- writes

local state -- active injection, or nil

local function active_bank(it)
  return (it.latch:read(0) >> 7) & 1
end

local function select_bank(it, cpu, bank)
  cpu:write_u8(BANK_SELECT[bank], 0)
  if active_bank(it) ~= bank then error("cannot select palette bank " .. bank) end
end

local function write_vram(it, ranges)
  local vram = it.vram
  for _, r in ipairs(ranges) do
    local data, start = r.data, r.start
    for i = 0, #data // 2 - 1 do
      vram:write(start + i, string.unpack("<I2", data, i * 2 + 1))
    end
  end
end

-- Palette ranges index both banks (0x0000-0x0FFF bank 0, 0x1000-0x1FFF bank 1).
local function write_palettes(it, ranges)
  if #ranges == 0 then return end
  local cpu = program()
  local game_bank = active_bank(it)
  if state then state.own_write = true end
  local ok, err = pcall(function()
    for bank = 0, 1 do
      local lo, hi = bank * BANK_WORDS, bank * BANK_WORDS + BANK_WORDS - 1
      local selected = false
      for _, r in ipairs(ranges) do
        local first = math.max(r.start, lo)
        local last = math.min(r.start + #r.data // 2 - 1, hi)
        if first <= last then
          if not selected then select_bank(it, cpu, bank); selected = true end
          for i = first, last do
            local word = string.unpack("<I2", r.data, (i - r.start) * 2 + 1)
            cpu:write_u16(0x400000 + (i - lo) * 2, word)
          end
        end
      end
    end
  end)
  if active_bank(it) ~= game_bank then select_bank(it, cpu, game_bank) end
  if state then state.own_write = false end
  if not ok then error(err, 0) end
end

local function apply_registers(it, regs)
  if regs.autoAnimSpeed ~= nil and it.anim_speed then it.anim_speed:write(0, regs.autoAnimSpeed & 0xFF) end
  if regs.autoAnimDisabled ~= nil and it.anim_disabled then
    it.anim_disabled:write(0, (regs.autoAnimDisabled == true or regs.autoAnimDisabled == 1) and 1 or 0)
  end
  if regs.fixedLayerSource ~= nil and it.fix_source then it.fix_source:write(0, regs.fixedLayerSource & 0xFF) end
end

-- ---------------------------------------------------------------- taps

-- Word of a saved block (little-endian string) at a word index.
local function saved_word(block, index)
  return (string.unpack("<I2", block, index * 2 + 1))
end

local function install_taps(st)
  local it, cpu = st.items, program()
  local game = st.game
  -- $3C0000-$3DFFFF: LSPC registers (mirror every 16 bytes)
  st.video_tap = cpu:install_write_tap(0x3C0000, 0x3DFFFF, "nsw_inject_video", function(offset, data, mask)
    local reg = offset & 0xE
    if reg == 2 then
      -- REG_VRAMRW: the LSPC writes at m_vram_offset (< 0x8800): keep the current word,
      -- record the game's word
      st.blocked = st.blocked + 1
      local addr = it.vram_offset:read(0)
      local old = game.vram[addr] or saved_word(st.saved.vram, addr)
      game.vram[addr] = (old & ~mask & 0xFFFF) | (data & mask)
      return it.vram:read(addr)
    elseif reg == 6 then
      -- REG_LSPCMODE: auto-animation speed (bits 15-8) and disable (bit 3); timer bits kept
      if mask & 0xFF00 == 0xFF00 then game.regs.autoAnimSpeed = (data >> 8) & 0xFF end
      if mask & 0x0008 ~= 0 then game.regs.autoAnimDisabled = (data & 0x0008) ~= 0 end
      local regs = st.regs
      if regs.autoAnimSpeed ~= nil then data = (data & 0x00FF) | ((regs.autoAnimSpeed & 0xFF) << 8) end
      if regs.autoAnimDisabled ~= nil then
        local off = regs.autoAnimDisabled == true or regs.autoAnimDisabled == 1
        data = (data & ~0x0008) | (off and 0x0008 or 0)
      end
      return data
    end
  end)
  -- $400000-$7FFFFF: palette RAM of the active bank (mirrored every 8 KiB)
  st.palette_tap = cpu:install_write_tap(0x400000, 0x7FFFFF, "nsw_inject_palette", function(offset, data, mask)
    if st.own_write then return end
    st.blocked = st.blocked + 1
    local index = active_bank(it) * BANK_WORDS + ((offset & 0x1FFF) >> 1)
    local old = game.palettes[index] or saved_word(st.saved.palettes, index)
    game.palettes[index] = (old & ~mask & 0xFFFF) | (data & mask)
    return it.palette:read(index)
  end)
end

local function remove_taps(st)
  if st.video_tap then st.video_tap:remove(); st.video_tap = nil end
  if st.palette_tap then st.palette_tap:remove(); st.palette_tap = nil end
end

-- ---------------------------------------------------------------- API

-- Injects <path>. opts.freeze (default true): keep the injection until release();
-- false: pause the machine, show the injection and give the display back to the game
-- when the machine is resumed. A paused machine is advanced by one frame (emu.step) so
-- that the display shows the injection. Returns a summary table.
function inject.start(path, opts)
  local content = inject.parse(read_file(path))
  local freeze = opts.freeze ~= false
  local it = machine_items()
  local first = state == nil
  if first then
    state = {
      items = it,
      blocked = 0,
      own_write = false,
      -- restored by release(true)
      saved = {
        vram = it.vram:read_block(0, VRAM_WORDS * 2),
        palettes = it.palette:read_block(0, PALETTE_WORDS * 2),
        regs = {
          autoAnimSpeed = it.anim_speed and it.anim_speed:read(0),
          autoAnimDisabled = it.anim_disabled and it.anim_disabled:read(0),
          fixedLayerSource = it.fix_source and it.fix_source:read(0),
        },
      },
      -- writes of the game blocked by the taps (word index -> value), replayed by release(true)
      game = { vram = {}, palettes = {}, regs = {} },
    }
    install_taps(state)
  end
  local st = state
  st.regs = content.regs
  st.mode = freeze and "frozen" or "once"
  st.file = path:match("[^/\\]+$")
  local ok, err = pcall(function()
    write_vram(it, content.vram)
    write_palettes(it, content.palettes)
    apply_registers(it, content.regs)
  end)
  if not ok then
    if first then inject.release(true) end
    error(err, 0)
  end
  if not freeze and not manager.machine.paused then emu.pause() end
  if manager.machine.paused then
    -- emu.step resumes the machine (resume notifier) for one frame, then pauses it again
    st.stepping = true
    emu.step()
    st.stepping = false
  end
  return { mode = st.mode, vramRanges = #content.vram, paletteRanges = #content.palettes }
end

-- Ends the injection: removes the taps and, when restore is true, gives the display back to
-- the game: the video state saved before the first injection plus the writes the game made
-- meanwhile (blocked by the taps). Returns false when nothing was injected.
function inject.release(restore)
  local st = state
  if not st then return false end
  remove_taps(st)
  state = nil
  if restore then
    local ok, err = pcall(function()
      local it, game = st.items, st.game
      write_vram(it, { { start = 0, data = st.saved.vram } })
      for addr, word in pairs(game.vram) do it.vram:write(addr, word) end
      local palettes = { { start = 0, data = st.saved.palettes } }
      local indices = {}
      for index in pairs(game.palettes) do indices[#indices + 1] = index end
      table.sort(indices)
      for _, index in ipairs(indices) do
        palettes[#palettes + 1] = { start = index, data = string.pack("<I2", game.palettes[index]) }
      end
      write_palettes(it, palettes)
      local regs = {}
      for k, v in pairs(st.saved.regs) do regs[k] = v end
      for k, v in pairs(game.regs) do regs[k] = v end
      apply_registers(it, regs)
    end)
    if not ok then error(err, 0) end
    if manager.machine.paused then emu.step() end
  end
  return true
end

-- To call from the machine frame notifier: re-applies the injected registers that the
-- game may change by other means than REG_LSPCMODE.
function inject.on_frame()
  if state then pcall(apply_registers, state.items, state.regs) end
end

-- To call from the machine resume notifier: a one-shot injection ends when the user resumes,
-- and the display goes back to the game.
function inject.on_resume()
  if state and state.mode == "once" and not state.stepping then inject.release(true) end
end

-- To call when the machine stops or resets: the injection is dropped without restoring.
function inject.drop()
  if state then
    pcall(remove_taps, state)
    state = nil
  end
  items = {}
end

-- Status published in status.json ("inject").
function inject.status()
  if not state then return { state = "none" } end
  return { state = state.mode, file = state.file or "", blockedWrites = state.blocked }
end

function inject.is_active()
  return state ~= nil
end

return inject
