from PIL import Image, ImageDraw
w,h=1920,1080
im=Image.new("RGB",(w,h))
d=ImageDraw.Draw(im)
for y in range(h):
    t=y/h
    d.line([(0,y),(w,y)], fill=(int(20+60*t), int(30+90*t), int(90+120*t)))
d.ellipse([w*0.55,h*0.1,w*0.95,h*0.5], fill=(240,170,90))
d.rectangle([0,h*0.72,w,h], fill=(40,90,60))
im.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\bg-test.png")
print("bg ok")
