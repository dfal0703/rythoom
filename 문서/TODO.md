# TODO

다음에 진행할 작업 목록. 완료하면 체크하고, 관련 커밋에서 이 파일도 같이 갱신할 것.

## 콘텐츠 공백 (우선순위 순)

- [ ] **레이저건 실제 구현** — `SkillCaster.FireBasicAttack`/`FireChargeAttack`의 `switch`
      `default` 분기(로그만 찍고 미스폰)를 채운다. `laser.tres`(연속 빔형 트레잇 예정)
- [ ] **저격총 실제 구현** — 위와 동일한 `switch` 분기. `sniper.tres`(관통형 트레잇 예정)
- [ ] **근접무기 실제 구현** — 위와 동일한 `switch` 분기. `melee.tres`
- [ ] **보스 몬스터 정의 + 소환** — `BlackAltar.Interact()`가 로그만 남기는 상태
      (`adapter/Combat/BlackAltar.cs:107`). 보스 종류/스탯/패턴 기획 확정 필요.
- [ ] **WaveScheduler 채우기** — `core/Waves/WaveScheduler.cs`가 빈 스캐폴딩. 웨이브
      구성(단계, 몬스터 조합, 타이밍)이 확정되면 `EnemySpawner`/`LegionEnemySpawner`
      하드코딩 타이밍을 여기로 이전.
- [ ] **BGM 트랙 할당** — 로비(`LobbyRoot.cs`)와 배틀(`CombatSession.cs`) 둘 다 오디오
      없이 리듬만 자체 진행 중. 곡 데이터 붙이면 `Conductor` 싱크 확인 필요.
- [x] **샷건 3D 모델 제작** — `scenes/shotgun_model.tscn`(공용, 저폴리 Box/CylinderMesh
      조립)로 분리해서 1인칭 뷰모델(`ShotgunViewModel.cs`)과 로비 제단(`Altar.cs`) 양쪽에서
      재사용. 1인칭은 장착 무기가 샷건일 때만 보이고 그 외엔 `HandOrbs` 구체로 되돌아감,
      발사 시 반동 킥 애니메이션. 제단 쪽은 샷건 제단만 기존 원형 아이콘 대신 이 모델을
      45도 기울여 세워서 보여줌(다른 무기 3종은 모델이 없어 계속 아이콘). 개머리판이
      받침대에 파묻히던 문제 수정(높이 1.25→1.55) + `FloatingWeaponDisplay.cs`로 은은한
      부양(sin 보빙) + Y축만 플레이어 쪽으로 따라 도는 빌보드형 회전 추가. **에디터
      실플레이로 비율/위치 확인 안 됨 — 다음 확인 필요.**

## 검증/QA

- [ ] **에디터 실플레이 체감 조정** — 카메라 흔들림 강도, 판정 이펙트 크기/색감, 몬스터
      사망 모션 타이밍은 headless 스모크 테스트로만 확인됨. 실제 플레이 필요.
- [ ] **headless `--quit-after` 종료 시 간헐적 Fatal error(0xC0000005/0xC000001D)** —
      `adapter/Combat/MuzzleFlashEffect.cs`/`MuzzleFlashEffectSpawner.cs` 추가 이후
      battlemap1.tscn을 headless로 강제 종료할 때 가끔(3회 중 2회꼴) GC 파이널라이저에서
      네이티브 엔진 access violation 발생. 두 파일을 아예 빼면 재현 안 됨 → 원인이 실제
      로직(둘 다 실행 경로에 닿지 않는 상태에서도 재현)이 아니라 Godot 4.7.1 mono
      빌드의 C# 스크립트 종료 시점 GC 레이스로 추정(순정 상태에서도 낮은 빈도로 leak
      경고는 있었음). **실제 플레이에서 ESC/타이틀 복귀로 종료할 때는 이 경로를 타지
      않아 게임플레이에 영향 없을 가능성이 높지만, 확인 안 됨 — 에디터에서 정상 종료
      플로우로 몇 번 꺼봐서 크래시 여부 재확인 필요.**
- [ ] **총구 화염 실플레이 확인** — Additive 블렌드(BlendMode.Add) + 빌보드 2겹
      (Glow/Spark)로 재구성, 총구(MuzzlePoint) 자식으로 스폰하도록 바꿔 이동 중 발사해도
      뒤처지지 않게 수정. Glow 없는 환경(battlemap1의 Environment에 glow_enabled 없음)이라
      emission 대신 가산 혼합으로 밝기를 낸 것 — 실제로 밝아 보이는지/크기 적절한지
      에디터에서 확인 필요. 총구에서 0.08m 더 띄움.
- [ ] **1인칭 뷰모델 프레이밍/M870 재제작 실플레이 확인** — (1) 반동을 회전 위주에서
      위치 킥(Y+Z) 위주로 바꿔 총 전체가 같이 움직이게 함(`ShotgunViewModel.cs`,
      RecoilKickDegrees 7→4, 새 RecoilKickDistanceY=0.06 추가). (2) 뷰모델 앵커를
      카메라에 더 가깝게(z -0.55→-0.42) + Model 스케일 1.25배로 화면 채움 증가. (3)
      `shotgun_model.tscn`을 레밍턴 M870 참고로 재설계(관형 탄창+탄창 캡, 황동 비드
      프론트사이트, 수직 손잡이 없앰) — 단 총열은 사용자 요청으로 다시 더블배럴
      유지. 셋 다 수치 기반 추정이라 에디터에서 직접 보고 미세조정 필요.
- [ ] **몹 상한 100 + 오라 렌더 최적화 실측** — 대량 스폰 시 프레임 드랍 확인.
- [ ] **SkillDescriptions.cs 무기별 콤보 문구** — 산탄총 4종만 채워져 있음. 레이저/저격/
      근접이 실장되면 F1 가이드용 설명도 같이 채워야 함.

## 기획 확장 (미확정, 논의 필요)

- [ ] 보스전 이후 루프 — 클리어 화면? 다음 스테이지? 난이도 상승 후 웨이브 반복?
- [ ] 메타 프로그레션 — 판마다 얻는 보상(무기 해금/스탯 강화/화폐) 유무
- [ ] 지형의 전투적 의미 — MST 절벽/램프 지형이 사거리·엄폐·저격 각도 등에 영향을 줄지
