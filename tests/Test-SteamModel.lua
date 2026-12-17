local base = 'LimitsMeter/@Resources/'
local M = dofile(base..'SteamModel.lua')
local function eq(expected, actual)
    assert(expected==actual,'expected '..tostring(expected)..', got '..tostring(actual))
end
local function rows(w,s,sw,sreset)
    return {codex={weekly=w,short=s,weeklyReset=sw,shortReset=sreset},claude={}}
end
local m=M.new()
local t=1000
local function accept(data)
    t=t+60
    return M.accept(m,data,t)
end
local stable=rows(80,50)
eq(60,accept(stable));eq(120,accept(stable));eq(120,accept(stable));eq(300,accept(stable));eq(300,accept(stable));eq(600,accept(stable))
eq(60,accept(rows(80,46)))
eq(80,m.providers.codex.target)
local _,alerts=accept(rows(11,11))
eq(0,#alerts)
_,alerts=accept(rows(10,10));eq(2,#alerts)
_,alerts=accept(nil);eq(0,#alerts)
_,alerts=accept(rows(9,9));eq(0,#alerts)
accept(rows(9,100));eq(9,m.providers.codex.refillFrom)
eq(0,m.providers.codex.target)
_,alerts=accept(rows(9,10));eq(1,#alerts)
eq('short',alerts[1].window)
accept(rows(0,42));eq(true,m.providers.codex.blocked);eq(0,m.providers.codex.target)
accept(rows(20,100));eq(false,m.providers.codex.blocked)
eq(0,M.volume(20,100,.2));eq(6,M.volume(20,70,.2));eq(nil,M.volume(70,nil,.2))
assert(M.visibleRpm(80)<M.visibleRpm(240))
assert(M.visibleRpm(10000)*6*M.frameSeconds<20)
local data=M.decode('OK\r\ncodex\t0\t-\t42\t6161\t-\r\nclaude\t10\t-\t-\t-\t-\r\n')
eq(0,data.codex.weekly);eq(6161,data.codex.shortReset);eq(nil,data.claude.short)
local fail,detail=M.decode('ERROR\r\nCLI failed\r\n');eq(nil,fail);eq('CLI failed',detail)
for i=0,100 do
    local x,y,slide,piston=M.linkage(i*math.pi/50)
    assert(math.abs((x-slide)^2+(y-M.wheelY)^2-M.conrod^2)<1e-8)
    assert(math.abs(slide-piston-M.pistonRod)<1e-8)
    assert(math.abs((x-M.wheelX)^2+(y-M.wheelY)^2-M.crank^2)<1e-8)
    -- piston (5 wide) stays in the bore 137..167, crosshead (8 wide) between gland and flywheel
    assert(piston-2.5>=137 and piston+2.5<=167)
    assert(slide-4>=173.9 and slide+4<=207)
end

-- Exercise the Rainmeter controller without launching the GUI or calling the real CLI.
local opts, values, commands = {}, {DataMode='Demo',Motion='1'}, {}
local response
SKIN={
    GetVariable=function(_,name,default) if name=='@' then return base end return values[name] or default end,
    GetMeasure=function() return {GetStringValue=function() return response end} end,
    Bang=function(_,command,a,b,c)
        if command=='!SetOption' then opts[a..':'..b]=c end
        if command=='!CommandMeasure' then commands[#commands+1]=a..':'..b end
    end
}
dofile(base..'SteamMeter.lua')
Initialize();Update()
eq('94%',opts['CodexWeekly:Text']);eq('12%',opts['ClaudeShort:Text']);eq(0,#commands)
RefreshNow();Update();eq('10%',opts['ClaudeShort:Text']);eq('255,111,113,255',opts['ClaudeShort:FontColor'])
for i=1,5 do DemoNext();Update() end
eq('42%',opts['ClaudeShort:Text']);eq('HOLD',opts['ClaudeShortReset:Text'])
eq(0,#commands)
values.DataMode='Live';Initialize();Update();RefreshNow()
eq(1,#commands);eq('SteamPoll:Run',commands[1])
response='OK\ncodex\t0\t-\t42\t-\t-\nclaude\t10\t-\t10\t-\t-\n'
PollFinished();Update();Update()
eq(2,#commands);eq('SteamToast:Run',commands[2])
ToastFinished();RefreshNow();PollFinished();Update()
eq(3,#commands);eq('SteamPoll:Run',commands[3])
eq('WEEKLY LIMIT REACHED',opts['CodexNote:Text'])
response='ERROR\nfixture failure\n';RefreshNow();PollFinished();Update()
eq('--',opts['CodexWeekly:Text']);eq('--',opts['CodexShort:Text'])
response='OK\ncodex\t-\t-\t-\t-\t-\tlogin\nclaude\t-\t-\t-\t-\t-\tmissing\n';RefreshNow();PollFinished();Update()
eq('CODEX: SIGN IN (RIGHT CLICK)',opts['CodexNote:Text']);eq('CLAUDE IS NOT INSTALLED',opts['ClaudeNote:Text'])
-- a reset reported a minute later is still the same reset
m=M.new();accept(rows(50,9,90000,9000));_,alerts=accept(rows(50,8,90060,9060));eq(0,#alerts);eq(20,m.providers.codex.target)
print('PASS Steam model, adaptive polling, thresholds, slider-crank and controller')
