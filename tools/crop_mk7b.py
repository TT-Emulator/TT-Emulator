from PIL import Image
im=Image.open(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-window.png").convert("RGB")
print(im.size)
c=im.crop((140,930,1330,1840)); c.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-bottom-crop.png")
# 放大对话框文字（2x nearest）
t=im.crop((260,1180,1220,1520)).resize((960*2,340*2),Image.NEAREST)
t.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-bottom-zoom.png")
# 上屏 logo 放大
l=im.crop((80,150,1360,520)).resize((1280,370),Image.NEAREST)
l.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-top-zoom.png")
print("ok")
