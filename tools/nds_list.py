import ndspy.rom, re
rom=ndspy.rom.NintendoDSRom.fromFile(r"D:\模拟器\NDS\rom\004 恶魔城 汉化版3个 041-043\043.恶魔城 被夺的刻印 V2.1(汉).nds")
names=rom.filenames
allnames=[names.filenameOf(i) for i in range(names.size)]
print("files",len(allnames))
hits=[n for n in allnames if re.search(r"demo|rend|movie|ev",n,re.I)]
print("hits",len(hits))
for n in hits[:40]: print(n)
# cdemo00 size/header
for n in hits:
    if n.endswith("f_cdemo00.dat"):
        d=rom.getFileByName(n); print(n,len(d),d[:32].hex()); break
