from PIL import Image
im=Image.open(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-window.png").convert("RGB")
w,h=im.size
def span(y):
    xs=[x for x in range(w) if sum(im.getpixel((x,y)))>40]
    return (min(xs),max(xs),max(xs)-min(xs)+1) if xs else None
print("top row 500:",span(500))
print("bottom row 1300:",span(1300))
print("bottom row 1600:",span(1600))
