-- Loaded only by the temporary -config used for a thumbnail session.
local base = getCommandLineValue('-capture-dir')
local queue = {}
for line in io.lines(base .. 'queue.txt') do table.insert(queue, line) end
local log = assert(io.open(base .. 'progress.txt', 'w'))
local function note(s) log:write(s .. '\n') log:flush() end
local play = game
local tick = tonumber(getCommandLineValue('-shot-tick') or '364') or 364
function game()
    local count, taken = 0, false
    hook.add('loop', 'stage_capture', function()
        count = count + 1
        if count == 1 then togglePlayer(1) togglePlayer(2) end
        if count == tick then screenshot() taken = true end
        if count == tick+32 then endMatch() end
        if count > 1100 then note('timeout') os.exit(4) end
    end)
    for i, stage in ipairs(queue) do
        count, taken = 0, false
        note('start ' .. i)
        if i > 1 then
            local added = addStage(stage)
            assert(added and added ~= 0, stage)
            clearSelected()
            setMatchNo(1)
            selectStage(i)
            setTeamMode(1,0,1) setTeamMode(2,0,1)
            selectChar(1,0,1) selectChar(2,0,2)
            loadStart('pausemenu=false')
            while loading() do end
        end
        local loaded = getStageInfo(i).def:gsub('\\','/'):lower()
        assert(loaded == stage:lower(), 'Incorrect stage: ' .. loaded)
        play()
        if not taken then note('cancel') os.exit(3) end
        note('done ' .. i)
    end
    note('ok')
    os.exit(0)
end
local ok, err = pcall(dofile, 'external/script/main.lua')
if not ok then note('error ' .. tostring(err)) os.exit(2) end
