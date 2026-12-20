# Commute Layout / 通勤布局分析

- [English](#english) — 1. Features · 2. Install · 3. Limits · 4. Next
- [中文](#中文) — 一、功能 · 二、安装 · 三、局限 · 四、下一步

> Cities: Skylines 1.21.2-f5 (offline / non-Steam build). 城市天际线 1.21.2-f5（离线版）. Self-made, personal use. 自制，个人使用。

## English

**Commute Layout 0.1.0** — Read-only in-game panel showing where the city layout makes commutes long: per building, per district, and an overview.

### 1. Features

- Ctrl+Shift+L opens the panel.
- Per building: share of far-away staff, mean distance, estimated walking hours, nearby stops, advice.
- CSV export.

### 2. Install

Building on section 1, installing is a file copy. Tested on 1.21.2-f5 only.

1. Copy the release folder `CommuteLayout` (dll + CitiesHarmony.API.dll if present) to `%LOCALAPPDATA%\Colossal Order\Cities_Skylines\Addons\Mods\`.
2. Requires the Harmony mod (CitiesHarmony) unless the mod is read-only.
3. Enable it in Content Manager → Mods. All settings are in Options → Mod Settings and apply immediately.

### 3. Limits

- Distances are straight-line × detour factor, not real pathfinding.

### 4. Next

Report issues with the game's `output_log.txt`; the mod logs with its own prefix.

---

## 中文

**通勤布局分析 0.1.0**：只读的游戏内面板，看哪里的布局让通勤变长：按楼、按区、总览三页。

### 一、功能

- Ctrl+Shift+L 打开面板。
- 按楼：住得远的比例、平均距离、估算步行小时、附近站点、建议。
- 可导出 CSV。

### 二、安装

承接上一节，安装就是拷文件。只在 1.21.2-f5 上测过。

1. 把发布包里的 `CommuteLayout` 文件夹（dll，以及附带的 CitiesHarmony.API.dll）拷到 `%LOCALAPPDATA%\Colossal Order\Cities_Skylines\Addons\Mods\`。
2. 需要先装 Harmony（CitiesHarmony），只读类 mod 除外。
3. 在「内容管理器 → 模组」里勾选。设置都在「选项 → 模组设置」，改了立即生效。

### 三、局限

- 距离是直线乘绕路系数，不是真实寻路。

### 四、下一步

遇到问题附上游戏的 `output_log.txt`，本 mod 的日志都带自己的前缀。
