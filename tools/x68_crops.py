import os, numpy as np
from collections import deque
from PIL import Image, ImageDraw
src=r"C:\Users\wxj85\Desktop\RetroTool\_scratch\icons-src"
def remove_bg(im, tol=28):
    a=np.asarray(im.convert("RGB")).astype(np.int16); h,w,_=a.shape
    corners=np.array([a[0,0],a[0,w-1],a[h-1,0],a[h-1,w-1]],dtype=np.int16)
    bg=np.median(corners,axis=0); near=np.sqrt(((a-bg)**2).sum(axis=2))<tol
    vis=np.zeros((h,w),bool); q=deque()
    for x in range(w):
        for y in (0,h-1):
            if near[y,x] and not vis[y,x]: vis[y,x]=True; q.append((y,x))
    for y in range(h):
        for x in (0,w-1):
            if near[y,x] and not vis[y,x]: vis[y,x]=True; q.append((y,x))
    while q:
        y,x=q.popleft()
        for dy,dx in ((1,0),(-1,0),(0,1),(0,-1)):
            ny,nx=y+dy,x+dx
            if 0<=ny<h and 0<=nx<w and not vis[ny,nx] and near[ny,nx]: vis[ny,nx]=True; q.append((ny,nx))
    alpha=np.where(vis,0,255).astype(np.uint8)
    return Image.fromarray(np.dstack([np.asarray(im.convert("RGB")),alpha]),"RGBA")
variants=[("x68-fl.jpg",(0,0,430,420)),("x68-fl.jpg",(0,0,500,330)),("x68-ace.jpg",(180,0,760,430))]
cell=260; sheet=Image.new("RGB",(cell*len(variants),cell),(246,247,249)); d=ImageDraw.Draw(sheet)
for i,(f,box) in enumerate(variants):
    im=Image.open(os.path.join(src,f)).convert("RGB").crop(box)
    im=remove_bg(im)
    bb=im.split()[3].getbbox()
    if bb: im=im.crop(bb)
    im.thumbnail((cell-20,cell-40)); sheet.paste(im,(i*cell+10,10),im)
    d.text((i*cell+8,cell-20),f"{f} {box}",fill=(20,20,20))
sheet.save(r"C:\Users\wxj85\Desktop\RetroTool\_scratch\icons-x68-crops.png"); print("ok")
