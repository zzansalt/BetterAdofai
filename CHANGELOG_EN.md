# Changelog

[한국어](./CHANGELOG.md) | **English**

---

## [v1.0.2](https://github.com/zzansalt/BetterAdofai/releases/tag/v1.0.2) - 2026-12-25

### New

- **Debug**
  - Added a Debug section for experimental features (with a warning banner and per-feature ON/OFF toggles)
  - Game Accuracy Correction: Corrects missing internal accuracy calculations and applies them directly to the game (OFF by default)

- **Extended Font Support**
  - Added loading for system and user-installed (`HKCU`) fonts on the PC
  - Added support for Windows GDI session fonts (`AddFontResource`-based fonts) with Korean/English name display, search, and automatic temp-file cleanup on exit

### Improved

- **Font Loading & List Performance**
  - Switched font scanning to run on demand via the **Load Installed Fonts** button to eliminate the initial settings window delay
  - Added virtualized scrolling to the font picker list

### Fix

- **Display Module**
  - Applied dynamic spacing to the Judgement Counter to prevent excessive gaps or overlapping when digit counts grow
  - Fixed mismatched Accuracy / X-Accuracy after checkpoint reloads by correcting it inside Display
  - Fixed an exception from `levelData.Hash` that prevented Display from showing when playtesting editor levels with empty metadata
  - Fixed 0-hit accuracy getting stuck at `0.00%` or stale values before the first hit
  - Buffered numeric input fields so partial or negative values (e.g., `-`) can be typed cleanly

- **Gameplay Module**
  - Blocked Quick Restart / Auto Retry during clear screens, cutscenes, and overlay layout editing, and extended the auto-start timeout

- **Fonts & Core**
  - Assigned unique names to file-loaded fonts and replaced the fixed GDI preview cap with an LRU cache so font list items render in their own font styles
  - Cached failed `TMP_FontAsset` lookups to avoid repeated hitches
  - Normalized `v`-prefixed version strings in `UpdateChecker` for accurate comparisons

## [v1.0.1](https://github.com/zzansalt/BetterAdofai/releases/tag/v1.0.1) - 2026-12-24

### New

- **Gameplay Module**
  - Auto Retry: Automatically restarts upon failing.
  - Quick Restart: Immediately restarts when your bound restart hotkey is pressed.

- **Display Module**
  - Added Judgement Counter

### Improved

- **UI Improvements**
  - Replaced Display sub-tabs (Metrics / Judgement Counter) with a full-width segmented control
  - Reduced nested boxes and improved contrast between surfaces, titles, and descriptions for better readability
  - Highlighted the Custom button in the preset list to stand out


## [v1.0.0](https://github.com/zzansalt/BetterAdofai/releases/tag/v1.0.0) - 2026-12-23

- **Display Module**
  - Supported metrics:
    - Progress
    - Accuracy
    - X-Accuracy
    - Song Time
    - Best
    - Attempts
    - Total Attempts
    - Current BPM
    - Tile BPM (TBPM)
    - KPS
    - FPS
    - Tiles
  - **Position & Size Editor** overlay: easily adjust position and size by dragging, not just by entering coordinates
