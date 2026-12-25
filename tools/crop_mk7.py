from PIL import Image
p=r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-window.png"
im=Image.open(p).convert("RGB")
w,h=im.size
print("size",w,h)
# 找画面区域：窗口边框内、菜单下方；粗略按整幅帧缩放到内容区
# 直接裁下屏对话框文字区域（按截图坐标估算）
crop=im.crop((200,720,1250,1200))
crop.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\mk7-bottom-crop.png")
print("saved",crop.size)
