# [DOWNLOAD](https://github.com/zzansalt/BetterAdofai/releases/download/v1.0.3/BetterAdofai-v1.0.3.zip)

# BetterAdofai

**한국어** | [English](./README_EN.md)

*A Dance of Fire and Ice*(얼불춤)를 위한 올인원 모드

[변경 내역 (한국어)](./CHANGELOG.md) · [Changelog (English)](./CHANGELOG_EN.md) · [Releases](https://github.com/zzansalt/BetterAdofai/releases)

---

## 주요 기능

### 게임플레이 (Gameplay)
- **자동 재시작**: 사망 시 키 입력 없이 자동으로 재시작
- **빠른 재시작**: 지정한 단축키 입력 시 즉시 재시작

---

### 디스플레이 (Display)

#### 지표 표시
- **통합 위치 / 크기 편집기** 오버레이
  - 지표 항목·콤보 카운터·하단 판정 카운터·진행률 바(고정 너비)의 드래그 이동, 자동 정렬 스냅, 모서리 핸들 / 마우스 휠 크기 조절
- **부분 색상**: `{#RRGGBB}텍스트{/}` 태그
- **조건부 색상 규칙**: 지표 수치 및 이벤트에 따라 전체 또는 특정 텍스트만 동적 색상 변경

##### 지원 지표
- 진행도 · 정확도 · 절대 정확도 · 음악 시간 · 최고 기록
- 시도 횟수 · 전체 시도 횟수 · 타일 BPM · 체감 BPM
- KPS · TPS · FPS · 타일 · 콤보

##### 지원 플레이스홀더

| 분류 | 플레이스홀더 |
| --- | --- |
| 진행 / 기록 | `{progress}`, `{best}`, `{attempt}`, `{full_attempt}`, `{combo}`, `{max_combo}`, `{tile}`, `{tiles}`, `{remain}` |
| 정확도 | `{acc}`, `{xacc}` |
| 시간 | `{time}`, `{time_ms}`, `{length}`, `{remain_time}` |
| BPM / 속도 | `{bpm}` (곡), `{tbpm}` (타일 BPM), `{cbpm}` (체감 BPM), `{speed}` |
| 성능 / 입력 | `{kps}`, `{tps}`, `{fps}` |
| 서식 / 색상 | `{이름..자리수}` (소수점 0~5자리), `{#RRGGBB}텍스트{/}` (부분 색상) |

#### 판정 카운터
- 하단 판정 표시 아래에 판정별 횟수 표시

#### 콤보 (Combo)
- `정확` 또는 `절대 정확` 기준 연속 콤보 표시
- 맵 전체 타일 대비 진행도에 따라 색이 변하는 그라데이션

#### 진행률 바 (Progress Bar)
- 타일 / 노래 시간 기준 진행률 표시
- 단색 / 그라데이션 채우기, **체크포인트 마커** 및 **최고 기록 핀**

---

### 리플레이 (Replay) `BETA`
- 플레이 자동 저장 및 수동 저장 단축키
- 리플레이 허브(재생, 타임라인, 타일 단위 이동, 배속, 자유 카메라, 고스트 겹쳐보기, 두 기록 비교)
- `YouTubeStream` 모드 맵 지원
- `FFmpeg` 기반 영상 내보내기 및 데이터 내보내기

---

### 디버그 (Debug)
- **게임 정확도 보정**: 게임 내부 정확도 계산 누락을 보정하여 적용 (실험 기능)

---

### 일반 · 커스터마이징
- **HSV 컬러 픽커**: 모든 색상 설정에 인라인 컬러 픽커 및 최근 사용한 색 6칸 저장 지원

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
- **내장 폰트**:
  - 카페24(주)의 *카페24 써라운드* (`SIL Open Font License 1.1`) — [OFL-Cafe24Ssurround.txt](./BetterAdofai/Font/OFL-Cafe24Ssurround.txt)
  - (주)넥슨코리아가 제공한 *메이플스토리 서체* — [LICENSE-Maplestory.txt](./BetterAdofai/Font/LICENSE-Maplestory.txt)
