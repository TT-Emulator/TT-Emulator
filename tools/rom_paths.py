import re
p=r"D:\模拟器\NDS\rom\004 恶魔城 汉化版3个 041-043\043.恶魔城 被夺的刻印 V2.1(汉).nds"
b=open(p,"rb").read()
pat=re.compile(rb"/[ -~]{2,80}")
seen=set(); out=[]
for m in pat.finditer(b):
    s=m.group().decode("latin1")
    if s in seen: continue
    seen.add(s)
    out.append(s)
print("paths",len(out))
kw=re.compile(r"(demo|movie|anim|cut|open|opening|end|ending|staff|event|ev[0-9]|title|logo)",re.I)
hits=[s for s in out if kw.search(s)]
print("kw hits",len(hits))
for s in hits[:120]: print(s)
