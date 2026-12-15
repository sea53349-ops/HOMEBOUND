# HOMEBOUND 구조 지도 (현재 코드 기준, 2026-12-15 4차 수정 반영)

예전 `hb-코드-지도.md`는 새 UI 키트를 붙이기 전 기준이다. 지금 구조는 이 문서, 규칙·수치는 `GAME_DESIGN_v5.md`를 본다. 코드와 다르면 코드가 맞다.

- `Assets/Scripts`의 거의 모든 파일은 `public partial class GameManager`. 따로 선 클래스: Balance, GameState/SaveData, GameLog, Sfx, SfxFile, GroundGrain, EnginePlume, HbHolo, HbHoloPulse, UiButtonFx, HomeboundUiBridge.
- 화면은 키트 UI(`HbUiKit`) 하나뿐이다. 예전 UI 분기(`UseNewUi` 스위치)는 커밋 7360332에서, 만든 뒤 끄던 옛 HUD 조각(왼쪽 위 정보 상자·목표 글자·위쪽 알림 글자·연료 줄·창고·이동 목록 글자)은 그 다음 커밋에서 지웠다. 지우기 전 원문은 커밋 93d089b·7360332에 있다.
- 게임 규칙 코드는 키트를 직접 부르지 않고 다리(HbBridgeAccess, HomeboundUiBridge, HbMenus, HbStaging)를 거친다. 원본 캔버스에 남은 UI: 인벤토리 창(I 키, 처음엔 닫힘)·조준점·채굴 고리·아래 상태 한 줄·재해 띠·튜토리얼 카드·컷신 막·로딩.
- Unity 6000.6.9f1, 내장 렌더 파이프라인 + Shader Graph 하나(HbVfxSprite), 그림·모델·소리는 StreamingAssets에서 실행 중에 읽는다.

## 1. 스크립트 (Assets/Scripts)

| 묶음 | 파일 — 맡은 일 |
|---|---|
| 본체·규칙 | GameManager.cs — 공용 필드, 부팅(Boot·Awake), 에셋 읽기, Update 흐름, 카메라·조명, glb 읽기 (기능은 아래 GameManager.*.cs로 나눴다) · Balance.cs — 모든 수치 표 · GameState.cs — SaveData와 순수 규칙(비용·화물·제출·연구·회차·세이브 칸) · GameLog.cs — game_log.txt |
| GameManager 기능 파일 | GameManager.Base.cs(기지 건설·강화·제출, 탐사선 이동, 강화 연출) · .Mining.cs(채굴 대상·캐기·Harvest) · .Scan.cs(E 스캔 파동·스캔 고리 풀) · .MiningTool.cs(타격 빛·채굴 도구·곡괭이 휘두르기) · .OreGlow.cs(광물 빛·빛 기둥·발광) · .World.cs(행성 진입·정리, 땅 바꾸기, 대기·조명, SurfaceY) · .Terrain.cs(지형 메시, 지표 텍스처 캐시와 떠난 행성 해제) · .Sky.cs(파노라마 하늘 대체 경로) · .Props.cs(랜드마크·장식·고유 소품·세워 둔 탐사선) · .Deposits.cs(매장지·바위·장애물) · .UiBuild.cs(원본 캔버스 UI 생성·UI 부품 헬퍼) · .Hud.cs(강화 창 열기·구매, UpdateUI, 조준점, 단계 달성, 알림, 노바 hold 보정) · .Menu.cs(타이틀·일시정지·타이틀로) · .Input.cs(시점·기지 F/B·이동 숫자 키) · .Ending.cs(귀환 준비·엔딩 비행·마지막 엔딩) |
| 채굴 루프 | AreaBuff.cs(R 광역 채굴) · Drone.cs(F 드론 운반) · Drill.cs(시추 설비) · OreShatter.cs(파편) · CrystalRule.cs(크리스탈 2회차부터 광물 숨김) · HbOreMarks.cs(광물 모양 표식) · ReturnMarker.cs(기지 방향 화살표) |
| 기지 | BaseConstruction.cs(건설·강화 연출, BaseFade) · BaseFootprint.cs(기지 충돌 격자) · BaseHint.cs(예전 UI 건설 안내) · BaseSharpness.cs(텍스처 선명도) |
| 메타 진행 | Forks.cs(강화 갈림길 5종) · Prestige.cs(귀환 결과·연구·다음 탐사, 매장지 재생) · RunEnd.cs(기록 화면·회차 보상) · Idle.cs(오프라인 보상·기지 위 누적 숫자) · Achievements.cs(도전 과제) · HarmonyLogs.cs(하모니 호 기록 조각) · Reward.cs(예전 강화 보상, 옛 세이브용) |
| 재해 | Hazard.cs(규칙) · HazardFx.cs(운석·눈보라·번개·분수 연출) · LavaFx3D.cs(3D 용암, Lava.shader) |
| 환경·행성 연출 | EnvDetail.cs(지면·잔돌·대기 파티클) · GroundSurface.cs / GroundGrain.cs(지면 노멀·잔자갈) · MapFill.cs(지평선 바위산·랜드마크) · PlanetFx.cs(오로라·번개·화산) · CrystalWisps.cs(크리스탈 빛 덩어리) · SkyProcedural.cs(절차적 하늘) · SpaceScene.cs(비행 조명, EarthReturn 씬) · EarthMaterial.cs |
| 이동·연출 | Travel.cs(행성 간 비행·페이드) · TravelPanel.cs(행성 목록) · EnginePlume.cs(추진 화염) · Story.cs(노바 대사 큐, 오프닝 컷신, 이륙. 옛 연료 게이지 BuildFuelGauge·UpdateFuelGauge는 부르는 곳이 없다) · VfxEvents.cs / VfxTextures.cs(2D 가산 이펙트) |
| 엔딩 | UnknownPlanet.cs(미지의 행성: 신호탑 3개 → 하모니 호 기록 → 크레딧) · UnknownArrow.cs(금빛 안내 화살표) · EndingShots.cs(-endingshots 캡처) |
| UI 다리·화면 | HbBridgeAccess.cs · HomeboundUiBridge.cs · HbMenus.cs(일시정지·설정·강화 창 연결) · HbStaging.cs(사건 → 연출) · HbUpgradeBuild.cs(강화 빌드 화면·광물 변환) · HbInput.cs(키 읽기) · HbHolo.cs / HbHoloPulse.cs / UiButtonFx.cs · PlayUI.cs(인벤토리 화물 게이지·키캡 그림) / Settings.cs / SaveSlots.cs / Tutorial.cs / TitleScreen.cs(설정 값·세이브 칸·튜토리얼·로딩·타이틀 배경) |
| 소리 | Sfx.cs(합성 효과음·음악 순환·앰비언스) · SfxFile.cs(wav 로더) · TitleMusic.cs |
| 검수 도구 | UiShots.cs(-uishots, -toolshots) · FxClip.cs(-fxclip) · EndingShots.cs(-endingshots) |

## 2. UI 키트 (Assets/HomeboundUI/Runtime, namespace HbUiKit)
HbHud(목표·화물·광물·연료·재해 줄·이동 바) · HbDialogue(노바 말풍선) · HbNova(상황 반응) · HbToast(알림 카드) · HbScreenFx(페이드·배너·흔들림·비네트) · HbChoice(카드 고르기: 갈림길·회차 보상) · HbSummary(기록 화면) · HbUpgradePanel · HbPause · HbSettings(글자 크기·흔들림·키 등) · HbKeys(키 바꾸기) · HbTutorial · HbTitleMenu / HbTitleFx · HbTravelScene(비행 3D 장면) · HbStage(3D 짧은 연출) · HbWorldFx(+N, 날아가는 아이콘) · HbAchievements · HbIdle · HbMeta(HbForks·HbPerks) · HbMineTiming(지금 규칙에선 안 씀) · HbRules · HbSprites · HbTheme · HbUI(부품, FadeHide/FadeShow) · HbTween · HbRuntime · HbGltfLoader. Demo/와 Template/은 샘플.

## 3. 셰이더 (Assets/Resources/Shaders)
Aurora(오로라, 엔딩 하늘 띠) · BaseFade(기지 페이드) · Ground(지면) · Lava(3D 용암) · ProceduralSky(하늘) · SkyFx(먼 번개·화산, 안개 무시) · HbVfxSprite.shadergraph(가산 이펙트, `Tools/make_vfx_shadergraph.py`가 생성, `Editor/VfxShaderCheck.cs`가 확인).

## 4. StreamingAssets
- Models(약 75 glb): base_station·base_stage2~10, probe_stage1·probe_ship·probe_stage3~10, ore_{blue,gold,violet,lava}_r1/_r2 + ore_crystal_* 기본(ore_lava_r3 없음 → 기본 모델 대체), shard_*, planet_{rock,ice,crystal,lava,earth,unknown}, decor_*·prop_*·prop_hero_*·rock_small_*, prop_probe_wreck·prop_signal_tower·horizon_mesa, 채굴 도구 6종, scout_drone, harmony_ship·unknown_pylon·unknown_wreck.
- Art: surface_*_v5.png(지표), Art/UI(아이콘·노바 얼굴·키아트·틀 38개), Art/VFX(fx_*.png 가산 스프라이트 34개), Art/Sky(절차적 하늘 실패 때 대체 그림 + 크레딧 슬라이드에서 씀, 지우지 말 것).
- Audio: music(title + 행성별 a/b), sfx(wav 68개: step/spot/nova/amb/harvest 묶음 + 단일 효과음).

## 5. 실행 인자와 도구
- 개발 빌드 전용 캡처(임시 세이브, 끝나면 종료): `-uishots`(Screenshots/ui), `-uishots -toolshots`, `-uishots -endingshots`, `-uishots -fxclip`(프레임 → `FxClipEncode.Run`으로 mp4).
- 배치모드: `AutoPlayBuild.Build / BuildRelease / TestRules / TestLegacySave / TestLoadPaths`(분야별 테스트는 Assets/Editor/AutoPlayTests_*.cs의 Tests*가 TestRules 안에서 돈다), `FxClipEncode.Run`, `VfxShaderCheck.Run`.
- Tools: compile_check.ps1(Roslyn 컴파일 검사, 마지막 줄 exit=0) · run_tests.ps1 · release_check.ps1(-Build, -Release) · balance_sim.py(회차별 클리어 시간) · make_vfx_shadergraph.py · make_thin_frames.ps1 · gemini_mcp/server.py(Gemini 브리지 MCP: ask_gemini, generate_vfx_image, review_image_with_gemini).
- Unity 배치모드는 한 번에 하나만 돌릴 수 있다(프로젝트 잠금). 여러 작업자가 동시에 돌리지 않는다.

## 6. 핵심 흐름
- 부팅: Awake → BuildUI(원본 캔버스) → HbAfterBuildUi(키트 다리·메뉴 만들기) → 로딩·타이틀.
- 새 게임: 세이브 칸 → StartGame + OpeningSequence(불시착) → EnterPlanet(0). 이어하기: LoadSlot → EnterPlanet(0) → 오프라인 보상.
- 루프: E 스캔(UpdateScanner, 하모니 기록 조각) → 채굴(UpdateMining → Harvest → AddCargo) → 기지 F 제출(SubmitCargo) 또는 드론 → 강화 창 BuyUpgrade → BaseEvolve면 갈림길(TryOfferFork).
- 이동: 탐사선 앞 F → TravelPanel → TravelTo → HbTravelScene → EnterPlanet(p).
- 재해: UpdateHazard(Hazard.cs) → HazardFx/LavaFx3D. 기지·탐사선 근처 안전.
- 귀환: 4단계 끝 → 5 → EndingSequence(이륙, 지구 비행) → 1~2회차는 Prestige → RunEnd(기록·회차 보상) → 연구 → 다음 탐사.
- 엔딩(3회차 첫 완료): FinalEnding → 미지의 행성 → UnknownPlanetStage → 지구 → 노바 → 크레딧 → 무한 모드 안내 → 타이틀.
- 저장: SaveData(JsonUtility), 칸 2개, 10초 자동 저장 + 사건 때 저장(백그라운드 쓰기), .bak 복구. 설정·키·도전 과제는 PlayerPrefs.
- 회차 끝 재개: runEndStep 1 기록 화면 → 2 보상 카드 → 3 연구·출발 창 → 0 탐사. 이어하기는 GameState.RunEndResumeOf로 그 자리부터 띄운다(Prestige.ResumeRunEnd).
- 메모리: 행성을 바꾸면 ApplyPlanetGround가 떠난 행성의 지표 텍스처(바탕·디테일·요철 지도)를 지우고(ReleaseGroundTextures), 한 프레임 뒤 UnloadUnusedAssets를 부른다.
- 노바 대사: NovaSayNow(줄 비우고 바로), NovaSayFirst(지금 대사 다음, hold는 NovaFirstHoldTick이 지킨다), NovaEnqueue(줄 끝, 3.4초).

## 7. 주석과 실제가 다른 곳
- ore_lava_r3.glb 없음(기본 모델 크기만 바꿔 씀) · probe_stage2.glb 없음 · Art/Ending 빈 폴더 · Art/Sky는 대체 하늘·크레딧에서 씀(지우지 말 것).
