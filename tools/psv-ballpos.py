"""提取 VitaPong 球的归一化中心。
关键：中间虚线每一段的尺寸和球完全一样（63x63），只能靠"不在虚线那一列"来区分。
用法: python ballpos.py <目录> <起始秒> <结束秒>
"""
import sys, os
from collections import deque
from PIL import Image
import numpy as np

d = sys.argv[1]
a = int(sys.argv[2])
b = int(sys.argv[3])

def ball(path):
    arr = np.asarray(Image.open(path).convert("L"))
    h, w = arr.shape
    mask = arr >= 200
    seen = np.zeros_like(mask)
    found = []
    ys, xs = np.nonzero(mask)
    for sy, sx in zip(ys, xs):
        if seen[sy, sx]:
            continue
        q = deque([(sy, sx)])
        seen[sy, sx] = True
        n = 0
        minx = maxx = sx
        miny = maxy = sy
        while q:
            cy, cx = q.popleft()
            n += 1
            if cx < minx: minx = cx
            if cx > maxx: maxx = cx
            if cy < miny: miny = cy
            if cy > maxy: maxy = cy
            for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                ny, nx = cy + dy, cx + dx
                if 0 <= ny < h and 0 <= nx < w and mask[ny, nx] and not seen[ny, nx]:
                    seen[ny, nx] = True
                    q.append((ny, nx))
        bw = maxx - minx + 1
        bh = maxy - miny + 1
        if not (3000 <= n <= 5000):
            continue
        if not (0.7 <= bw / float(bh) <= 1.4):
            continue
        cx0 = (minx + maxx) / 2.0
        if abs(cx0 - 1481.0) < 60:      # 中间虚线那一列
            continue
        if maxy > h * 0.95 or miny < h * 0.07:
            continue
        found.append((cx0 / w, ((miny + maxy) / 2.0) / h, n))
    return found

for sec in range(a, b + 1):
    p = os.path.join(d, "t%03d.png" % sec)
    if not os.path.exists(p):
        continue
    f = ball(p)
    if not f:
        print("t=%03d  no-ball" % sec)
    elif len(f) > 1:
        print("t=%03d  AMBIGUOUS %s" % (sec, f))
    else:
        print("t=%03d  x=%.4f y=%.4f  area=%d" % (sec, f[0][0], f[0][1], f[0][2]))
