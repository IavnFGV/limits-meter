-- Drawing of one SteamMeter card. Coordinates are local to the 290x188 card.
-- Layers per card, so that the static machinery is built only once and slow parts less often:
--   Art (body, tank) > Water (tank water) > Front (pipes, boiler, frames)
--   > Boil (boiler water, fire, steam) > Move (piston, rods, flywheel)
local Art = {}
local M, set
local GROUND = 172
local clear = '0,0,0,0'

local function clamp(n) return math.max(0,math.min(1,n)) end
local function rgba(c,a) return string.format('%d,%d,%d,%d',c[1],c[2],c[3],math.floor((a or 255)+.5)) end
local function mix(a,b,t)
    return {math.floor(a[1]*(1-t)+b[1]*t+.5),math.floor(a[2]*(1-t)+b[2]*t+.5),math.floor(a[3]*(1-t)+b[3]*t+.5)}
end
local white, black = {255,255,255}, {0,0,0}
local brass = {hi={255,224,158}, mid={205,150,78}, lo={104,68,36}}

function Art.palette(a)
    local function steel(c) return mix(c,a,.16) end
    -- Darkening a warm accent with blue makes mud, so the liquid is a richer, darker accent instead.
    local mean=(a[1]+a[2]+a[3])/3
    local function liquid(light)
        local c={}
        for i=1,3 do c[i]=math.floor(math.max(0,math.min(255,(mean+(a[i]-mean)*1.45)*light))+.5) end
        return c
    end
    return {
        accent=a,
        bgTop=mix(a,{20,28,36},.90), bgLow=mix(a,{7,11,16},.95), edge=mix(a,{38,50,58},.55),
        hi=steel({205,214,216}), mid=steel({118,132,139}), lo=steel({52,63,71}), dark=steel({27,35,42}),
        glass=mix(a,{6,11,16},.92),
        foam=mix(a,white,.45), water=liquid(.74), deep=liquid(.27),
        cloudTop=mix(a,white,.22), cloudLow=mix(a,{10,30,42},.42)
    }
end

-- ---------------------------------------------------------------- shape helpers
local function fill(c) return ' | Fill Color '..c..' | StrokeWidth 0' end
local function grad(name) return ' | Fill LinearGradient '..name..' | StrokeWidth 0' end
local function glow(name) return ' | Fill RadialGradient '..name..' | StrokeWidth 0' end
local function rect(x,y,w,h,r) return string.format('Rectangle %.2f,%.2f,%.2f,%.2f,%.2f',x,y,w,h,r or 0) end
local function oval(x,y,rx,ry) return string.format('Ellipse %.2f,%.2f,%.2f,%.2f',x,y,rx,ry or rx) end
local function line(x,y,x2,y2,w,c)
    return string.format('Line %.2f,%.2f,%.2f,%.2f | StrokeWidth %.2f | Stroke Color %s | StrokeStartCap Round | StrokeEndCap Round',x,y,x2,y2,w,c)
end
local function stroke(path,w,c)
    return string.format('Path %s | StrokeWidth %.2f | Stroke Color %s | StrokeStartCap Round | StrokeEndCap Round',path,w,c)
end

-- A layer must emit the same number of shapes each time: leftovers are not removed by Rainmeter.
local function layer(meter)
    local index, changed = 0, false
    local L = {}
    function L.shape(s)
        index=index+1
        local key=index==1 and 'Shape' or 'Shape'..index
        if set(meter,key,s) then changed=true end
        return key
    end
    function L.option(key,value) if set(meter,key,value) then changed=true end end
    function L.done() if changed then SKIN:Bang('!UpdateMeter',meter) end end
    return L
end

-- 270 degrees runs from top to bottom: the light always falls from above.
local function materials(L,P)
    L.option('Steel','270 | '..rgba(P.hi)..' ; 0 | '..rgba(P.mid)..' ; 0.28 | '..rgba(P.lo)..' ; 1')
    L.option('Iron','270 | '..rgba(P.mid)..' ; 0 | '..rgba(P.lo)..' ; 0.35 | '..rgba(P.dark)..' ; 1')
    L.option('Brass','270 | '..rgba(brass.hi)..' ; 0 | '..rgba(brass.mid)..' ; 0.4 | '..rgba(brass.lo)..' ; 1')
    L.option('Shadow','0,0 | 0,0,0,150 ; 0 | 0,0,0,0 ; 1')
end

local function leg(L,name,x1,x2,top,foot1,foot2)
    L.option(name,string.format('%.1f,%.1f | LineTo %.1f,%.1f | LineTo %.1f,%d | LineTo %.1f,%d | ClosePath 1',x1,top,x2,top,foot2,GROUND,foot1,GROUND))
    L.shape('Path '..name..' | Fill LinearGradient Iron | StrokeWidth 0.8 | Stroke Color 0,0,0,90')
end

local function pipe(L,name,w)
    L.shape(stroke(name,w+2,'10,12,14,170'))
    L.shape(stroke(name,w,rgba(brass.lo)))
    L.shape(stroke(name,w*.66,rgba(brass.mid)))
    L.shape(stroke(name,w*.22,rgba(brass.hi,210))..' | Offset -0.6,-0.8')
end

local function flange(L,x,y,w,h)
    L.shape(rect(x-w/2,y-h/2,w,h,1.4)..' | Fill LinearGradient Brass | StrokeWidth 0.7 | Stroke Color 20,14,8,170')
end

local function clock(L,P,x,y,width)
    -- the same steel frame, dark lip and glass as on the boiler
    L.shape(rect(x,y-12,width,24,12)..' | Fill LinearGradient Steel | StrokeWidth 1 | Stroke Color 0,0,0,130')
    L.shape(rect(x+3,y-9,width-6,18,9)..fill(rgba(P.dark)))
    L.shape(rect(x+4,y-8,width-8,16,8)..fill(rgba(P.glass)))
    L.shape(oval(x,y,10)..' | Fill LinearGradient Brass | StrokeWidth 0.7 | Stroke Color 20,14,8,170')
    L.shape(oval(x,y,7.4)..fill('250,243,224,255'))
    L.shape(line(x,y,x,y-5,1.4,'45,36,28,255'))
    L.shape(line(x,y,x+3.6,y+1.8,1.4,'176,62,40,255'))
end

-- ---------------------------------------------------------------- static layers
local function drawArt(meter,P)
    local L=layer(meter); materials(L,P)
    L.option('Card','270 | '..rgba(P.bgTop)..' ; 0 | '..rgba(P.bgLow)..' ; 1')
    L.option('Halo','0,0 | '..rgba(P.accent,46)..' ; 0 | '..rgba(P.accent,0)..' ; 1')
    L.option('Floor','270 | '..rgba(P.edge,70)..' ; 0 | '..rgba(P.edge,0)..' ; 1')
    L.shape(rect(1,1,288,186,12)..' | Fill LinearGradient Card | StrokeWidth 1.2 | Stroke Color '..rgba(P.edge))
    L.shape(oval(92,82,90,78)..glow('Halo'))
    L.shape(rect(3,GROUND,284,13,0)..grad('Floor'))
    L.shape(oval(76,GROUND,76,6)..glow('Shadow'))
    leg(L,'LegA',26,40,122,10,26)
    leg(L,'LegB',112,126,122,122,138)
    -- tank barrel going back, then its front ring and dark glass
    L.option('Barrel','73,24 | LineTo 95,24 | CurveTo 147,81,124,24,147,49 | CurveTo 95,138,147,113,124,138 | LineTo 73,138 | ClosePath 1')
    L.shape('Path Barrel | Fill LinearGradient Iron | StrokeWidth 1 | Stroke Color 0,0,0,110')
    L.option('Seam','86,25 | CurveTo 137,81,116,25,137,50 | CurveTo 86,137,137,112,116,137')
    L.shape(stroke('Seam',3.2,rgba(P.dark,170)))
    L.shape(stroke('Seam',1,rgba(P.hi,95))..' | Offset -1,-0.6')
    L.shape(oval(73,81,52,57)..' | Fill LinearGradient Steel | StrokeWidth 1 | Stroke Color 0,0,0,120')
    L.shape(oval(73,81,47,52)..fill(rgba(P.dark)))
    L.shape(oval(73,81,45.6,50.6)..fill(rgba(P.glass)))
    for i=0,17 do
        local a=i*math.pi/9
        L.shape(oval(73+49.5*math.cos(a),81+54.5*math.sin(a),1.05)..fill(rgba(P.dark,210)))
    end
    L.done()
end

local function drawFront(meter,P)
    local L=layer(meter); materials(L,P)
    -- tank glass reflection
    L.option('TankGlint','33,65 | CurveTo 59,34,36,49,46,38')
    L.shape(stroke('TankGlint',3.2,'255,255,255,46'))
    L.option('TankGlint2','30,83 | LineTo 30.6,75')
    L.shape(stroke('TankGlint2',2.6,'255,255,255,34'))
    -- weekly supply: cloud > clock > tank
    L.option('Inlet','212,26 | LineTo 154,26 | CurveTo 147,33,150,26,147,29 | LineTo 147,51.5 | LineTo 127,51.5')
    pipe(L,'Inlet',7); flange(L,127,51.5,4,12); flange(L,193,26,4,12)
    L.option('Cloud','215,38 | CurveTo 211,18,200,38,198,21 | CurveTo 231,11,214,9,224,7 | CurveTo 256,8,237,2,250,2 | CurveTo 270,14,263,7,268,9 | CurveTo 272,38,285,14,290,38 | ClosePath 1')
    L.option('CloudFill','270 | '..rgba(P.cloudTop)..' ; 0 | '..rgba(P.cloudLow)..' ; 1')
    L.shape('Path Cloud'..fill('0,0,0,70')..' | Offset -1,2')
    L.shape('Path Cloud | Fill LinearGradient CloudFill | StrokeWidth 1 | Stroke Color '..rgba(P.foam,190)..' | Offset -2,0')
    -- short window supply: tank > clock > boiler
    L.option('FillPipe','130,76.5 | LineTo 147,76.5 | LineTo 147,88 | CurveTo 142,93,147,91,145,93 | LineTo 108,93 | CurveTo 103,98,105,93,103,95 | LineTo 103,100')
    pipe(L,'FillPipe',5); flange(L,130,76.5,3.5,9)
    clock(L,P,147,51.5,128); clock(L,P,147,76.5,92)
    -- firebox and boiler supports
    leg(L,'LegC',32,44,148,28,41); leg(L,'LegD',102,114,148,105,118)
    L.shape(oval(160,GROUND,36,5)..glow('Shadow')); L.shape(oval(245,GROUND,42,6)..glow('Shadow'))
    L.option('Outlet','119,116 | LineTo 119,109 | CurveTo 124,104,119,106,121,104 | LineTo 142,104 | CurveTo 147,109,145,104,147,106 | LineTo 147,118')
    pipe(L,'Outlet',5)
    L.shape(rect(19,99,108,60,29)..fill('0,0,0,90')..' | Offset 1.5,2.5')
    L.shape(rect(19,98,108,60,29)..' | Fill LinearGradient Steel | StrokeWidth 1 | Stroke Color 0,0,0,130')
    L.shape(rect(23,102,100,52,25)..fill(rgba(P.dark)))
    L.shape(rect(24.4,103.4,97.2,49.2,23.6)..fill(rgba(P.glass)))
    flange(L,103,98.4,16,5)
    -- base, wheel stand, crosshead guides, cylinder and its exhaust pipe
    L.shape(rect(134,GROUND-5,150,5,1.5)..' | Fill LinearGradient Steel | StrokeWidth 0.7 | Stroke Color 0,0,0,120')
    leg(L,'LegE',239,244,126,215,230); leg(L,'LegF',246,251,126,260,275)
    leg(L,'LegG',141,149,134,136,147); leg(L,'LegH',157,165,134,159,170)
    leg(L,'LegI',194,198,130,192,200)
    L.option('Exhaust','152,138 | LineTo 152,147 | CurveTo 157,152,152,150,154,152 | LineTo 176,152')
    pipe(L,'Exhaust',5); flange(L,177,152,3,9)
    local cy=M.wheelY
    L.shape(rect(134,cy-13,36,26,4)..' | Fill LinearGradient Steel | StrokeWidth 1 | Stroke Color 0,0,0,130')
    L.shape(rect(137,cy-8.5,30,17,2)..fill(rgba(P.glass)))
    for _,x in ipairs({136.5,167.5}) do
        for _,y in ipairs({-10.7,10.7}) do L.shape(oval(x,cy+y,.9)..fill(rgba(P.dark,220))) end
    end
    flange(L,147,cy-13,9,3); flange(L,152,cy+13,9,3); flange(L,171.5,cy,4,11)
    for _,y in ipairs({-7.8,5.3}) do
        L.shape(rect(172,cy+y,35,2.5,.8)..' | Fill LinearGradient Steel | StrokeWidth 0.6 | Stroke Color 0,0,0,150')
    end
    L.done()
end

-- ---------------------------------------------------------------- moving layers
-- Two wave crests in a box, clipped by the vessel glass.
local function water(L,name,vessel,left,top,width,height,value,wave,amp)
    local level=top+height*(1-(value or 0)/100)
    local has=value and value>0
    for k=1,2 do
        local pts={string.format('%.1f,%.2f',left,top+height+1)}
        for i=0,8 do
            local a=i*.95+wave*(k==1 and -1 or 1.25)+k*2
            pts[#pts+1]=string.format('LineTo %.1f,%.2f',left+width*i/8,level+math.sin(a)*amp-(k==1 and 1 or 0))
        end
        pts[#pts+1]=string.format('LineTo %.1f,%.2f | ClosePath 1',left+width,top+height+1)
        L.option(name..k,table.concat(pts,' | '))
        local body=L.shape('Path '..name..k..(not has and fill(clear) or k==1 and fill(rgba(L.P.foam,200)) or grad('Depth')))
        L.shape('Combine '..body..' | Intersect '..L.shape(vessel..fill(clear)))
    end
    return level
end

local function depth(L,P)
    L.P=P
    L.option('Depth','270 | '..rgba(P.water)..' ; 0 | '..rgba(P.deep)..' ; 1')
    L.option('Alarm','0,0 | 255,40,48,255 ; 0 | 255,40,48,0 ; 1')
end

local function alarm(L,name,row,p,phase,x,y,rx,ry)
    local low=row and row<=10
    local elapsed=p.flash and p.flash[name] and phase-p.flash[name] or 2
    local a=low and 95+120*math.max(0,1-elapsed/1.1) or 0
    L.option('Alarm','0,0 | 235,30,42,'..math.floor(a)..' ; 0 | 235,30,42,0 ; 1')
    L.shape(oval(x,y,rx,ry)..glow('Alarm'))
end

local function tongue(L,name,x,base,w,h,lean,c)
    L.option(name,string.format('%.2f,%.2f | CurveTo %.2f,%.2f,%.2f,%.2f,%.2f,%.2f | CurveTo %.2f,%.2f,%.2f,%.2f,%.2f,%.2f | ClosePath 1',
        x-w,base, x+lean,base-h, x-w*1.15,base-h*.5, x-w*.1+lean,base-h*.6,
        x+w,base, x+w*.25+lean,base-h*.55, x+w*1.15,base-h*.45))
    L.shape('Path '..name..fill(c))
end

local function drawTank(meter,P,p,phase,tank)
    local L=layer(meter); depth(L,P)
    water(L,'Wave',oval(73,81,45.6,50.6),27,30.4,92,101.2,tank,p.wave*.55,.9)
    alarm(L,'weekly',p.row.weekly,p,phase,73,72,44,36)
    L.done()
end

local function pressureOf(p) return clamp((p.rpm or 0)/12) end

local function drawBoil(meter,P,p,phase,v,f,paused)
    local L=layer(meter); materials(L,P); depth(L,P)
    local row=p.row
    local lit=row.short and not p.blocked
    local heat=lit and clamp((p.rpm or 0)/48)^.8 or 0
    local wave=p.wave
    -- boiler water, bubbles and the refill stream
    local level=water(L,'Boil',rect(24.4,103.4,97.2,49.2,23.6),24,103.4,98,49.2,v,wave,.7+1.3*heat)
    for i=1,7 do
        local age=(wave*.16*(1+i%3*.35)+i*.37)%1
        local y=151-(151-level)*age
        local a=lit and v and v>6 and heat*190*math.sin(age*math.pi) or 0
        L.shape(oval(32+i*10.5+math.sin(wave+i)*1.5,y,.8+age*1.1)..' | Fill Color '..rgba(P.foam,a*.35)..' | StrokeWidth 0.7 | Stroke Color '..rgba(P.foam,a))
    end
    local flow=p.fx and not paused
    local head,tail=clamp((f-.12)/.12),clamp((f-.64)/.16)
    local length=math.max(1,level-102)
    L.shape(line(103,102+length*tail,103,102+length*head,3.4,flow and head>tail and rgba(P.foam) or clear))
    local splash=flow and f>.24 and f<.77
    for i=-2,2 do
        local up=math.abs(math.sin(phase*21+i*1.7))*6
        L.shape(oval(103+i*3.4,level-up,1.1)..fill(splash and rgba(P.foam,220) or clear))
    end
    alarm(L,'short',row.short,p,phase,73,126,46,24)
    L.option('BoilGlint','29,118 | CurveTo 47,106.5,31,110,38,106.5 | LineTo 70,106.5')
    L.shape(stroke('BoilGlint',2.4,'255,255,255,52'))
    -- fire: glow on the boiler belly, five tongues, embers on the grate
    L.option('Heat','0,0 | 255,128,40,'..math.floor(lit and 80+110*heat or 0)..' ; 0 | 255,90,20,0 ; 1')
    L.shape(oval(73,163,30+22*heat,13+8*heat)..glow('Heat'))
    for i=-2,2 do
        local flick=math.sin(wave*(2.1+i*.23)+i*2.4)
        local tall=(1-math.abs(i)*.17)*(5+11*heat+flick*(.6+2.2*heat))
        local x=73+i*(5+3.4*heat)
        local lean=math.sin(wave*1.3+i)*(.5+1.8*heat)
        tongue(L,'Fire'..i+2,x,GROUND-2,2.6+2.1*heat,tall,lean,lit and '244,104,32,235' or clear)
        tongue(L,'Core'..i+2,x,GROUND-2,1.4+1.1*heat,tall*.58,lean*.5,lit and '255,220,120,245' or clear)
    end
    L.shape(rect(50,GROUND-3,46,4,1.5)..' | Fill LinearGradient Iron | StrokeWidth 0.7 | Stroke Color 0,0,0,140')
    L.shape(line(54,GROUND-2.4,92,GROUND-2.4,1,lit and rgba({255,140,50},90+150*heat) or clear))
    -- exhaust steam, one cloud per half turn
    local pressure=pressureOf(p)
    for i=0,5 do
        local age=(p.steam+i/6)%1
        local a=pressure*215*(1-age)^1.3*clamp(age*9)
        L.option('Puff'..i,'0,0 | '..rgba({236,243,245},a)..' ; 0 | '..rgba({236,243,245},a*.6)..' ; 0.5 | 236,243,245,0 ; 1')
        L.shape(oval(181+27*age,152-9*age*age+math.sin(i*2.2+age*3)*2*age,3+7.5*age,2.8+6.5*age)..glow('Puff'..i))
    end
    L.done()
end

local function drawMove(meter,P,p)
    local L=layer(meter); materials(L,P)
    local pressure=pressureOf(p)
    -- cylinder: live steam behind the piston, then piston, rod and crank
    local a=p.angle or 0
    local px,py,slide,piston=M.linkage(a)
    local ry=M.wheelY
    L.shape(rect(137.5,ry-8,math.max(.1,piston-140),16,1.5)..fill(rgba({226,238,240},30+75*pressure)))
    -- flywheel
    local cx,cy=M.wheelX,M.wheelY
    L.shape(oval(cx,cy,33)..fill(rgba(P.bgLow,120)))
    for i=0,2 do
        local x,y=32*math.cos(a+i*math.pi/3),32*math.sin(a+i*math.pi/3)
        L.shape(line(cx-x,cy-y,cx+x,cy+y,3.4,rgba(P.dark)))
        L.shape(line(cx-x,cy-y,cx+x,cy+y,2,rgba(P.mid)))
    end
    local arc={}
    for i=0,12 do
        local outer=i<=6
        local t=a+math.pi+(outer and i-3 or 9.5-i)*.17
        local r=outer and 31.5 or 22
        arc[#arc+1]=string.format('%s%.2f,%.2f',i==0 and '' or 'LineTo ',cx+r*math.cos(t),cy+r*math.sin(t))
    end
    L.option('Weight',table.concat(arc,' | ')..' | ClosePath 1')
    L.shape('Path Weight | Fill LinearGradient Brass | StrokeWidth 0.8 | Stroke Color 20,14,8,170')
    L.shape(oval(cx,cy,34.8)..' | Fill Color '..clear..' | StrokeWidth 7.4 | Stroke Color 8,11,14,200')
    L.shape(oval(cx,cy,34.8)..' | Fill Color '..clear..' | StrokeWidth 5.8 | Stroke LinearGradient Steel')
    L.shape(oval(cx,cy,32)..' | Fill Color '..clear..' | StrokeWidth 1 | Stroke Color '..rgba(brass.mid,220))
    L.shape(line(cx,cy,px,py,8,rgba(P.dark))); L.shape(line(cx,cy,px,py,5.6,rgba(P.mid)))
    L.shape(oval(cx,cy,6.5)..' | Fill LinearGradient Brass | StrokeWidth 0.8 | Stroke Color 20,14,8,190')
    L.shape(oval(cx,cy,2.2)..fill(rgba(P.dark)))
    -- piston and connecting rod
    L.shape(line(piston,ry,slide,ry,4.4,rgba(P.dark))); L.shape(line(piston,ry-.4,slide,ry-.4,2.6,rgba(P.hi)))
    L.shape(rect(piston-2.5,ry-8,5,16,1)..' | Fill LinearGradient Steel | StrokeWidth 0.7 | Stroke Color 0,0,0,170')
    L.shape(rect(slide-4,ry-5.1,8,10.2,1.5)..' | Fill LinearGradient Steel | StrokeWidth 0.8 | Stroke Color 0,0,0,170')
    L.shape(line(slide,ry,px,py,6,'46,28,14,255')); L.shape(line(slide,ry,px,py,4.2,rgba(brass.mid)))
    L.shape(line(slide,ry-.8,px,py-.8,1.2,rgba(brass.hi,220)))
    L.shape(oval(slide,ry,3)..' | Fill LinearGradient Brass | StrokeWidth 0.7 | Stroke Color 46,28,14,255')
    L.shape(oval(px,py,3.6)..' | Fill LinearGradient Brass | StrokeWidth 0.7 | Stroke Color 46,28,14,255')
    L.shape(oval(px,py,1.3)..fill('46,28,14,255'))
    L.done()
end

function Art.new(linkageModel,setter)
    M,set=linkageModel,setter
    return Art
end

function Art.static(name,P)
    drawArt(name..'Art',P); drawFront(name..'Front',P)
end

-- v: displayed short value, tank: displayed tank volume, f: refill animation progress 0..1
function Art.frame(name,P,p,phase,v,tank,f,paused)
    -- Water, fire and steam run at 10 fps; only the wheel and a refill need every frame.
    p.tick=(p.tick or (name=='Codex' and 0 or 1))+1
    local slow=p.tick<4 or p.tick%3==0
    if slow then drawTank(name..'Water',P,p,phase,tank) end
    if slow or f<1 then drawBoil(name..'Boil',P,p,phase,v,f,paused) end
    if slow or (p.rpm or 0)>0 then drawMove(name..'Move',P,p) end
end

return Art
