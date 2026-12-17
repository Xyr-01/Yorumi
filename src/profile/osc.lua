-- A floating, two-row controller for mpv.net. All positions are logical pixels.
local utils=require "mp.utils"
local overlay=mp.create_osd_overlay("ass-events")
overlay.z=120
local min,max,floor,abs=math.min,math.max,math.floor,math.abs
local function round(x) return floor(x+.5) end
local function clamp(x,l,r) return max(l,min(x,r)) end
local function clock(t)
    t=max(0,floor(t or 0))
    return string.format("%02d:%02d:%02d",floor(t/3600),floor(t/60)%60,t%60)
end
local function safe(s)
    return s:gsub("[\r\n]"," "):gsub("\\","\\\226\129\160"):gsub("{","\\{")
end
local function glyph(hex)
    return string.char(224+floor(hex/4096),128+floor(hex/64)%64,128+hex%64)
end
local scrim=mp.create_osd_overlay("ass-events")
scrim.z=116
local shadeKey=""
local w,h,s,vw,vh,edge,bar,cy=0,0,1,0,0,36,0,0
local x,y=-500,-500
local mode,deadline,opacity="auto",0,0
local sections=false
local drag,pressed,lastseek=nil,nil,0
local preview,thumb,lastThumb=false,nil,""
local buttons={}
local title,chapters="",{}
local function clearThumb()
    if preview then mp.commandv("script-message-to","thumbfast","clear") end
    preview=false;lastThumb=""
end
mp.register_script_message("thumbfast-info",function(json)
    thumb=utils.parse_json(json);lastThumb=""
end)
local function layout()
    local W,H=mp.get_osd_size()
    if not W or W<2 or H<2 then return false end
    if W==w and H==h then return true end
    w,h=W,H
    s=max(.2,min(1.8,max(1,h/1080),w/715,h/500))
    vw,vh=round(w/s),round(h/s)
    bar,cy=vh-72,vh-34
    overlay.res_x=vw;overlay.res_y=vh
    mp.set_mouse_area(0,round((bar-18)*s),w,h,"simple_controls")
    buttons={}
    local function btn(pos,id,icon,tip,cmd)
        buttons[#buttons+1]={x=pos,id=id,icon=icon,tip=tip,cmd=cmd}
    end
    btn(edge+9,"file",0xE8BB,"关闭播放","quit-watch-later")
    btn(edge+53,"shot",0xE722,"截图","async screenshot")
    btn(edge+97,"list",0xE8FD,"播放列表","script-binding select/select-playlist")
    btn(edge+141,"prefs",0xE713,"播放信息","script-binding stats/display-stats-toggle")
    btn(edge+185,"subs",0xE7F0,"字幕","script-binding select/select-sid")
    btn(edge+229,"audio",0xE8D6,"音轨","script-binding select/select-aid")
    if vw>800 then btn(edge+273,"full",0xE740,"全屏","cycle fullscreen") end
    btn(vw-354,"prev",0xE892,"上一集","playlist-prev")
    btn(vw-300,"play",0xE768,"播放","cycle pause")
    btn(vw-246,"stop",0xE71A,"停止","stop")
    btn(vw-192,"next",0xE893,"下一集","playlist-next")
    btn(vw-142,"mute",0xE995,"静音","cycle mute")
    lastThumb=""
    return true
end
local function hit()
    if abs(y-bar)<=16 and x>=edge-10 and x<=vw-edge+10 then return "seek" end
    if abs(y-cy)<=20 then
        if x>=vw-120 and x<=vw-edge+7 then return "volume" end
        for _,b in ipairs(buttons) do if abs(x-b.x)<21 then return b.id,b end end
    end
end
local function section(active)
    if sections==active then return end
    sections=active
    if active then mp.enable_key_bindings("simple_controls")
    else mp.disable_key_bindings("simple_controls") end
end
local function fraction() return clamp((x-edge)/(vw-2*edge),0,1) end
local function adjust(final)
    if drag=="seek" then
        local duration=mp.get_property_number("duration",0)
        local now=mp.get_time()
        if duration>0 and (final or now-lastseek>.09) then
            local dest=clamp(duration*fraction(),0,max(0,duration-.08))
            mp.commandv("no-osd","seek",tostring(dest),final and "absolute+exact" or "absolute+keyframes")
            lastseek=now
        end
    elseif drag=="volume" then
        mp.set_property_number("volume",round(100*clamp((x-vw+114)/(114-edge),0,1)))
        mp.set_property_bool("mute",false)
    end
end
local function position()
    layout()
    local a,b=mp.get_mouse_pos()
    x,y=a/s,b/s
end
local function down()
    position()
    pressed=hit()
    if pressed=="seek" or pressed=="volume" then
        drag=pressed
        lastseek=mp.get_time()
        if drag=="volume" then adjust(false) end
    end
end
local function up()
    position()
    local name,b=hit()
    if drag then adjust(true)
    elseif b and pressed==name then mp.command(b.cmd) end
    drag=nil;pressed=nil
    deadline=mp.get_time()+1.6
end
mp.set_key_bindings({{"MBTN_LEFT",function() down(); up() end,down,up},{"MBTN_LEFT_DBL",function() end}},"simple_controls","force")
mp.observe_property("mouse-pos","native",function(_,p)
    if not p or not layout() then return end
    if p.hover==false and not drag then
        x,y=-500,-500;deadline=0
    elseif p.x and p.y then
        x,y=p.x/s,p.y/s
        deadline=mp.get_time()+1.8
        if drag then adjust(false) end
        if active and y>=bar-18 and mode~="never" then section(true) end
    end
end)
mp.add_key_binding(nil,"visibility",function()
    mode=({auto="always",always="never",never="auto"})[mode]
    mp.osd_message(({auto="控制栏 · 自动",always="控制栏 · 常驻",never="控制栏 · 隐藏"})[mode])
    deadline=mp.get_time()+1.6
end)
local lines={}
local function alpha(a) return string.format("%02X",clamp(round(255*(1-opacity*a)),0,255)) end
local function shape(px,py,path,color,a)
    lines[#lines+1]=string.format("{\\an7\\pos(%d,%d)\\bord0\\shad0\\1c&H%s&\\alpha&H%s&\\p1}%s",round(px),round(py),color,alpha(a),path)
end
local function rect(l,t,r,b,color,a)
    local W,H=round(r)-round(l),round(b)-round(t)
    if W>0 and H>0 then shape(l,t,string.format("m 0 0 l %d 0 %d %d 0 %d",W,W,H,H),color,a) end
end
local function dot(px,py,R,color,a)
    local d=2*R;local m=round(.45*R)
    shape(px-R,py-R,string.format("m %d 0 b %d 0 %d %d %d %d %d %d %d %d %d %d %d %d 0 %d 0 %d 0 %d %d 0 %d 0",
        R,d-m,d,m,d,R,d,d-m,d-m,d,R,d,m,d,d-m,R,m,m,R),color,a)
end
local function label(px,py,str,size,align,amount,font,clip)
    lines[#lines+1]=string.format("{\\pos(%d,%d)\\an%d\\fn%s\\fs%d\\bord0\\shad0\\1c&HFFFFFF&\\alpha&H%s&\\q2%s}%s",
        round(px),round(py),align,font or "Segoe UI",size,alpha(amount),clip or "",str)
end
local function draw()
    local duration=mp.get_property_number("duration",0)
    local t=mp.get_property_number("time-pos",0)
    local vol=mp.get_property_number("volume",0)
    local muted=mp.get_property_bool("mute",false)
    local paused=mp.get_property_bool("pause",false)
    local curr=drag or hit()
    local hasFocus=curr=="seek" and duration>0
    local progress=drag=="seek" and fraction() or (duration>0 and clamp(t/duration,0,1) or 0)
    local knob=edge+(vw-2*edge)*progress
    lines={}
    -- A dark scrim fades into the video, leaving the rest of the frame untouched.
    local key=w..":"..h..":"..opacity
    if key~=shadeKey then
        local steps=100
        scrim.res_x=w;scrim.res_y=h
        for i=1,steps do
            rect(0,h-182*s*(steps-i+1)/steps,w,h-182*s*(steps-i)/steps,"000000",.82*(i/steps)^1.14)
        end
        scrim.data=table.concat(lines,"\n");scrim:update()
        shadeKey=key;lines={}
    end
    local white="FFFFFF"
    label(edge,bar-27,clock(drag=="seek" and progress*duration or t),18,4,1,"Segoe UI Semibold")
    label(edge+71,bar-27,"/",17,5,.56)
    label(edge+84,bar-27,clock(duration),18,4,.82)
    rect(edge+166,bar-34,edge+167,bar-19,white,.34)
    label(edge+183,bar-27,safe(title),17,4,.94,"Microsoft YaHei UI",string.format("\\clip(0,0,%d,%d)",vw-edge-(curr=="volume" and 65 or 0),vh))
    local th=hasFocus and 2 or 1.5
    rect(edge,bar-th,vw-edge,bar+th,"000000",.42)
    rect(edge,bar-th,vw-edge,bar+th,white,.34)
    rect(edge,bar-th,knob,bar+th,white,1)
    if duration>0 then
        for _,c in ipairs(chapters) do
            local cx=edge+(vw-2*edge)*c.time/duration
            if cx>edge+2 and cx<vw-edge-2 then rect(cx-1,bar-th,cx+1,bar+th,"000000",.55) end
        end
        local r=hasFocus and 7 or 5
        dot(knob,bar+1,r+1,"000000",.24)
        dot(knob,bar,r,white,1)
    end
    for _,b in ipairs(buttons) do
        local icon,desc=b.icon,b.tip
        if b.id=="play" and not paused then icon=0xE769;desc="暂停" end
        if b.id=="mute" then
            if muted or vol==0 then icon=0xE74F;desc="取消静音" elseif vol<35 then icon=0xE993 elseif vol<68 then icon=0xE994 end
        end
        if b.id=="full" and mp.get_property_bool("fullscreen") then icon=0xE73F;desc="退出全屏" end
        local focus=curr==b.id
        if focus then
            dot(b.x,cy,19,white,pressed==b.id and .32 or .16)
            local tx=clamp(b.x,54,vw-54)
            rect(tx-46,bar-76,tx+46,bar-46,"0E0E0E",.90)
            label(tx,bar-61,desc,15,5,1,"Microsoft YaHei UI")
        end
        local u=b.x
        if b.id=="play" then
            if paused then shape(u-8,cy-11,"m 0 0 l 19 11 0 22",white,1)
            else
                rect(u-7,cy-10,u-3,cy+10,white,1)
                rect(u+3,cy-10,u+7,cy+10,white,1)
            end
        elseif b.id=="stop" then rect(u-7,cy-7,u+7,cy+7,white,.96)
        elseif b.id=="next" then
            shape(u-7,cy-7,"m 0 0 l 11 7 0 14 m 13 0 l 15 0 15 14 13 14",white,1)
        elseif b.id=="prev" then
            shape(u-7,cy-7,"m 0 0 l 2 0 2 14 0 14 m 15 0 l 15 14 4 7",white,1)
        elseif b.id=="file" then
            shape(u-10,cy-8,"m 0 0 l 8 0 10 2 20 2 20 16 0 16 m 1 1 l 1 5 19 5 19 3 9 3 7 1 m 1 6 l 1 15 19 15 19 6",white,.98)
        else label(u,cy,glyph(icon),21,5,focus and 1 or .94,"Segoe MDL2 Assets") end
    end
    local vs,ve=vw-114,vw-edge
    local vx=vs+(ve-vs)*clamp(vol/100,0,1)
    rect(vs,cy-1,ve,cy+2,white,.36)
    rect(vs,cy-1,vx,cy+2,white,muted and .3 or 1)
    dot(vx,cy,curr=="volume" and 6 or 4,white,muted and .5 or 1)
    if curr=="volume" then label(vw-edge,bar-27,round(vol).."%",17,6,1) end
    if hasFocus and opacity>.15 then
        local time=duration*fraction()
        local mx=clamp(x,54,vw-54)
        rect(x-1,bar-6,x+1,bar+6,white,.8)
        local frame=thumb and not thumb.disabled and thumb.width and thumb.width<w-20 and thumb.height<s*(bar-96)
        local tw=frame and thumb.width/s or 96
        local tx=clamp(mx,tw/2+10,vw-tw/2-10)
        local ty=bar-49
        if frame then
            local ox=round(tx*s-thumb.width/2)
            local oy=round((ty-30)*s)-thumb.height
            local key=string.format("%.2f:%d:%d",time,ox,oy)
            if key~=lastThumb then
                mp.commandv("script-message-to","thumbfast","thumb",tostring(time),tostring(ox),tostring(oy))
                lastThumb=key;preview=true
            end
        else clearThumb() end
        rect(tx-tw/2,ty-30,tx+tw/2,ty,"101010",.94)
        label(tx,ty-15,clock(time),17,5,1,"Segoe UI Semibold")
    else clearThumb() end
    local data=table.concat(lines,"\n")
    if data~=overlay.data then overlay.data=data;overlay:update() end
end
local active=false
local function hide()
    drag=nil;pressed=nil;opacity=0;section(false);clearThumb()
    overlay:remove();overlay.data="";scrim:remove();shadeKey=""
end
mp.observe_property("chapter-list","native",function(_,v) chapters=v or {} end)
mp.register_event("file-loaded",function()
    title=mp.get_property("filename/no-ext","")
    active=true;deadline=mp.get_time()+1.6
end)
mp.register_event("end-file",function() active=false;hide() end)
mp.register_event("shutdown",hide)
local function tick()
    if not active then return end
    if opacity==0 and mode~="always" and not drag and y<bar-18 and mp.get_time()>deadline then return end
    if not layout() then return end
    local visible=mode=="always" or (mode=="auto" and (drag or y>=bar-18 or mp.get_time()<deadline))
    if not visible and opacity==0 then section(false);return end
    opacity=clamp(opacity+(visible and .34 or -.19),0,1)
    if opacity==0 then hide();return end
    section(visible or drag~=nil)
    draw()
end
mp.add_periodic_timer(1/30,tick)

