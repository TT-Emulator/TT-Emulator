import re
p=r"D:\模拟器\NDS\rom\004 恶魔城 汉化版3个 041-043\043.恶魔城 被夺的刻印 V2.1(汉).nds"
b=open(p,"rb").read()
pat=re.compile(rb"[ -~]{3,64}\.[A-Za-z0-9]{1,4}")
hits={}
for m in pat.finditer(b):
    s=m.group().decode("latin1")
    if re.search(r"\.(nsbmd|nsbtx|sdat|bnr|bin|dat|res|ev|scr|anm|mo|thp|mpg|pac|pak|nclr|ncgr|nscr|ncer|nanr)$",s,re.I):
        hits.setdefault(s,0); hits[s]+=1
print("unique",len(hits))
for k,v in sorted(hits.items(),key=lambda x:-x[1])[:80]: print(v,k)
