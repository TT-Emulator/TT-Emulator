from PIL import Image
p=r"C:\Users\wxj85\Desktop\RetroTool\_scratch\user-bg.jpg"
im=Image.open(p); print(im.format, im.size, im.mode)
im.load(); print("ok")
