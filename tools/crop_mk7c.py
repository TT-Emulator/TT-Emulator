from PIL import Image
im=Image.open(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-integer.png").convert("RGB")
im.crop((250,1150,1230,1530)).resize((980*2,380*2),Image.NEAREST).save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-integer-zoom.png")
print("ok")
