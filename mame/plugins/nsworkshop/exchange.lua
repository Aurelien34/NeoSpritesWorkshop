-- Exchange folder shared with the application (capture-format.md §2):
-- command.json (written by the app, deleted once read) and status.json
-- (written by the plugin, atomically).
local json = require("nsworkshop.json")
local fs = require("nsworkshop.fs")

local exchange = {}

-- Reads and deletes <dir>/command.json. Returns the decoded command table,
-- nil when there is no command, or false plus an error message when the file
-- is not valid JSON.
function exchange.take_command(dir)
  local path = dir .. "/command.json"
  local f = io.open(path, "rb")
  if not f then return nil end
  local text = f:read("a")
  f:close()
  os.remove(path)
  local cmd, err = json.decode(text)
  if type(cmd) ~= "table" then return false, "invalid command.json: " .. tostring(err or "not an object") end
  return cmd
end

function exchange.write_status(dir, status)
  fs.mkdirs(dir)
  fs.write_atomic(dir .. "/status.json", json.encode(status))
end

return exchange
