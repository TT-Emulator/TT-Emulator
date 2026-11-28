# 历史版本

2026-11-28 整理时，把项目根目录的旧 `RetroTool_*.exe`、隐藏的崩溃副本、`RetroTool.exe.bak`
按版本/构建时间归档到这里。

## 命名

```text
v0.8-2026-11-28-1700\RetroTool.exe
v0.8-2026-11-28-1325-CD10181C\RetroTool.exe
v0.8-2026-11-28-...-crash\RetroTool.exe
v0.7-2026-10-30\RetroTool.exe
```

- `v0.8`：README 里的当前主版本号（旧构建都还是 0.8 系列）；
- 时间：构建/备份时间；
- `CDxxxx`/`crash`：原文件名里的标识或隐藏崩溃副本；
- 每个目录里的 `版本信息.txt` 记录**原始文件名、大小、SHA-256、原修改时间**。

## 回滚

- 2026-11-29：根目录又发现 3 个**隐藏**的 `GUID_RetroTool.exe`（Windows/杀软替换运行中 exe 时留下的临时副本），
  已归档到 `v0.8-2026-11-28-231920`、`v0.8-2026-11-28-232427`、`v0.8-2026-11-28-234958`；
  清单见 `..\notes\organize-temp-exes-20261129.tsv`。以后检查根目录必须用 `Get-ChildItem -Force`，不能漏掉隐藏文件。

把对应目录里的 `RetroTool.exe` 复制回项目根目录即可。回滚前先备份当前根目录的
`RetroTool.exe`（可以新建一个 `v0.8-<时间>-manual` 目录）。

## 索引

完整移动清单（原路径 → 新路径 + 哈希）：

```text
..\notes\organize-history-20261128.tsv
```

`LinkV2-2026-11-01` 是整理前整个 LinkV2 旧工程副本，不是单个 exe。
