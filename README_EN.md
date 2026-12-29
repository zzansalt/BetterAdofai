# [DOWNLOAD](https://github.com/zzansalt/BetterAdofai/releases/download/v1.0.3/BetterAdofai-v1.0.3.zip)

# BetterAdofai

[한국어](./README.md) | **English**

An all-in-one mod for *A Dance of Fire and Ice*

[변경 내역 (한국어)](./CHANGELOG.md) · [Changelog (English)](./CHANGELOG_EN.md) · [Releases](https://github.com/zzansalt/BetterAdofai/releases)

---

## Features

### Gameplay
- **Auto Retry**: Automatically restarts upon failing without pressing a key
- **Quick Restart**: Immediately restarts when pressing the bound hotkey

---

### Display

#### Metrics
- **Unified Position & Size Editor** overlay
  - Drag-to-move, auto-alignment snapping, and corner-handle / mouse-wheel resizing for metric items, Combo Counter, Judgement Counter, and fixed-width Progress Bar
- **Inline Partial Color**: `{#RRGGBB}text{/}` tag
- **Conditional Color Rules**: Dynamically recolor an entire item or specific text based on metric values and game events

##### Supported Metrics
- Progress · Accuracy · X-Accuracy · Song Time · Best
- Attempts · Total Attempts · Tile BPM (TBPM) · Current BPM
- KPS · TPS · FPS · Tiles · Combo

##### Supported Placeholders

| Category | Placeholders |
| --- | --- |
| Progress / Records | `{progress}`, `{best}`, `{attempt}`, `{full_attempt}`, `{combo}`, `{max_combo}`, `{tile}`, `{tiles}`, `{remain}` |
| Accuracy | `{acc}`, `{xacc}` |
| Time | `{time}`, `{time_ms}`, `{length}`, `{remain_time}` |
| BPM / Speed | `{bpm}` (Song), `{tbpm}` (Tile BPM), `{cbpm}` (Current BPM), `{speed}` |
| Performance / Input | `{kps}`, `{tps}`, `{fps}` |
| Format / Color | `{name..N}` (0–5 decimals), `{#RRGGBB}text{/}` (inline color) |

#### Judgement Counter
- Displays per-judgement counts beneath the bottom judgement bar

#### Combo
- Tracks consecutive `Perfect` or `X-Perfect` combos
- Progress-based gradient that shifts color according to overall level tile progress

#### Progress Bar
- Displays progress by Tile or Song Time
- Solid / gradient fill, **Checkpoint Markers**, and **Best Progress Pin**

---

### Replay `BETA`
- Automatic run saving and manual save hotkey
- Replay Hub (playback, timeline, tile-by-tile stepping, speed control, free camera, ghost overlay, two-run comparison)
- `YouTubeStream` mod level support
- `FFmpeg`-based video export and data export

---

### Debug
- **Game Accuracy Correction**: Corrects missing internal accuracy calculations directly in-game (experimental)

---

### General & Customization
- **HSV Color Picker**: Inline color picker with persistent 6-slot recent color history across all color settings

---

## Installation

1. Install [Unity Mod Manager](https://github.com/newman55/unity-mod-manager/releases/download/0.34.2/UnityModManagerInstaller.zip).
2. Download the latest `BetterAdofai-v*.zip` from [Releases](https://github.com/zzansalt/BetterAdofai/releases).
3. Launch UMM.
4. Drag and drop the `.zip` file onto the **Mods** tab in UMM to install it.
5. Launch the game.

---

## License

- **BetterAdofai**: [MIT License](./LICENSE.txt) — Copyright (c) 2026 zzansalt
- **Bundled Fonts**:
  - *Cafe24 Ssurround* by Cafe24 Corp. (`SIL Open Font License 1.1`) — [OFL-Cafe24Ssurround.txt](./BetterAdofai/Font/OFL-Cafe24Ssurround.txt)
  - *Maplestory* by NEXON Korea Corp. — [LICENSE-Maplestory.txt](./BetterAdofai/Font/LICENSE-Maplestory.txt)
