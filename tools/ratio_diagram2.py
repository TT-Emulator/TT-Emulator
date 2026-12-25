from PIL import Image, ImageDraw, ImageFont
font=ImageFont.truetype(r"C:\Windows\Fonts\msyh.ttc", 18)
small=ImageFont.truetype(r"C:\Windows\Fonts\msyh.ttc", 15)
s=2
W,H,gap=256,192,88
img=Image.new("RGB",(W*s,(H*2+gap)*s+70),(24,24,28)); d=ImageDraw.Draw(img)
def box(x,y,w,h,fill,text):
    d.rectangle([x*s,y*s,(x+w)*s,(y+h)*s],fill=fill,outline=(210,210,210))
    d.text((x*s+10,y*s+10),text,font=font,fill=(255,255,255))
box(0,0,256,192,(70,110,170),"NDS 上屏 256×192 (4:3)")
d.rectangle([0,192*s,256*s,(192+gap)*s],fill=(38,41,46))
d.text((16,192*s+gap*s//2-12),"转轴间隙 21mm ≈ 88px（真机）",font=small,fill=(235,235,235))
box(0,192+gap,256,192,(70,110,170),"NDS 下屏 256×192 (4:3)")
d.text((16,(192*2+gap)*s+16),"上下屏等大；间距/屏高 = 88/192 ≈ 0.458",font=small,fill=(220,220,220))
img.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\nds-ratio.png")

s2=2
img2=Image.new("RGB",(400*s2,480*s2+70),(24,24,28)); d2=ImageDraw.Draw(img2)
d2.rectangle([0,0,400*s2,240*s2],fill=(70,110,170),outline=(210,210,210))
d2.text((10,10),"3DS 上屏 400×240 (5:3)  76.8mm",font=font,fill=(255,255,255))
x=40
d2.rectangle([x*s2,240*s2,(x+320)*s2,480*s2],fill=(70,110,170),outline=(210,210,210))
d2.text((x*s2+8,240*s2+8),"3DS 下屏 320×240 (4:3)  61.44mm",font=font,fill=(255,255,255))
d2.text((10,480*s2+16),"下屏宽 = 上屏 80%（61.44/76.8），左右各留 40px",font=small,fill=(220,220,220))
img2.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\threeds-ratio.png")
print("ok")
