-- Minimal JSON encoder/decoder for the nsworkshop plugin.
-- MAME applies the user's C locale: tostring/format may print a decimal comma
-- (seen on a French Windows), so numbers are formatted explicitly.
local json = {}

local function encode(v)
  local t = type(v)
  if t == "table" then
    if v.__array or #v > 0 then
      local parts = {}
      for _, e in ipairs(v) do parts[#parts + 1] = encode(e) end
      return "[" .. table.concat(parts, ",") .. "]"
    end
    local keys = {}
    for k in pairs(v) do
      if k ~= "__array" then keys[#keys + 1] = tostring(k) end
    end
    table.sort(keys)
    local parts = {}
    for _, k in ipairs(keys) do parts[#parts + 1] = encode(k) .. ":" .. encode(v[k]) end
    return "{" .. table.concat(parts, ",") .. "}"
  elseif t == "string" then
    return '"' .. v:gsub('[%c"\\]', function(c)
      if c == '"' then return '\\"' elseif c == "\\" then return "\\\\" end
      return string.format("\\u%04x", c:byte())
    end) .. '"'
  elseif t == "boolean" then
    return v and "true" or "false"
  elseif t == "number" then
    if math.type(v) == "integer" then return string.format("%d", v) end
    if v ~= v or v == math.huge or v == -math.huge then return "null" end
    return (string.format("%.17g", v):gsub(",", "."))
  end
  return "null"
end
json.encode = encode

-- Decoder: returns value or nil, error message.
local function skip(s, i)
  return s:find("[^ \t\r\n]", i) or #s + 1
end

local decode_value

local escapes = { ['"'] = '"', ["\\"] = "\\", ["/"] = "/", b = "\b", f = "\f", n = "\n", r = "\r", t = "\t" }

local function decode_string(s, i)
  local out, j = {}, i + 1
  while true do
    local c = s:sub(j, j)
    if c == "" then error("unterminated string") end
    if c == '"' then return table.concat(out), j + 1 end
    if c == "\\" then
      local e = s:sub(j + 1, j + 1)
      if e == "u" then
        local cp = tonumber(s:sub(j + 2, j + 5), 16) or error("bad \\u escape")
        out[#out + 1] = utf8.char(cp)
        j = j + 6
      else
        out[#out + 1] = escapes[e] or error("bad escape")
        j = j + 2
      end
    else
      out[#out + 1] = c
      j = j + 1
    end
  end
end

function decode_value(s, i)
  i = skip(s, i)
  local c = s:sub(i, i)
  if c == "{" then
    local obj = {}
    i = skip(s, i + 1)
    if s:sub(i, i) == "}" then return obj, i + 1 end
    while true do
      if s:sub(i, i) ~= '"' then error("object key expected") end
      local key
      key, i = decode_string(s, i)
      i = skip(s, i)
      if s:sub(i, i) ~= ":" then error("':' expected") end
      obj[key], i = decode_value(s, i + 1)
      i = skip(s, i)
      local d = s:sub(i, i)
      if d == "}" then return obj, i + 1 end
      if d ~= "," then error("',' or '}' expected") end
      i = skip(s, i + 1)
    end
  elseif c == "[" then
    local arr = { __array = true }
    i = skip(s, i + 1)
    if s:sub(i, i) == "]" then return arr, i + 1 end
    while true do
      arr[#arr + 1], i = decode_value(s, i)
      i = skip(s, i)
      local d = s:sub(i, i)
      if d == "]" then return arr, i + 1 end
      if d ~= "," then error("',' or ']' expected") end
      i = i + 1
    end
  elseif c == '"' then
    return decode_string(s, i)
  elseif s:sub(i, i + 3) == "true" then
    return true, i + 4
  elseif s:sub(i, i + 4) == "false" then
    return false, i + 5
  elseif s:sub(i, i + 3) == "null" then
    return nil, i + 4
  end
  local num = s:match("^-?%d+%.?%d*[eE]?[-+]?%d*", i)
  if not num or num == "" then error("unexpected character at " .. i) end
  -- tonumber honours the locale too: integers are safe, fractions use math
  local int = math.tointeger(tonumber(num:match("^-?%d+$") or ""))
  if int then return int, i + #num end
  local mant, exp = num:match("^(-?[%d.]+)[eE]?([-+]?%d*)$")
  local whole, frac = mant:match("^(-?%d+)%.?(%d*)$")
  local value = tonumber(whole) + (frac ~= "" and tonumber(frac) / 10 ^ #frac or 0) * (whole:sub(1, 1) == "-" and -1 or 1)
  if exp and exp ~= "" then value = value * 10 ^ tonumber(exp) end
  return value, i + #num
end

function json.decode(s)
  local ok, value, i = pcall(decode_value, s, 1)
  if not ok then return nil, tostring(value) end
  if skip(s, i) <= #s then return nil, "trailing characters" end
  return value
end

return json
