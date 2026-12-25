"""比较读档前后截图。用「差异像素数」（阈值 40）而不是平均差，因为球只占几百个像素。
用法: python shot_compare.py <目录> <参照秒> <比较起点> <比较终点>
"""
import sys, os
from PIL import Image
import numpy as np

d = sys.argv[1]
ref = int(sys.argv[2])
a = int(sys.argv[3])
b = int(sys.argv[4])

def load(sec):
    p = os.path.join(d, "t%03d.png" % sec)
    if not os.path.exists(p):
        return None
    return np.asarray(Image.open(p).convert("L"), dtype=np.int16)

r = load(ref)
if r is None:
    print("missing ref t%03d" % ref)
    sys.exit(1)

rows = []
for sec in range(a, b + 1):
    im = load(sec)
    if im is None:
        continue
    diff = np.abs(im - r)
    rows.append((int((diff > 40).sum()), float(diff.mean()), sec))

print("参照 t=%03d；差异像素数（阈值40）从小到大：" % ref)
for cnt, mean, sec in sorted(rows):
    print("  t=%03d  diffpx=%7d  meandiff=%6.3f" % (sec, cnt, mean))
