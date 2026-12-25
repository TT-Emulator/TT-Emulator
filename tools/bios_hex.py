import os,binascii
d=r"C:\Users\wxj85\Desktop\RetroTool\system"
for f in ["bios7.bin","bios9.bin","firmware.bin","gba_bios.bin"]:
    p=os.path.join(d,f)
    b=open(p,"rb").read(32)
    print(f, os.path.getsize(p), binascii.hexlify(b[:16]).decode(), repr(b[:8]))
