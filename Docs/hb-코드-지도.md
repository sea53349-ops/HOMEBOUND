# HOMEBOUND 원본 코드 지도 (새 UI 키트를 붙이기 전)

- 대상: `C:\works\1208\HOMEBOUND` (Unity 6000.6.9f1, 장면 전체를 코드로 만든다)
- 이 문서는 읽기만 하고 만든 지도다. 코드는 한 줄도 고치지 않았다.
- 줄 번호는 모두 파일을 열거나 검색해서 확인한 것이다. 확인하지 못한 것은 "미확인"이라고 적었다.
- 파일 경로를 따로 적지 않은 것은 모두 `Assets/Scripts/` 아래다. `GM` = `GameManager.cs`.
- 코드가 바뀌면 줄 번호가 밀린다. 다리 스크립트를 쓰기 직전에 함수 이름으로 다시 찾아 확인할 것.

## 0. 먼저 알아 둘 구조

| 항목 | 내용 |
|---|---|
| 게임 본체 | `GameManager : MonoBehaviour` 하나. partial 클래스로 `Assets/Scripts`의 여러 파일에 나뉘어 있다 (GM 3673줄, Story 740, Tutorial 452, PlayUI 458, Hazard 356, Travel 298, TitleScreen 243, Settings 208, Prestige 199, AreaBuff 177, Drone 154, SaveSlots 138, Reward 123, TravelPanel 118, Drill 49, BaseHint 44 등) |
| 순수 로직 | `GameState.cs` (779줄). 저장 데이터는 `SaveData`(l.8~), 접근은 `state.Data` |
| 수치 표 | `Balance.cs` (341줄) |
| 소리 | `Sfx.cs` (1223줄, static), `SfxFile.cs` (63줄) |
| 캔버스 | uGUI 캔버스 하나("Canvas", ScreenSpaceOverlay, sortingOrder 기본값 0, CanvasScaler 1920x1080 match 0.5). GM l.2580-2586에서 만든다. 다른 파일은 모두 `FindAnyObjectByType<Canvas>()`로 찾는다 (GM l.319, Prestige.cs:55, Reward.cs:61, Story.cs:346/435, Travel.cs:33) |
| 입력 | 옛 Input Manager (`ProjectSettings.asset` l.731 `activeInputHandler: 0`). 메뉴는 uGUI EventSystem + StandaloneInputModule (GM l.2588-2591) |
| 어셈블리 | asmdef 없음. `Assets/Scripts`와 `Assets/HomeboundUI`가 같은 Assembly-CSharp라 서로 바로 부를 수 있다 |
| 접근 제한 | GM의 필드와 함수는 거의 모두 private. **다리 스크립트를 `public partial class GameManager`의 새 파일로 만들면** private에 그대로 접근할 수 있다. 별도 클래스로 만들면 접근자(public 함수)를 원본에 추가해야 한다 |

주의: `FindAnyObjectByType<Canvas>()`를 쓰는 곳 가운데 Reward/Prestige/Travel/Story의 UI는 **처음 쓸 때 늦게 만들어진다**(lazy). 키트가 `HbUI.CreateCanvas`(`Assets/HomeboundUI/Runtime/HbUI.cs` l.89)로 캔버스를 여러 개 만든 뒤에는 이 검색이 키트 캔버스를 돌려줄 수 있다. 8장 C-2 참고.

## 1. 게임 시작점, 화면 상태 변수, Update 분기 순서

### 1-1. 시작 순서

| 순서 | 위치 | 하는 일 |
|---|---|---|
| 1 | GM `Boot()` l.294-298 | `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`. GameManager 오브젝트를 만든다 |
| 2 | GM `Awake()` l.300-322 | `state.Load()` l.303 → `SetupCamera()` l.305 → `Sfx.Init(cam)` l.306 → 커서 풀기 l.307-308 → `LoadSettings()` l.310 → `BuildBase()` l.315 → `BuildProbe()` l.316 → `BuildMap()` l.317 → `BuildUI()` l.318 → `BuildMenus(canvas)` l.319 → `SafeLoadAssetsAsync()` l.321 |
| 3 | GM `LoadAssetsAsync()` l.324-391 | 모델을 비동기로 읽는다. 끝에 `worldReady = true` l.387, `StartTitleMusic()` l.388, `EnterPlanet(0)` l.390 |
| 4 | 타이틀 | `inTitle == true` 동안 `UpdateTitle()` l.2863-2874 / `UpdateLoadingAndTitleArt()` (TitleScreen.cs l.207-242) |
| 5 | 슬롯 선택 → 시작 | `OnSlotChosen` (SaveSlots.cs l.94-137) → `StartGame()` GM l.2889-2903 |

보조: `SetupCamera` l.494 (`cam = Camera.main` l.496, 태그 MainCamera), `SetupLight` l.511, `EnsureTierModelsAsync` l.185, `TierTemplate` l.218, `EnterPlanet(int)` l.756-792, `ClearPlanet` l.794.

### 1-2. 화면 상태 변수

| 변수 | 선언 | 뜻 / 누가 바꾸나 |
|---|---|---|
| `bool inTitle = true` | GM l.162 | 타이틀 중. `StartGame` l.2889-2903에서 false, `ReturnToTitle` l.3084에서 true |
| `bool paused` | GM l.163 | 일시정지. `PauseGame` l.2911-2920 / `ResumeGame` l.2922-2934. **시간(Time.timeScale)은 멈추지 않는다** |
| `bool worldReady` | GM l.99 | 모델 로딩 끝. l.387에서 true |
| `Mode mode = Mode.Planet` | GM l.79 (`enum Mode { Base, Planet }` l.13) | 현재는 Planet만 쓰는 것으로 보인다 (Base로 바꾸는 곳 미확인) |
| `int planetIndex = -1` | GM l.80 | 지금 있는 행성 (0 암석, 1 얼음, 2 크리스탈, 3 용암) |
| `bool traveling` | Travel.cs l.10 | 행성 이동, 오프닝 컷신, 이륙 연출 중. `TravelTo` l.63/105, `TravelSequence` l.282, `OpeningSequence` Story.cs l.483/514, `LiftoffSequence` Story.cs l.685 |
| `bool endingFlight` | GM l.2977 | 지구 귀환 연출 중. `EndingSequence` l.2978-3000, `OpenExpeditionPanel`(Prestige.cs l.23)에서 false |
| `bool openingPlaying` | Story.cs l.477 | 새 게임 오프닝 컷신 중. l.515에서 false |
| `bool expeditionOpen` | Prestige.cs l.18 | 다음 탐사(회차 결과) 패널 열림 |
| `bool rewardOpen` | Reward.cs l.14 | 기지 강화 보상 패널 열림 |
| `bool upPanelOpen` | GM l.3181 | 강화 창 열림. `OpenUpgradePanel(bool)` l.3189-3196, 실제 표시 조건은 `UpgradePanelVisible()` l.3199 |
| `bool travelPanelOpen` | TravelPanel.cs l.10 | 이동 목록 열림. `ToggleTravelPanel` l.82 |
| `settingsOpen` | Settings.cs l.23 | 설정 창 열림 (Update l.421에서 쓰는 이름은 이것을 읽는 프로퍼티로 보임, 정확한 이름 미확인) |
| `slotMode` | SaveSlots.cs l.9 (`enum SlotMode { None, NewGame, Continue, Save }` l.7) | 슬롯 선택 화면의 용도 |
| `scanActive` / `scanCooldownLeft` | GM l.84 / l.83 | 스캔 진행 / 재사용 대기 |
| `DischargeActive` | Hazard.cs l.48 | 재해(방전) 중. 스캔을 막는다 (GM l.1477-1481) |
| `AreaBuffActive` | AreaBuff.cs l.23 | 광역 채굴 중 |

### 1-3. `Update()` 분기 순서 (GM l.411-480)

위에서 아래로, 먼저 걸리면 그 아래는 그 프레임에 돌지 않는다.

| 줄 | 조건 | 하는 일 |
|---|---|---|
| l.415 | 항상 | `UpdateSettingsPanel()` (Settings.cs l.195-207) |
| l.416-420 | `inTitle` | `UpdateTitle()` / `UpdateLoadingAndTitleArt()` 후 return |
| l.421 | 설정 창 열림 | return |
| l.422 | `expeditionOpen` | `UpdateExpeditionPanel()` (Prestige.cs l.134) 후 return |
| l.423 | `rewardOpen` | `UpdateRewardPanel()` (Reward.cs l.86-94) 후 return |
| l.426-431 | Esc, `!traveling && !endingFlight`일 때만 | 강화 창이 열려 있으면 닫기 → 이동 목록이 열려 있으면 닫기 → 아니면 `TogglePause()` l.2905 |
| l.432-437 | `paused` | `UpdateControls()`, `HideNova()` 후 return |
| l.438 | | `UpdateNova()` (Story.cs l.322) |
| l.439 | `!worldReady` | return |
| l.440-444 | `traveling \|\| endingFlight` | return (연출은 코루틴이 돌린다) |
| l.445-471 | 평소 탐사 | `CheckEnding` l.445 → `CheckStoryTriggers` l.446 → `UpdateTutorial` l.447 → `UpdateFuelGauge` l.448 → `Look` l.450 → `HandleTeleportInput` l.451 → `HandleEndingKey` l.452 → `HandleBaseInput` l.453 → `HandleUpgradeInput` l.454 → `MoveProbe` l.455 → `UpdateScanner` l.456 → `UpdateMining` l.457 → `UpdateRegrow` l.458 → `UpdateHazard` l.459 → `UpdatePickaxe` l.460 → `UpdateBase` l.461 → `UpdateOreGlow` l.462 → `LimitOreLights` l.463 → `UpdateCamera` l.465 → `UpdateEnvDetail` l.466 → `UpdateUI` l.467 → `UpdateReturnMarker` l.468 → `UpdateDrone` l.469 → `UpdateDrill` l.470 → `UpdateControls` l.471 |
| l.473 | | `feedbackTimer` 감소 |
| l.474-479 | 10초마다 | `state.Save()` 자동 저장 (`autoSaveTimer` l.134) |

결과: 타이틀, 설정, 보상 패널, 회차 패널, 일시정지, 이동 중에는 채굴, 재해, 드릴, 드론, 자동 저장이 모두 멈춘다. 다리 스크립트가 "탐사 중인가"를 판단할 때는 아래 식을 쓰면 된다.

```
탐사 중 = !inTitle && worldReady && !paused && !traveling && !endingFlight
          && !expeditionOpen && !rewardOpen && !openingPlaying && 설정 창과 슬롯 창이 닫혀 있음
```

## 2. 기존 UI가 만들어지고 갱신되는 곳

공통: 전부 `BuildUI()` (GM l.2578-2806)와 `BuildMenus(Transform canvas)` (GM l.2810-2861)에서 만들어진다. HUD 계열의 부모는 `hud` (GM l.164 선언, "HUD" 오브젝트 l.2594-2597, Canvas의 자식)이고, 코드에서 부모 인자 이름은 `H`다. 화면 전체를 덮는 창은 `MakeScreen(canvas, 색)` (GM l.3122)으로 Canvas 바로 아래에 만든다.

**중요**: `hud`는 게임 코드가 상태에 따라 계속 켜고 끈다. 한 번 `hud.SetActive(false)` 해도 다시 켜진다. 켜는 곳: GM l.2900(StartGame), l.2930(ResumeGame), Reward.cs:117, Travel.cs:104, Travel.cs:279, Story.cs:513. 끄는 곳: GM l.2812, l.2915, l.3008, l.3088, Reward.cs:51, Prestige.cs:39, Travel.cs:127, Story.cs:525, Story.cs:686.

### 2-1. HUD (탐사 화면)

| UI | 만드는 곳 | 변수 (루트) | 부모 | 매 프레임 갱신 | 끄려면 |
|---|---|---|---|---|---|
| HUD 루트 | GM l.2594-2597 | `hud` (l.164) | Canvas | 위 "중요" 참고 | 통째로 끄면 안 된다 (강화 창, 이동 목록, 조준점, 재해 띠가 모두 자식) |
| 왼쪽 위 배경 상자 | GM l.2603 | `hudBg` (l.151) | hud | 없음 | `hudBg.gameObject.SetActive(false)` |
| 단계/목표 글자 | GM l.2608 | `stageText` (l.137) | hud | `UpdateUI` l.3346 `stageText.text = StageText()` (0.1초 간격, `HudTextInterval` l.3258) | `stageText.gameObject.SetActive(false)`. 단 `StageText()` l.3440-3471 안에 단계 상승 소리(l.3444)와 `lastStage` 갱신(l.3445)이 있으니 호출은 남겨 둘 것 |
| 인벤토리(광물 4칸 + 화물 막대) | GM l.2614-2620 "Inventory", 광물 아이콘/글자 l.2646-2674, `BuildCargoBar` 호출 l.2634 (PlayUI.cs l.46), `cargoText` l.2635 | `invRoot` (l.147), `oreIcon/oreAmtText/oreIconImg` (l.144-146), `oreWhText` (l.148), `cargoText` (l.137) | hud | `UpdateUI` l.3300-3318 (큰 숫자 = `state.Data.cargo[k]`, 작은 글자 = "창고 " + warehouse), `UpdateCargoBar` l.3329 (PlayUI.cs l.66), cargoText l.3331-3332 | `invRoot.SetActive(false)`. I 키가 다시 켠다(Tutorial.cs l.253)는 점 주의 |
| 창고 글자(옛것) | GM l.2639-2640 | `warehouseText` | hud | 꺼진 채로 둔다 (l.2640) | 이미 꺼져 있음 |
| 연료 게이지 | `BuildFuelGauge(H, …)` 호출 GM l.2682 (Story.cs l.145) | `fuelLabel`, `fuelPctText` (Story.cs l.14), `fuelFill` (l.15), `fuelShown` (l.17) | hud | `UpdateFuelGauge` Story.cs l.184-203 (Update l.448) | 루트가 따로 없다. 각 오브젝트를 끄거나 `BuildFuelGauge`가 만든 것을 묶는 부모를 새로 둬야 한다 (만든 오브젝트 전체 목록 미확인) |
| 연료 줄 글자 | `BuildFuelRowText(H, …)` 호출 GM l.2683 (PlayUI.cs l.434) | `fuelRowLabel`, `fuelRowPct` (PlayUI.cs l.432) | hud | `UpdateFuelRowText` PlayUI.cs l.448 (UpdateUI l.3347) | 두 글자의 gameObject를 끈다 |
| 행성 탭 | HUD에는 없다. 옛 `travelText`는 꺼 둠 (GM l.2679-2680) | | | | 행성 고르기는 2-7 이동 목록이 전부 |
| 조준점 | GM l.2693-2699 | `crosshair` (l.138) | hud | `UpdateCrosshair` l.3372 (UpdateUI l.3334) | 남겨 둘 것 (키트에 대체품 없음) |
| 채굴 진행 고리 | GM l.2702-2716 | `mineRing` (l.237) | hud | `UpdateUI` l.3265-3293 | `HbMineTiming`으로 바꾸면 l.3265-3293을 건너뛰게 해야 한다. 그냥 두는 쪽이 안전 |
| 아래 한 줄 상태(광역 채굴, 드론) | GM l.2719 `signalBg`, l.2722 `signalText` | `signalText` (l.137) | hud | `UpdateUI` l.3338-3345, 글은 `SignalText()` l.2187 → `AreaBuffText()` AreaBuff.cs l.168 | 키트에 같은 자리가 없으니 남기거나 `HbHud.SetLegend`로 옮긴다 |
| 피드백 글자 | GM l.2686 `feedbackBg`, l.2687 `feedbackText` | `feedbackText` (l.137), `feedbackBg` (l.151) | hud | 띄우기 `ShowFeedback(string msg)` l.3475-3479 (2.5초), 사라지기 `UpdateUI` l.3354-3365 | `ShowFeedback` 한 곳에서 키트 토스트로 돌리면 된다 (호출 36곳: GM 21, AreaBuff 5, Drone 3, Hazard 2, Tutorial 2, Drill 1, Reward 1, Travel 1) |
| 재해 경고 띠 | `BuildHazardBanner(H)` 호출 GM l.2746 (Hazard.cs l.63) | `hazardBg` (Hazard.cs l.26, 만들기 l.65), `hazardText` (l.25) | hud | `ShowHazardBanner` Hazard.cs l.108, `UpdateHazard` l.117-175 | `ShowHazardBanner` 한 곳에서 바꾼다 |
| 기지 없음 안내 | `BuildBaseHint(H)` 호출 GM l.2747 (BaseHint.cs l.12) | `baseHintBg` (l.9), `baseHintText` (l.8) | hud | `UpdateBaseHint` BaseHint.cs l.26-43 (UpdateUI l.3326) | `UpdateBaseHint`가 매번 SetActive(show)를 하므로(l.30-31) 한 번 꺼도 다시 켜진다. 함수 앞에서 막아야 한다 |
| 상호작용 안내(F 등) | `BuildInteractPrompt(H)` Tutorial.cs l.81 (BuildTutorial l.68에서 호출) | `interactRoot` (l.74, 만들기 l.83 "InteractPrompt") | hud | `UpdateInteractPrompt` Tutorial.cs l.182-205 (l.189에서 SetActive) | `UpdateInteractPrompt`에서 값을 `HbHud.SetPrompts`로 넘기고 원본 루트는 끈다 |
| 튜토리얼 카드 | `BuildTutorial(H)` 호출 GM l.2748 (Tutorial.cs l.46-71) | `tutBg` (l.36, 만들기 l.48), `tutText` (l.35) | hud | `UpdateTutorial` Tutorial.cs l.250-320 (켜기 l.317-318, 끄기 l.273/294-295) | 8장 B-3 참고. 원본 튜토리얼을 살리고 키트 튜토리얼은 쓰지 않는 쪽을 권한다 |
| 큰 알림 카드 | Tutorial.cs l.58 `hopBg`, l.61 `hopText` | `hopBg` (l.38), `hopText` (l.37) | hud | 띄우기 `ShowBigNotice(string text, float secs)` Tutorial.cs l.241-248, 사라지기 `UpdateHopHint` l.208-238 (l.214) | `ShowBigNotice` 한 곳에서 `HbScreenFx.Banner`로 돌린다 |
| 키 안내(처음 한 번) | `BuildKeyGuide(H)` Tutorial.cs l.386 (BuildTutorial l.70) | `keyGuideRoot` (l.357, 만들기 l.388 "KeyGuide") | hud | `UpdateKeyGuide` Tutorial.cs l.435-451 (Enter로 닫음 l.449) | 열려 있는 동안 Enter를 읽으므로 키트 창과 겹치지 않게 순서를 정한다 |
| 이동 목록 | `BuildTravelPanel(H)` TravelPanel.cs l.13-80 (BuildTutorial l.69) | `shipListRoot` (l.7, 만들기 l.16 "TravelPanel") | hud | `UpdateTravelPanel` l.89-117 (l.95에서 SetActive) | 2-7 참고 |
| 강화 창 | 2-5 참고 | `upPanel`, `upBackdrop` | hud | | |

HUD 밖(Canvas 바로 아래)에 있는 것:

| UI | 만드는 곳 | 변수 | 매 프레임 갱신 | 끄려면 |
|---|---|---|---|---|
| NOVA 대사 상자 | `EnsureNovaUI` Story.cs l.343 (처음 쓸 때 만듦, l.346에서 캔버스 검색, l.350 `novaRoot = bg.gameObject`) | `novaRoot` (l.224, "NovaBox"), `novaText` (l.225), `novaQueue` (l.230), `novaCur` (l.231) | `UpdateNova` l.322. 모든 대사는 `ShowNovaLine` l.306-317 한 곳을 지난다 (소리 ui_move l.316) | `ShowNovaLine`에서 키트 말풍선으로 보내고 `novaRoot.SetActive(true)`(l.314, l.329)를 막는다. 큐/시간 관리는 원본을 그대로 쓴다 |
| 이동 중 글자 | `EnsureTravelUI` Travel.cs l.30-48 | `travelLabel` (l.13) | `TravelSequence` 안 l.215-217, l.267 | 8장 E-1 참고 |
| 페이드 그림 | `EnsureTravelUI` Travel.cs l.30-48 ("TravelFade") | `fadeImage` (l.12) | `Fade` l.50, `ClearFade` l.110 | 원본 컷신 전부가 이 그림을 쓴다. 끄지 말 것 |
| 컷신 띠, 건너뛰기 안내, 경보 | `SetCutsceneUI` Story.cs l.431 (l.435 캔버스 검색) | `cutTop, cutBottom, cutHint` (l.428), `alarmImg` (l.429) | 오프닝/이륙 코루틴 | 그대로 둔다 |
| 감사 카드(최종 엔딩) | `ThanksCard` GM l.3045-3074 ("ThanksCanvas", sortingOrder 500 l.3047-3050) | 지역 변수 | anyKeyDown l.3070 | 키트 메뉴(10)보다 위, 키트 FX(1000)보다 아래에 그려진다 |

### 2-2. 타이틀 메뉴

| 항목 | 위치 |
|---|---|
| 루트 | `titlePanel` (GM l.164). `BuildTitleLayout(Transform canvas)` TitleScreen.cs l.34-115에서 `MakeScreen`으로 만든다 (l.36). Canvas 자식 |
| 배경 그림 | "TitleArt" l.45, `titleBgRt` (l.18). `UpdateLoadingAndTitleArt` l.207-242에서 직접 천천히 확대/이동한다 (l.210-216) |
| 로고 | "Logo" l.75 (지역 변수, 필드 없음) |
| 버튼 묶음 | "TitleMenu" l.93-95. 버튼은 GM l.2817-2820: "처음부터" → `OpenSlotPicker(SlotMode.NewGame)`, "이어하기" → `OpenSlotPicker(SlotMode.Continue)`, "설정" → `OpenSettingsPanel`, "종료" → `QuitGame`. `startBtn` (l.166), `continueBtn` (SaveSlots.cs l.17) |
| 키 입력 | `Input.*`를 직접 읽지 않는다. uGUI EventSystem의 방향키/Enter 내비게이션과 마우스(`UiButtonFx.cs`: 마우스를 올리면 선택). `UpdateTitle` l.2863-2874와 `EnsureSelected` l.2878이 선택이 풀리면 다시 잡아 준다 |
| 안내 글 | TitleScreen.cs l.105-108 (지역 변수) |
| 버전 글 | TitleScreen.cs l.109-111, 글자 그대로 `"HOMEBOUND  v0.9"` (l.110). `Application.version`은 1.0 (`ProjectSettings.asset` l.152 `bundleVersion: 1.0`) |
| 로딩 화면 | `loadingPanel` (TitleScreen.cs l.11), `BuildLoadingScreen` l.132 (l.134 MakeScreen), 로딩 글자 `startLabel/loadLabel` (GM l.167-168), `loadFill` (l.169), `loadDone` (l.170) |
| 끄려면 | `titlePanel.SetActive(false)`. 단 `ReturnToTitle` l.3090이 다시 켠다. 키트 타이틀로 바꾸려면 l.3090과 l.2898을 함께 고쳐야 한다 |

### 2-3. 저장 슬롯 선택 (SaveSlots.cs)

| 항목 | 위치 |
|---|---|
| 루트 | `slotPanel` (l.10). `BuildSlotPanel(Transform canvas)` l.19-46 (l.21 MakeScreen, Canvas 자식). GM l.2832에서 호출 |
| 열기/닫기 | `OpenSlotPicker(SlotMode)` l.49-63 (일시정지 창을 잠깐 숨김 l.59), `CloseSlotPanel` l.76-92 |
| 버튼 갱신 | `RefreshSlotButtons` l.65. 칸 요약 글은 `GameState.SlotSummary(int)` (GameState.cs l.66-82) |
| 고른 뒤 | `OnSlotChosen` l.94-137. 덮어쓰기는 같은 칸을 한 번 더 눌러야 한다 (`pendingSlot` l.98-103) |
| 끄려면 | `slotPanel.SetActive(false)`만으로는 `slotMode`가 남는다. 반드시 `CloseSlotPanel()`을 부를 것 |

### 2-4. 일시정지 메뉴, 조작법 상자, 설정

| UI | 위치 |
|---|---|
| 일시정지 루트 | `pausePanel` (GM l.164), GM l.2824-2831 (MakeScreen, Canvas 자식). 버튼: "계속하기" `ResumeGame` l.2827, "저장하고 종료하기" `OpenSlotPicker(SlotMode.Save)` l.2828, "설정" l.2829, "종료" `QuitGame` l.2830 |
| 조작법 상자 | `controlsPanel` (GM l.164, "Controls" l.2836-2860), `controlsGroup` (l.165), 글자 `hintText` (l.2845). 내용은 `ControlsLeft` l.278-285, `ControlsRight` l.286-292. `UpdateControls` l.3105-3112가 `controlsPanel.SetActive(paused)` (l.3107)를 매 프레임 한다 |
| 열기/닫기 | `TogglePause` l.2905, `PauseGame` l.2911-2920 (hud 끔 l.2915, 창 켬 l.2916-2917, 커서 풀기, `Sfx.SetPaused(true)`), `ResumeGame` l.2922-2934 |
| 설정 루트 | `settingsPanel` (Settings.cs l.20). `BuildSettingsPanel(Transform canvas)` l.87 (l.89 MakeScreen). GM l.2833에서 호출 |
| 설정 함수 | `LoadSettings` l.27, `ApplyVolume` l.39 (`AudioListener.volume`), `ApplyQuality` l.42, `ApplyScreenMode` l.68, `SaveSettings` l.78, `OpenSettingsPanel` l.119, `CloseSettingsPanel` l.131, `ChangeSetting` l.151, `UpdateSettingsPanel` l.195-207 |
| 설정 저장 키 | PlayerPrefs `"opt_volume"`, `"opt_sens"`, `"opt_quality"`, `"opt_windowed"` (l.10). 감도 범위 0.5~6, 기본 3 (l.12). 값은 `static float MouseSens` (l.16) |
| 끄려면 | 일시정지: `pausePanel`과 `controlsPanel`을 끄되 `UpdateControls` l.3107이 조작법 상자를 다시 켜므로 그 줄도 막아야 한다. 설정: `OpenSettingsPanel` 대신 키트 설정을 열면 된다 |

### 2-5. 강화 창

| 항목 | 위치 |
|---|---|
| 루트 | `upPanel` (GM l.156, "UpgradePanel" l.2738-2743, hud 자식), 어두운 배경 `upBackdrop` (l.2728-2736) |
| 줄 만들기 | `BuildUpgradeHeader(panel)` 호출 GM l.2758 (PlayUI.cs l.78, 안내 글 "↑↓ 선택 Enter 강화" l.93), 열/줄 GM l.2761-2805, `BuildUpgradeSectionHead` PlayUI.cs l.101, `BuildUpgradeRow` l.114. 변수 `upBtns/upLabels/upCostIcon/upCostText` (GM l.152-155), 선택 `upSel` (l.157) |
| 마우스 | 줄의 onClick: GM l.2797-2804. 첫 클릭은 선택, 같은 줄을 다시 클릭하면 `BuyUpgrade(idx)` |
| 열기 | F 키로만 연다 (`HandleBaseInput` GM l.662-676 → `OpenUpgradePanel(true)` l.3189-3196). 열면 커서가 풀린다. 기지 근처에 있다고 저절로 뜨지 않는다 |
| 키 | `HandleUpgradeInput` GM l.3202-3218: ↓↑ l.3210-3211, 휠 l.3213, Enter l.3217 |
| 갱신 | `UpdateUI` l.3322-3323 (`upPanel.SetActive(canUp)`), `UpdateUpgradeRows(bool visible, bool textDue)` PlayUI.cs l.243-332 (잠금 글 l.285-288, 레벨 l.296-301, 설명 l.304-308, 비용 l.314-330), `UpdateUpgradeDecor` l.360 |
| 끄려면 | `UpdateUI` l.3322가 매 프레임 SetActive를 하므로 한 번 꺼서는 안 된다. `canUp`을 false로 만드는 스위치를 넣고, `upPanelOpen`은 그대로 상태로 쓴다 |

### 2-6. 보상 패널, 다음 탐사 패널

| UI | 위치 |
|---|---|
| 보상 패널 | `rewardPanel` (Reward.cs l.9). `EnsureRewardUI` l.58 (처음 열 때 만듦, l.61 캔버스 검색, l.62 MakeScreen). `OpenRewardPanel` l.31-56 (hud 끔 l.51, 커서 풀기), `UpdateRewardPanel` l.86-94 (숫자 1~3), `PickReward(int)` l.100-122 (`ChooseReward` l.105, Save l.106, 피드백 l.108, NOVA l.111, 닫기 l.116, hud 켬 l.117). 대사 표 `EvolveLines` l.17-29 |
| 다음 탐사 패널 | `expeditionPanel` (Prestige.cs l.12). `EnsureExpeditionUI` l.52 (l.55 캔버스 검색, l.56 MakeScreen). `OpenExpeditionPanel` l.21-50, `RefreshExpeditionUI` l.85, `TryBuyPerk` l.107, `DepartNextExpedition` l.118-131, `UpdateExpeditionPanel` l.134 |
| 끄려면 | 둘 다 `rewardOpen` / `expeditionOpen`이 Update를 막는 상태다. 화면만 끄면 게임이 멈춘 채로 남는다. 키트 화면으로 바꾸더라도 고르기/출발은 `PickReward(int)` / `DepartNextExpedition()`을 불러 끝내야 한다 |

### 2-7. 이동 목록 (TravelPanel.cs)

- 루트 `shipListRoot` (l.7, hud 자식), 상태 `travelPanelOpen` (l.10), 열 수 있는 거리 `TravelPanelReach = 16` (l.11).
- `ToggleTravelPanel` l.82, `UpdateTravelPanel` l.89-117 (Tutorial.cs l.258에서 호출).
- 숫자 키 1~4 (GM l.722)와 5 (GM l.2957)는 **이 목록이 열려 있을 때만** 듣는다.

## 3. 입력을 읽는 곳 전부

`Assets/Scripts` 전체를 `Input.`으로 검색한 결과다. `Assets/Editor`에는 입력을 읽는 코드가 없다.

| 파일:줄 | 키 | 하는 일 | 듣는 상태 |
|---|---|---|---|
| GM:426 | Esc | 강화 창 닫기 → 이동 목록 닫기 → 일시정지 켜고 끄기 | 타이틀/설정/보상/회차 패널이 아니고, `!traveling && !endingFlight` |
| GM:538-539 | `GetAxis("Mouse X"/"Mouse Y")` × `MouseSens` | 시점 돌리기 (`Look` l.533-550) | 탐사 중, 커서가 잠겨 있을 때만 |
| GM:541-542 | ← → | 시점 좌우 | 탐사 중 |
| GM:546-547 | ↑ ↓ | 시점 위아래 | 탐사 중, `!UpgradePanelVisible()` |
| GM:664 | F | 상황별: 기지 조준 시 제출 + 강화 창 열기, 세워 둔 탐사선 조준 시 이동 목록, 기지 밖에서는 드론 호출 (`HandleBaseInput` l.662-676, 드론은 Drone.cs `TrySendDrone` l.76-92) | 탐사 중 |
| GM:675 | B | 기지 건설 `TryBuildBase` | 탐사 중 |
| GM:722 | 1~4 (Alpha, Keypad) | 행성 이동 `TeleportTo` | 탐사 중, `travelPanelOpen`일 때만 |
| GM:1400-1403 | W A S D | 이동 (`MoveProbe` l.1397-1441) | 탐사 중 |
| GM:1427 | Space | 점프 | 탐사 중, `!upPanelOpen` |
| GM:1445 | 마우스 왼쪽 (누르고 있기) | 채굴 `MineHeld` | 탐사 중, `!upPanelOpen` |
| GM:1475 | E | 스캔 | 탐사 중 |
| GM:1503 | R | 광역 채굴 `TryAreaBuff` (AreaBuff.cs l.25) | 탐사 중 |
| GM:2957 | 5 (Alpha, Keypad) | 지구 귀환 `TryStartEnding` | 탐사 중, `travelPanelOpen`일 때만 |
| GM:3070 | 아무 키 | 감사 카드 닫기 | 최종 엔딩 |
| GM:3210-3211 | ↓ ↑ | 강화 줄 선택 | 강화 창 열림 |
| GM:3213 | 마우스 휠 | 강화 줄 선택 | 강화 창 열림 |
| GM:3217 | Enter, 키패드 Enter | `BuyUpgrade(upSel)` | 강화 창 열림 |
| Reward.cs:90-92 | 1~3 (Alpha, Keypad) | `PickReward` | `rewardOpen` |
| Settings.cs:198 | Esc | 설정 닫기 | 설정 창 열림 (타이틀에서도) |
| Settings.cs:202 | → ← | 설정 값 바꾸기 | 설정 창 열림 |
| Story.cs:601 | 아무 키 | 오프닝 건너뛰기 (시작 0.6초 뒤부터) | 오프닝 컷신 |
| Tutorial.cs:155, 198 | `Input.mousePosition` | 조준 판정 (커서가 풀려 있을 때) | 탐사 중 |
| Tutorial.cs:253 | I | 인벤토리 켜고 끄기 | 탐사 중 |
| Tutorial.cs:266 | T | 튜토리얼 건너뛰기 | 탐사 중, 튜토리얼 진행 중 |
| Tutorial.cs:449 | Enter, 키패드 Enter | 키 안내 닫기 | 키 안내가 떠 있을 때 |
| uGUI EventSystem | 방향키, Enter/Space(Submit), 마우스 | 타이틀, 일시정지, 슬롯, 설정, 보상, 회차 패널의 버튼 | 해당 창이 켜져 있을 때 |

키트 쪽에서 스스로 입력을 읽는 곳(겹치는지 볼 것, 모두 `Assets/HomeboundUI/Runtime/`):
`HbTitleMenu.cs` l.208-214 (↑↓ W S, Enter, **Space**, 클릭), `HbPause.cs` l.261-268 (↑↓ W S, Enter, Esc, 클릭), `HbSettings.cs` l.348-357, `HbUpgradePanel.cs` l.319-324 (↑↓, 휠, Enter), `HbSummary.cs` l.277-278 (Enter, Space, 클릭), `HbChoice.cs` l.178-183 (←→ A D, Enter, 클릭), `HbKeys.cs` l.503-527, `HbAchievements.cs` l.214, `HbIdle.cs` l.174, `HbTutorial.cs` l.275 (건너뛰기 키를 누르고 있기, 기본 Tab l.50), `HbDialogue.cs` l.199 (AdvanceKey), 그리고 다리 틀 `Template/HbGameBridgeTemplate.cs` l.193 (Esc).

## 4. 사건이 실제로 일어나는 함수

| 사건 | 파일:함수:줄 | 메모 (다리에서 부를 자리) |
|---|---|---|
| 채굴 진행 | GM `UpdateMining` l.1782-1817 → `MineStep` l.1819-1827 | **타격 횟수가 없다.** 누르고 있으면 진행도가 연속으로 찬다. 대상은 `TargetDeposit()` l.1453-1468 (스캔된 매장지 중 가장 가까운 것, 조준이 아니라 거리, `MineReach = 2.4` l.51) |
| 곡괭이 타격 순간 (보이는 것만) | GM `UpdatePickaxe` l.1738-1779, 맞는 순간 l.1760-1774 | 0.5초마다 한 번. 불꽃, 빛, `shakeT = 0.16` l.1769, 소리 `pick_hit`/`pick_hit_b` l.1771, 헛손질 `pick_miss` l.1773. `OnMineHit`은 여기에 건다 |
| 매장지 다 캠 (화물 증가) | GM `Harvest` l.1829-1863 | `double amount = state.DepositAmount` l.1832, `state.AddCargo` l.1833, `AddMined` l.1834, `MarkHarvested` l.1837, `ScheduleRegrow` l.1838, 조각 `SpawnOreShatter` l.1858, `SaveSoon` l.1860, 소리 `Sfx.Harvest(d.ore)` l.1861, 피드백 l.1862. `OnOreMined`은 l.1834 뒤 |
| 광역 채굴로 여러 개 캠 | GM `UpdateMining` l.1806-1816 | 한 프레임에 `Harvest`가 여러 번 불릴 수 있다 |
| 화물 가득 차서 막힘 | GM `UpdateMining` l.1792-1800 | `Sfx.Play("cargo_full")` l.1794, 피드백 l.1796-1798, 한 번만 알리는 `cargoFullWarned` (l.258) |
| 스캔 발사 | GM `UpdateScanner` l.1471-1540, 발사 l.1487-1500 | 소리 `scan_fire` l.1498. 방전 중 막힘 l.1477-1481, 대기 중 l.1482-1486 |
| 스캔으로 찾음 (하나씩) | GM `UpdateScanner` l.1507-1527 | 파동이 닿는 순서대로 드러난다. 찾은 프레임마다 `Sfx.Play("scan_find", 1f)` l.1528 |
| 스캔 끝 (찾은 개수) | GM `UpdateScanner` l.1529-1533 | `scanFound` (l.88)로 개수를 세고 피드백. 하나도 없으면 "근처에 자원이 없습니다" 류 문구 (l.1532) |
| 제출 | GM `SubmitCargo` l.726-740 | 소리 `submit` l.734, `double got = state.Submit()` l.737, Save l.738, 피드백 l.739. `Submit()`은 합계만 돌려준다 (GameState.cs l.641-652). 광물별 양이 필요하면 **부르기 전에 `state.Data.cargo`를 복사**해 둘 것 |
| 드론 배달 | Drone.cs `UpdateDrone` l.18-68, 도착 l.41-50 | `state.DroneDeliver(droneLoad)` l.47, Save l.48, 피드백 l.49. 보내기 `TrySendDrone` l.76-92 → `StartDroneTrip` l.104-137. 취소 `CancelDrone` l.141-153 |
| 기지 건설 | GM `TryBuildBase` l.678-714 | `state.TryBuildBase` l.691, 소리 `build` l.697, `RefreshBase` l.698, Save l.712, 피드백 l.713 |
| 강화 구매 | GM `BuyUpgrade(int idx)` l.3220-3255 | `state.Buy` l.3227. 성공: 피드백 l.3244, 소리 `upgrade` l.3246, Save l.3247. 실패: l.3252-3253 (소리 `fail`) |
| 기지/탐사선 단계 상승 (BaseEvolve) | GM `BuyUpgrade` l.3229-3237 | `evolveT = 0`, `evolveSwapPending`, 소리 `fanfare` l.3234. 그 뒤 `OpenRewardPanel()` l.3248 |
| 모델 교체 | GM `UpdateBase` l.593-657 (진행 0.35 이상에서 `RefreshEvolveVisuals` 호출 l.601-610), `RefreshEvolveVisuals` l.1183-1192, `RefreshBase` l.1142-1177 | 옛 모델을 Destroy하고 새로 Instantiate한다. 옛/새 Transform을 함께 들고 있는 순간이 없다. `UpdateBase`가 `baseRoot.localScale`을 매 프레임 쓴다 (l.633) |
| 보상 고름 | Reward.cs `PickReward(int)` l.100-122 | `OnReward`는 l.108 자리 |
| 행성 해금 | 별도 사건 함수 없음. `state.IsPlanetUnlocked(p)` (GameState.cs l.190)가 BaseEvolve 레벨로 계산 | 알림은 Tutorial.cs `UpdateHopHint` l.217-224 (`hopHintShown`, `NovaEnqueue`, `ShowBigNotice`). `OnPlanetUnlocked`는 `BuyUpgrade`의 BaseEvolve 분기(l.3229-3237)에서 구매 전후 `IsPlanetUnlocked`를 비교해 부르는 것이 정확하다 |
| 이동 시작 | GM `TeleportTo` l.742-752 (잠김 피드백 l.747, `StartCoroutine(TravelTo(p))` l.751) → Travel.cs `TravelTo(int p, string label = null, GameObject planetOverride = null)` l.61-107 | `traveling = true` l.63. 출발할 때 화물을 자동으로 창고에 넣는다: `state.BankCargoRaw()` l.70, Save l.71, 피드백 l.72 |
| 이동 진행 | Travel.cs `TravelSequence` l.115-283 | 소리 `takeoff` l.121, hud 끔 l.127, 글자 l.215, 반복 l.220-261, 진행도 `k = t / TravelTime` l.222 (`TravelTime = 3.4` l.19), 장면 위치 `TravelOrigin (0,5000,0)` l.18. **주 카메라 `cam`을 직접 옮긴다** |
| 도착 | Travel.cs `TravelSequence` 소리 `land` l.264, `EnterPlanet(p)` l.274, hud 켬 l.279, `traveling = false` l.282 | GM `EnterPlanet` l.756-792, 피드백 "착륙:" l.790 |
| 단계 완료 | 별도 사건 함수 없음. GM `StageText()` l.3440-3471 안에서 `state.CurrentStage`가 `lastStage`(l.135)와 달라지면 소리 `ui_confirm` l.3444, `lastStage` 갱신 l.3445 | `OnStageCleared` 류는 여기에 건다. HUD 글자를 꺼도 `StageText()` 호출은 남겨야 한다 |
| 연료 게이지 변화 | Story.cs `UpdateFuelGauge` l.184-203 (`fuelShown` l.17), 값 `FuelPercent()` l.21, 10%마다 대사 `CheckFuelLine` l.114-123 (대사 표 `FuelLines` l.24) | `OnFuelMilestone`은 `CheckFuelLine`과 겹친다 |
| 귀환 가능해짐 | GM `CheckEnding` l.2945-2952 (`EndingReady()` l.2943) | 피드백, 소리 `fanfare`, `SpawnEndingBeacon` (MapFill.cs l.82). 한 번만: `endingReadyNotified` l.2938 |
| 지구 귀환 시작 | GM `HandleEndingKey` l.2954-2965 → `TryStartEnding` l.2968-2975 (`endingSeen`, Save l.2972) → `EndingSequence` l.2978-3000 | `LiftoffSequence` (Story.cs l.677-740, 소리 `takeoff` l.726) l.2988 → `TravelTo(0, "지구로 귀환", earth)` l.2990 → 최종 회차면 `FinalEnding` l.2996, 아니면 `OpenExpeditionPanel` l.2997 → `ClearFade` l.2998 |
| 회차 결과 패널 | Prestige.cs `OpenExpeditionPanel` l.21-50 | `endingFlight = false` l.23, **`lastStarGain = state.CompleteExpedition()` l.27 (여기서 회차 데이터가 초기화된다)**, Save l.31, hud 끔 l.39, 패널 켬 l.40 |
| 다음 회차 출발 | Prestige.cs `DepartNextExpedition` l.118-131 | `EnterPlanet(0)` l.125, `StartGame()` l.126. 영구 연구 구매 `TryBuyPerk` l.107 (Save l.112) |
| 최종 엔딩 | GM `FinalEnding` l.3004-3042 | `finalSeen` + Save l.3006-3007, hud 끔 l.3008, `TravelTo`(미지 행성) l.3027, `ThanksCard` l.3032-3033, `CompleteExpedition` l.3035, `EnterPlanet(0)` l.3040, `ReturnToTitle` l.3041 |
| 새 게임 시작 | SaveSlots.cs `OnSlotChosen` NewGame 분기 l.107-116 | `GameState.Slot = slot`, `ResetData`, Save l.110, `ResetRunSession` l.112, `EnterPlanet(0)` l.113, `StartGame` l.114, `StartCoroutine(OpeningSequence())` l.115 |
| 오프닝 끝 | Story.cs `OpeningSequence` l.479-519 | `EnterPlanet(0)` l.511, hud 켬 l.513, `traveling = false` l.514, `openingPlaying = false` l.515, `NovaSayNow` l.517, `Fade` l.518. 건너뛰기는 `OpeningInner` (l.521~) 안 l.601 |
| 이어하기 직후 | SaveSlots.cs `OnSlotChosen` Continue 분기 l.118-128 | `LoadSlot` l.120, `EnsureTierModelsAsync` l.121, `ResetRunSession` l.123, `EnterPlanet(0)` l.124, `MigrateStoryFlags` l.125, `StartGame` l.126, `rewardPending`이 있으면 `OpenRewardPanel` l.127. `OnGameLoaded`는 l.126 뒤 |
| 타이틀로 돌아감 | GM `ReturnToTitle` l.3076-3094 | Save l.3081, `inTitle = true` l.3084, 창 정리 l.3087-3089, `titlePanel` 켬 l.3090. 일시정지의 "저장하고 종료하기"는 SaveSlots.cs Save 분기 l.130-135 (Save l.132, `ReturnToTitle` l.134) |
| 재해 피격 | Hazard.cs `StrikeImpact` l.331-355 | 맞으면 `state.LoseCargo` l.340, `shakeT = 0.4` l.350, 소리 `fail` l.351, 피드백 l.353, Save l.354. 경고/진행/끝은 `UpdateHazard` l.122-133 / l.135-152 / l.167-174 |

### Save를 부르는 곳 전부

| 위치 | 언제 |
|---|---|
| GM l.474-479 | 10초마다 자동 (`state.Save()`는 바뀐 것이 없으면 건너뛴다, GameState.cs l.758-778) |
| GM `OnApplicationQuit` l.483 | 프로그램 종료 (드론 취소 후 저장) |
| GM `SaveSoon()` l.487-490 | 곧 저장 예약. `Harvest` l.1860, Drill.cs l.33에서 쓴다 |
| GM l.712 | 기지 건설 |
| GM l.738 | 제출 |
| GM l.2972 | 귀환 시작 |
| GM l.3006-3007 | 최종 엔딩 시작 |
| GM l.3081 | 타이틀로 돌아감 |
| GM l.3100 | `QuitGame` l.3096-3102 (항상 저장하고 종료) |
| GM l.3247 | 강화 구매 |
| SaveSlots.cs l.110, l.132 | 새 게임, 저장하고 종료 |
| Reward.cs l.106 | 보상 고름 |
| Prestige.cs l.31, l.112 | 회차 완료, 영구 연구 구매 |
| Travel.cs l.71 | 이동 출발 시 화물 자동 입고 |
| Drone.cs l.48, l.148 | 드론 배달, 드론 취소 |
| Hazard.cs l.354 | 재해 피격 |

"저장하지 않고 종료"는 원본에 없다. 종료 경로는 모두 저장한다.

## 5. 값이 있는 곳

`state`는 GM l.77의 `GameState state`. 줄 번호는 `GameState.cs`.

| 값 | 어디 | 형 | 메모 |
|---|---|---|---|
| 창고 (광물별) | `state.Data.warehouse[ore]` (l.10) | `double[]` 길이 4 | 제출, 드론, 드릴, 이동 시 자동 입고로 늘고 강화 비용으로 준다 |
| 화물 (광물별) | `state.Data.cargo[ore]` (l.11) | `double[]` | `AddCargo` l.606, `LoseCargo` l.613, `BankCargoRaw` l.628, `Submit` l.641-652 |
| 화물 합계 / 한도 | `state.CargoTotal` l.490 / `state.CargoCap` l.487 (`CargoCapAt` l.488) | `double` / `double` | 기본 `Balance.CargoBase = 30` (Balance.cs l.28) |
| 누적 채굴량 | `state.Data.mined[ore]` (l.12), `state.Mined(int ore)` l.308, `AddMined` l.302 | `double` | **단계 목표는 이 값으로 잰다** (창고가 아니다) |
| 연료 진행 | `state.FuelProgress` l.228-263 (0~1), `RunFuelProgress` l.268 | `double` | 화면 값은 GM의 `FuelPercent()` (Story.cs l.21): 귀환 준비가 되기 전에는 99에서 멈춘다. 2회차부터 이름이 "에너지"로 바뀐다 (Story.cs의 라벨 처리, 정확한 줄 미확인) |
| 현재 단계 | `state.CurrentStage` l.292-300 | `int`, 0부터 | 다 끝나면 `Balance.Stages.Length`(=4)와 같아진다. 배열 범위 주의 |
| 단계 목표량 | `state.StageGoal(int s)` l.224, 완료 여부 `StageDone(int)` l.204 | `double` | 단계 표 `Balance.Stages` (Balance.cs l.127-132): 1단계 첫 착륙 200 / 2단계 얼음 탐사 1200 + 탐사선 Lv3 / 3단계 결정 채집 3000 + 탐사선 Lv6 / 4단계 기지 완성 (광물 목표 없음, ore = -1). 회차 배수 `ExpeditionGoalMul {1, 60, 700, 8000}` (Balance.cs l.199), `ExpScale` l.218 |
| 단계 목표 현재값 | `state.Mined(Stages[s].ore)` | `double` | 화면 문장은 GM `StageText()` l.3440-3471 (다 끝남 l.3447-3448, 잠긴 행성 l.3453-3459, 진행 l.3462-3467, 회차 머리말 l.3468) |
| 탐사선 레벨 합 | `state.ProbeLevel` l.166-174 | `int` | 앞 6개 강화(`Balance.ProbeUpgradeCount = 6`, Balance.cs l.138) 레벨의 합. 목표는 단계 2, 3에만 있다 (Lv3, Lv6) |
| 기지 수 | `state.BasesBuilt` l.312, `IsBaseBuilt(int p)` l.310, `Data.baseBuilt` (l.14) | `int` / `bool` | 4단계 목표에 쓰인다. 건설 비용 `Balance.BaseBuildCost = 5` (Balance.cs l.31) |
| 강화 레벨 | `state.Level(Balance.Up)` l.95, `Data.levels[i]` (l.13) | `int` | `enum Up { Engine, Scanner, DeepScanner, Signal, Mining, Cargo, Refine, Drill, BaseEvolve, LavaCore, Collect, Drone }` (Balance.cs l.137), 12개 |
| 강화 비용 | `state.Cost(int i)` l.369, `CostAt` l.372, 내는 광물 `CostOre(int i)` l.400 | `double` / `int` | 회차 배수 `ExpeditionCostMul {1, 250, 5000, 100000}` (Balance.cs l.200), `CostExpScale` l.220. 상위 광물 조건 `NeedsUpper` l.428, `UpperOre` l.419, `TierOreAt` l.412 |
| 강화 살 수 있나 | `state.CanBuy(int i)` l.439, 사기 `Buy` l.446-454 | `bool` | |
| 강화 잠금 | `state.IsUnlocked(int i)` l.336 (선행 강화), `IsOpenInRun(int i)` l.334 (회차 조건 `minExpedition`, Balance.cs l.184) | `bool` | 잠금 문구는 PlayUI.cs l.285-288에서 만든다 |
| 강화 최대 | `state.IsMaxed(int i)` l.345, 목표 레벨 `GoalLevel(int i)` l.121, `IsGoalMet` l.348, `IsOverGoal` l.397 | `bool` / `int` | 정의는 `Balance.Upgrades` (Balance.cs l.288-324). `infinite`(Balance.cs l.191)인 강화는 최대가 없다: 채굴 팔, 화물칸, 정제 장치, 용암 코어, 채집 증폭. 기지/탐사선 강화는 회차별 상한 `state.EvolveCap` l.117 (`EvolveCapByRun {3, 6, 9, 9}`, Balance.cs l.148) |
| 강화 효과 미리보기 | `state.EffectPreview` l.513 | 문자열 | 설명 글은 PlayUI.cs `ShortDesc` l.349 |
| 행성 해금 | `state.IsPlanetUnlocked(int p)` l.190 | `bool` | `p == 0` 이거나 BaseEvolve 레벨 ≥ p |
| 현재 행성 | GM `planetIndex` (l.80) | `int` | 저장 데이터가 아니다. 불러오면 항상 0번 행성에서 시작 (`EnterPlanet(0)`) |
| 행성 표 | `Balance.Planets` (Balance.cs l.94; 암석 l.97, 얼음 l.102, 크리스탈 l.106, 용암 l.110), 광물 이름 `Balance.OreName` (l.7) | | 행성 4개. 지구는 행성 표에 없고 귀환 키(5)로만 간다 |
| 회차 번호 | `state.Data.expedition` (l.28) | `int`, 1부터 | 마지막 회차 `Balance.FinalExpedition = 4` (Balance.cs l.247), `IsFinalExpedition` l.225, `IsFreeRun` l.223 |
| 항성 데이터(회차 재화) | `Data.starData` (l.29), `starDataTotal` (l.30), `StarDataGain` l.560, `BuyPerk` l.564, `Data.perks` (l.31) | `double` | 영구 연구 표 `Balance.Perks` (Balance.cs l.266-272) |
| 보상 | `Data.rewards` (l.32), `Data.rewardPending` (l.33), `RewardOptions` l.137, `ChooseReward` l.153 | | 표 `Balance.Rewards` (Balance.cs l.158-168) |
| 외형 단계 | `state.ProbeTier` l.113, `VisualTier(int p)` l.114 | `int` 0~9 | 모델 표 `Balance.BaseTiers` (Balance.cs l.142), `ProbeTiers` (l.144) |
| 스캔 | `ScanRadius` l.466, `ScanCooldown` l.467, GM `scanCooldownLeft` (l.83) | `float` | "스캔 준비됨" = `scanCooldownLeft <= 0 && !scanActive && !DischargeActive` |
| 채굴 시간 / 매장지 양 | `MineTime` l.475 / `DepositAmount` l.504 | `float` / `double` | 기본 양 `Balance.DepositYield = 6` (Balance.cs l.25) |
| 저장 칸 | `GameState.Slot` (static, l.54), `SlotCount => 2` l.55, `SlotPath` l.56, `SlotHasData` l.63, `SlotSummary(int)` l.66-82, `LoadSlot` l.85 | | 파일 `save_v4.json`, `save_v4_slot2.json` (persistentDataPath) |
| 숫자 표시 | `Balance.Format(double)` (Balance.cs l.327-340) | | K, M, B, T, Qa … 로 줄여 쓴다 |

## 6. 효과음, 모델, 글꼴

### 6-1. 효과음 (Sfx.cs)

| 항목 | 위치 / 내용 |
|---|---|
| 초기화 | `public static void Init(Camera cam)` l.91. 배치 모드에서는 끈다 (l.95) |
| 재생 | `public static void Play(string id, float vol = 1f, float pitchJitter = 0.05f)` l.130-141. **음높이 인자가 없다** (흔들림 폭만 있다) |
| 채집음 | `public static void Harvest(int ore)` l.147 (`HarvestPitch` l.144). 파일은 `harvest_0`, `harvest_1`. **`"harvest"`라는 이름만으로는 재생되지 않는다** |
| 그 밖 | `Step(int planet)` l.175, `AttachBaseHum` l.211, `PlayAmbience(int)` l.234, `StopAmbience` l.265, `SetPaused(bool)` l.431, `TravelLoop(bool)` l.436, `TravelSpeed(float)` l.455 |
| 음높이 | 내부 함수 `static void PlayClip(AudioClip clip, float vol, float jitter, float pitch = 1f)` l.502-526 에는 pitch가 있다 (l.524). private이라 밖에서 못 부른다. 음높이를 쓰려면 `Sfx.cs`에 public 함수 하나(예: `PlayPitched(string id, float vol, float pitch)`)를 추가해야 한다. 추가하지 않으면 `Sfx.Play(id, 1f, 0f)`로 대신한다 |
| 연속 재생 제한 | `MinGap(id)` l.481-491: fail 0.6초, fanfare 2.0초, scan_cooldown 0.4초, ui_move 0.08초, 그 밖 0.03초. `Gate` l.494가 같은 이름을 간격 안에 다시 부르면 버린다 |
| 기본 음량 | `BaseVol(id)` l.531-553. 모르는 이름은 0.5 |
| 소리 찾기 | `GetClip(id)` l.598-626: 캐시 → `SfxFile.TryLoad(id)` (SfxFile.cs l.9, 경로 l.14) → 파일이 없으면 코드로 만든 소리. 코드 소리가 있는 이름 15개: `pick_hit, pick_miss, scan_fire, scan_find, scan_cooldown, cargo_full, submit, upgrade, fanfare, build, fail, ui_move, ui_confirm, takeoff, land`. 파일도 코드 소리도 없으면 조용히 무시 |
| 파일 위치 | `Assets/StreamingAssets/Audio/sfx/*.wav`. 지금 있는 것: amb_0~3, base_hum, build, cargo_full, fail, fanfare, harvest_0, harvest_1, land, pick_hit, pick_hit_b, pick_miss, scan_cooldown, scan_find, scan_fire, spot_{0~3}_{0~3}, step_{0~3}_{0~3}, submit, takeoff, travel_loop, ui_confirm, ui_move, upgrade |
| 새 wav 추가 | 같은 폴더에 `{이름}.wav`를 넣기만 하면 `Sfx.Play("{이름}")`으로 나온다. **16비트 PCM WAV만** 읽는다 (`ParseWav` SfxFile.cs l.26, 형식 검사 l.42, l.52). 음량/간격을 따로 주려면 `BaseVol`, `MinGap`에 case를 더한다 |
| 키트가 쓰는 이름 | `HbTheme.cs` l.115-124: ui_move, ui_confirm, fail, cargo_full, fanfare, upgrade (있음) / **toast, type, collect, banner (없음)**. 없는 4개는 `HomeboundUI-package/Optional/Audio/sfx/`에 있다 |
| 시간 | Sfx는 비스케일 시간으로 돈다 (`Tick` l.556, 주석 l.555) |

### 6-2. 모델

| 항목 | 위치 |
|---|---|
| 읽기 | GM `LoadGlbTemplate(string relative, float targetSize)` l.2453 (`Task<GameObject>`, `loadDone` 증가), `LoadGlbTemplateRaw` l.2462-2508 (glTFast, 원본은 꺼 둔 틀로 보관 l.2500), `FitToSize` l.2510 |
| 경로 | `Assets/StreamingAssets/Models/`. 상대 경로는 `"Models/base_station.glb"` 꼴 (Balance.cs l.142-145) |
| 틀 보관 | `probeTemplates`, `baseTemplates` (GM l.109-110), `baseInstance` (l.111), `pickaxeInstance` (l.122), `parkedProbe` (l.1179) |
| 단계별 추가 로딩 | `EnsureTierModelsAsync` l.185, `TierTemplate` l.218 |
| 그림 | `LoadSpriteCached` l.2522, `LoadSprite` l.2530, `LoadUiSprite` l.2544, `ApplyUiFrame` l.2567 |
| 키트 쪽 | `HbGltfLoader.Load(string modelName, Transform parent, Action<bool> done)` (`HbGltfLoader.cs` l.77)는 같은 폴더를 **확장자 없는 이름**으로 다시 읽는다 (l.80). `HbTravelScene`의 기본 이름: 행성 `planet_rock/ice/crystal/lava/earth` (`HbTravelScene.cs` l.41), 탐사선 `probe_stage{0}` (l.49), 대체 `probe_ship` (l.50). 모두 원본 폴더에 있는 파일이다 |

### 6-3. 글꼴

| 항목 | 위치 |
|---|---|
| 본문 | GM `UiFont` l.3524-3533: `Resources.Load("Fonts/IBMPlexSansKR-Medium")` → 없으면 `NotoSansKR-Regular` → 없으면 `LegacyRuntime.ttf` |
| 제목 | GM `HeadFont` l.3534-3541: `"Fonts/DoHyeon-Regular"`. 24pt 이상에서만 쓴다 (`HeadFontMinSize = 24` l.3542, `UseHeadFont` l.3544) |
| 파일 | `Assets/Resources/Fonts/` : DoHyeon-Regular.ttf, IBMPlexSansKR-Medium.ttf, NotoSansKR-Regular.otf |
| 글자 도우미 | `FitText` l.3547, `MakeText` l.3561, `MakeButton` l.3575, `MakePanel` l.3629, `MakeScreen` l.3122, `MakeBox` l.3131, `MakeLabel` l.3149, `MakeMenuButton` l.3157-3171 (클릭 소리 ui_confirm l.3169) |
| 접근 | `UiFont`, `HeadFont`는 private static. 다리가 GM partial이면 바로 쓸 수 있다. 다리 틀의 `FindFont`(`HbGameBridgeTemplate.cs` l.151-156)는 `Resources.LoadAll<Font>("")`에서 이름으로 찾으므로 그대로도 동작한다 |

## 7. 자동 생산

| 종류 | 위치 | 계산 |
|---|---|---|
| 드릴 (시추 설비) | Drill.cs `UpdateDrill(float dt)` l.12-48. GM Update l.470에서 호출 | `paused`, `inTitle`, `!state.HasDrill`이면 바로 나간다 (l.14). `state.DrillInterval`(GameState.cs l.531)마다, 기지가 있는 행성마다 `state.DrillAmount`(l.509, `DrillAt` l.510)를 `state.Data.warehouse[그 행성 광물]`에 더한다 (Drill.cs l.24-32). `SaveSoon` l.33, 60초마다 피드백 l.36-47. 표: `Balance.DrillInterval 15 / Step 1.5 / Min 4` (Balance.cs l.56-58) |
| 드론 | Drone.cs `UpdateDrone` l.18-68. GM Update l.469에서 호출 | **자동이 아니다.** 기지 밖에서 F를 눌러 부른다 (`TrySendDrone` l.76-92). 화물을 싣고 가서 도착하면 `state.DroneDeliver(droneLoad)` (Drone.cs l.47, GameState.cs l.104). 재사용 대기 `state.DroneInterval` (GameState.cs l.101), 표 `Balance.DroneCooldowns` (Balance.cs l.50). HUD 글 `DroneHudText` l.95 |
| 도는 조건 | | 둘 다 Update의 "평소 탐사" 구간에서만 돈다. 타이틀, 일시정지, 창이 열린 동안, 이동 중에는 멈춘다 |
| 자리 비움 보상 | 없음 | 게임을 꺼 둔 동안의 생산은 계산하지 않는다. 종료 시각도 저장하지 않는다 |
| 매장지 다시 자람 | Prestige.cs `ScheduleRegrow` l.147, `UpdateRegrow` l.176. `Balance.DepositRegrowSeconds = 120` (Balance.cs l.252) | 생산은 아니지만 시간으로 도는 것이라 함께 적는다 |

## 8. 가이드와 다른 점

`HomeboundUI-package/이식-가이드.md`와 `Assets/HomeboundUI/Template/HbGameBridgeTemplate.cs`가 가정한 것 가운데 이 프로젝트와 다른 것. 줄마다 "→" 뒤가 다리 스크립트에서 맞추는 방법이다.

### A. 입력이 두 번 읽힌다

| # | 다른 점 | 근거 | → 맞추는 방법 |
|---|---|---|---|
| A-1 | 다리 틀이 Esc를 직접 읽어 일시정지를 연다. 원본도 Esc를 읽어 강화 창 닫기 → 이동 목록 닫기 → 일시정지를 한다 | 틀 l.193, GM l.426-431, Settings.cs l.198 | → 틀의 Esc 읽기를 지우고, 원본 `PauseGame()` / `ResumeGame()` 안에서 키트 창을 열고 닫는다. Esc를 읽는 곳은 GM l.426 한 곳만 남긴다 |
| A-2 | 키트 일시정지 창이 닫힐 때도 Esc를 읽는다 (`HbPause.cs` l.264). 같은 프레임에 GM l.426이 다시 일시정지를 열 수 있다 | | → 키트 창이 닫힌 프레임을 기억해 그 프레임에는 GM l.426을 건너뛴다 (원본에 이미 `uiConsumedFrame` l.2887 이 있다) |
| A-3 | 키트 강화 창이 ↑↓, 휠, Enter를 읽는다. 원본 `HandleUpgradeInput`도 같은 키를 읽는다. Enter 한 번에 두 번 살 수 있다 | `HbUpgradePanel.cs` l.319-324, GM l.3210-3217 | → 키트 강화 창을 쓰면 `HandleUpgradeInput` l.3202-3218 을 건너뛰게 하고, 구매는 키트 콜백에서 `BuyUpgrade(idx)` 하나만 부른다 |
| A-4 | 키트 타이틀이 Enter, **Space**, ↑↓, W S, 클릭을 읽는다. 원본 타이틀은 uGUI 버튼이라 EventSystem도 같은 Enter를 받는다 | `HbTitleMenu.cs` l.208-214, GM l.2817-2820 | → 키트 타이틀을 쓰는 동안 `titlePanel`을 끄고(버튼이 꺼지면 EventSystem이 누르지 못한다) `UpdateTitle`의 `EnsureSelected`도 건너뛴다 |
| A-5 | 키트 요약/선택/보상 화면이 Enter, Space, 클릭, 1~3과 겹치는 키를 읽는다. 원본은 ↑↓로 시점을 돌리고(GM l.546-547), 키 안내가 Enter를(Tutorial.cs l.449), 감사 카드와 오프닝이 아무 키를 읽는다 (GM l.3070, Story.cs l.601) | `HbSummary.cs` l.277-278, `HbChoice.cs` l.178-183 | → 키트 창을 여는 동안 원본의 상태 변수(`rewardOpen`, `expeditionOpen`, `paused` 가운데 맞는 것)를 반드시 true로 둬 Update가 아래로 내려가지 않게 한다 |
| A-6 | 화면을 `SetActive(false)`로 숨겨도 입력 코드는 계속 돈다. 원본은 화면이 아니라 상태 변수로 움직인다 | 1-3 표 | → "숨기기"가 아니라 "원본 상태 변수는 그대로 쓰고 그리는 것만 바꾼다"는 원칙으로 간다 |
| A-7 | `HbKeys`(키 바꾸기)는 원본의 모든 `Input.GetKey*`를 `HbKeys.Down/Held`로 바꿔야 동작한다. 기본값도 다르다: 강화 창 U (`HbKeys.cs` l.119), 원본은 F. R(광역 채굴), I(인벤토리), T(튜토리얼 건너뛰기), Space(점프)는 정의에 없다 | `HbKeys.cs` l.111-119, 3장 표 | → 1차 이식에서는 `HbKeys` 화면을 쓰지 않는다. 쓰려면 3장 표의 줄을 하나씩 바꾸고 `HbKeys.Define`으로 R, I, T, Space를 더한다 |
| A-8 | 가이드는 "1~5 행성 이동"을 언제나 듣는 키로 본다 (`HbKeys.cs` l.35-39, l.42-48, `HbPause.Controls` l.41-53). 원본은 이동 목록이 열려 있을 때만 듣고, 5는 지구 귀환이다 | GM l.722, l.2957 | → `HbPause.Controls`와 `HbKeys.FixedControls`를 원본 `ControlsLeft/ControlsRight` (GM l.278-292) 내용으로 바꿔 넣는다. HUD의 행성 표시는 `travelPanelOpen`일 때만 숫자 키 안내를 붙인다 |
| A-9 | 채굴은 마우스 왼쪽만, Space는 점프 | GM l.1445, l.1427 | → 프롬프트 글을 "좌클릭 (길게)"로. Space로 사는 동작은 원본에 이미 없다 |
| A-10 | 채굴 대상은 조준이 아니라 거리로 정한다 | GM `TargetDeposit` l.1453-1468 | → `S.NearOre`는 `TargetDeposit() != null`로, `OnMineTargetChanged`도 이 함수의 결과가 바뀔 때 부른다. 틀 l.439의 `Camera.main` 조준 계산은 쓰지 않는다 |

### B. 원본에 이미 있는 기능과 겹친다

| # | 다른 점 | 근거 | → 맞추는 방법 |
|---|---|---|---|
| B-1 | 설정이 이미 있다. 저장 키와 감도 범위가 다르다: 원본 `opt_sens` 0.5~6 (기본 3), 키트 `hb.settings.sensitivity` 0.2~3 (기본 1). 원본에는 그래픽 품질이 있고 키트에는 없다. 키트에는 흔들림, 채굴 타이밍, 광물 모양 토글과 해상도가 있다 | Settings.cs l.10-16, `HbSettings.cs` l.34, l.56, l.92-97 | → 값의 주인은 원본으로 둔다. 키트 화면을 쓰려면 `HbSettings.SensitivityMin/Max`를 0.5/6으로 바꾸고, 바뀔 때마다 `MouseSens`와 `SaveSettings()`로 되돌려 쓴다. 품질 항목은 원본 설정 창을 남기거나 키트에 줄을 더한다. 틀의 `HbSettings.Load()`가 `AudioListener.volume`을 기본 0.8로 덮어쓰지 않는지 확인 |
| B-2 | 일시정지에서 시간이 멈추지 않는다. 원본은 `Time.timeScale`을 한 번도 건드리지 않고 `paused`로 Update를 일찍 끝낸다. 키트는 `HbPause.FreezeTime`(기본 true)로 timeScale을 0으로 만들고, `HbChoice`도 같다. `HbScreenFx.HitStop`은 timeScale을 낮춘다 | `Assets/Scripts`에서 `timeScale` 검색 결과 0건(주석 1건, Sfx.cs l.555), `HbPause.cs` l.35/93-96, `HbChoice.cs` l.37/74, `HbScreenFx.cs` l.360-370 | → `HbPause.FreezeTime = false`, `HbChoice.FreezeTime = false`로 두고 원본 `paused`/`rewardOpen`만 쓴다. HitStop은 쓰지 않거나 탐사 중에만 쓴다. timeScale을 0으로 두면 `Time.deltaTime`으로 도는 `Fade`, `TravelSequence`, 오프닝, 이륙 코루틴이 멈춘다 |
| B-3 | 튜토리얼이 이미 있다. 6단계, 진행도는 저장 파일 안(`tutorialStep`, GameState.cs l.21-22, 칸마다 따로), 건너뛰기는 T. 키트 튜토리얼은 PlayerPrefs `hb.tutorial.done` 하나(칸 구분 없음)이고 건너뛰기는 Tab을 누르고 있기 | Tutorial.cs l.8, l.33, l.250-320, `HbTutorial.cs` l.50, l.66-68 | → 원본 튜토리얼을 그대로 쓰고 `HbTutorial`은 켜지 않는다. 카드 모양만 바꾸려면 `UpdateTutorial` l.317-318에서 그리는 부분만 키트로 보낸다 |
| B-4 | 회차 보상(영구 연구)이 이미 있다 (Prestige.cs, 저장 파일에 저장). 키트 `HbPerks`, `HbMeta`(갈림길), `HbAchievements`, `HbIdle`은 PlayerPrefs에 저장한다. 저장 칸 2개가 한 값을 함께 쓰게 된다 | `HbMeta.cs` l.30, l.137, `HbAchievements.cs` l.36, `HbIdle.cs` l.31 | → 이 넷은 1차 이식에서 쓰지 않는다. 쓰려면 PlayerPrefs 키에 칸 번호를 붙이거나 `SaveData`로 옮겨야 한다 |
| B-5 | 기지 강화 뒤 보상 패널이 뜬다 (3택 1, 고를 때까지 게임 멈춤). 가이드의 `OnBaseStageUp`(틀 l.359)은 갈림길 화면을 띄우는 자리다 | GM l.3248, Reward.cs l.31-56 | → 갈림길을 겹쳐 띄우지 않는다. 보상 패널을 키트 `HbChoice`로 다시 그리려면 `OpenRewardPanel`에서 카드 3장을 넘기고 고른 결과로 `PickReward(i)`를 부른다. `rewardPending`이 2 이상일 수 있다 (연속으로 다시 열림) |
| B-6 | 재해(Hazard.cs)가 이미 있다. 키트 `HbHeat`/`HbRules`의 열 막대와 다른 규칙이다 | Hazard.cs l.117-175, l.331-355 | → `HbHeat`는 쓰지 않는다. 경고 띠만 `ShowHazardBanner` l.108에서 키트 배너로 바꾼다 |
| B-7 | 연료 10%마다 NOVA 대사, 화물 가득 대사, 단계 상승 소리, 귀환 가능 알림이 이미 있다 | Story.cs l.114-123, `NovaCondition` l.236, GM l.3444, l.2945-2952 | → 틀의 `OnFuelMilestone`(l.688), `OnCargoFull`(l.705)의 토스트/대사를 같이 켜면 두 번 나온다. 어느 쪽을 쓸지 하나만 고른다 |
| B-8 | 화면 흔들림이 이미 있다 (`shakeT`, GM l.235, `UpdateCamera` l.552-563이 매 프레임 카메라 회전을 다시 쓴다). 키트도 `Camera.main`을 자동으로 흔든다 | `HbScreenFx.cs` l.286, l.334 | → 둘 중 하나만. 원본 흔들림을 남기면 키트의 자동 흔들림 옵션을 끈다. 설정의 "화면 흔들림" 토글을 쓰려면 `shakeT`를 넣는 곳(GM l.1769, Hazard.cs l.350, AreaBuff.cs l.51)에서 `HbSettings`의 값을 본다 |
| B-9 | 타이틀 배경이 이미 천천히 움직인다 | TitleScreen.cs l.210-216 | → `HbTitleFx`의 확대와 겹친다. 하나만 켠다 |
| B-10 | 스캔이 이미 파동 순서대로 드러난다 | GM l.1507-1528 | → `HbStage.ScanReveal`(`HbStage.cs` l.134)로 다시 시간차를 주지 않는다. `OnScanResult`만 l.1528 자리에서 부른다. 원본은 소리를 프레임당 한 번만 내니 키트 쪽 소리와 겹치지 않게 한다 |

### C. 화면을 끄고 켜는 방법이 다르다

| # | 다른 점 | 근거 | → 맞추는 방법 |
|---|---|---|---|
| C-1 | 가이드는 "기존 HUD 루트를 끈다"고 한다. 원본 `hud`는 강화 창, 이동 목록, 조준점, 채굴 고리, 재해 띠, 튜토리얼, 키 안내, 상호작용 안내, 큰 알림의 부모이고, 게임 코드가 6곳에서 다시 켠다 | 2장 "중요", GM l.2900, l.2930, Reward.cs:117, Travel.cs:104/279, Story.cs:513 | → `hud`는 건드리지 않는다. `hudBg`, `stageText`, `invRoot`, 연료 게이지, `feedbackBg/feedbackText`처럼 **바꾸려는 것만 하나씩** 끈다. 키트 HUD는 `hud.activeSelf`를 따라 `HbHud.SetVisible`(`HbHud.cs` l.150)을 부르면 원본의 켜고 끄기를 그대로 따라간다 |
| C-2 | 원본은 `FindAnyObjectByType<Canvas>()`로 캔버스를 찾는다. 키트는 캔버스를 10개 넘게 만든다 (HUD -10, 메뉴 10, FX 1000 등, `HbUI.CreateCanvas` l.89, `HbTheme.cs` l.52-54). 보상/회차/이동/NOVA/컷신 UI는 처음 쓸 때 만들어지므로 그때 키트 캔버스가 잡힐 수 있다 | Reward.cs:61, Prestige.cs:55, Travel.cs:33, Story.cs:346, 435 | → 원본에 캔버스 필드 하나를 두고 5곳을 그 필드로 바꾸는 것이 가장 안전하다(코드 수정 5줄). 고치지 않으려면 키트 캔버스를 만들기 전에 `EnsureTravelUI`, `EnsureNovaUI`, `EnsureRewardUI`, `EnsureExpeditionUI`, `SetCutsceneUI`를 먼저 한 번씩 불러 둔다 |
| C-3 | 그리는 순서: 원본 캔버스는 0, 키트 HUD는 -10, 키트 메뉴는 10, 감사 카드는 500, 키트 FX는 1000 | GM l.2580-2586, l.3047-3050 | → 키트 HUD가 원본 `hud` 아래에 깔린다. 원본 페이드(`fadeImage`, 순서 0)는 키트 메뉴(10)를 가리지 못한다. 이동/컷신 동안 키트 메뉴류를 직접 숨긴다 |
| C-4 | `upPanel`, `controlsPanel`, `baseHintBg`, `interactRoot`, `shipListRoot`는 매 프레임 SetActive를 다시 한다 | GM l.3322, l.3107, BaseHint.cs l.30-31, Tutorial.cs l.189, TravelPanel.cs l.95 | → 한 번 끄는 것으로는 안 된다. 각 Update 함수 앞에 `UseNewUi` 같은 스위치를 넣어 막는다 |
| C-5 | 타이틀의 로고, 안내 글, 버전 글은 지역 변수라 필드가 없다 | TitleScreen.cs l.75, l.105-111 | → 타이틀을 통째로 키트로 바꾸면 `titlePanel` 하나만 끄면 된다. 일부만 바꾸려면 필드를 추가해야 한다 |
| C-6 | 버전: 화면 글은 `v0.9` 고정, `Application.version`은 1.0 | TitleScreen.cs l.110, ProjectSettings.asset l.152 | → 키트 타이틀이 `Application.version`을 보여 주면 1.0이 뜬다. 어느 쪽이 맞는지 정해 한쪽을 고친다 |
| C-7 | 강화 창은 기지 근처에서 저절로 뜨지 않는다. F로 열고, 열면 커서가 풀리고, 마우스 두 번 클릭으로도 산다. 틀은 `S.NearBase`인 동안 늘 띄운다 | GM l.662-676, l.3189-3196, l.2797-2804, 틀 `PushUpgrades` | → 키트 강화 창의 표시 조건을 `UpgradePanelVisible()` (GM l.3199)로 한다. 커서 잠금/풀기는 `OpenUpgradePanel`에 그대로 맡긴다 |

### D. 값의 형과 뜻이 다르다

| # | 다른 점 | 근거 | → 맞추는 방법 |
|---|---|---|---|
| D-1 | 모든 양이 `double`이고 회차가 오르면 매우 커진다 (목표 배수 8000, 비용 배수 100000). 틀은 `long`/`int`: `Ore long[4]`, `Cargo/CargoMax int`, `GoalOreCurrent/Target long`, `HbHud.SetOre(int, long)` l.424, `SetCargo(int, int)` l.531, `HbGoal(label, long, long, valueText)` l.17, `HbUpgradeItem(…, long cost, …)` (`HbUpgradePanel.cs` l.28), `OnOreMined(int, int, Vector3)` 틀 l.469, `OnCargoSubmittedAll(int[], Vector3)` l.496, `OnSpent(Vector3, long)` l.597, `HbStage.SpendText(…, long)` | Balance.cs l.199-200 | → `(long)System.Math.Min(v, long.MaxValue)`로 넘기되, 화면 글자는 `Balance.Format(double)`로 만든 문자열을 쓴다 (`HbGoal`의 `valueText` 인자). 화물은 `int`라 21억을 넘으면 넘친다: 비율(현재/한도)만 `int`로 줄여 넘기고 숫자 글은 따로 넣는다. 키트 쪽 `SetOre`가 숫자를 어떻게 줄여 쓰는지는 미확인이라 확인 필요 |
| D-2 | HUD "광물" 칸의 뜻. 원본은 큰 숫자가 화물, 작은 글이 창고다. 틀의 `Ore[]`는 창고다 | GM l.3300-3318 | → 어느 값을 큰 숫자로 보일지 먼저 정한다. 제출 연출(광물이 숫자로 날아감)은 창고 숫자가 오를 때 맞다 |
| D-3 | 단계 목표는 창고가 아니라 누적 채굴량으로 잰다. 4단계는 광물 목표가 없고(기지 4곳 + 기지 강화), 탐사선 레벨 목표는 2, 3단계에만 있다. 다 끝나면 `CurrentStage == 4` | GameState.cs l.292-300, Balance.cs l.127-132, GM l.3440-3471 | → `HbHud.SetObjective(title, params HbGoal[])` (`HbHud.cs` l.230)에 단계마다 다른 줄 묶음을 넘긴다. `Balance.Stages[CurrentStage]`를 읽기 전에 범위를 검사한다. 잠긴 행성 문구(l.3453-3459)와 회차 머리말(l.3468)도 옮긴다 |
| D-4 | 연료는 `double` 0~1이고, 화면 값은 준비 전 99%에서 멈춘다. 2회차부터 이름이 바뀐다 | GameState.cs l.228-263, Story.cs l.21 | → `HbHud.SetFuel((float)(FuelPercent() / 100.0))`처럼 원본 화면 값을 쓴다 (`FuelPercent()`의 반환 단위는 호출 전에 확인) |
| D-5 | 행성은 4개다. 틀은 5개(지구 포함)이고 `PlanetUnlocked bool[5]` | Balance.cs l.94-113 | → `HbHud.SetPlanets`에 4개 + "지구 귀환" 칸을 넘기고, 5번 칸의 열림은 `EndingReady()` (GM l.2943)로 한다 |
| D-6 | 강화는 12개, 잠금 조건이 두 가지(선행 강화, 회차), 최대가 없는 강화 5개, 회차별 상한이 있는 강화 1개. 원본 창은 인덱스 6 미만을 탐사선 열에 두는데 채집 증폭(인덱스 10)은 이름이 "[탐사선]"이면서 기지 열에 있다 | Balance.cs l.288-324, GameState.cs l.334-348 | → `Upgrades()`에서 잠긴 것은 `HbUpgradeItem.Locked(name, group, reason)` (`HbUpgradePanel.cs` l.36), 문구는 PlayUI.cs l.285-288 것을 그대로 쓴다. 최대 없는 강화의 `maxLevel`에 무엇을 넣을지(0? 목표 레벨?)는 키트 동작을 보고 정한다(미확인). 키트 줄 번호와 원본 `Balance.Up` 번호의 대응표를 다리에 둔다 |
| D-7 | 비용은 광물 한 종류가 아닐 수 있다 (상위 광물 조건 `NeedsUpper`) | GameState.cs l.412-428 | → 키트 항목은 `cost` + `costOre` 한 쌍뿐이다. 설명 글에 상위 조건을 적는다 |
| D-8 | 현재 행성은 저장되지 않는다. 불러오면 항상 0번 행성 | SaveSlots.cs l.124 | → `OnGameLoaded`의 도착 배너는 0번 행성 기준으로 |

### E. 흐름이 다르다

| # | 다른 점 | 근거 | → 맞추는 방법 |
|---|---|---|---|
| E-1 | 행성 이동. 원본은 주 카메라를 y=5000의 장면으로 옮기고 자체 페이드와 글자를 쓰며, `EnterPlanet(p)`가 코루틴 안에서 불린다. 키트 `PlayTravel`(틀 l.643)은 자기 카메라(depth 50, `HbTravelScene.cs` l.36/155)와 장면으로 덮고 `switchScene` 콜백으로 장면을 바꾸게 한다. 이동 중 원본은 `traveling = true`로 입력을 막는다. 출발할 때 화물이 자동으로 창고에 들어간다 | Travel.cs l.61-107, l.115-283 | → 1안(권장): 원본 `TravelSequence`를 그대로 두고 띠와 진행 막대만 얹는다 (`OnTravelStart` l.127 자리, `OnTravelProgress(k)` l.222 자리, `OnTravelArrived` l.279 자리). 원본 `travelLabel`만 끈다. 2안: 키트 3D 장면을 쓰려면 `TravelTo` 안에서 `traveling`을 유지한 채 `TravelSequence` 대신 키트를 부르고, 콜백에서 `EnterPlanet(p)`를 부른다. 어느 쪽이든 Travel.cs l.67-73의 자동 입고는 남긴다. 키트의 takeoff/land 소리(틀 l.643~)는 원본 l.121, l.264와 겹치니 한쪽만 |
| E-2 | 지구 귀환. 원본은 이륙 연출 → 지구로 비행 → `OpenExpeditionPanel`(이때 `CompleteExpedition()`으로 회차 데이터 초기화) → 영구 연구 구매 → 출발. 최종 회차는 `FinalEnding`으로 간다. 틀의 `PlayReturnToEarth`(l.672)는 행성 4번으로 가는 이동 한 번이고 `ShowRunSummary(int run, string playTime, long oreMined, int upgrades, Action)` (l.777)을 바로 띄운다 | GM l.2978-3000, Prestige.cs l.21-50 | → 요약 화면에 쓸 숫자(회차, 캔 양, 강화 수)는 **Prestige.cs l.27보다 앞에서** 떠 둔다. 요약 화면은 `OpenExpeditionPanel` 앞에 끼우고, 닫히면 원본 패널을 연다. 요약이 떠 있는 동안 `endingFlight`를 true로 둔다. 플레이 시간은 원본에 재는 값이 없다(미확인) |
| E-3 | 타이틀. 원본은 저장 칸 2개라 "처음부터/이어하기"가 모두 칸 선택 화면을 거치고, 덮어쓰기 확인(같은 칸 두 번)도 거기에 있다. 틀 `ShowTitle(hasSave, saveSummary, onContinue, onNewGame, onQuit)` (l.719)은 저장 하나를 가정하고 "처음부터"를 두 번 확인한다 | SaveSlots.cs l.49-137 | → 키트 타이틀의 콜백을 `OpenSlotPicker(SlotMode.Continue)` / `OpenSlotPicker(SlotMode.NewGame)`로 잇는다. `hasSave`는 두 칸 중 하나라도 `GameState.SlotHasData`면 true. 키트의 "처음부터" 재확인은 끈다(칸 화면이 확인한다). 요약 글은 칸마다 `GameState.SlotSummary(i)`. 설정 버튼도 넣어야 한다(틀 인자에 없음). 칸 선택 화면이 떠 있는 동안 키트 타이틀의 입력을 막는다 |
| E-4 | 일시정지 메뉴. 원본 항목은 계속하기 / 저장하고 종료하기(칸 선택) / 설정 / 종료. 종료는 항상 저장한다. 키트는 "저장하고 타이틀로"와 "저장 없이 종료"를 나눈다 | GM l.2827-2830, l.3096-3102, l.483 | → `S.SaveAndGoTitle()`은 `OpenSlotPicker(SlotMode.Save)`로, `S.QuitGame()`은 `QuitGame()`으로 잇는다. "저장 없이"라는 글은 사실과 달라지니 키트 버튼 글을 바꾼다 |
| E-5 | 채굴에 타격 횟수가 없다. 틀의 `OnMineHit(Transform, int hit, int hitsTotal)` (l.348)과 `HbStage.MineHit` (`HbStage.cs` l.109)은 "몇 번째 타격 / 전체"를 받는다. `HbMineTiming`(타이밍 고리)은 원본 규칙에 없는 새 놀이다 | GM l.1819-1827, l.1738-1779 | → 곡괭이가 맞는 순간(GM l.1760-1774)에 진행도로 만든 값을 넘긴다: `hitsTotal = ceil(MineTime / 0.5)`, `hit = 지금까지의 타격 수`. 원본의 l.1771 소리와 키트 소리 중 하나만. `HbMineTiming`은 쓰지 않는다 |
| E-6 | 광역 채굴은 한 프레임에 여러 매장지를 캔다 | GM l.1806-1816 | → `OnOreMined`가 한 프레임에 여러 번 불려도 되게 한다 (토스트는 합쳐서 한 번) |
| E-7 | 제출은 합계만 돌려준다 | GameState.cs l.641-652 | → `SubmitCargo` l.737 앞에서 `state.Data.cargo`를 복사해 광물별 양으로 `OnCargoSubmittedAll`을 부른다. 드론 배달(Drone.cs l.47)과 이동 시 자동 입고(Travel.cs l.70)도 창고가 오르는 길이다 |
| E-8 | 모델 교체. 원본은 옛 모델을 지우고 새로 만든다. `baseRoot.localScale`을 매 프레임 쓴다. 자체 강화 연출(`evolveT`)이 있다. 틀의 `OnModelUpgraded`/`HbStage.SwapModel(Transform oldModel, Transform newModel, …)` (`HbStage.cs` l.191)은 두 Transform이 함께 있어야 한다 | GM l.593-657, l.1183-1192 | → `SwapModel`은 쓰지 않는다. 원본 연출을 두고 교체 순간(GM l.601-610)에 `HbStage.Ring`/`Celebrate`만 얹는다 |
| E-9 | 자리 비움 보상이 없다. 틀 `OnContinued(double[] perMinute, …)` (l.388)는 꺼 둔 동안의 생산을 준다 | 7장 | → 부르지 않는다. 넣으려면 게임 규칙(밸런스)을 바꾸는 일이므로 따로 결정한다 |
| E-10 | NOVA 대사는 원본에 큐, 조건, 저장 플래그(`novaSaid`)가 있다 | Story.cs l.230-341 | → 대사 관리는 원본을 쓰고 `ShowNovaLine` l.306-317 에서 그리기만 키트로 보낸다. `HideNova` l.301, `ClearNova` l.294 도 키트 말풍선을 함께 닫게 한다. 키트의 반응 대사 기능은 켜지 않는다 |

### F. 소리, 그림, 빌드

| # | 다른 점 | 근거 | → 맞추는 방법 |
|---|---|---|---|
| F-1 | `Sfx.Play`에 음높이 인자가 없다. 틀은 `S.PlaySfxPitched(id, pitch)`를 쓴다 | Sfx.cs l.130, l.502 | → `Sfx.cs`에 public 함수 하나를 더하거나, 음높이 없이 `Sfx.Play(id, 1f, 0f)`로 낸다 |
| F-2 | 같은 이름을 0.03초 안에 다시 부르면 버려진다. fanfare는 2초에 한 번 | Sfx.cs l.481-494 | → 빠르게 이어 치는 연출(음높이 계단)은 일부가 빠질 수 있다. 연출 간격을 0.05초 이상으로 |
| F-3 | 키트가 쓰는 이름 가운데 `harvest`, `toast`, `type`, `collect`, `banner`는 원본에 파일도 코드 소리도 없어 조용하다 | 6-1 표 | → `harvest`는 `Sfx.Harvest(ore)`로 바꿔 부른다. 나머지 4개는 `HomeboundUI-package/Optional/Audio/sfx/`의 wav를 `Assets/StreamingAssets/Audio/sfx/`에 복사한다 (16비트 PCM인지 확인) |
| F-4 | 틀은 광물 아이콘을 `Art/UI/ore_icon_N.png`에서 읽는다 | 틀 `HbSprites.LoadStreaming` 사용부 | → 원본이 쓰는 아이콘 경로(GM l.2646-2674 부근, `LoadUiSprite` l.2544)와 같은지 확인하고 다르면 원본의 `oreIconImg[k].sprite`를 그대로 넘긴다 (경로 미확인) |
| F-5 | 틀은 `HbGltfLoader.Install()`로 모델을 다시 읽는다. 원본은 이미 읽어 둔 틀(`probeTemplates`, 행성 모델)이 있다 | GM l.109-110 | → 키트 3D 이동 장면을 쓸 때만 필요하다. 쓰면 같은 glb를 두 번 읽어 메모리가 는다 |
| F-6 | 빌드: `Assets/Editor/AutoPlayBuild.cs`의 항상 포함 셰이더 목록 (l.84-86: Standard, Skybox/Panoramic, Sprites/Default, glTF 3종, Legacy Shaders/Particles/Additive) | AutoPlayBuild.cs `DoBuild` l.74 | → 키트가 `Shader.Find`로 찾는 셰이더가 이 목록에 있는지 빌드 전에 확인한다 (키트 쪽 Shader.Find 목록은 미확인). 없으면 빌드에서 분홍색이 된다 |
| F-7 | 오토플레이: 소스에 오토플레이 코드가 **남아 있지 않다** (AutoPlayBuild.cs l.26 주석 "오토플레이·스크린샷·관리자 모드 코드는 소스에서 삭제했다", `Assets/Scripts`에서 `AutoPlay`, `GetCommandLineArgs`, `ScreenCapture` 검색 0건). 주석만 남은 곳: GM l.2967, Reward.cs l.96, GameState.cs l.92 | | → 오토플레이가 기대는 UI나 입력은 없다. 남은 편집기 검사 `TestRules` (AutoPlayBuild.cs l.177)와 `TestLegacySave` (l.155)는 `GameState`만 쓰므로 UI를 바꿔도 영향이 없다. 단 `GameState`의 함수 이름/형을 바꾸면 이 검사가 깨진다 |
| F-8 | 키트 캔버스와 `HbRuntime`은 `DontDestroyOnLoad`다 (`HbUI.cs` l.109, `HbRuntime.cs` l.33). 원본은 장면이 하나라 문제는 없다 | | → 그대로 둔다 |
| F-9 | 데모 단축키 F7~F11, K, J, P, O, I, L (`HomeboundUI-package/README.md` l.67). I는 원본 인벤토리 키와 겹친다 | Tutorial.cs l.253 | → 데모 스크립트는 원본 게임과 함께 돌리지 않는다. 빌드에서는 `Runtime/Demo`를 빼는 것을 검토 |

### G. 다리 스크립트를 놓는 자리

| 가이드의 가정 | 이 프로젝트 | → 맞추는 방법 |
|---|---|---|
| 다리는 별도 MonoBehaviour이고 `S`의 값을 게임에서 읽어 온다 | 게임 값과 함수가 거의 모두 GM의 private | → `Assets/Scripts/HbBridge.cs`를 `public partial class GameManager`로 만든다. `S`의 가짜 값 자리를 `state.…`와 GM 필드로 바로 채운다 |
| `Create()`를 Boot 근처에서 부른다 | UI는 `Awake`의 `BuildUI` l.318, `BuildMenus` l.319에서 만들어진다 | → l.319 바로 뒤에 다리 초기화 한 줄. C-2의 캔버스 문제 때문에 순서가 중요하다 |
| 다리의 `Update`가 매 프레임 HUD 값을 민다 | 원본 `UpdateUI` l.3262-3366이 0.1초 간격으로 글자를 바꾼다 | → `UpdateUI` 끝(l.3366 앞)에서 다리의 밀어넣기 함수를 부른다. 일시정지나 이동 중에는 `UpdateUI`가 돌지 않으므로, 그때 필요한 것(HUD 숨김)은 `hud.SetActive`를 부르는 자리에서 처리한다 |
| 한 번에 전부 바꾼다 | 화면마다 상태 변수와 엮여 있다 | → `const bool UseNewUi` 하나로 켜고 끌 수 있게 하고, HUD → 피드백/알림 → NOVA → 강화 창 → 일시정지/설정 → 타이틀 → 이동/귀환 순서로 한 화면씩 옮긴다 |

## 9. 가장 위험한 충돌 5가지 (요약)

1. **입력이 두 번 읽힌다.** 키트가 Esc, Enter, ↑↓, 휠, Space, 클릭을 스스로 읽고 원본도 같은 키를 읽는다. 강화가 두 번 사지거나 일시정지가 닫히자마자 다시 열린다. (8장 A)
2. **`hud`를 통째로 끌 수 없다.** 강화 창과 이동 목록 등 기능 UI의 부모이고, 게임 코드가 6곳에서 다시 켠다. 바꾸려는 조각만 끄고, 매 프레임 SetActive를 다시 하는 5곳은 스위치로 막아야 한다. 늦게 만들어지는 UI가 키트 캔버스에 붙을 수도 있다. (8장 C)
3. **시간과 상태.** 원본은 시간을 멈추지 않고 상태 변수로 Update를 끊는다. 키트가 timeScale을 0으로 만들면 원본의 페이드, 이동, 컷신 코루틴이 멈춘다. 반대로 키트 창만 띄우고 원본 상태 변수를 세우지 않으면 뒤에서 게임이 계속 돈다. (8장 B-2, A-5, A-6)
4. **숫자의 형과 뜻.** 원본은 `double`이고 회차가 오르면 `int` 범위를 넘는다. 키트는 `long`/`int`다. HUD 광물 칸의 뜻(화물/창고)과 단계 목표의 기준(누적 채굴량, 4단계는 광물 목표 없음, `CurrentStage == 4`)도 다르다. (8장 D)
5. **흐름이 다르다.** 타이틀은 저장 칸 2개를 거치고, 이동은 주 카메라를 옮기는 코루틴 안에서 `EnterPlanet`이 불리며, 지구 귀환은 `CompleteExpedition()`이 결과 패널보다 먼저 데이터를 초기화한다. 기지 강화 뒤에는 보상 패널이 게임을 멈춘다. 틀의 `ShowTitle`, `PlayTravel`, `PlayReturnToEarth`, `ShowRunSummary`, `OnBaseStageUp`을 그대로 붙이면 저장이 꼬이거나 화면이 겹친다. (8장 E)
