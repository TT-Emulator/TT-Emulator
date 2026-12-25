import os, sys
from collections import deque
import numpy as np
from PIL import Image

SRC = r"C:\Users\wxj85\Desktop\RetroTool\_scratch\icons-src"
OUT = r"C:\Users\wxj85\Desktop\RetroTool\assets\icons"
SHEET = r"C:\Users\wxj85\Desktop\RetroTool\_scratch\icons-photo-sheet.png"

os.makedirs(OUT, exist_ok=True)

ids = ["nes","snes","md","ss","ps","pce","gbc","gba","nds","3ds","psp","psv","neogeo","ngp","ws","msx","x68000"]

SRC_MAP = {"neogeo":"neogeo-fl.jpg","ngp":"ngp-fl.jpg","ws":"ws-fl.jpg","msx":"msx-b.jpg","x68000":"x68-pair.jpg","nds":"nds.jpg"}

def find_src(pid):
    if pid in SRC_MAP:
        p = os.path.join(SRC, SRC_MAP[pid])
        if os.path.exists(p):
            return p
    for ext in (".png",".jpg",".jpeg"):
        p = os.path.join(SRC, pid + ext)
        if os.path.exists(p):
            return p
    return None

def remove_bg(im, tol=32):
    a = np.asarray(im.convert("RGB")).astype(np.int16)
    h, w, _ = a.shape
    corners = np.array([a[0,0], a[0,w-1], a[h-1,0], a[h-1,w-1]], dtype=np.int16)
    bg = np.median(corners, axis=0)
    dist = np.sqrt(((a - bg) ** 2).sum(axis=2))
    near = dist < tol
    visited = np.zeros((h, w), dtype=bool)
    q = deque()
    for x in range(w):
        for y in (0, h - 1):
            if near[y, x] and not visited[y, x]:
                visited[y, x] = True; q.append((y, x))
    for y in range(h):
        for x in (0, w - 1):
            if near[y, x] and not visited[y, x]:
                visited[y, x] = True; q.append((y, x))
    while q:
        y, x = q.popleft()
        for dy, dx in ((1,0),(-1,0),(0,1),(0,-1)):
            ny, nx = y + dy, x + dx
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and near[ny, nx]:
                visited[ny, nx] = True; q.append((ny, nx))
    alpha = np.where(visited, 0, 255).astype(np.uint8)
    return Image.fromarray(np.dstack([np.asarray(im.convert("RGB")), alpha]), "RGBA")

def crop_subject(im):
    bbox = im.split()[3].getbbox()
    if bbox:
        im = im.crop(bbox)
    return im

def pad_square(im, margin=0.06):
    w, h = im.size
    side = int(max(w, h) * (1 + margin * 2))
    canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    canvas.paste(im, ((side - w) // 2, (side - h) // 2), im)
    return canvas

def pixelize(im, size=128, colors=48):
    # 先高质量缩到目标像素网格，再量化成有限色板 —— “高精度像素化”
    im = im.resize((size, size), Image.LANCZOS)
    rgb = im.convert("RGB").quantize(colors=colors, method=Image.MEDIANCUT, dither=Image.NONE).convert("RGB")
    rgb.putalpha(im.split()[3])
    return rgb

results = []
for pid in ids:
    src = find_src(pid)
    if src is None and pid == "msx":
        src = os.path.join(SRC, "msx-a.jpg")
    if src is None:
        print("MISS", pid); continue
    try:
        im = Image.open(src)
        im = remove_bg(im)
        im = crop_subject(im)
        im = pad_square(im)
        im = pixelize(im)
        out = os.path.join(OUT, pid + ".png")
        im.save(out)
        results.append((pid, out, im.size))
        print("OK", pid, os.path.basename(src), im.size)
    except Exception as e:
        print("ERR", pid, e)

# 拼接一张预览图
if results:
    cols = 6
    cell = 170
    rows = (len(results) + cols - 1) // cols
    sheet = Image.new("RGBA", (cols * cell, rows * cell), (246, 247, 249, 255))
    from PIL import ImageDraw, ImageFont
    draw = ImageDraw.Draw(sheet)
    for i, (pid, path, size) in enumerate(results):
        icon = Image.open(path)
        x = (i % cols) * cell
        y = (i // cols) * cell
        sheet.alpha_composite(icon, (x + (cell - size[0]) // 2, y + 8))
        draw.text((x + 8, y + cell - 26), pid, fill=(40, 40, 44, 255))
    sheet.save(SHEET)
    print("sheet", SHEET)
