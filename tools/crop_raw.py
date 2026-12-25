from PIL import Image
im=Image.open(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-raw-frame.png").convert("RGB")
print(im.size)
# 下屏 320x240 位于 (40,240)-(360,480)
bot=im.crop((40,240,360,480))
bot.resize((320*4,240*4),Image.NEAREST).save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-raw-bottom-zoom.png")
bot.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-raw-bottom.png")
print("ok")
