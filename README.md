# [DOWNLOAD](https://github.com/zzansalt/BetterAdofai/releases/download/v1.0.1/BetterAdofai-v1.0.1.zip)

# BetterAdofai

**한국어** | [English](./README_EN.md)

*A Dance of Fire and Ice*(얼불춤)를 위한 올인원 모드

[변경 내역 (한국어)](./CHANGELOG.md) · [Changelog (English)](./CHANGELOG_EN.md) · [Releases](https://github.com/zzansalt/BetterAdofai/releases)

---

## 주요 기능

### 게임플레이 (Gameplay)
- **자동 재시작**: 사망시 자동으로 재시작
- **빠른 재시작**: 지정한 단축키 입력시 바로 재시작

---

### 디스플레이 (Display)

#### 지표 표시
- **위치 / 크기 편집기** 오버레이
  - 드래그 이동 및 모서리 핸들 / 마우스 휠 크기 조절

##### 지원 지표
- 진행도
- 정확도
- 절대 정확도
- 음악 시간
- 최고 기록
- 시도 횟수
- 전체 시도 횟수
- 타일 BPM
- 체감 BPM
- KPS
- FPS
- 타일

##### 지원 플레이스홀더

| 분류 | 플레이스홀더 |
| --- | --- |
| 진행 / 기록 | `{progress}`, `{best}`, `{attempt}`, `{full_attempt}`, `{tile}`, `{tiles}`, `{remain}` |
| 정확도 | `{acc}`, `{xacc}` |
| 시간 | `{time}`, `{time_ms}`, `{length}`, `{remain_time}` |
| BPM / 속도 | `{bpm}` (곡), `{tbpm}` (타일 BPM), `{cbpm}` (체감 BPM), `{speed}` |
| 성능 / 입력 | `{kps}`, `{fps}` |

---

#### 판정 카운터
- 하단 판정 표시 아래에 9개 판정별 횟수 표시 (`놓침`, `느림!!`, `느림!`, `느림`, `정확`, `빠름`, `빠름!`, `빠름!!`, `과부하`)

---

## 설치

1. [Unity Mod Manager](https://github.com/newman55/unity-mod-manager/releases/download/0.34.2/UnityModManagerInstaller.zip)를 설치합니다.
2. [Releases](https://github.com/zzansalt/BetterAdofai/releases)에서 최신 `BetterAdofai-v*.zip` 파일을 내려받습니다.
3. UMM을 실행합니다.
4. UMM의 **Mods** 탭에 `.zip` 파일을 드래그 앤 드롭하여 설치합니다.
5. 게임을 실행합니다.

---

## 라이선스

- **BetterAdofai**: [MIT License](./LICENSE.txt) — Copyright (c) 2026 zzansalt
- **내장 폰트**: 카페24(주)의 *카페24 써라운드* (`SIL Open Font License 1.1`)  
  전문은 [OFL-Cafe24Ssurround.txt](./BetterAdofai/Font/OFL-Cafe24Ssurround.txt)에서 확인할 수 있습니다.
