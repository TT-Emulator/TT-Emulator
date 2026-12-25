import struct,sys
p=r"D:\模拟器\NDS\rom\004 恶魔城 汉化版3个 041-043\043.恶魔城 被夺的刻印 V2.1(汉).nds"
b=open(p,"rb").read()
fnt_off=struct.unpack_from("<I",b,0x48)[0]
fnt_size=struct.unpack_from("<I",b,0x4C)[0]
fnt=b[fnt_off:fnt_off+fnt_size]
root_off=struct.unpack_from("<I",fnt,0)[0]
def walk(off,prefix,out):
    sub=struct.unpack_from("<I",fnt,off)[0]
    dircount=sub & 0xFF
    first_file=sub>>8
    base=off+(sub & 0xFFFFFF)
    pos=base+8*dircount
    fid=first_file
    for i in range(dircount):
        e=base+8*i
        sub2=struct.unpack_from("<I",fnt,e)[0]
        walk((sub2 & 0xFFFFFF)+off, prefix+"?", out) if False else None
    # correct: directory entry subtable offset is relative to FNT start? parse properly
# standard: entries in directory table; subtable offset relative to directory table start? Actually FNT first u32: offset to subtable relative to FNT start (low 24 bits) and dir count
def walk_dir(dir_off, prefix, out):
    sub=struct.unpack_from("<I",fnt,dir_off)[0]
    dircount=sub & 0xFF
    first_file=sub>>8
    sub_off=sub & 0xFFFFFF   # relative to FNT start? In practice relative to FNT start
    if sub_off<len(fnt):
        base=sub_off
    else:
        base=dir_off+sub_off
    # entries at sub_off: 8 bytes each for dirs then files
    fid=first_file
    for i in range(dircount):
        e=base+8*i
        v=struct.unpack_from("<I",fnt,e)[0]
        d=struct.unpack_from("<H",fnt,e+4)[0]
        name_off=base+8*dircount+ (0) # dirs names are in subtable too...
        # Actually entries themselves are 8 bytes with name directly following for files; dirs: subtable offset
        out.append((prefix+"/?", True))
    # simpler fallback: iterate names in table as strings
print("fnt",hex(fnt_off),hex(fnt_size))
# heuristic: extract printable names in FNT
import re
names=re.findall(rb"[A-Za-z0-9_./\-]{3,60}", fnt)
for n in names[:80]: print(n.decode("latin1"))
print("count",len(names))
