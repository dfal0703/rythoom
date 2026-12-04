# rhythoom

리듬에 맞춰 쏘는 **1인칭 핵앤슬래시**입니다. 화면의 마름모 리듬 UI에 맞춰 공격하고, 악보대로 연주하면 스킬이 발동합니다.

| 구분 | 개인 프로젝트 |
|---|---|
| 기간 | 2026.08 ~ |
| 상태 | 개발 중 (프로토타입) |

## 실행 화면

![전투: 산탄총의 총구 화염과 몬스터에 적중한 모습](docs/screenshots/battle.png)

**스킬 사용 예: 산탄 강화 3단에서 블랙홀 충격탄**. 적중한 몬스터를 끌어모으며 위로 날아오른 뒤 공중에서 한 발 더 쏩니다.

![산탄 강화 3단에서 블랙홀 충격탄을 쏘고 위로 날아오르는 장면](docs/screenshots/skill-blackhole.gif)

전투 화면과 스킬 장면은 촬영용으로 몬스터를 배치해 찍었습니다.

| 로비 (무기 제단과 포탈) | 스탯 제단 선택 |
|---|---|
| ![로비](docs/screenshots/lobby.png) | ![스탯 제단 선택 화면](docs/screenshots/stat-altar.png) |

## 기술 스택

Godot 4.7 (.NET) · C# / .NET 8 · Godot State Charts · Project DJ Godot (선택) · Python (음원 도구)

## 주요 구현

- **리듬 전투**: 박자 판정(Perfect·Great·Miss)과 입력 조합(악보)으로 발동하는 산탄총 스킬 4종
- **엔진과 분리한 설계**: 판정·전투·성장·맵 생성은 순수 C# `core/`, Godot 연결은 `adapter/`
- **절차적 아레나**: 시드 기반의 지형 높낮이와 장애물
- **성장과 압박**: 레벨업 선택지, 아이템과 스탯 제단, 점점 강해지는 몬스터 군단

## 진행 상황

| 구현 | 로비, 전투, 성장, 산탄총 |
|---|---|
| 남은 일 | 레이저건·저격총·근접무기, 보스 몬스터, 수치 조정 ([TODO](./문서/TODO.md)) |

## 실행

Godot 4.7.1 **.NET** 빌드와 .NET SDK 8 이상에서 `project.godot` 을 열고 실행합니다. 오디오 확장은 선택입니다([설치 방법](./문서/2026-10-21%20사운드%20환경%20%28Project%20DJ%29.md)).

## 외부 자료와 라이선스

| 항목 | 라이선스 / 출처 |
|---|---|
| [Godot State Charts](https://github.com/derkork/godot-statecharts) | MIT ([LICENSE](./addons/godot_state_charts/LICENSE)) |
| [Project DJ Godot](https://github.com/Rliop913/Project_DJ_Godot) | LGPL-2.1 (저장소에 포함하지 않음) |
| 음악 "Relentless Rampage" | [Suno](https://suno.com)로 생성 |

<sub>전투 방식과 화풍은 *Doom*을, 리듬 조합 공격은 *리듬 천국*을 참고했으며 두 작품 및 권리자와는 관련이 없습니다. 이 저장소의 코드와 에셋에는 아직 별도의 라이선스를 부여하지 않았고, 외부 자료는 각자의 라이선스를 따릅니다.</sub>
