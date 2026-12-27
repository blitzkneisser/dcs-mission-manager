--HawgSave begin (Tankbuster Tuesday campaign save)
do
	local open, dir, max, date = io.open, lfs.writedir(), 65536, os.date
	local path, before = dir .. "persistence/Tankbuster_Tuesday/tankbuster_save.txt", dir .. "tankbuster_save.txt"	-- before: its place until 2026-12-27, only read
	-- saves: tankbuster_save.txt -> persistence/Tankbuster_Tuesday
	lfs.mkdir(dir .. "persistence"); lfs.mkdir(dir .. "persistence/Tankbuster_Tuesday")
	HawgSave = {
		save = function(text)
			if type(text) ~= "string" or #text > max then return nil, "invalid data" end
			local f, err = open(path, "w")
			if not f then return nil, err end
			f:write(text)
			f:close()
			return true
		end,
		load = function()
			local f = open(path, "r") or open(before, "r")
			if not f then return nil end
			local text = f:read(max)
			f:close()
			return text
		end,
		date = function() return date("%Y-%m-%d %H:%M") end,
	}
end
--HawgSave end
