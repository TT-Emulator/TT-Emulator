import os, hashlib
from PIL import Image
src=r"C:\Users\wxj85\Desktop\RetroTool\_scratch\icons-src"
for f in ["x68-fl.jpg","x68-X68000EXPERT2.jpg","x68-X68000ACEHD.jpg","x68-ace.jpg"]:
    p=os.path.join(src,f)
    if os.path.exists(p):
        im=Image.open(p)
        print(f, im.size, hashlib.md5(open(p,"rb").read()).hexdigest()[:10])
