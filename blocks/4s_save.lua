--4S_save begin (Small Scale Skirmish Series: Black Sea Shanty, Mind the Gap)
do
	local open, dir, max, date = io.open, lfs.writedir(), 262144, os.date
	-- persistence\4S\ holds the campaigns, persistence\4S\survey\ the files of the survey missions
	-- saves: 4S_*.txt -> persistence/4S; not 4S_survey_*; backups 4S_save_backups
	local home, mkdir = dir .. "persistence/4S/", lfs.mkdir
	mkdir(dir .. "persistence"); mkdir(dir .. "persistence/4S")
	local function path(slot)
		slot = tostring(slot or "")
		if not slot:match("^[%w_]+$") or #slot > 64 then return nil end
		-- the missions name their file: 4S_<mission>_<variant>.txt; second value: its place until 2026-12-27, only read
		if slot:sub(1, 10) == "4S_survey_" then return home .. "survey/" .. slot .. ".txt" end
		if slot:sub(1, 3) == "4S_" then return home .. slot .. ".txt", dir .. slot .. ".txt" end
		return dir .. "black_sea_shanty_" .. slot .. ".txt"	-- saves from before 2026-12-22
	end
	S4Save = {
		save = function(text, slot)
			local p = path(slot)
			if not p or type(text) ~= "string" or #text > max then return nil, "invalid data" end
			if slot:sub(1, 10) == "4S_survey_" then mkdir(home .. "survey") end
			local f, err = open(p, "w")
			if not f then return nil, err end
			f:write(text)
			f:close()
			return true
		end,
		load = function(slot)
			local p, before = path(slot)
			if not p then return nil end
			local f = open(p, "r") or (before and open(before, "r"))
			if not f then return nil end
			local text = f:read(max)
			f:close()
			return text
		end,
		date = function() return date("%Y-%m-%d %H:%M") end,
	}
end
--4S_save end
