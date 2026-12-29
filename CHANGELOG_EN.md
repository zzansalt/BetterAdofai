# Changelog

[한국어](./CHANGELOG.md) | **English**

---

## [v1.0.3](https://github.com/zzansalt/BetterAdofai/releases/tag/v1.0.3) - 2026-12-30

### New

- **Replay Module (`BETA`)**
  - Automatic gameplay recording and manual save hotkey support
  - Replay Hub (list, filters, playback, ghost, two-run comparison)
  - Timeline, tile-by-tile stepping, start/end jumps, playback speed, free camera movement, and `YouTubeStream` mod level support
  - `FFmpeg`-based video export and video production data export

- **Display Module**
  - **Combo**: `Perfect` / `X-Perfect` mode selection and multi-stop progress gradient
  - **Progress Bar**: Top/Bottom anchor switching, Tile / Song Time mode, solid / gradient fill, Checkpoint Markers, and Best Progress Pin
  - **Inline Partial Color**: `{#RRGGBB}text{/}` inline color tag
  - **Conditional Color Rules**: Dynamically recolor an entire item or specific text based on metrics (`Accuracy`, `X-Accuracy`, `Progress`, `KPS`, `TPS`, `Current BPM`, `Tile BPM`, `FPS`, `Combo`, `Remaining Tiles`) and events (`New Best`, `Failed`, `Cleared`)
  - **Judgement Counter**: Aligned left (Early) to right (Late) to match the bottom judgement bar, plus `Split X-Perfect`
  - Added `{tps}`, `{combo}`, and `{max_combo}` placeholders

- **Bundled Font & Color Picker**
  - Added *Maplestory Bold* as a second built-in default font
  - Added an inline **HSV Color Picker** and recent color history across all color settings

### Improved

- **Unified Position & Size Editor**
  - Extended drag-to-move, auto-snapping, and resizing support to Combo Counter, Judgement Counter, and Progress Bar
- **Settings UI/UX**
  - Added active (`· ON`) indicators to Display sub-tabs and a collapsible preset picker tray
- **Default Number Format**
  - Removed default decimal places from `KPS`, `Tile BPM`, and `Current BPM` (decimals remain configurable via `{name..N}`)

### Fix

- **Gameplay / Display**
  - Switched to live `scrController.state` checks for reliable fail/clear detection
  - Added an input guard so hotkeys do not trigger while focused on settings input fields
  - Improved Display metric synchronization (`KPS`, song time, etc.) during Replay playback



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
