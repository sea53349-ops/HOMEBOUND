using System;
using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────
// HOMEBOUND 쪽 다리 스크립트. (Assets/HomeboundUI/Template/HbGameBridgeTemplate.cs 를 복사해 게임에 맞춘 것)
//
// 게임 값은 GameManager 의 Hb... 접근자(Assets/Scripts/HbBridgeAccess.cs)로 읽습니다.
// 템플릿의 가짜 값 창고(S 클래스)는 지웠습니다.
//
// 1단계(새 UI 연결)에서 연결한 것:
//   HUD(목표·연료·광물·화물·행성 바·키 안내), 알림 카드, NOVA 말풍선, 타이틀 메뉴, 이동 띠, 도착 배너, 글꼴과 효과음.
// 이 단계에서 일부러 연결하지 않은 것 (원본 창을 그대로 씁니다):
//   보상 고르기(HbChoice), 튜토리얼(HbTutorial), 3D 이동 장면(HbTravelScene), 채굴 타격 연출(HbStage.MineHit → HitStop), 이동 속도 표시(HbFieldStatus).
// 3·4단계에서 연결한 것 (GameManager 쪽 HbMenus.cs, HbInput.cs):
//   강화 창(HbUpgradePanel), 일시정지(HbPause), 설정(HbSettings), 조작 키 바꾸기(HbKeys).
//   원본은 Time.timeScale 을 쓰지 않으므로, 시간을 멈추는 기능(FreezeTime, HitStop)은 이 다리에서 부르지 않습니다.
// ─────────────────────────────────────────────────────────────

namespace HbUiKit
{
    public class HomeboundUiBridge : MonoBehaviour
    {
        // ══ 1. 시작 ═══════════════════════════════════════════

        static HomeboundUiBridge instance;

        /// <summary>게임 시작 시 한 번 부릅니다(GameManager.Awake). 여러 번 불러도 하나만 만들어집니다.</summary>
        public static HomeboundUiBridge Create()
        {
            if (instance != null) return instance;
            var go = new GameObject("HomeboundUiBridge");
            DontDestroyOnLoad(go);
            return go.AddComponent<HomeboundUiBridge>();
        }

        void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            pending.Clear();
            lastFeedback = null;
            ConnectTheme();
            HbHud.FuelMilestone += OnFuelMilestone;
            ApplyRunLabels();
            HbHud.SetVisible(false, 0f);   // 타이틀에서는 HUD를 숨겨 둡니다
            ForgetPushed();
            hudState = 0;
        }

        void OnDestroy()
        {
            if (instance != this) return;
            HbHud.FuelMilestone -= OnFuelMilestone;
            instance = null;
        }

        // ══ 2. 테마 연결 (글꼴, 효과음) ═══════════════════════

        static void ConnectTheme()
        {
            // 글꼴: 게임이 이미 읽어 둔 글꼴을 그대로 씁니다.
            HbTheme.TitleFont = GameManager.HbTitleFont;
            HbTheme.BodyFont = GameManager.HbBodyFont;
            if (HbTheme.TitleFont != null) HbTheme.TitleStyle = FontStyle.Normal; // 전용 제목 글꼴은 굵게 처리하지 않습니다

            // 효과음: UI가 요청하는 이름을 원본의 재생 함수로 넘깁니다.
            // toast, type, collect, banner 파일은 Assets/StreamingAssets/Audio/sfx 에 넣어 두었습니다.
            HbTheme.PlaySfx = PlayKitSfx;
            // 음높이를 바꿔 재생하는 소리(채굴 타격, 스캔 발견음)
            HbStage.PlayPitched = PlayKitSfxPitched;

            // 원본은 Time.timeScale 을 쓰지 않습니다(일시정지도 상태 변수로 멈춥니다).
            // 키트의 일시정지·선택 창을 나중에 붙이더라도 시간을 멈추지 않게 미리 꺼 둡니다.
            HbPause.FreezeTime = false;
            HbChoice.FreezeTime = false;

            // HbSettings.Load() 와 HbKeys.Load() 는 GameManager.HbMenusInit(HbMenus.cs)이 부릅니다:
            // 예전 설정 창의 저장값을 처음 한 번 넘겨받고, 원본 조작에 맞는 키 목록을 먼저 등록해야 하기 때문입니다.
        }

        static void PlayKitSfx(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            // 화물이 가득 찼을 때의 경고음은 원본이 직접 냅니다(GameManager 채굴 코드). 겹치지 않게 키트 쪽은 내지 않습니다.
            if (id == HbSfx.CargoFull) return;
            if (TryHarvest(id)) return;
            Sfx.Play(id);
        }

        static void PlayKitSfxPitched(string id, float pitch)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (TryHarvest(id)) return;
            Sfx.PlayPitched(id, pitch);
        }

        // 키트의 "harvest_0/1": 원본에서는 매장지를 다 캤을 때의 소리(Sfx.Harvest, 파일 harvest_0/1 중 하나 + 광석별 음높이)입니다.
        static bool TryHarvest(string id)
        {
            if (!id.StartsWith("harvest", StringComparison.Ordinal)) return false;
            var g = GameManager.Hb;
            Sfx.Harvest(g != null ? g.HbPlanetOre : 0);
            return true;
        }

        // 회차에 따라 바뀌는 글자. 원본: 1회차는 연료, 2회차부터는 지구에 보낼 에너지 (Story.cs, PlayUI.cs)
        static void ApplyRunLabels()
        {
            var g = GameManager.Hb;
            HbHud.FuelLabel = g != null && g.HbRun > 1 ? "에너지" : "귀환 연료";
        }

        // ══ 3. 매 프레임: 게임 값을 HUD에 넘깁니다 ════════════

        int hudState = -1;       // -1 모름, 0 숨김, 1 보임
        bool wasTitle;
        float slowTimer;

        readonly List<HbGoal> goalBuf = new List<HbGoal>();
        string oTitle;
        HbGoal[] oGoals;
        int pMask = -1, pIndex = -1;
        readonly double[] oreShown = { -1, -1, -1, -1 };
        double cargoShown = -1, cargoCapShown = -1;
        int promptShown = -1;
        bool legendSet;

        void ForgetPushed()
        {
            hudState = -1;
            oTitle = null; oGoals = null;
            pMask = -1; pIndex = -1;
            for (int i = 0; i < oreShown.Length; i++) oreShown[i] = -1;
            cargoShown = -1; cargoCapShown = -1;
            promptShown = -1; legendSet = false;
            slowTimer = 0f;
        }

        void Update()
        {
            var g = GameManager.Hb;
            if (g == null) return;

            // 타이틀로 돌아가면 떠 있던 알림과 배너를 치웁니다.
            bool title = g.HbInTitle;
            if (title && !wasTitle)
            {
                HbToast.ClearAll();
                HbScreenFx.BannerHide();
                pending.Clear();
                lastFeedback = null;
            }
            wasTitle = title;

            // HUD는 원본이 탐사 화면(hud)을 켜 둔 동안에만 보입니다. 이동·컷신·일시정지·보상 창에서는 숨깁니다.
            bool exploring = g.HbExploring;
            int want = exploring ? 1 : 0;
            if (want != hudState)
            {
                bool first = hudState < 0;
                hudState = want;
                HbHud.SetVisible(exploring, first ? 0f : 0.25f);
            }
            g.HbUpgradeSync();   // 강화 창: 기지에서 F로 연 동안만 띄우고, 탐사 화면이 아니면 내립니다
            if (!exploring) return;

            FlushFeedback();
            PushFast(g);

            // 목표·행성 바·키 안내는 0.1초마다 (원본의 조준 판정 간격과 같습니다)
            slowTimer -= Time.unscaledDeltaTime;
            if (slowTimer > 0f) return;
            slowTimer = 0.1f;
            PushObjective(g);
            PushPlanets(g);
            PushPrompts(g);
        }

        // 연료, 광물, 화물: 숫자만 넘기므로 매 프레임 불러도 됩니다. (바뀌었을 때만 다시 그립니다)
        void PushFast(GameManager g)
        {
            HbHud.SetFuel(g.HbFuel01);

            // 광물 칸 = 기지 창고 보유량
            for (int i = 0; i < 4; i++)
            {
                double w = g.HbWarehouse(i);
                if (w == oreShown[i]) continue;
                oreShown[i] = w;
                HbHud.SetOre(i, GameManager.HbLong(w));
                // 키트의 숫자 줄임은 K, M 까지만 있습니다. 게임의 큰 수 표기(Balance.Format)로 글자를 맞춥니다.
                SetKitText("hud/ore/ore" + i + "/count", Balance.Format(w));
            }

            double c = g.HbCargoTotal, cap = g.HbCargoCap;
            if (c != cargoShown || cap != cargoCapShown)
            {
                cargoShown = c; cargoCapShown = cap;
                int ci, capi;
                if (cap < int.MaxValue) { ci = GameManager.HbInt(c); capi = GameManager.HbInt(cap); }
                else
                {
                    // int 범위를 넘는 화물칸: 막대 비율과 '가득' 판정이 맞게 비율(0~10억)로 줄여 넘깁니다.
                    const int Unit = 1000000000;
                    capi = Unit;
                    ci = c >= cap ? Unit : Mathf.Min(Unit - 1, GameManager.HbInt(c / cap * Unit));
                }
                HbHud.SetCargo(ci, capi);
                SetKitText("hud/cargo/value", Balance.Format(c) + " / " + Balance.Format(cap));
            }
        }

        // 키트 HUD의 글자 하나를 게임 표기로 덮어씁니다. 키트 파일은 고치지 않고, 대상이 없으면 아무 일도 하지 않습니다.
        static void SetKitText(string path, string text)
        {
            if (!HbHud.IsBuilt) return;
            Transform t = HbHud.Canvas.transform.Find(path);
            if (t == null) return;
            var label = t.GetComponent<UnityEngine.UI.Text>();
            if (label != null && label.text != text) label.text = text;
        }

        void PushObjective(GameManager g)
        {
            string title;
            g.HbBuildObjective(out title, goalBuf);
            if (SameGoals(title)) return;
            oTitle = title;
            oGoals = goalBuf.ToArray();
            HbHud.SetObjective(title, oGoals);
        }

        bool SameGoals(string title)
        {
            if (oGoals == null || title != oTitle || oGoals.Length != goalBuf.Count) return false;
            for (int i = 0; i < oGoals.Length; i++)
            {
                HbGoal a = oGoals[i], b = goalBuf[i];
                if (a.current != b.current || a.target != b.target || a.label != b.label || a.valueText != b.valueText) return false;
            }
            return true;
        }

        // 행성 이동 바: 행성 4곳 + 지구. 해금 상태나 현재 위치가 바뀌었을 때만 다시 만듭니다.
        void PushPlanets(GameManager g)
        {
            int n = g.HbPlanetCount;
            int mask = g.HbEndingReady ? 1 << n : 0;
            for (int i = 0; i < n; i++) if (g.HbPlanetUnlocked(i)) mask |= 1 << i;
            int cur = g.HbPlanetIndex;
            if (mask == pMask && cur == pIndex) return;
            pMask = mask; pIndex = cur;
            var planets = new HbPlanet[n + 1];
            for (int i = 0; i < n; i++)
                planets[i] = new HbPlanet(g.HbPlanetName(i), g.HbPlanetUnlocked(i), "강화 Lv " + i);
            planets[n] = new HbPlanet("지구", g.HbEndingReady, "조건 미달");
            HbHud.SetPlanets(planets, cur);
        }

        // 키 이름은 설정의 '조작 키 바꾸기'에서 정한 키를 따릅니다 (GameManager.KeyLabel, 기본은 원본 조작 그대로).
        static readonly HbKeyHint[] PromptNone = new HbKeyHint[0];
        static HbKeyHint[] PromptMine, PromptBuild, PromptBuildGo, PromptScan, Legend;
        static bool keyTextsDirty = true;

        /// <summary>조작 키가 바뀌었을 때(시작할 때도 한 번) GameManager 가 부릅니다. 다음 갱신 때 키 안내를 새 이름으로 다시 만듭니다.</summary>
        public static void OnKeysChanged() { keyTextsDirty = true; }

        static void BuildKeyTexts()
        {
            string mine = GameManager.KeyLabel(GameManager.KeyMine, "좌클릭");
            string scan = GameManager.KeyLabel(GameManager.KeyScan, "E");
            string build = GameManager.KeyLabel(GameManager.KeyBuild, "B");
            PromptMine = new[] { new HbKeyHint(mine, "길게 눌러 채굴") };
            PromptBuild = new[] { new HbKeyHint(build, "기지 건설") };
            PromptBuildGo = new[] { new HbKeyHint(build, "착륙 지점에서 기지 건설") };
            PromptScan = new[] { new HbKeyHint(scan, "스캔") };
            Legend = new[]
            {
                new HbKeyHint(mine, "채굴"), new HbKeyHint(scan, "스캔"),
                new HbKeyHint(GameManager.KeyLabel(GameManager.KeyInteract, "F"), "기지·탐사선"),
                new HbKeyHint(build, "기지 건설"),
                new HbKeyHint(GameManager.KeyLabel(GameManager.KeyInv, "I"), "인벤토리"), new HbKeyHint("Esc", "메뉴")
            };
        }

        // 지금 할 수 있는 행동 하나만 크게 보여 줍니다. 조건은 원본의 판정을 그대로 씁니다.
        void PushPrompts(GameManager g)
        {
            if (keyTextsDirty || Legend == null)
            {
                keyTextsDirty = false;
                BuildKeyTexts();
                promptShown = -1; legendSet = false;   // 같은 안내라도 새 키 이름으로 다시 그립니다
            }
            int which = 0;
            if (g.HbPanelOpen) which = 0;                                  // 강화 창·이동 목록이 열려 있으면 그 창의 안내만
            else if (g.HbHasBuildOre && g.HbAtBuildSpot) which = 3;        // 기지를 세울 수 있다
            else if (g.HbNearOre && !g.HbCargoFull) which = 2;             // 광물을 조준했다
            else if (g.HbHasBuildOre) which = 4;                           // 광석은 모았는데 착륙 지점이 아니다
            else if (g.HbScanReady && !g.HbNearOre) which = 5;             // 스캔할 수 있다
            // 기지·탐사선 앞의 "F" 안내는 원본의 상호작용 안내(Tutorial.cs UpdateInteractPrompt)가 그대로 띄웁니다.
            if (which != promptShown)
            {
                promptShown = which;
                HbHud.SetPrompts(which == 2 ? PromptMine : which == 3 ? PromptBuild : which == 4 ? PromptBuildGo
                    : which == 5 ? PromptScan : PromptNone);
            }
            if (!legendSet) { legendSet = true; HbHud.SetLegend(Legend); }
        }

        // ══ 4. 게임에서 일이 일어났을 때 ══════════════════════

        /// <summary>
        /// 저장을 불러왔거나 새 게임·새 회차를 시작한 직후에 부릅니다.
        /// HUD를 새로 만들어, 값이 한꺼번에 바뀌어도 "+N" 표시나 연료 축하가 잘못 뜨지 않게 합니다.
        /// </summary>
        public static void OnGameLoaded()
        {
            HbToast.ClearAll();
            HbDialogue.Clear();
            HbScreenFx.BannerHide();
            ApplyRunLabels();
            HbHud.Rebuild();
            pending.Clear();
            lastFeedback = null;
            if (instance == null) return;
            instance.ForgetPushed();
            // 새로 만든 HUD는 숨긴 채로 두었다가, 탐사 화면이 열리면 값이 채워진 상태로 나타나게 합니다.
            HbHud.SetVisible(false, 0f);
            instance.hudState = 0;
        }

        // ── 알림 (원본의 ShowFeedback) ──

        struct Pending { public string msg; public float at; }
        static readonly List<Pending> pending = new List<Pending>();
        static string lastFeedback;
        static float lastFeedbackAt;
        const float SameGap = 1.5f;      // 같은 문구가 이 시간 안에 다시 오면 무시 (화물 가득 안내는 누르고 있는 동안 매 프레임 옵니다)
        const float PendingLife = 12f;   // 탐사 화면이 아닐 때 온 알림을 기억해 두는 시간
        const int PendingMax = 3;

        /// <summary>원본의 ShowFeedback(msg) 이 부릅니다. 오른쪽 위 알림 카드로 띄웁니다.</summary>
        public static void Feedback(string msg)
        {
            if (string.IsNullOrEmpty(msg) || instance == null) return;
            float now = Time.unscaledTime;
            if (msg == lastFeedback && now - lastFeedbackAt < SameGap) return;
            lastFeedback = msg; lastFeedbackAt = now;

            var g = GameManager.Hb;
            if (g != null && g.HbInTitle) return;
            if (g != null && g.HbExploring) { ShowFeedbackToast(msg); return; }
            // 이동·컷신·창이 떠 있는 동안 온 알림: 탐사 화면으로 돌아오면 띄웁니다 (예: "출발 전 화물 자동 보관")
            for (int i = pending.Count - 1; i >= 0; i--) if (pending[i].msg == msg) pending.RemoveAt(i);
            if (pending.Count >= PendingMax) pending.RemoveAt(0);
            pending.Add(new Pending { msg = msg, at = now });
        }

        static void FlushFeedback()
        {
            if (pending.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = 0; i < pending.Count; i++)
                if (now - pending[i].at <= PendingLife) ShowFeedbackToast(pending[i].msg);
            pending.Clear();
        }

        static readonly string[] WarnWords =
        {
            "없습니다", "부족", "필요합니다", "먹통", "가득", "잃", "화물 -", "열립니다", "준비 중", "충전 중", "아직", "근처에서"
        };

        static void ShowFeedbackToast(string msg)
        {
            // 원본 문구의 줄 구분("  ")은 그대로 두고, 종류만 나눕니다.
            if (msg.StartsWith("보상: ", StringComparison.Ordinal))
            {
                HbToast.Show("보상", msg.Substring(4), HbToastKind.Reward);
                return;
            }
            if (msg.StartsWith("착륙: ", StringComparison.Ordinal))
            {
                HbToast.Show("착륙", msg.Substring(4), HbToastKind.Info);
                return;
            }
            for (int i = 0; i < WarnWords.Length; i++)
            {
                if (msg.IndexOf(WarnWords[i], StringComparison.Ordinal) < 0) continue;
                HbToast.Show("확인", msg, HbToastKind.Warn);
                return;
            }
            HbToast.Show("알림", msg, HbToastKind.Info);
        }

        // ── 연료 눈금 (HbHud.SetFuel 이 25/50/75/100% 를 넘을 때 알려 줍니다) ──

        static void OnFuelMilestone(int percent)
        {
            // 25/50/75%: 막대 연출과 축하음은 HUD가 스스로 냅니다. 대사는 원본의 NOVA 퍼센트 대사가 맡으므로 더하지 않습니다.
            if (percent < 100) return;
            // 100%: 귀환 준비 완료 (원본의 EndingReady). 안내 문구는 원본 알림("귀환 준비 완료! ...")이 함께 뜹니다.
            HbScreenFx.Flash(HbTheme.Gold, 0.5f, 0.35f);
            HbScreenFx.Banner(HbHud.FuelReadyLabel, null, 2.2f, HbTheme.Gold);
        }

        // ── 행성 이동: 원본의 3D 비행 장면 위에 아래쪽 띠(목적지 + 진행 막대)만 얹습니다 ──

        public static void OnTravelStart(string label, string tip)
        {
            HbScreenFx.BannerHide();
            HbScreenFx.TravelBegin(label, tip);
        }

        public static void OnTravelProgress(float value01)
        {
            HbScreenFx.TravelProgress(Mathf.Clamp01(value01));
        }

        public static void OnTravelEnded()
        {
            HbScreenFx.TravelEnd();
        }

        /// <summary>행성에 내려 화면이 열리는 순간. 큰 제목으로 행성 이름을 띄웁니다.</summary>
        public static void OnTravelArrived(string planetName, string desc)
        {
            // 같은 내용의 "착륙: 이름 - 설명" 알림은 배너가 대신합니다.
            for (int i = pending.Count - 1; i >= 0; i--)
                if (pending[i].msg.StartsWith("착륙: ", StringComparison.Ordinal)) pending.RemoveAt(i);
            HbScreenFx.Banner(planetName, desc);
        }

        // ══ 5. 타이틀 ═════════════════════════════════════════

        /// <summary>
        /// 타이틀 메뉴를 띄웁니다. 로고와 배경은 원본 타이틀 화면이 그리고, 키트는 메뉴만 맡습니다.
        /// 세이브 칸이 2개라 "이어하기"와 "처음부터"는 원본의 칸 선택 창을 엽니다. 덮어쓰기 확인도 그 창이 합니다.
        /// 창이 열리면 GameManager 가 이 메뉴를 내리고(HbTitleMenu.Hide), 닫히면 다시 부릅니다.
        /// </summary>
        public static void ShowTitle(bool hasSave, string saveNote, Action onContinue, Action onNewGame, Action onSettings, Action onQuit)
        {
            var items = new[]
            {
                new HbMenuItem("이어하기", hasSave, hasSave ? saveNote : "저장된 게임 없음"),
                new HbMenuItem("처음부터"),
                new HbMenuItem("설정"),
                new HbMenuItem("종료"),
            };
            HbTitleMenu.Show(items, i =>
            {
                Action a = i == 0 ? onContinue : i == 1 ? onNewGame : i == 2 ? onSettings : onQuit;
                if (a != null) a();
            }, "HOMEBOUND  v" + Application.version, hasSave ? 0 : 1);
        }
    }
}
