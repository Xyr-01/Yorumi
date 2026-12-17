-- Only at open. Respect explicit selections and restored watch-later tracks.
local function score(t)
    local file = (t["external-filename"] or ""):match("[^/\\]+$") or ""
    local base = mp.get_property("filename/no-ext","")
    if base ~= "" then
        local i,j = file:find(base,1,true)
        if i then file=file:sub(1,i-1).." "..file:sub(j+1) end
    end
    local tag = (" "..(t.lang or "").." "..(t.title or "").." "..file.." "):lower():gsub("_","-")
    local function has(s) return tag:find(s,1,true) end
    local simple=has("简") or has("簡") or has("simplified") or has("zh-cn") or has("hans")
    for word in tag:gmatch("[a-z0-9]+") do
        if word=="chs" or word=="sc" or word=="gb" or word=="gb2312" or word=="chinesechs" or word=="zhs" or word=="chsjpn" or word=="jpnchs" then simple=true end
    end
    if not simple or has("commentary") or has("评论") or has("評論") then return 0 end
    if has("signs") or has("forced") or has("仅特效") or t.forced then return 1 end
    return 10 + (t.external and 2 or 0) + (t.selected and 1 or 0)
end
mp.register_event("file-loaded",function()
    if mp.get_property("options/sid","auto")~="auto" then return end
    local best,rank=nil,1
    for _,t in ipairs(mp.get_property_native("track-list",{})) do
        if t.type=="sub" then
            local n=score(t)
            if n>rank then best,rank=t,n end
        end
    end
    if best and not best.selected then mp.set_property("file-local-options/sid",tostring(best.id)) end
end)

