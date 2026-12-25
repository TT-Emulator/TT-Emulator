import os
from PIL import Image, ImageDraw
src=r"C:\Users\wxj85\Desktop\RetroTool\_scratch\icons-src"
files=["msx-b.jpg","x68-fl.jpg","x68-ace.jpg"]
cell=300
sheet=Image.new("RGB",(cell*3,cell),(246,247,249)); d=ImageDraw.Draw(sheet)
for i,f in enumerate(files):
    p=os.path.join(src,f)
    if not os.path.exists(p): continue
    im=Image.open(p).convert("RGB"); im.thumbnail((cell-10,cell-30))
    sheet.paste(im,(i*cell+(cell-im.width)//2,6)); d.text((i*cell+8,cell-22),f,fill=(30,30,30))
sheet.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\icons-raw-candidates2.png"); print("ok")
