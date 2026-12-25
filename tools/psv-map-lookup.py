"""按 RVA 在 MSVC .map 里找最近的符号。
用法: python map_lookup.py <map文件> <十六进制RVA> [附近符号数]
注意：map 里 section 1(.text) 的 RVA 起点通常是 0x1000。
"""
import sys, re

path = sys.argv[1]
rva = int(sys.argv[2], 16)
near = int(sys.argv[3]) if len(sys.argv) > 3 else 6

sec_rva = {1: 0x1000, 2: 0x2000}
pat = re.compile(r'^\s+([0-9a-fA-F]{4}):([0-9a-fA-F]{8})\s+(\S+)')

rows = {1: [], 2: []}
with open(path, 'r', errors='replace') as f:
    for line in f:
        m = pat.match(line)
        if not m:
            continue
        sec = int(m.group(1), 16)
        if sec not in rows:
            continue
        off = int(m.group(2), 16)
        rows[sec].append((off, m.group(3)))

for sec, entries in rows.items():
    if not entries:
        continue
    base = sec_rva.get(sec, 0x1000)
    target = rva - base
    entries.sort()
    best = None
    for off, sym in entries:
        if off <= target:
            best = (off, sym)
        else:
            break
    if best is None or target - best[0] > 0x40000:
        continue
    print("section %d: target offset=0x%x" % (sec, target))
    print("  最近符号: %s  (offset=0x%x, 距 +0x%x)" % (best[1], best[0], target - best[0]))
    idx = entries.index(best)
    lo = max(0, idx - near)
    hi = min(len(entries), idx + near + 1)
    print("  附近:")
    for off, sym in entries[lo:hi]:
        mark = " <== " if off == best[0] else "      "
        print("    %08x %s%s" % (off, sym, mark))
