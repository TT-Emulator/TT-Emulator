import os
from PIL import Image, ImageDraw
src=r"C:\Users\wxj85\Desktop\RetroTool\_scratch\icons-src"
files=["msx-a.jpg","msx-b.jpg","neogeo-fl.jpg","ngp-fl.jpg","ws-fl.jpg","x68-fl.jpg"]
cell=260
sheet=Image.new("RGB",(cell*3,cell*2),(246,247,249))
d=ImageDraw.Draw(sheet)
for i,f in enumerate(files):
    p=os.path.join(src,f)
    if not os.path.exists(p): continue
    im=Image.open(p).convert("RGB"); im.thumbnail((cell-10,cell-30))
    x=(i%3)*cell+(cell-im.width)//2; y=(i//3)*cell+6
    sheet.paste(im,(x,y)); d.text(((i%3)*cell+8,(i//3)*cell+cell-22),f,fill=(30,30,30))
sheet.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\icons-raw-candidates.png")
print("ok")
