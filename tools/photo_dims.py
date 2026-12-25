from PIL import Image
for p in [r"C:\Users\wxj85\Desktop\RetroTool\_scratch\icons-src\3ds.png",
          r"C:\Users\wxj85\Desktop\RetroTool\_scratch\icons-src\3ds.jpg"]:
    try:
        im=Image.open(p); print(p, im.size, im.mode)
    except Exception as e: print("ERR",p,e)
