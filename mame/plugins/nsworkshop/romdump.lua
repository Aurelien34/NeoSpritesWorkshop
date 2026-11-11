-- Dumps the MAME memory regions into the ROM cache read by the application
-- (RegionCacheRomSource, capture-format.md §4):
--   <cache root>/<game>/manifest.json + <region>.bin
-- The manifest is removed first and written last, so a partial dump is never
-- seen as a valid cache entry.
local json = require("nsworkshop.json")
local fs = require("nsworkshop.fs")

local romdump = {}

romdump.DEFAULT_REGIONS = { "sprites", "fixed", "fixedbios", "zoomy" }
romdump.REQUIRED = { sprites = true, fixedbios = true }
local BLOCK = 0x800000 -- region:read block size (8 MiB)

-- Regions of the running machine by last tag component
-- (":cslot1:sprites" -> "sprites").
function romdump.find_regions()
  local found = {}
  for tag, region in pairs(manager.machine.memory.regions) do
    local leaf = tag:match("([^:]+)$")
    if leaf and (not found[leaf] or #tag < #found[leaf].tag) then
      found[leaf] = { tag = tag, region = region }
    end
  end
  return found
end

-- Returns a coroutine that performs the dump, yielding a progress table
-- { region, bytesDone, bytesTotal } after each block, and returning a result
-- table { directory, bytes, regions }. Errors are raised (coroutine.resume
-- reports them).
function romdump.job(cache_root, wanted)
  return coroutine.create(function()
    wanted = (wanted and #wanted > 0) and wanted or romdump.DEFAULT_REGIONS
    local game = manager.machine.system.name:lower()
    local dir = cache_root .. "/" .. game
    local available = romdump.find_regions()
    local list, total = {}, 0
    for _, leaf in ipairs(wanted) do
      local r = available[leaf]
      if r then
        list[#list + 1] = { leaf = leaf, tag = r.tag, region = r.region, size = r.region.size }
        total = total + r.region.size
      elseif romdump.REQUIRED[leaf] then
        error("region '" .. leaf .. "' not found in " .. game)
      end
    end
    for leaf in pairs(romdump.REQUIRED) do
      local listed = false
      for _, l in ipairs(wanted) do listed = listed or l == leaf end
      if not listed then error("region '" .. leaf .. "' is required by the application cache") end
    end

    fs.mkdirs(dir)
    local manifest_path = dir .. "/manifest.json"
    os.remove(manifest_path)
    local manifest = { game = game, mameVersion = emu.app_version(), regions = {} }
    local done = 0
    for _, r in ipairs(list) do
      local file = r.leaf .. ".bin"
      local path = dir .. "/" .. file
      local tmp = path .. ".tmp"
      local f = assert(io.open(tmp, "wb"))
      for offset = 0, r.size - 1, BLOCK do
        local len = math.min(BLOCK, r.size - offset)
        local ok, err = f:write(r.region:read(offset, len))
        if not ok then f:close(); os.remove(tmp); error("cannot write " .. tmp .. ": " .. tostring(err)) end
        done = done + len
        coroutine.yield({ region = r.leaf, bytesDone = done, bytesTotal = total })
      end
      f:close()
      os.remove(path)
      assert(os.rename(tmp, path))
      manifest.regions[r.leaf] = { tag = r.tag, size = r.size, file = file }
    end
    fs.write_atomic(manifest_path, json.encode(manifest))
    return { directory = dir, bytes = total, regions = #list }
  end)
end

return romdump
