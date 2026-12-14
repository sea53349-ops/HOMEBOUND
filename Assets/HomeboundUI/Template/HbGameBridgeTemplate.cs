using System;
using UnityEngine;

namespace HbUiKit
{
    /// <summary>
    /// 원본 게임과 새 UI를 잇는 "다리" 견본입니다.
    /// 이 파일 하나만 원본에 맞게 고치면 이식이 끝나도록 만들었습니다.
    ///
    /// 쓰는 법
    ///   1) 이 파일을 원본의 스크립트 폴더로 복사하고 클래스 이름을 바꿉니다. (예: HomeboundUiBridge)
    ///   2) "1. 원본 값" 구역의 S.xxx 를 원본의 실제 변수/함수로 바꿉니다. S 클래스는 견본용 가짜 값이므로 지웁니다.
    ///   3) 게임 시작 코드에서 한 번  HomeboundUiBridge.Create();  를 부릅니다.
    ///   4) 기존 HUD, 보상 문구, NOVA 대화창, 타이틀 버튼을 만들던 코드를 끕니다.
    ///   5) "5. 게임에서 일이 일어났을 때" 구역의 함수를 원본의 해당 지점에서 한 줄씩 불러 줍니다.
    ///
    /// 고치기 전에도 그대로 실행됩니다(가짜 값으로 HUD가 뜹니다). 빈 오브젝트에 붙여 확인해 볼 수 있습니다.
    /// </summary>
    public class HbGameBridgeTemplate : MonoBehaviour
    {
        // ══ 1. 원본 값 (견본용 가짜 값) ═══════════════════════
        // TODO(원본): 이 S 클래스를 통째로 지우고, 아래에서 S.xxx 를 쓰는 곳마다 원본의 실제 값으로 바꾸세요.
        static class S
        {
            public static bool InExploration = true;        // 지금 탐사 화면인가 (타이틀, 행성 이동, 엔딩이면 false)

            public static int Stage = 2;                     // 현재 단계
            public static string StageName = "얼음 탐사";
            public static string GoalOreName = "금빛 광석";  // 이번 단계 목표 광물
            public static long GoalOreCurrent = 64, GoalOreTarget = 1200;
            public static int ProbeLevel = 8, ProbeLevelTarget = 3;

            public static float Fuel01 = 0.27f;              // 귀환 연료 (0~1)
            public static long[] Ore = { 132, 64, 0, 0 };    // 광물 보유량 (ore_icon_0~3 과 같은 순서)
            public static int Cargo = 12, CargoMax = 55;     // 화물

            public static int PlanetIndex = 1;               // 지금 있는 행성
            public static string[] PlanetNames = { "암석", "얼음", "크리스탈", "용암", "지구" };
            public static bool[] PlanetUnlocked = { true, true, false, false, false };
            public static string NextUnlockHint = "기지 3단계에서 열림"; // 다음 행성의 해금 조건

            public static bool NearOre = true;               // 캘 수 있는 광물 앞에 있는가
            public static bool NearBase = false;             // 기지 앞에 있는가
            public static bool CanBuild = false;             // 지금 기지 건설/강화가 가능한가
            public static bool ScanReady = true;             // 스캔을 쓸 수 있는가

            // 강화 목록 (견본). 원본의 강화 데이터에서 같은 모양으로 만들어 넘기면 됩니다.
            public static int UpgradeVersion = 1;            // 강화 값이 바뀔 때마다 1씩 올리는 숫자 (창을 다시 그릴 때를 알려 줌)
            public static HbUpgradeItem[] Upgrades()
            {
                return new[]
                {
                    new HbUpgradeItem("엔진", "탐사선", 1, 8, 8, 0, true, "탐사선 이동 속도가 빨라집니다"),
                    new HbUpgradeItem("스캐너", "탐사선", 1, 20, 13, 0, true, "스캔 범위가 넓어집니다"),
                    HbUpgradeItem.Locked("심층 스캐너", "탐사선", "스캐너 Lv 4 에서 열림"),
                    new HbUpgradeItem("채굴 팔", "탐사선", 0, 8, 16, 0, false, "한 번에 캐는 양이 늘어납니다"),
                    new HbUpgradeItem("화물칸", "탐사선", 0, 12, 20, 0, false, "한 번에 나를 수 있는 양이 늘어납니다"),
                    new HbUpgradeItem("정제 장치", "탐사기지", 0, 8, 105, 1, false, "제출한 광물을 연료로 바꾸는 효율이 오릅니다"),
                    new HbUpgradeItem("시추 설비", "탐사기지", 0, 20, 140, 1, false, "기지가 스스로 광물을 캡니다")
                };
            }
            public static void BuyUpgrade(int index) { }     // 원본의 강화 구매 함수
            public static void SaveAndGoTitle() { }          // 원본의 "저장하고 타이틀로"
            public static void QuitGame() { Application.Quit(); }

            public static void PlaySfx(string id) { }        // 원본의 효과음 재생 함수 (파일 이름으로 재생)
            public static void PlaySfxPitched(string id, float pitch) { PlaySfx(id); } // 음높이를 바꿔 재생 (AudioSource.pitch = pitch)
        }

        // ══ 2. 시작 ═══════════════════════════════════════════

        static HbGameBridgeTemplate instance;

        /// <summary>게임 시작 시 한 번 부릅니다. 여러 번 불러도 하나만 만들어집니다.</summary>
        public static HbGameBridgeTemplate Create()
        {
            if (instance != null) return instance;
            var go = new GameObject("HomeboundUiBridge");
            DontDestroyOnLoad(go);
            return go.AddComponent<HbGameBridgeTemplate>();
        }

        void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            cargoInFlight = 0; flightUntil = 0f;
            Array.Clear(oreInFlight, 0, oreInFlight.Length);
            ConnectTheme();
            HbHud.FuelMilestone += OnFuelMilestone;
            HbHud.CargoBecameFull += OnCargoFull;
        }

        void OnDestroy()
        {
            if (instance != this) return;
            HbHud.FuelMilestone -= OnFuelMilestone;
            HbHud.CargoBecameFull -= OnCargoFull;
            instance = null;
        }

        // ══ 3. 테마 연결 (글꼴, 효과음) ═══════════════════════

        static void ConnectTheme()
        {
            // 글꼴: 게임에 이미 들어 있는 글꼴을 씁니다.
            // TODO(원본): 원본 코드가 Font 변수를 이미 갖고 있다면 FindFont 대신 그 변수를 그대로 넣으세요.
            HbTheme.TitleFont = FindFont("DoHyeon-Regular");
            HbTheme.BodyFont = FindFont("IBMPlexSansKR-Medium");       // 또는 "NotoSansKR-Regular"
            if (HbTheme.TitleFont != null) HbTheme.TitleStyle = FontStyle.Normal; // 전용 제목 글꼴은 굵게 처리하지 않습니다

            // 효과음: UI가 요청하는 이름(대부분 Audio/sfx 의 파일 이름)을 원본의 재생 함수로 넘깁니다.
            HbTheme.PlaySfx = id =>
            {
                switch (id)
                {
                    // 새 효과음 파일(Optional/Audio/sfx)을 원본에 넣기 전까지는 기존 소리로 대신하거나 끕니다.
                    // 파일을 넣은 뒤에는 이 switch 를 지우세요.
                    case HbSfx.Toast: id = "ui_confirm"; break;
                    case HbSfx.Collect: id = "ui_move"; break;
                    case HbSfx.Type: return;
                    case HbSfx.Banner: return;
                }
                S.PlaySfx(id);
            };

            // 음높이를 바꿔 재생하는 소리(채굴 타격, 스캔 발견음). 연결하지 않으면 음높이 없이 납니다.
            HbStage.PlayPitched = (id, pitch) => S.PlaySfxPitched(id, pitch);

            // 3D 이동 장면이 게임의 Models 폴더에서 행성과 탐사선 모델을 읽도록 연결합니다.
            // glTFast 가 없으면 아무 일도 하지 않고, 이동 장면은 단순한 도형으로 나옵니다.
            // TODO(원본): 원본에 모델을 읽는 함수가 있다면 HbTravelScene.ModelLoader 에 그것을 대신 연결해도 됩니다.
            HbGltfLoader.Install();

            // 설정(소리 크기, 마우스 감도)을 읽어 적용합니다.
            // TODO(원본): 시점 회전 코드에서 회전 값에 HbSettings.MouseSensitivity 를 곱하세요. (1 = 기본)
            // TODO(원본): 소리를 AudioMixer 로 다룬다면 HbSettings.ApplyVolume 에 그 함수를 연결하세요.
            HbSettings.Load();
            // 조작 키: 저장된 키를 읽고, 키가 바뀔 때마다 화면의 키 안내를 다시 만듭니다.
            // TODO(원본): 원본의 Input.GetKeyDown(KeyCode.E) 같은 곳을 HbKeys.Down(HbKeys.Scan) 으로 바꿔야 바꾼 키가 실제로 먹습니다.
            HbKeys.Load();
            HbKeys.Changed -= RefreshKeyNames;
            HbKeys.Changed += RefreshKeyNames;
            RefreshKeyNames();

            // 강화 창의 광물 아이콘 (없으면 색 마름모로 나옵니다)
            for (int i = 0; i < 4; i++)
                HbUpgradePanel.SetOreIcon(i, HbSprites.LoadStreaming("Art/UI/ore_icon_" + i + ".png"));
        }

        static Font FindFont(string fontName)
        {
            foreach (Font f in Resources.LoadAll<Font>(""))
                if (f != null && f.name == fontName) return f;
            return null; // 못 찾으면 키트가 시스템 한글 글꼴을 대신 씁니다
        }

        // ══ 4. 매 프레임: 게임 상태 → HUD ═════════════════════

        int hudState = -1;                     // -1 아직 모름, 0 숨김, 1 표시
        int oStage = -1, oProbe = -1, oProbeTarget = -1, pIndex = -1, pMask = -1;
        long oCur = -1, oTarget = -1;

        // 날아가는 중인 광물. 아이콘이 도착할 때 숫자가 오르도록 그만큼을 잠시 빼고 보여 줍니다.
        static readonly long[] oreInFlight = new long[4];
        static int cargoInFlight;
        static float flightUntil;

        void Update()
        {
            int want = S.InExploration ? 1 : 0;
            if (want == 1 && !HbHud.IsBuilt) ForgetPushed(); // HUD가 아직 없거나 새로 만들어졌으면 값을 전부 다시 보냅니다
            if (want != hudState)
            {
                hudState = want;
                if (want == 1 || HbHud.IsBuilt) HbHud.SetVisible(want == 1);
            }
            if (want == 0)
            {
                if (HbUpgradePanel.IsVisible) HbUpgradePanel.Hide();
                upgradeShown = -1;
                HbFieldStatus.Hide();
                return;
            }
            PushHud();
            PushPrompts();
            PushUpgrades();
            // 화물이 찰수록 느려지는 규칙(설계안 2장)을 넣었다면: 지금 속도를 화물 패널 위에 보여 줍니다. 규칙을 안 넣었으면 이 줄을 지우세요.
            HbFieldStatus.SetSpeed(HbRules.CargoSpeed(S.CargoMax > 0 ? (float)S.Cargo / S.CargoMax : 0f));

#if ENABLE_LEGACY_INPUT_MANAGER
            // Esc: 일시정지. TODO(원본): 원본의 기존 일시정지 화면을 끄고 이것으로 바꾸세요.
            if (Input.GetKeyDown(KeyCode.Escape) && !HbPause.IsVisible && !HbSettings.IsVisible) OpenPause();
#endif
        }

        int upgradeShown = -1;

        // 강화 창: 기지 앞에 있을 때만 띄우고, 값이 바뀐 때에만 다시 그립니다.
        void PushUpgrades()
        {
            if (!S.NearBase)
            {
                if (HbUpgradePanel.IsVisible) HbUpgradePanel.Hide();
                upgradeShown = -1;
                return;
            }
            if (!HbUpgradePanel.IsVisible) { HbUpgradePanel.Show(S.Upgrades(), i => { S.BuyUpgrade(i); HbTutorial.Complete("upgrade"); }); upgradeShown = S.UpgradeVersion; }
            else if (upgradeShown != S.UpgradeVersion) { HbUpgradePanel.SetItems(S.Upgrades()); upgradeShown = S.UpgradeVersion; }
        }

        /// <summary>
        /// 일시정지 화면을 엽니다. 열려 있는 동안 게임 시간이 멈춥니다.
        /// "저장하지 않고 종료"는 경고를 한 번 보여 준 뒤 한 번 더 눌러야 실행됩니다.
        /// </summary>
        public static void OpenPause()
        {
            HbPause.Show(choice =>
            {
                if (choice == HbPauseChoice.SaveAndQuit) S.SaveAndGoTitle();
                else if (choice == HbPauseChoice.QuitWithoutSaving) S.QuitGame();
            });
        }

        void ForgetPushed()
        {
            hudState = -1;
            oStage = -1; oProbe = -1; oProbeTarget = -1; pIndex = -1; pMask = -1;
            oCur = -1; oTarget = -1;
        }

        void PushHud()
        {
            // 목표: 값이 바뀐 프레임에만 문자열을 새로 만듭니다.
            if (S.Stage != oStage || S.GoalOreCurrent != oCur || S.GoalOreTarget != oTarget
                || S.ProbeLevel != oProbe || S.ProbeLevelTarget != oProbeTarget)
            {
                oStage = S.Stage; oCur = S.GoalOreCurrent; oTarget = S.GoalOreTarget;
                oProbe = S.ProbeLevel; oProbeTarget = S.ProbeLevelTarget;
                HbHud.SetObjective(S.Stage + "단계 · " + S.StageName,
                    new HbGoal(S.GoalOreName, S.GoalOreCurrent, S.GoalOreTarget),
                    new HbGoal("탐사선 레벨", S.ProbeLevel, S.ProbeLevelTarget, "Lv " + S.ProbeLevel + " / " + S.ProbeLevelTarget));
            }

            // 연료, 광물, 화물: 숫자만 넘기므로 매 프레임 불러도 됩니다. (바뀌었을 때만 다시 그립니다)
            HbHud.SetFuel(S.Fuel01);
            if (Time.unscaledTime > flightUntil)
            {
                // 안전장치: 날아가는 연출이 끝났을 시간인데 남은 값이 있으면 지웁니다.
                cargoInFlight = 0;
                Array.Clear(oreInFlight, 0, oreInFlight.Length);
            }
            for (int i = 0; i < 4; i++) HbHud.SetOre(i, Math.Max(0L, S.Ore[i] - oreInFlight[i]));
            HbHud.SetCargo(Mathf.Max(0, S.Cargo - cargoInFlight), S.CargoMax);

            // 행성 이동 바: 해금 상태나 현재 위치가 바뀌었을 때만 다시 만듭니다.
            int mask = 0;
            for (int i = 0; i < S.PlanetUnlocked.Length; i++) if (S.PlanetUnlocked[i]) mask |= 1 << i;
            if (mask != pMask || S.PlanetIndex != pIndex)
            {
                pMask = mask; pIndex = S.PlanetIndex;
                var planets = new HbPlanet[S.PlanetNames.Length];
                for (int i = 0; i < planets.Length; i++)
                    planets[i] = new HbPlanet(S.PlanetNames[i], S.PlanetUnlocked[i], S.NextUnlockHint);
                HbHud.SetPlanets(planets, S.PlanetIndex);
            }
        }

        // TODO(원본): 키 이름은 원본의 실제 조작에 맞추세요. 같은 행동은 모든 화면에서 같은 키 이름으로 적어야 합니다.
        // (HbPause.Controls 의 조작법 표, 강화 창의 안내와 맞추세요)
        // 배포 빌드에서 채굴은 마우스 왼쪽을 길게 눌러야 됐습니다. Space 로도 되게 할 거라면 강화 구매 키와 겹치지 않게 하세요.
        static HbKeyHint[] PromptSubmit = { new HbKeyHint("F", "광물 제출") };
        static HbKeyHint[] PromptMine = { new HbKeyHint("좌클릭", "길게 눌러 채굴") };
        static HbKeyHint[] PromptBuild = { new HbKeyHint("B", "기지 건설") };
        static HbKeyHint[] PromptScan = { new HbKeyHint("E", "스캔") };
        static readonly HbKeyHint[] PromptNone = new HbKeyHint[0];
        static HbKeyHint[] Legend =
        {
            new HbKeyHint("E", "스캔"), new HbKeyHint("F", "제출"), new HbKeyHint("B", "기지 건설"), new HbKeyHint("Esc", "메뉴")
        };

        /// <summary>플레이어가 조작 키를 바꾸면 화면의 키 이름도 따라 바뀌게 합니다. (일시정지의 조작법 표는 HbKeys 가 스스로 고칩니다)</summary>
        static void RefreshKeyNames()
        {
            string scan = HbKeys.Name(HbKeys.Scan), submit = HbKeys.Name(HbKeys.Submit), build = HbKeys.Name(HbKeys.Build);
            PromptSubmit = new[] { new HbKeyHint(submit, "광물 제출") };
            PromptMine = new[] { new HbKeyHint(HbKeys.Name(HbKeys.Mine), "길게 눌러 채굴") };
            PromptBuild = new[] { new HbKeyHint(build, "기지 건설") };
            PromptScan = new[] { new HbKeyHint(scan, "스캔") };
            Legend = new[] { new HbKeyHint(scan, "스캔"), new HbKeyHint(submit, "제출"), new HbKeyHint(build, "기지 건설"), new HbKeyHint("Esc", "메뉴") };
        }

        void PushPrompts()
        {
            // 지금 할 수 있는 행동 하나만 크게 보여 줍니다. 조건은 원본의 판정을 그대로 쓰세요.
            HbKeyHint[] prompt = PromptNone;
            if (S.NearBase && S.Cargo > 0) prompt = PromptSubmit;
            else if (S.NearOre && S.Cargo < S.CargoMax) prompt = PromptMine;
            else if (S.CanBuild) prompt = PromptBuild;
            else if (S.ScanReady) prompt = PromptScan;
            HbHud.SetPrompts(prompt);
            HbHud.SetLegend(Legend);
        }

        // ══ 5. 게임에서 일이 일어났을 때 ══════════════════════
        // 원본의 해당 지점에서 한 줄씩 불러 주세요. 숫자(세기, 시간)는 취향에 맞게 고치면 됩니다.

        /// <summary>
        /// 저장을 불러왔거나 새 게임을 시작한 직후에 부릅니다.
        /// HUD를 새로 만들어, 값이 한꺼번에 바뀌어도 "+N" 표시나 연료 축하가 잘못 뜨지 않게 합니다.
        /// </summary>
        public static void OnGameLoaded()
        {
            HbToast.ClearAll();
            HbDialogue.Clear();
            HbScreenFx.BannerHide();
            HbSummary.Hide(0f);
            HbTravelScene.End();
            HbTitleFx.End();
            HbNova.ResetCooldowns();
            HbPause.Hide();
            if (HbSettings.IsVisible) HbSettings.Hide();
            HbTutorial.Stop();
            HbMineTiming.End();
            HbChoice.Hide();
            HbFieldStatus.Hide();
            HbHeat.Reset();
            HbTween.KillOwner(NovaDelays);
            upgradeAnnounced.Clear();
            HbHud.Rebuild();
            cargoInFlight = 0; flightUntil = 0f;
            Array.Clear(oreInFlight, 0, oreInFlight.Length);
            if (instance != null) instance.ForgetPushed();
        }

        /// <summary>곡괭이가 광물에 맞은 순간. 마지막 한 방처럼 센 타격이면 strong = true.</summary>
        public static void OnMineHit(bool strong = false)
        {
            HbScreenFx.HitStop(strong ? 0.07f : 0.04f);        // 아주 짧게 멈칫: 타격감
            HbScreenFx.Shake(strong ? 0.10f : 0.05f, 0.18f);   // 화면 흔들림
        }

        /// <summary>
        /// 곡괭이가 광물에 맞은 순간(광물을 넘기는 버전). hit 은 이 광물을 몇 번째 치는지(1부터), hitsTotal 은 깨지는 데 필요한 횟수.
        /// 위의 멈칫과 흔들림에 더해 광물이 찌그러졌다 돌아오고, 불꽃이 튀고, pick_hit 이 칠 때마다 반음씩 올라갑니다.
        /// 마지막 한 방에는 링과 harvest 소리가 더해집니다. 이 함수를 쓰면 원본의 pick_hit 재생은 끄세요(소리가 겹칩니다).
        /// </summary>
        public static void OnMineHit(Transform ore, int hit, int hitsTotal)
        {
            HbStage.MineHit(ore, hit, hitsTotal);
        }

        // ── 갈림길, 회차 보상, 자리 비움 보상, 열 (설계안 3~6장을 넣을 때) ──

        /// <summary>
        /// 기지 단계가 오른 순간. 2, 3, 4단계가 될 때 둘 중 하나를 고르는 화면이 뜹니다(이미 골랐으면 뜨지 않습니다).
        /// 고른 결과는 HbForks.Picked(id) 로 읽어 원본의 계산에 반영하세요. 예: if (HbForks.Picked(HbForks.Haul) == 1) 화물한도 *= 1.5f;
        /// </summary>
        public static void OnBaseStageUp(int newStage)
        {
            string id = newStage == 2 ? HbForks.Haul : newStage == 3 ? HbForks.Dig : newStage == 4 ? HbForks.Earn : null;
            if (id != null) HbForks.Offer(id);
        }

        /// <summary>
        /// 회차 요약 화면을 닫은 뒤에 부릅니다. 보상 세 장 중 하나를 고르게 하고, 이번 회차의 갈림길을 지운 다음 next 를 부릅니다.
        /// 쌓인 보상은 HbPerks.Value(id) 로 읽습니다. 예: 화물한도 *= 1f + HbPerks.Value(HbPerks.Cargo);
        /// </summary>
        public static void OnRunFinished(int runNumber, float runMinutes, Action next)
        {
            HbAchievements.Unlock(HbAchievements.FirstReturn);
            HbAchievements.Add(HbAchievements.Runs);
            if (runMinutes <= 20f) HbAchievements.Unlock(HbAchievements.Speedrun);
            HbForks.ResetRun();
            HbPerks.Offer(3, id => { if (next != null) next(); });
        }

        /// <summary>저장한 직후에 부릅니다. 자리를 비운 시간을 재기 위해 지금 시각을 적어 둡니다.</summary>
        public static void OnSaved()
        {
            HbIdle.Stamp();
        }

        /// <summary>
        /// 이어하기 직후에 부릅니다. 꺼져 있던 동안 쌓인 양을 한 화면으로 보여 주고, 받으면 give 를 부릅니다.
        /// perMinute 는 광물 4종의 분당 자동 생산량(시추 설비, 드론)입니다. give 에서 그 양을 보유량에 더하세요.
        /// </summary>
        public static void OnContinued(double[] perMinute, string[] oreNames, Action<long[]> give)
        {
            double sec = HbIdle.ElapsedSeconds();
            var gain = new long[perMinute.Length];
            for (int i = 0; i < gain.Length; i++) gain[i] = HbIdle.Earned(perMinute[i], sec);
            var icons = new Sprite[gain.Length];
            for (int i = 0; i < icons.Length; i++) icons[i] = HbSprites.LoadStreaming("Art/UI/ore_icon_" + i + ".png");
            HbIdle.ShowReport(sec, oreNames, gain, () => { if (give != null) give(gain); }, icons);
        }

        /// <summary>
        /// 용암 행성에서 매 프레임 부릅니다. 열 막대를 그리고, 이번 프레임에 화물을 잃어야 하는 횟수를 돌려줍니다.
        /// 다른 행성에서는 부르지 말고, 떠날 때 OnLeaveHeatPlanet() 을 부르세요.
        /// </summary>
        public static int OnHeatTick(float dt, bool nearBase)
        {
            int burns = HbHeat.Step(dt, nearBase);
            HbFieldStatus.SetHeat(HbHeat.Value01);
            if (burns > 0) { HbHud.PulseCargo(); S.PlaySfx("fail"); }
            return burns;
        }

        public static void OnLeaveHeatPlanet(bool goalReached)
        {
            if (goalReached && HbHeat.Burns == 0) HbAchievements.Unlock(HbAchievements.NoBurn);
            HbHeat.Reset();
            HbFieldStatus.HideHeat();
        }

        // ── 처음 안내(튜토리얼) ──
        // 새 게임의 오프닝이 끝난 곳에서 StartTutorial() 을 한 번 부르고,
        // 각 행동이 실제로 일어난 곳에서 HbTutorial.Complete("move" / "scan" / "mine" / "build" / "submit") 를 부릅니다.
        // ("upgrade" 는 위의 PushUpgrades 가 구매 때 부릅니다.) 지금 단계가 아니면 아무 일도 하지 않으니 조건 없이 불러도 됩니다.

        /// <summary>처음 하는 플레이어에게만 6단계 안내를 띄웁니다. 끝냈거나 건너뛴 적이 있으면 아무 일도 하지 않습니다.</summary>
        public static void StartTutorial()
        {
            HbTutorial.Start(HbTutorial.DefaultSteps());
        }

        // ── 채굴 타이밍 (선택: 설계안 1장의 "맞춰 치면 더 캐는" 채굴을 넣을 때) ──

        /// <summary>
        /// 채굴할 광물이 정해졌을 때(가까이 섰을 때) 그 광물을 넘기고, 멀어지거나 깨졌을 때 null 을 넘깁니다.
        /// 광물 위에 타이밍 고리가 뜨고 광물을 따라다닙니다.
        /// </summary>
        public static void OnMineTargetChanged(Transform ore)
        {
            if (ore == null) { HbMineTiming.End(); return; }
            HbMineTiming.Begin(() =>
            {
                Camera cam = Camera.main;
                return ore != null && cam != null ? (Vector2)cam.WorldToScreenPoint(ore.position) : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            });
        }

        /// <summary>
        /// 채굴 키를 누른 순간. 타이밍 판정을 하고 타격 연출을 낸 뒤, 이번 타격으로 캐는 양에 곱할 값을 돌려줍니다
        /// (보통 1, 좋음 1.5, 완벽 2). 고리가 떠 있지 않으면 항상 1입니다.
        /// </summary>
        public static float OnMineStrike(Transform ore, int hit, int hitsTotal)
        {
            HbStrike result = HbMineTiming.Strike();
            OnMineHit(ore, hit, hitsTotal);
            if (result == HbStrike.Perfect) HbScreenFx.Shake(0.08f, 0.15f);
            HbAchievements.Report(HbAchievements.Rhythm, HbMineTiming.Combo);   // 도전 과제 "박자감": 완벽 10연속
            return HbMineTiming.Multiplier(result);
        }

        /// <summary>화물이 가득 차서 캘 수 없을 때. 화물 패널이 튕기고 NOVA 가 한마디 합니다(자주 하지는 않습니다).</summary>
        public static void OnMineBlockedByCargo()
        {
            HbHud.PulseCargo();
            S.PlaySfx("fail");
            HbNova.React(HbNova.CargoFullMine);
        }

        /// <summary>
        /// 광물을 캐서 화물에 담은 순간. worldPos 는 광물의 위치.
        /// 원본이 화물 수치를 올린 "뒤"에 부르세요. (먼저 부르면 화물 숫자가 잠깐 줄어 보입니다)
        /// </summary>
        public static void OnOreMined(int oreIndex, int amount, Vector3 worldPos)
        {
            if (amount <= 0) return;
            HbWorldFx.FloatText(worldPos + Vector3.up * 0.6f, "+" + amount, HbTheme.Gold);
            cargoInFlight += amount;
            flightUntil = Time.unscaledTime + 2f;
            HbWorldFx.FlyToCargo(oreIndex, worldPos, Mathf.Clamp(amount, 1, 5), () => cargoInFlight = Mathf.Max(0, cargoInFlight - amount));
        }

        /// <summary>
        /// 기지에 화물을 제출한 순간. 광물 종류마다 한 번씩 부릅니다. worldPos 는 기지의 위치.
        /// 원본이 보유량을 올린 "뒤"에 부르세요. (먼저 부르면 보유량 숫자가 잠깐 줄어 보입니다)
        /// </summary>
        public static void OnCargoSubmitted(int oreIndex, int amount, Vector3 worldPos)
        {
            if (amount <= 0 || oreIndex < 0 || oreIndex >= oreInFlight.Length) return;
            oreInFlight[oreIndex] += amount;
            flightUntil = Time.unscaledTime + 2f;
            HbWorldFx.FlyOre(oreIndex, worldPos, Mathf.Clamp(amount / 3, 3, 8),
                () => oreInFlight[oreIndex] = Math.Max(0L, oreInFlight[oreIndex] - amount));
        }

        /// <summary>
        /// 기지에 화물을 한꺼번에 제출한 순간(광물 종류별 수량을 넘기는 버전). amounts[i] 는 i번 광물의 제출량.
        /// 종류마다 0.15초 간격으로 차례로 들어갑니다. 화물을 거의 가득 채워 온 큰 제출에는 약한 번쩍임이 더해집니다.
        /// 원본이 보유량을 올린 "뒤"에 부르세요.
        /// </summary>
        public static void OnCargoSubmittedAll(int[] amounts, Vector3 worldPos)
        {
            if (amounts == null) return;
            int total = 0;
            for (int i = 0; i < amounts.Length; i++) total += Mathf.Max(0, amounts[i]);
            if (total <= 0) return;
            // 차례를 기다리는 동안 숫자가 먼저 오르지 않도록, 전부를 "날아가는 중"으로 잡아 둡니다.
            for (int i = 0; i < amounts.Length && i < oreInFlight.Length; i++) oreInFlight[i] += Mathf.Max(0, amounts[i]);
            flightUntil = Time.unscaledTime + 3f;
            HbStage.Staggered(amounts, i =>
            {
                if (i >= oreInFlight.Length) return;
                int amount = amounts[i];
                HbWorldFx.FlyOre(i, worldPos, Mathf.Clamp(amount / 3, 3, 8),
                    () => oreInFlight[i] = Math.Max(0L, oreInFlight[i] - amount));
            });
            if (total >= S.CargoMax * 0.9f)
            {
                HbScreenFx.Flash(HbTheme.Gold, 0.4f, 0.18f);
                HbStage.Burst(worldPos, HbTheme.Gold, 12, 160f);
            }
        }

        /// <summary>
        /// 제출이나 채굴로 살 수 있게 된 강화가 생겼을 때. 같은 강화(key)는 사거나 불러오기 전까지 한 번만 알립니다.
        /// 예: OnUpgradeAvailable("engine4", "엔진 Lv 4")
        /// </summary>
        public static void OnUpgradeAvailable(string key, string label)
        {
            if (key == null || !upgradeAnnounced.Add(key)) return;
            HbToast.Show("강화 가능", label, HbToastKind.Info);
        }

        static readonly System.Collections.Generic.HashSet<string> upgradeAnnounced = new System.Collections.Generic.HashSet<string>();
        static readonly object NovaDelays = new object(); // 조금 뒤에 할 NOVA 대사. 불러오기 때 한꺼번에 취소합니다.

        /// <summary>스캔을 쏜 순간. 가장자리가 잠깐 어두워졌다 돌아옵니다.</summary>
        public static void OnScanFired()
        {
            HbScreenFx.Vignette(0.3f, 0.12f);
            HbTween.Delay(0.45f, () => HbScreenFx.Vignette(0f, 0.6f));
        }

        /// <summary>
        /// 스캔 결과가 나온 순간. origin 은 스캔을 쏜 위치, found 는 찾은 광물들의 위치, ringSpeed 는 스캔 링이 퍼지는 속도(월드 단위/초).
        /// 링이 닿는 순서대로 reveal(번호)가 불리니 거기서 그 광물의 빛기둥을 켜세요. scan_find 가 반음씩 올라가며 납니다.
        /// 하나도 못 찾았으면 낮은 소리와 함께 NOVA 가 한마디 합니다. 이 함수를 쓰면 원본의 scan_find 재생은 끄세요.
        /// </summary>
        public static void OnScanResult(Vector3 origin, System.Collections.Generic.IList<Vector3> found, float ringSpeed, Action<int> reveal)
        {
            HbStage.ScanReveal(origin, found, ringSpeed, reveal, () => HbNova.React(HbNova.ScanEmpty));
        }

        /// <summary>보상을 받았을 때. 예: OnReward("시추 가속 · 시추 설비 생산량 +30%")</summary>
        /// <summary>
        /// 스캔이 끝났을 때 띄울 문구를 고릅니다. newlyFound = 이번 스캔으로 새로 찾은 수, alreadyVisible = 이미 보이던 수.
        /// 배포 빌드는 앞에 광물이 보이는데도 "근처에 자원이 없습니다"라고 나왔습니다. 새로 찾은 것이 없을 때와
        /// 정말 아무것도 없을 때를 나눠 말해 줍니다.
        /// </summary>
        public static void OnScanSummary(int newlyFound, int alreadyVisible)
        {
            if (newlyFound > 0) HbToast.Show("스캔 완료", "자원 " + newlyFound + "곳을 새로 찾았습니다", HbToastKind.Info);
            else if (alreadyVisible > 0) HbToast.Show("스캔 완료", "새로 찾은 자원은 없습니다 · 보이는 " + alreadyVisible + "곳을 캐세요", HbToastKind.Info);
            else HbToast.Show("스캔 완료", "근처에 자원이 없습니다 · 자리를 옮겨 다시 스캔하세요", HbToastKind.Warn);
        }

        public static void OnReward(string text)
        {
            HbToast.Show("보상", text, HbToastKind.Reward);
        }

        /// <summary>
        /// NOVA 가 말할 때. 원본의 대사 문장을 그대로 넘기세요.
        /// mood 에 HbMood.Smug(우쭐) / Worried(걱정) / Happy(기쁨)를 주면 그 표정으로 말합니다.
        /// 표정 그림(Art/UI/nova_face_smug.png 등)이 없으면 기본 얼굴로 나오므로, 그림을 넣기 전에 써도 됩니다.
        /// </summary>
        public static void OnNovaLine(string text, string mood = null)
        {
            HbDialogue.SayMood("NOVA", text, mood);
        }

        /// <summary>기지나 탐사선 강화가 끝났을 때. 예: OnUpgraded("탐사선", 9)</summary>
        public static void OnUpgraded(string what, int newLevel)
        {
            HbScreenFx.Flash(HbTheme.Accent, 0.35f, 0.25f);
            HbScreenFx.Shake(0.08f, 0.25f);
            HbToast.Show("강화 완료", what + " Lv " + newLevel, HbToastKind.Reward);
        }

        /// <summary>
        /// 강화로 모델이 바뀔 때(기지, 탐사선). 옛 모델이 줄어들고 새 모델이 튕기며 등장합니다. 링과 불꽃, build/upgrade 소리 포함.
        /// newModel 은 꺼 둔 채로 넘기세요. 알맞은 순간에 켜지고 옛 모델은 꺼집니다(지우는 것은 원본이 합니다).
        /// 예: OnModelUpgraded(oldBase.transform, newBase.transform, "기지", 3)
        /// </summary>
        public static void OnModelUpgraded(Transform oldModel, Transform newModel, string what, int newLevel)
        {
            HbStage.SwapModel(oldModel, newModel);
            HbToast.Show("강화 완료", what + " Lv " + newLevel, HbToastKind.Reward);
        }

        /// <summary>업그레이드를 사서 광물을 쓴 순간. worldPos 위로 "-N" 이 떠오릅니다.</summary>
        public static void OnSpent(Vector3 worldPos, long amount)
        {
            HbStage.SpendText(worldPos, amount);
        }

        /// <summary>새 행성으로 가는 길이 열렸을 때.</summary>
        public static void OnPlanetUnlocked(string planetName)
        {
            HbToast.Show("새 항로", planetName + " 행성으로 가는 길이 열렸습니다");
        }

        /// <summary>
        /// 행성 이동을 시작할 때. tip 에는 도착할 행성의 특징을 한 줄 넣습니다.
        /// 화면을 덮지 않습니다. 원본의 3D 이동 장면 위에 위아래 띠, 목적지, 진행 막대, 팁만 얹습니다.
        /// </summary>
        public static void OnTravelStart(string planetName, string tip = null)
        {
            HbToast.ClearAll();
            HbScreenFx.Cinematic(true);                         // 위아래 띠 + HUD 숨김
            HbScreenFx.TravelBegin(planetName + " 행성으로 비행 중", tip);
        }

        /// <summary>행성 이동 진행도(0~1). 이동하는 동안 매 프레임 부릅니다.</summary>
        public static void OnTravelProgress(float value01)
        {
            HbScreenFx.TravelProgress(value01);
        }

        /// <summary>행성에 도착(착륙)한 순간.</summary>
        public static void OnTravelArrived(string planetName, int stage)
        {
            HbScreenFx.TravelEnd();
            HbScreenFx.Flash(Color.white, 0.5f, 0.6f);          // 착륙 섬광
            HbScreenFx.Shake(0.18f, 0.45f);                     // 착륙 충격
            HbScreenFx.Cinematic(false, 0.6f);
            HbScreenFx.Banner(planetName + " 행성", stage + "단계 탐사 시작");
        }

        /// <summary>
        /// 행성 이동 전체를 키트의 3D 장면으로 재생합니다. 위의 OnTravelStart/Progress/Arrived 를 따로 부를 필요가 없습니다.
        ///   fromPlanet, toPlanet: 행성 번호(0 암석, 1 얼음, 2 크리스탈, 3 용암, 4 지구)
        ///   probeStage: 탐사선 단계(그 단계의 모델이 나옵니다)   firstVisit: 처음 가는 행성이면 이륙 장면(약 3초)을 붙이고 길게(7초), 아니면 짧게(3초)
        ///   switchScene: 착륙 섬광이 화면을 덮은 순간에 불립니다. 여기서 원본의 행성을 실제로 바꾸세요.
        /// 예: PlayTravel(0, 1, "얼음", "금빛 광석은 얼음 기둥 아래에 모여 있습니다", 3, true, 2, () => LoadPlanet(1));
        /// TODO(원본): 이동하는 동안 플레이어 조작을 막고, 음악을 바꾸려면 여기에 넣으세요.
        /// </summary>
        public static void PlayTravel(int fromPlanet, int toPlanet, string planetName, string tip, int probeStage, bool firstVisit, int stage, Action switchScene)
        {
            OnTravelStart(planetName, tip);
            S.PlaySfx("takeoff");
            bool spoke = false;
            bool takeoff = firstVisit || TakeoffOnRevisit;
            HbTravelScene.Play(fromPlanet, toPlanet, probeStage, firstVisit ? 7f : 3f, p =>
            {
                OnTravelProgress(p);
                if (HbTravelScene.IsTakingOff) { if (HbTravelScene.TakeoffProgress < 0.5f) HbScreenFx.Shake(0.04f, 0.2f); return; }   // 이륙의 떨림
                if (!takeoff && p < 0.12f) HbScreenFx.Shake(0.05f, 0.2f);  // 출발의 떨림
                if (firstVisit && !spoke && p > 0.5f) { spoke = true; HbNova.React(HbNova.CruiseFirst); }
            }, () =>
            {
                S.PlaySfx("land");
                OnTravelArrived(planetName, stage);                         // 섬광이 화면을 덮습니다
                HbTravelScene.End();
                if (switchScene != null) switchScene();
                if (!firstVisit) HbTween.Delay(2.5f, () => HbNova.React(HbNova.Revisit), NovaDelays);
            }, takeoff);
        }

        /// <summary>다시 가는 행성(짧은 이동)에도 이륙 장면을 붙일지. 기본은 처음 갈 때와 지구 귀환에만 붙입니다.</summary>
        public static bool TakeoffOnRevisit = false;

        /// <summary>
        /// 지구로 돌아가는 엔딩의 이동. 이동 장면을 그대로 쓰되 도착 행성이 지구이고 더 깁니다(10초).
        /// arrived 는 지구에 닿은 순간에 불립니다. 거기서 ShowRunSummary 로 이으면 됩니다.
        /// </summary>
        public static void PlayReturnToEarth(int fromPlanet, int probeStage, Action arrived)
        {
            HbToast.ClearAll();
            HbScreenFx.Cinematic(true);
            HbScreenFx.TravelBegin("지구로 귀환 중", null);
            S.PlaySfx("takeoff");
            HbTravelScene.Play(fromPlanet, 4, probeStage, 10f, OnTravelProgress, () =>
            {
                HbScreenFx.TravelEnd();
                HbScreenFx.Flash(Color.white, 0.8f, 0.8f);
                HbScreenFx.Cinematic(false, 0.6f);
                HbTravelScene.End();
                if (arrived != null) arrived();
            }, true);
        }

        static void OnFuelMilestone(int percent)
        {
            // 귀환 연료가 25/50/75/100% 를 넘는 순간. (막대 번쩍임과 fanfare 는 HbHud 가 이미 했습니다)
            if (percent >= 100)
            {
                HbScreenFx.Flash(HbTheme.Gold, 0.8f, 0.5f);
                HbScreenFx.Banner("귀환 준비 완료", "지구로 돌아갈 연료가 모였습니다", 3f, HbTheme.Gold);
                HbStage.CelebrateScreen(new Vector2(Screen.width * 0.5f, Screen.height * 0.62f));
                HbTween.Delay(3.2f, () => HbNova.React(HbNova.FuelFull, true), NovaDelays);
            }
            else
            {
                HbToast.Show("귀환 연료", percent + "% 도달", HbToastKind.Reward);
                if (percent == 50) HbNova.React(HbNova.FuelHalf);
            }
        }

        static void OnCargoFull()
        {
            // 화물이 가득 찬 순간. (막대 색 변화와 cargo_full 소리는 HbHud 가 이미 했습니다)
            // TODO(원본): NOVA 대사가 있다면 여기서 OnNovaLine(...) 으로 한마디 하게 하세요.
            HbToast.Show("화물", "화물칸이 가득 찼습니다. 기지로 돌아가세요", HbToastKind.Warn);
        }

        // ══ 6. 타이틀 ═════════════════════════════════════════

        /// <summary>
        /// 타이틀 화면에 들어갈 때 부릅니다. 로고와 배경은 원본이 그대로 그리고, 버튼만 새 것으로 바꿉니다.
        /// saveSummary 예: "2단계 · 얼음 행성 · 귀환 연료 27%"
        /// 저장이 있는데 "처음부터"를 고르면 지워진다는 안내를 띄우고 한 번 더 눌러야 시작합니다.
        /// </summary>
        public static void ShowTitle(bool hasSave, string saveSummary, Action onContinue, Action onNewGame, Action onQuit)
        {
            // 게임 도중 타이틀로 돌아온 경우를 위해 떠 있던 것들을 치웁니다. (HUD는 InExploration 이 false 면 Update 가 숨깁니다)
            HbToast.ClearAll();
            HbDialogue.Clear();
            HbScreenFx.BannerHide();
            HbSummary.Hide(0f);
            ShowTitleMenu(hasSave, saveSummary, onContinue, onNewGame, onQuit, false);
        }

        static void ShowTitleMenu(bool hasSave, string saveSummary, Action onContinue, Action onNewGame, Action onQuit, bool confirmNew)
        {
            HbTitleMenu.Show(new[]
            {
                new HbMenuItem("이어하기", hasSave, hasSave ? saveSummary : "저장된 탐사가 없습니다"),
                new HbMenuItem("처음부터", true, confirmNew ? "<color=#FF963C>저장이 지워집니다 · 한 번 더 누르면 시작</color>" : null),
                new HbMenuItem("설정"),
                new HbMenuItem("종료")
            }, index =>
            {
                if (index == 2)
                {
                    // 설정 창을 띄웠다가 닫으면 메뉴로 돌아옵니다.
                    HbSettings.Show(HbTitleMenu.Unlock);
                    return;
                }
                if (index == 1 && hasSave && !confirmNew)
                {
                    // 저장을 실수로 지우지 않도록 한 번 더 확인합니다. 다른 항목으로 옮겼다 돌아와도 안내는 남습니다.
                    ShowTitleMenu(hasSave, saveSummary, onContinue, onNewGame, onQuit, true);
                    return;
                }
                HbTitleMenu.Hide();
                Action next = index == 0 ? onContinue : index == 1 ? onNewGame : onQuit;
                // 암전했다가 밝아지는 사이에 장면을 바꿉니다.
                HbScreenFx.FadeThrough(() => { HbTitleFx.End(); if (next != null) next(); });
            }, "HOMEBOUND v" + Application.version, confirmNew ? 1 : hasSave ? 0 : 1);
        }

        /// <summary>
        /// 타이틀의 움직임을 켭니다. ShowTitle 과 함께 부르세요. 배경 그림이 20초에 3%씩 아주 느리게 커졌다 돌아오고,
        /// 별 몇 개가 깜빡이고, 로고가 0.3초 늦게 떠오릅니다. 시작을 고르면 암전 사이에 저절로 꺼집니다.
        /// backdrop, logo 는 원본이 그리는 배경과 로고의 Transform(없으면 null).
        /// </summary>
        public static void StartTitleMotion(Transform backdrop, Transform logo)
        {
            HbTitleFx.Begin(backdrop, logo);
        }

        // ══ 7. 회차 요약 ══════════════════════════════════════

        /// <summary>
        /// 한 회차(탐사)를 마치고 지구에 돌아왔을 때 부릅니다.
        /// 기록을 한 줄씩 보여 주고, Enter 를 누르면 암전한 사이에 onContinue 로 넘어갑니다.
        /// 배경은 Art/UI/ending_bg.png 가 있으면 그 그림, 없으면 짙은 남색입니다.
        /// 예: ShowRunSummary(1, "42:18", 18240, 37, () => { /* 다음 회차 시작 */ });
        /// TODO(원본): 보여 줄 기록은 원본이 실제로 세고 있는 값에 맞춰 고르세요. 아래 세 줄은 예시입니다.
        /// </summary>
        public static void ShowRunSummary(int run, string playTime, long oreMined, int upgrades, Action onContinue)
        {
            HbToast.ClearAll();
            HbDialogue.Clear();
            HbScreenFx.BannerHide();
            HbSummary.Show(run + "번째 탐사 완료", "지구 귀환", new[]
            {
                new HbStat("걸린 시간", playTime),
                new HbStat("캔 광물", oreMined),
                new HbStat("강화", upgrades, "회")
            }, () =>
            {
                // 암전했다가 밝아지는 사이에 요약 화면을 치우고 다음으로 넘어갑니다.
                HbScreenFx.FadeThrough(() => { HbSummary.Hide(0f); if (onContinue != null) onContinue(); });
            }, HbSprites.LoadStreaming("Art/UI/ending_bg.png"));
        }
    }
}
