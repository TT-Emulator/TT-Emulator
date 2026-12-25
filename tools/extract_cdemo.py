import ndspy.rom, re, os
rom=ndspy.rom.NintendoDSRom.fromFile(r"D:\模拟器\NDS\rom\004 恶魔城 汉化版3个 041-043\043.恶魔城 被夺的刻印 V2.1(汉).nds")
out=r"C:\Users\wxj85\Desktop\RetroTool\_scratch\ooe"
os.makedirs(out,exist_ok=True)
for i in range(len(rom.files)):
    n=rom.filenames.filenameOf(i)
    if n and re.search(r"sc2/f_(cdemo|rend)\d+\.dat$",n):
        d=rom.getFileByName(n)
        open(os.path.join(out,os.path.basename(n)),"wb").write(d)
        print(n,len(d),d[:16].hex())
print("done")
