# 사운드 환경 (Project DJ Godot)

샷건 음악을 만들기 전에 곡을 넣으면 바로 박에 맞춰 나오도록 준비한 오디오 환경이다.
에셋은 [Project DJ Godot](https://store.godotengine.org/asset/rrop/project-dj-godot/)
(C++ GDExtension, LGPL-2.1). **리듬 시계는 계속 `Conductor`가 기준**이고, 음악은 그 시계를
따라가며 맞춘다. 곡이 없거나 확장이 설치돼 있지 않으면 지금까지처럼 씬의 `MusicPlayer`가
재생된다(게임은 항상 돌아간다).

**현재 동작**: 로비(무기 선택 방)에는 BGM이 없고 **메트로놈**(링 꼭짓점마다 클릭, 링 한 바퀴의 첫 박만
높은 음)만 난다. **샷건을 든 채 포탈로 입장하면** 전투가 시작되면서 샷건 곡이 **곡의 처음(인트로)부터**
나오고, 인트로가 끝나면 반복 구간을 계속 돈다. 로비로 돌아갔다가 다시 입장해도 처음부터 시작한다.

## 1. 설치 / 갱신

```
powershell -ExecutionPolicy Bypass -File tools/install_project_dj.ps1
```

- 필요: git, git-lfs, 7-Zip. **Godot 에디터를 먼저 닫을 것**(DLL이 잠긴다).
- Windows 바이너리와 비트 감지 모델(`onnx_models`)만 받는다(약 230MB). Linux/macOS는 미설치.
- 에셋 제작자 서버(`pdje.uk`)에서 LFS 객체를 받는다. 커밋은 스크립트 안 `$Commit`에 고정
  (PDJE 0.9.4 / wrapper 0.9.3). 스토어 페이지는 0.9.2(unstable 표기)지만 실제로는 이 버전을 쓴다.
- `addons/Project_DJ_Godot/`는 `.gitignore`에 들어 있다. 새 PC에서는 위 스크립트를 한 번 실행.
- 설치/`project.godot` 변경 후에는 **에디터를 다시 열어야** 한다(열린 에디터가 옛 설정을 들고 있다가
  덮어쓸 수 있다).
- 같은 프로젝트를 에디터로 열어 둔 채 헤드리스 Godot를 띄우면 확장 DLL 충돌이 난다. 자동 검증은
  프로젝트 복사본에서 돌릴 것.
- 배포 시 LGPL-2.1 고지 필요, 내보내기에는 `.gdextension`/DLL/onnx 포함 확인 필요(미검증).

## 2. 곡 넣는 법 (샷건 음악 포함)

1. **작곡 규칙**: wav, 마디 첫 박이 파일 맨 앞(0초), 길이 = 곡 마디 정수, 템포가 곡 내내 일정할 것
   (Conductor는 고정 BPM 시계라 곡 템포가 흔들리면 뒤로 갈수록 박이 어긋난다). 곡 템포는 곡에
   어울리게 정하고, **완성된 곡의 실제 BPM에 맞춰 무기 `Bpm`을 정한다.**
   링 한 바퀴(Conductor 1박)가 4박 + 엇박 8칸이라 **링 1바퀴 = 곡 1마디**로 맞추려면
   무기 `Bpm` = 곡 BPM ÷ 4 (예: 128 BPM → 32). 링을 더 빠르게 하려면 ÷2(링 1바퀴 = 반 마디) 등으로
   고른다. 이때 `SourceBpm`도 같은 값으로 두면 시간 늘이기 없이 원속도로 재생된다.
   곡의 실제 BPM은 AudioLab의 D(비트 감지)로 잰다.
2. `audio/…/shotgun_theme.wav`에 넣는다. 임포트 압축은 PCM이어야 하며 프로젝트 기본값(`[importer_defaults]
   wav compress/mode=0`)으로 이미 맞춰져 있다(이미 만든 `.import`가 있으면 Compress/Mode를 Disabled로).
3. `resources/music/shotgun_theme.tres` 생성(`MusicTrackResource`): `Id`, `Audio`(위 wav), `SourceBpm`,
   `LoopStartSeconds`, `BeatZeroSeconds`, `LoopBars`. 곡은 처음부터 **한 번** 재생되고, 파일 끝에 닿으면
   `LoopStartSeconds` 위치로 되감겨 그 뒤로 **그 구간이 반복**된다(`LoopStartSeconds = 0`이면 처음부터
   반복 — 인트로 없음). `LoopBars`는 0(= `LoopStartSeconds`부터 파일 끝까지) 권장 — 1단위가 Conductor
   4박(샷건은 4.8초 이상)이라 곡 마디로 세면 헷갈린다. **파일 끝 = 반복 구간 끝**이어야 이음새가 깨끗하다.
4. `resources/weapons/shotgun.tres`의 `MusicTrackId = "shotgun_theme"`.
5. 개발 중 임시로 무기와 무관하게 강제: 실행 인자 `-- --music-track=<id>`.

### 무기 BPM이 게임플레이에 주는 영향 (판정은 전부 박 길이 비례)

슬롯 8칸 = 박 길이 ÷ 8, 판정창 최대 도달 오차 = 박 길이 ÷ 16 (`Perfect` 0.35배, `Great` 0.90배).

| 항목 | 35.3 | 50 (원래 설계) | 70.6 | **44.5 (현재, 곡 178 BPM ÷4)** |
|---|---|---|---|---|
| 링 한 바퀴 | 1.70s | 1.20s | 0.85s | 1.35s |
| 슬롯 간격 | 212ms | 150ms | 106ms | 168ms |
| Perfect / Great | ±37 / ±96ms | ±26 / ±68ms | ±19 / ±48ms | ±29 / ±76ms |
| 우클릭 최소 홀드(0.7칸) | 149ms | 105ms | 74ms | 118ms |
| 풀차지(2박) | 3.4s | 2.4s | 1.7s | 2.7s |
| 연속 슬롯 클릭 속도(산탄 난사 콤보 4연타) | 4.7/s | 6.7/s | 9.4/s(너무 어려움) | 5.9/s |

빡빡하거나 느슨하면 `PlayerCombat`의 `PerfectToleranceRatio`/`GreatToleranceRatio`(판정창 비율)와
`MinHoldRatio`(0.7 → 1.4면 149ms)로 조정한다. 재장전/버프 지속은 초 단위라 BPM과 무관하다.

이전 설계값 50(슬롯 150ms)의 체감을 곡과 맞게 얻으려면 곡 템포가 **100 BPM(÷2) 또는 200 BPM(÷4)**여야 한다
(링 1바퀴 = 반 마디 또는 1마디). 141 BPM 곡은 그 사이라 ÷4(35.3)와 ÷2(70.6) 중 고를 수밖에 없다.

### 곡 파일 만들기 (`tools/tempo_normalize.py` → `tools/make_loop.py`)

1. **mp3 → wav**: mp3는 인코더 패딩 때문에 첫 박/루프 위치가 밀리므로 wav로 변환해서 쓴다(Suno 무료 플랜은 mp3만 준다).
2. **템포 보정 (`tools/tempo_normalize.py`)**: AI 곡은 템포가 흔들린다 — 시작이 느리게 출발해 올라가고(예: 175 →
   178.3 BPM) 끝에서 처진다. Conductor는 고정 BPM이라 그대로 쓰면 앞부분 박이 최대 ~180ms 어긋난다. 박을 추적해
   곡 전체를 한 템포로 맞춘다. **기본 방식은 리샘플링(`--method resample`, 테이프 속도를 미세하게 바꾸는 것과 같음)**:
   겹쳐 더하는 과정이 없어 소리가 깨지지 않고 스펙트럼이 원곡과 거의 같다(8~20kHz 손실 0~1%). 대신 보정량만큼 음정이
   변한다 — 이 곡은 맨 앞 2~12초에 최대 +31센트(0.3반음), 20초 이후 ±10센트 이내. `--method wsola`는 음정은
   유지하지만 일그러진 기타/드럼에서 소리가 깨져 들려(사용자 청취 피드백) 쓰지 않는다.
3. **반복 구간 + 인트로 (`tools/make_loop.py`)**: 보정된 파일에서 앞부분을 자르고, 반복할 구간의 시작 박/마디 수를
   정해 만든다 — 반복 구간 끝을 "반복 시작 직전의 소리"와 크로스페이드해서 되감기는 지점의 파형이 끊김 없이 이어진다.
   출력되는 `LoopStartSeconds`를 `.tres`에 적는다.

현재 샷건 곡 (Suno "Relentless Rampage 175", 무료 플랜 생성 — 상업 이용 불가). 재현 명령:
```
python tools/tempo_normalize.py "음악/Relentless Rampage 175.wav" 보정본.wav --bpm-guess 178 --bpm 178.0913     --start-seconds 0.100          # 곡의 첫 소리(원본 ~118ms) 직전부터 쓴다 — 곡의 진짜 시작이 잘리지 않게
# 보정본에서 박 격자 원점(출력 48.6ms)과 실제 타격의 평균 지연(+11ms, 격자 대비 타격 시작 위치를 재서 구함)을 더한
# 59.6ms가 링 0번 박의 파일 위치(BeatZeroSeconds)다.
python tools/make_loop.py 보정본.wav audio/music/shotgun_theme_175.wav --bpm 178.0913 --first-beat 0.0596     --start 0.0 --start-beat 96 --bars 32 --crossfade-beats 2 --guard-ms 2 --intro
```
- 정밀 템포 178.0913 BPM(요청 175, Suno가 3 높게 생성), 무기 `Bpm` = 44.522825(÷4, 링 1바퀴 = 1마디), `SourceBpm` 동일.
  곡과 박이 맞는 값은 ÷2/÷4 같은 정확한 배수뿐이다(어림값을 쓰면 인트로 끝에서 박이 어긋난다).
- `BeatZeroSeconds = 0.0596`: 파일은 곡의 진짜 시작부터 있고(18ms 무음 → 첫 소리), 게임이 리듬(Conductor) 시작을 그만큼
  미룬다 — 곡 앞 60ms는 리듬보다 먼저 들린다. (이전에는 박을 맞추려고 곡 맨 앞 4박을 잘라 시작이 부자연스러웠다.)
- 파일 75.52초 = 인트로 0~32.40초(조용한 빌드업 포함) 한 번 + 반복 32.40~75.52초(32마디, 43.1초).
  반복 시작은 곡의 섹션 경계(경계 새로움 0.64)이자 이음새 유사도가 가장 높은 지점(0.79).
- 보정 후 검증(소리 없이 파일 분석): 박 위상이 0~185초 전체에서 0ms로 고정(보정 전 10 → 190ms로 흐름), 박 선명도 3.65 → 7.34.
- 이전 곡(141 BPM `shotgun_theme`)도 남겨 두었다 — `shotgun.tres`의 `MusicTrackId`와 `Bpm`(35.29875)만 되돌리면 된다.
  그 곡은 앞 90초의 템포 흔들림(최대 ~150ms)을 보정하지 않았다.

처음 쓰는 곡은 루트 DB(`user://pdje/rootdb`)에 한 번 등록(렌더)한다. 오디오 내용이 바뀌면 새 곡으로
다시 등록되므로 같은 ID로 다시 내보내도 된다.

## 3. AudioLab (귀로 확인하는 곳)

`scenes/dev/audio_lab.tscn`을 에디터에서 F6. 박 깜빡임(주황 = 마디 첫 박)과 소리가 맞는지 본다.

| 키 | 동작 |
|---|---|
| Space | 재생/정지 |
| Tab | 곡 변경 (`resources/music/*.tres`) |
| `[` `]` | BPM ∓5 (시간 늘이기 + 리듬 재시작) |
| F | 필터 순환: 끔 → 로우패스 500Hz → 하이패스 3000Hz |
| E | 에코 |
| `,` `.` | 지연 보정 ∓10ms (소리가 늦으면 값을 키운다) |
| `-` `=` | 음악 볼륨 |
| D | 비트 감지 분석(수 초 멈춤) — BPM, 첫 박 위치, 박 규칙성 |
| R / Ctrl+S | 보정 초기화 / 설정 저장 |
| Esc | 게임과 같은 일시정지 메뉴 |

`-- selftest [weapons]`를 붙이면 같은 흐름을 자동으로 돌며 `EVT`/`SYNC` 로그를 남긴다
(일시정지·필터·재시작·무기 교체). 루프백 녹음과 대조하는 검증용.

## 4. 구조

| 파일 | 역할 |
|---|---|
| `core/Audio/` | 순수 로직: `MusicTrackDefinition`, `MusicTempo`(배율), `LoopSchedule`, `AudioClockMonitor`(드리프트), `BeatGridAnalysis` |
| `adapter/Audio/PdjeBridge.cs` | 확장 호출을 전부 가둔 래퍼(문자열 `Call`, FX ID는 `EnumWrapper` 상수 이름으로 조회). 확장이 없으면 모두 조용히 false |
| `adapter/Audio/AudioDirector.cs` | Autoload. Conductor 시작/정지·무기 교체·설정 변경에 맞춰 곡을 켜고 끄고, 지연·일시정지·루프를 맞춘다 |
| `tools/tempo_normalize.py`, `tools/make_loop.py` | 곡 템포 보정, 인트로 + 반복 구간 wav 생성 |
| `adapter/Audio/Metronome.cs` | 로비 메트로놈(코드로 합성한 클릭, 출력 지연 보정) |
| `adapter/Audio/AudioLab.cs` | 개발용 점검 씬 |
| `adapter/Resources/MusicTrackResource.cs` | `resources/music/{id}.tres` |
| `Conductor.cs` | `PlaybackStarted/Stopped`, `ExternalMusic`, `DelayStart`, `LiveSongPositionSeconds` 추가 |
| `LobbyRoot.cs` / `lobby.tscn` | 로비 BGM 제거(메트로놈만), `AudioDirector`는 전투 상태에서만 곡 재생 |
| `SettingsManager.cs` | `AudioOffsetMs`(기본 142) 저장 |

FX는 `AudioDirector.SetMusicFilter/SetMusicEcho` 등으로 열려 있다(재장전/차지에 연결하는 건 곡이
생긴 뒤에). 버스에는 `SFX_Weapon/SFX_Enemy/SFX_UI`(→ `SFX`)를 추가해 두었고 아직 쓰는 곳은 없다.

## 5. 실측으로 확인한 동작 (WASAPI 루프백 녹음, 버스트 톤 트랙)

- **Godot 오디오 버스를 거치지 않는다.** 같은 환경에서 `AudioStreamPlayer`의 버스 피크는 −16dB,
  PDJE는 −200dB(무음)였다. 그래서 `Music` 버스 슬라이더와 `GetTree().Paused`가 먹지 않는다 →
  볼륨은 `VOL` FX(`VolPower` = 선형 배율, 0.5 → 진폭 0.51배), 일시정지는 직접 처리.
- **호출 → 소리 지연**: 버퍼 48프레임에서 `SetMusic` 약 142ms(편차 ±2), `CueMusic`(되감기) 142~150ms.
  버퍼 480이면 시작 150ms지만 Cue가 152~194ms로 흔들려 루프 위치가 무작위가 된다 → **버퍼는 48 유지**.
  이 지연만큼 Conductor 0점을 뒤로 미룬다(`DelayStart`).
- **일시정지**: `SetMusic(false/true)`는 끄는 지연과 켜는 지연이 같아 위치가 이어진다.
  `Deactivate/Activate`는 재개가 ~40ms 빨라서 일시정지마다 어긋남이 쌓인다 → 쓰지 않는다.
- **시작 직후 `CueMusic` 금지**: 앞 ~90ms가 두 번 재생된다. 방금 로드한 곡은 이미 0 위치다.
  멈춘 상태의 Cue는 소리 없이 되감기만 한다(`Stop()` = 끄고 되감기).
- **시간 늘이기**: `ChangeBpm(title, target, origin)` = 배속 `target/origin`(절대 지정, 누적 안 됨).
  정지 상태에서도 적용된다.
- **필터**: `HLswitch` 0 = 하이패스, 1 = 로우패스. 500Hz 로우패스/3000Hz 하이패스에서 1kHz 톤이 완전히 사라지고,
  끄면 복귀한다.
- **곡 중간으로 이동**: `CueMusic(title, "<48kHz 프레임>")`은 그 위치로 옮기고 이어서 재생한다(인트로 +
  반복 구조의 되감기에 쓴다). 호출 후 약 149ms에 바뀐다.
- **편집기(InitEditor)는 한 번 열면 계속 열어 둔다**: 닫았다가 다시 열면 실패한다. 첫 부팅 시 곡 등록
  (렌더)은 151초 곡에 약 1.9초, 이후에는 DB에 있어 곡 로드만 약 60~100ms.
- **로비 메트로놈**: Godot 오디오 경로라 `GetOutputLatency`(10ms)만 보정하면 박보다 ~45ms 늦게 들린다(WASAPI
  공유 모드 실제 지연) → 장치 지연 40ms를 더해 박과 −0.4ms로 맞췄다.
- **실제 곡 재생 검증**(곡 파일과의 상호상관): 전투 입장 0.7초 뒤 시작, 시작/재입장 모두 곡의 처음부터 ±11ms로
  리듬 시계에 맞음. 151.28초에 인트로가 끝나고 반복 시작점으로 돌아가 이후 −3.3ms로 계속 맞음.
- **전투 입장 직후 첫 렌더 끊김**: `ChangeSceneToFile` 뒤 새 씬의 첫 렌더(셰이더·지형 메시 업로드)에 셰이더 캐시가
  있어도 약 0.6초, 캐시가 없으면 2.7초가 걸리고 그동안 화면과 `_Process`가 멈춘다. 이 사이에 PDJE는 별도
  스레드로 이미 재생 중이라, `_Ready`에서 `Conductor.Play()`를 부르면 첫 화면이 뜰 때 곡이 0.6~1.9초 진행돼 있다
  (곡 앞부분이 잘린 것처럼 들린다). 그래서 `CombatSession`은 프레임 간격 50ms 미만인 프레임이 3번 이어진 뒤에
  `Play()`를 부른다(120프레임이 지나면 그냥 시작). 헤드리스에는 렌더가 없어 이 끊김이 안 잡히므로, 렌더러를 켠
  채(볼륨 0) 프레임 간격과 `SongPositionSeconds`를 찍는 프로브로 확인했다 — 수정 후 곡 위치가 첫 안정 프레임에서 0.
- **최종 오차**(리듬 시계 대비 들린 박): 시작/재시작 +1.7/+0.1/−1.2ms, 루프 이음새 ±10ms,
  일시정지 후 +13ms, 무기 교체(50→65→50BPM) ±16ms. 22초 구간에서 드리프트 없음.
- **비트 감지(Beat This)**: 드럼이 있는 트랙은 박 33개를 1.2초 간격(50BPM)으로 정확히 잡았다.
  순수 사인 클릭은 못 잡고, 마디 첫 박(다운비트)은 느린 템포에서 불안정하다. 38초 곡에 약 8초.
  실제 곡(141BPM 펑크 록, 195초)에서는 박 시각이 20ms 단위로 양자화되고 빠른 필인에서 박이 중복 감지되어
  BPM이 142.9로 나왔다(온셋 신호를 박 격자에 접는 분석으로는 141.2). **AudioLab D의 BPM은 ±1% 수준의 대략값**이라
  `Bpm`을 정할 만큼의 정밀도(±0.05)가 필요하면 별도 정밀 분석이 필요하다 — 고정 BPM 시계라서 0.1BPM 오차도
  3분이면 박 위치가 ~140ms 밀린다.

## 6. 알려진 한계 / 확인 필요

- 오디오 지연 보정(`AudioOffsetMs`)을 조정하는 옵션 UI가 없다(AudioLab에서 조정 후 Ctrl+S).
  기기마다 지연이 다를 수 있다.
- 시간 늘이기를 쓰면 박마다 ~3.5ms 쌓였다 마디마다 되돌아오는 톱니(±8ms)가 있고, 시작 직전 앞선 조각이
  한 번 들릴 수 있다. 곡을 무기 BPM으로 직접 작곡하면 해당 없음.
- 에코(`EchoBps/EchoDryWet/EchoFeedback`) 인자의 청감은 확인하지 않았다 — AudioLab(E)에서 귀로 확인.
- 출력 장치를 재생 중에 바꾸는 경우(헤드셋 연결/해제), 내보낸 빌드, Linux/macOS는 미검증.
- 곡의 앞부분 약 20초는 조용한 빌드업이라 전투 입장 직후 한동안 음량이 작다(의도: 곡의 처음부터).
  바로 강하게 시작하길 원하면 `--intro`를 빼고 반복 구간만 쓴다.
- 리샘플링 보정은 곡 앞부분 음정을 최대 +31센트 올린다(2~12초, 천천히 내려옴). 거슬리면 `make_loop.py`의 시작을 곡 16초 이후로
  늦춘다(그 이후는 ±10센트 이내). 귀로 확인 필요.
- 검증은 루프백 녹음이라 실제로 소리가 난다. 테스트용 소리는 자동화 시에도 사용자 스피커로 나간다.
- 효과음(SFX)은 전혀 없다. 샷건 SFX는 `SFX_Weapon` 버스에 붙이면 된다.
