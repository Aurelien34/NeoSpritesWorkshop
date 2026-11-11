-- File helpers: recursive mkdir and atomic writes (.tmp then rename).
local fs = {}

function fs.exists(path)
  local f = io.open(path, "rb")
  if f then f:close() return true end
  return false
end

-- Creates a folder and its parents (accepts '/' and '\' separators).
function fs.mkdirs(path)
  local norm = path:gsub("\\", "/"):gsub("/+$", "")
  if norm == "" or lfs.attributes(norm, "mode") == "directory" then return end
  local prefix = norm:match("^%a:/") or norm:match("^//[^/]+/[^/]+/") or (norm:sub(1, 1) == "/" and "/") or ""
  local current = prefix
  for part in norm:sub(#prefix + 1):gmatch("[^/]+") do
    current = (current == "" or current:sub(-1) == "/") and current .. part or current .. "/" .. part
    if lfs.attributes(current, "mode") ~= "directory" then
      local ok, err = lfs.mkdir(current)
      if not ok and lfs.attributes(current, "mode") ~= "directory" then
        error("cannot create folder " .. current .. ": " .. tostring(err))
      end
    end
  end
end

-- Writes <path>.tmp then renames it to <path>. os.rename does not replace an
-- existing file on Windows, so the destination is removed first: readers must
-- tolerate a short absence of the file.
function fs.write_atomic(path, data)
  local tmp = path .. ".tmp"
  local f, err = io.open(tmp, "wb")
  if not f then error("cannot write " .. tmp .. ": " .. tostring(err)) end
  local ok, werr = f:write(data)
  f:close()
  if not ok then os.remove(tmp); error("cannot write " .. tmp .. ": " .. tostring(werr)) end
  if not os.rename(tmp, path) then
    os.remove(path)
    local renamed, rerr = os.rename(tmp, path)
    if not renamed then os.remove(tmp); error("cannot rename " .. tmp .. ": " .. tostring(rerr)) end
  end
end

return fs
