#!/usr/bin/env python3
"""Recompute the machine-checkable WFC evidence claims from the committed raw files."""

from __future__ import annotations

import datetime as dt
import hashlib
import re
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent
TZ = dt.timezone(dt.timedelta(hours=8))  # Asia/Shanghai, the timezone of the capture
problems: list[str] = []

# Git does not preserve working-tree mtimes. frame-mtime.tsv records the original file
# mtimes (Unix ns, UTC+8 text) copied with metadata before this evidence was committed.
MTIME_NS: dict[str, int] = {}
for row in (ROOT / "frame-mtime.tsv").read_text(encoding="utf-8").splitlines()[1:]:
    dirname, filename, mtime_ns, _human = row.split("\t")
    MTIME_NS[f"{dirname}/{filename}"] = int(mtime_ns)


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def recorded_ts(path: Path) -> float:
    return MTIME_NS[path.relative_to(ROOT).as_posix()] / 1_000_000_000


def when(path: Path) -> str:
    return dt.datetime.fromtimestamp(recorded_ts(path), TZ).strftime("%Y-%m-%d %H:%M:%S.%f")[:-3]


def frames(name: str) -> list[tuple[int, Path]]:
    found = []
    for p in (ROOT / name).glob("raw-*.png"):
        m = re.fullmatch(r"raw-(\d+)\.png", p.name)
        if m:
            found.append((int(m.group(1)), p))
    return sorted(found)


def require(condition: bool, message: str) -> None:
    if not condition:
        problems.append(message)
        print("FAIL:", message)


print("Evidence root:", ROOT)
print("Timezone for timestamp formatting: UTC+08:00")
print("Timing source: recorded original mtimes in frame-mtime.tsv (not checkout mtimes)")
print("\n== Raw frame sets ==")
expected_counts = {
    "gui-auto9-frames": 189,
    "gui-auto10-frames": 252,
    "gui-dualA-frames": 291,
    "gui-dualB-frames": 170,
}
cadence = {
    "gui-auto9-frames": 30,
    "gui-auto10-frames": 30,
    "gui-dualA-frames": 60,
    "gui-dualB-frames": 60,
}
frame_sets = {}
for name, expected in expected_counts.items():
    items = frames(name)
    frame_sets[name] = items
    numbers = [n for n, _ in items]
    hashes = {sha(p) for _, p in items}
    dims = {struct.unpack(">II", p.read_bytes()[16:24]) for _, p in items}
    require(len(items) == expected, f"{name}: expected {expected} frames, found {len(items)}")
    require(all(b - a == cadence[name] for a, b in zip(numbers, numbers[1:])),
            f"{name}: frame numbers are not a {cadence[name]}-frame cadence")
    require(dims == {(256, 384)}, f"{name}: unexpected PNG dimensions {dims}")
    require(all(p.relative_to(ROOT).as_posix() in MTIME_NS for _, p in items),
            f"{name}: missing recorded mtimes")
    print(f"{name}: count={len(items)}, dump_interval={cadence[name]} frames, first={items[0][1].name} @ {when(items[0][1])}, "
          f"last={items[-1][1].name} @ {when(items[-1][1])}, unique_hashes={len(hashes)}, dims={dims}")

print("\n== Key frames (SHA-256 prefixes) ==")
key_frames = [
    ("gui-auto9-frames", "raw-004740.png", "4a989863a0d8e0af", "Wi-Fi ID saved to Game Card"),
    ("gui-auto10-frames", "raw-006300.png", "d6139c362040c936", "Searching / REGIONAL"),
    ("gui-auto10-frames", "raw-006660.png", "3637497685a922f3", "Searching / REGIONAL"),
    ("gui-dualA-frames", "raw-003240.png", "d6139c362040c936", "first REGIONAL search frame cited by handoff"),
    ("gui-dualA-frames", "raw-017160.png", "b55d64faa553ff63", "11:29:00 checkpoint / Searching"),
    ("gui-dualA-frames", "raw-017460.png", "b55d64faa553ff63", "last saved A frame"),
    ("gui-dualB-frames", "raw-003360.png", "d6139c362040c936", "first REGIONAL search frame cited by handoff"),
    ("gui-dualB-frames", "raw-009900.png", "b55d64faa553ff63", "11:29:00 checkpoint / Searching"),
    ("gui-dualB-frames", "raw-010200.png", "b55d64faa553ff63", "last saved B frame"),
]
for dirname, filename, prefix, label in key_frames:
    p = ROOT / dirname / filename
    digest = sha(p)
    require(digest.startswith(prefix), f"{dirname}/{filename}: hash prefix differs, got {digest[:16]}")
    print(f"{dirname}/{filename}: sha256={digest[:16]}… @ {when(p)} | {label}")

print("\n== Core logs: WFC/libslirp events ==")
for filename, expected_packets in [("gui-auto10-core.txt", 133), ("gui-dualA-core.txt", 152)]:
    text = (ROOT / filename).read_text(encoding="utf-8", errors="replace")
    packets = text.count("slirp: response packet")
    indirect = text.count("Initialized indirect-mode Wi-fi support")
    flushed = text.count("Flushed 2304-byte WFC settings")
    times = re.findall(r"^(\d\d:\d\d:\d\d\.\d+).*slirp: response packet", text, flags=re.M)
    require(packets == expected_packets, f"{filename}: expected {expected_packets} slirp responses, found {packets}")
    require(indirect >= 1, f"{filename}: missing indirect-mode Wi-Fi initialization")
    require(flushed >= 1, f"{filename}: missing flushed WFC settings")
    print(f"{filename}: bytes={(ROOT / filename).stat().st_size}, slirp_response_packet={packets}, "
          f"indirect_init={indirect}, flushed_wfc_settings={flushed}, response_time_range={times[0]}..{times[-1]}")

print("\n== Distinct synthetic test profiles ==")
settings_hashes: dict[str, str] = {}
for p in sorted((ROOT / "profile-wfcsettings").glob("*_wfcsettings.bin")):
    settings_hashes[p.name] = sha(p)
    require(p.stat().st_size == 2304, f"{p.name}: expected 2304-byte WFC settings, got {p.stat().st_size}")
    print(f"{p.name}: {p.stat().st_size} bytes, sha256={settings_hashes[p.name]}")
require(len(set(settings_hashes.values())) == 3, "the three test profile WFC settings are not distinct")

print("\n== Dual-instance overlap from raw frame timestamps ==")
a_first = dict(frame_sets["gui-dualA-frames"])[3240]
b_first = dict(frame_sets["gui-dualB-frames"])[3360]
a_last = frame_sets["gui-dualA-frames"][-1][1]
b_last = frame_sets["gui-dualB-frames"][-1][1]
overlap = min(recorded_ts(a_last), recorded_ts(b_last)) - max(recorded_ts(a_first), recorded_ts(b_first))
require(overlap > 0, "no positive dual-instance overlap")
print(f"A first search raw-003240 @ {when(a_first)}; B first search raw-003360 @ {when(b_first)}")
print(f"A last saved raw-{frame_sets['gui-dualA-frames'][-1][0]:06d} @ {when(a_last)}; "
      f"B last saved raw-{frame_sets['gui-dualB-frames'][-1][0]:06d} @ {when(b_last)}")
print(f"Overlap between these saved endpoints: {overlap:.3f} s")

# These sample windows begin/end at the recorded raw frame mtimes 11:28:26..11:29:00 (UTC+8)
# quoted in the handoff. Rates from recorded file mtimes are a different measurement from the handoff's
# internal frame counter; both show ~60 fps and may differ by a fraction of a frame.
start_window = dt.datetime(2026, 12, 23, 11, 28, 26)
end_window = dt.datetime(2026, 12, 23, 11, 29, 0)
print("\n== Frame cadence from saved raw PNG mtimes (11:28:26..11:29:00 UTC+8) ==")
for name in ["gui-dualA-frames", "gui-dualB-frames"]:
    items = frame_sets[name]
    selected = []
    for n, p in items:
        t = dt.datetime.fromtimestamp(recorded_ts(p), TZ).replace(tzinfo=None)
        if start_window <= t <= end_window:
            selected.append((n, p))
    require(len(selected) >= 2, f"{name}: no frames found in the cadence window")
    dt_seconds = recorded_ts(selected[-1][1]) - recorded_ts(selected[0][1])
    index_delta = selected[-1][0] - selected[0][0]
    rate = index_delta / dt_seconds
    print(f"{name}: raw-{selected[0][0]:06d}..raw-{selected[-1][0]:06d}, "
          f"{len(selected)} PNG samples, index_delta={index_delta}, dt={dt_seconds:.3f}s, fps={rate:.3f}")
    require(58.0 <= rate <= 61.0, f"{name}: cadence {rate:.3f} outside ~60-fps range")

print("\n== Tested binaries (hash manifest; binaries are not in Git) ==")
manifest = (ROOT / "tested-binary-sha256.txt").read_text(encoding="utf-8").splitlines()
for line in manifest:
    digest, rest = line.split("  ", 1)
    require(re.fullmatch(r"[0-9a-f]{64}", digest) is not None and len(digest) == 64, "bad binary hash line: " + line)
    require("RetroTool_WFC.exe" in rest or "melondsds_libretro.dll" in rest or "RetroToolNdsWifiService.exe" in rest or "RetroTool.exe" in rest, "unexpected binary in manifest: " + line)
    print(line)

print("\n== Honest boundary ==")
print("PASS only means the saved artifacts are internally consistent with the recorded WFC search-page observations.")
print("No raw frame, core log, or profile here shows a matched opponent, car/track selection, a race, or 1x game timing.")
print("The shared per-profile A log's saved response packets end earlier than the raw-frame run; B has no separate saved core log. "
      "core-log-slice-112400-112906.txt is a time slice of the shared core.log, not a complete per-process log.")

if problems:
    print(f"\nRESULT: FAIL ({len(problems)} problem(s))")
    sys.exit(1)
print("\nRESULT: PASS (all recomputed evidence checks consistent)")
