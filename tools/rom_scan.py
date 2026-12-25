import sys,re,struct
p=r"D:\模拟器\NDS\rom\004 恶魔城 汉化版3个 041-043\043.恶魔城 被夺的刻印 V2.1(汉).nds"
b=open(p,"rb").read()
print("size",len(b))
print("title",b[0:12])
print("gamecode",b[12:16])
# THP magic
for magic in [b"THP\0",b"MPEG",b"\x00\x00\x01\xba",b"mo\0\0",b"MOD\0"]:
    i=b.find(magic); print(magic, i)
# ASCII strings with media extensions
pat=re.compile(rb"[ -~]{4,80}\.(?:thp|mpg|mpeg|mo|mod|pcm|adx|brstm|sad|mov|avi|bik|usm|sfd)",re.I)
hits=[]
for m in pat.finditer(b):
    hits.append((m.start(),m.group().decode("latin1")))
print("ext hits",len(hits))
for h in hits[:40]: print(hex(h[0]),h[1])
# count "movie"/"demo" filename-ish strings
for kw in [b"movie",b"Movie",b"demo",b"Demo",b"event",b"Event",b"opening",b"ending"]:
    print(kw, b.count(kw))
