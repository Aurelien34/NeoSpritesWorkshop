-- Checks os.rename onto an existing file (Windows: fails, "File exists"), and
-- that string.pack, lfs and os.getenv are available to MAME Lua.
-- Run: NEOSPRITES_EXCHANGE_DIR=<dir> ./run.sh pbobblen 2 -video none -sound none -noplugin neosprites -autoboot_script ../checks/rename_semantics.lua
local d = os.getenv("NEOSPRITES_EXCHANGE_DIR") or "."
local function w(p, s) local f = assert(io.open(p, "wb")); f:write(s); f:close() end
w(d .. "/a.tmp", "new"); w(d .. "/a.json", "old")
print("[rename] onto existing:", os.rename(d .. "/a.tmp", d .. "/a.json"))
local f = io.open(d .. "/a.json", "rb"); print("[rename] content now:", f:read("a")); f:close()
os.remove(d .. "/a.tmp"); os.remove(d .. "/a.json")
print("[rename] _VERSION", _VERSION, "string.pack", type(string.pack), "lfs", type(lfs), "os.getenv(PATH) set", os.getenv("PATH") ~= nil)
manager.machine:exit()
