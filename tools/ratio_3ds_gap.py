from PIL import Image, ImageDraw, ImageFont
font=ImageFont.truetype(r"C:\Windows\Fonts\msyh.ttc", 18)
small=ImageFont.truetype(r"C:\Windows\Fonts\msyh.ttc", 15)
s=2; w,h=400,480; gap=56
img=Image.new("RGB",(w*s,(h+gap)*s+70),(24,24,28)); d=ImageDraw.Draw(img)
d.rectangle([0,0,w*s,240*s],fill=(70,110,170),outline=(210,210,210))
d.text((10,10),"3DS 上屏 400×240 (5:3) 76.8mm",font=font,fill=(255,255,255))
d.rectangle([0,240*s,w*s,(240+gap)*s],fill=(38,41,46))
d.text((16,240*s+gap*s//2-12),"转轴间隙 56px（约 10.8mm）",font=small,fill=(235,235,235))
x=40
d.rectangle([x*s,(240+gap)*s,(x+320)*s,(480+gap)*s],fill=(70,110,170),outline=(210,210,210))
d.text((x*s+8,(240+gap)*s+8),"3DS 下屏 320×240 (4:3) 61.44mm",font=font,fill=(255,255,255))
d.text((10,(480+gap)*s+16),"下屏宽 = 上屏 80%；间隙与 NDS 的 88px 分开",font=small,fill=(220,220,220))
img.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\threeds-ratio-gap.png")
print("ok")
