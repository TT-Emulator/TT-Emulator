from PIL import Image, ImageDraw
# NDS 比例图
s=2
W,H=256,192
gap=88
img=Image.new("RGB",(W*s,(H*2+gap)*s+80),(24,24,28))
d=ImageDraw.Draw(img)
def box(x,y,w,h,fill,text):
    d.rectangle([x*s,y*s,(x+w)*s,(y+h)*s],fill=fill,outline=(200,200,200))
    d.text((x*s+8,y*s+8),text,fill=(255,255,255))
box(0,0,256,192,(70,110,170),"NDS 上屏 256×192 (4:3)")
box(0,192+gap,256,192,(70,110,170),"NDS 下屏 256×192 (4:3)")
d.rectangle([0,192*s,256*s,(192+gap)*s],fill=(40,44,50))
d.text((10*s+8,192*s+gap*s//2-10),"转轴间隙 21mm ≈ 88px（真机）",fill=(230,230,230))
img.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\nds-ratio.png")
# 3DS 比例图
s2=2
img2=Image.new("RGB",(400*s2,480*s2+40),(24,24,28))
d2=ImageDraw.Draw(img2)
d2.rectangle([0,0,400*s2,240*s2],fill=(70,110,170),outline=(200,200,200))
d2.text((10,10),"3DS 上屏 400×240 (5:3) 76.8mm",fill=(255,255,255))
x=40
d2.rectangle([x*s2,240*s2,(x+320)*s2,480*s2],fill=(70,110,170),outline=(200,200,200))
d2.text((x*s2+8,240*s2+8),"3DS 下屏 320×240 (4:3) 61.44mm",fill=(255,255,255))
d2.text((10,480*s2+6),"下屏宽 = 上屏 80%，左右各留 40px",fill=(230,230,230))
img2.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\threeds-ratio.png")
print("ok")
