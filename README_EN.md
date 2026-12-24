# [DOWNLOAD](https://github.com/zzansalt/BetterAdofai/releases/download/v1.0.1/BetterAdofai-v1.0.1.zip)

# BetterAdofai

[한국어](./README.md) | **English**

An all-in-one mod for *A Dance of Fire and Ice*

[변경 내역 (한국어)](./CHANGELOG.md) · [Changelog (English)](./CHANGELOG_EN.md) · [Releases](https://github.com/zzansalt/BetterAdofai/releases)

---

## Features

### Gameplay
- **Auto Retry**: Automatically restarts upon failing
- **Quick Restart**: Immediately restarts when pressing the bound hotkey

---

### Display

#### Metrics
- **Position & Size Editor** overlay
  - Drag to move and resize via corner handle or mouse wheel

##### Supported Metrics
- Progress
- Accuracy
- X-Accuracy
- Song Time
- Best
- Attempts
- Total Attempts
- Tile BPM (TBPM)
- Current BPM
- KPS
- FPS
- Tiles

##### Supported Placeholders

| Category | Placeholders |
| --- | --- |
| Progress / Records | `{progress}`, `{best}`, `{attempt}`, `{full_attempt}`, `{tile}`, `{tiles}`, `{remain}` |
| Accuracy | `{acc}`, `{xacc}` |
| Time | `{time}`, `{time_ms}`, `{length}`, `{remain_time}` |
| BPM / Speed | `{bpm}` (Song), `{tbpm}` (Tile BPM), `{cbpm}` (Current BPM), `{speed}` |
| Performance / Input | `{kps}`, `{fps}` |

---

#### Judgement Counter
- Displays counts for 9 judgements beneath the bottom judgement bar (`Miss`, `Late!!`, `Late!`, `Late`, `Perfect`, `Early`, `Early!`, `Early!!`, `Overload`)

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
- **Bundled Font**: *Cafe24 Ssurround* by Cafe24 Corp. (`SIL Open Font License 1.1`)  
  Full text is available in [OFL-Cafe24Ssurround.txt](./BetterAdofai/Font/OFL-Cafe24Ssurround.txt).
