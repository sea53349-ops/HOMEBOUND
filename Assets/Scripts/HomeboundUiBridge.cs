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
//   보상 고르기(HbChoice), 3D 이동 장면(HbTravelScene), 이동 속도 표시(HbFieldStatus).
// 2단계(연출 연결)에서 연결한 것 (이 파일 4-2절, GameManager 쪽 HbStaging.cs):
//   채굴 타격·수확, 화물 가득, 스캔, 제출·드론 운반, 강화 구매, 모델 교체, 기지 건설, 단계 달성, 행성 도착, 보상.
//   HbStage.MineHit 은 부르지 않습니다(안에서 HitStop 으로 시간을 늦춥니다). 같은 연출을 조각(Squash, Shake, Burst, 음높이)으로 직접 조립합니다.
// 5단계(튜토리얼): 키트의 HbTutorial 카드는 GameManager(HbStaging.cs)가 세이브의 단계 값에 맞춰 띄웁니다.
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
            // 보유량 칸의 "+N" 도 게임의 큰 수 표기(K, M, B … Dc)를 쓴다. 키트 기본은 K/M 까지라 옆 숫자와 단위가 어긋났다
            //   1,000 이상은 모두 줄여 적는다(GameManager.HbNum): 같은 줄에 "2,390"과 "2.5M"이 섞이지 않게
            HbHud.NumberFormat = v => GameManager.HbNum(v);

            // 효과음: UI가 요청하는 이름을 원본의 재생 함수로 넘깁니다.
            // toast, type, collect, banner 파일은 Assets/StreamingAssets/Audio/sfx 에 넣어 두었습니다.
            HbTheme.PlaySfx = PlayKitSfx;
            // 음높이를 바꿔 재생하는 소리(채굴 타격, 스캔 발견음)
            HbStage.PlayPitched = PlayKitSfxPitched;

            // 원본은 Time.timeScale 을 쓰지 않습니다(일시정지도 상태 변수로 멈춥니다).
            // 키트의 일시정지·선택 창을 나중에 붙이더라도 시간을 멈추지 않게 미리 꺼 둡니다.
            HbPause.FreezeTime = false;
            HbChoice.FreezeTime = false;
            HbToast.Max = 3;   // 알림 카드는 한 번에 셋까지 (화면을 덮지 않게)

            // HbSettings.Load() 와 HbKeys.Load() 는 GameManager.HbMenusInit(HbMenus.cs)이 부릅니다:
            // 기존 설정 창의 저장값을 처음 한 번 넘겨받고, 원본 조작에 맞는 키 목록을 먼저 등록해야 하기 때문입니다.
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
            // 글자 크기 '크게': 화물 패널의 상태 글이 오른쪽의 적재량 숫자와 겹치지 않게 줄여 적습니다
            HbHud.CargoFullLabel = HbTheme.FontScale > 1f ? "가득 참 · 귀환" : "가득 참 · 기지로 귀환";
        }

        // ══ 3. 매 프레임: 게임 값을 HUD에 넘깁니다 ════════════

        int hudState = -1;       // -1 모름, 0 숨김, 1 보임
        bool wasTitle, wasOverlay, wasPanel;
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
            fuelSeen = -1f; fuelHud = -1f; fuelFlying = false; fuelGen++;   // 다음 연료 값은 연출 없이 그대로 넣는다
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
                heldBanners.Clear();
                bannerBusyUntil = -1f;
                pending.Clear();
                lastFeedback = null;
                modalQueue.Clear();
            }
            wasTitle = title;

            // 일시정지·설정·보상 고르기·다음 탐사·칸 선택 창이 뜨면 큰 제목 배너를 바로 내립니다.
            // (배너는 맨 위 층에 그려져서, 도착 직후 2~3초 안에 연 창의 글자를 가립니다)
            bool overlay = g.HbOverlayUp;
            if (overlay && !wasOverlay)
            {
                HbScreenFx.BannerHide();
                bannerBusyUntil = -1f;
                HbToast.ClearAll();   // 떠 있던 알림 카드도 치운다 (일시정지·보상 창 밑에 남아 겹쳐 보였다)
            }
            wasOverlay = overlay;

            // 강화 창·이동 목록이 열리면 떠 있던 배너를 내린다 (배너가 창 글자를 가리지 않게).
            // 막 뜬 배너(창을 여는 같은 순간에 생긴 것)는 버리지 않고 창이 닫힌 뒤에 다시 띄운다
            bool panel = g.HbPanelUp;
            if (panel && !wasPanel && BannerBusy)
            {
                if (Time.unscaledTime - lastBannerAt < 0.8f) heldBanners.Insert(0, lastBanner);
                HbScreenFx.BannerHide();
                bannerBusyUntil = -1f;
            }
            wasPanel = panel;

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
            if (HbHud.IsBuilt) HbHud.SetOverlayOnTop(g.HbOverlayLift);   // 강화 창·고르기 카드 위로 알림과 노바 대사를 올린다 (창 뒤에 가려 읽히지 않았다)
            HbHud.SetCenterWindow(g.HbCenterWindowPx);   // 강화·연구 창이 떠 있으면 말풍선은 창 왼쪽 바깥, 알림은 오른쪽 바깥 (자리가 모자라면 닫힐 때까지 미룬다)
            FlushModals(g);      // 기다리던 창(오프라인 보상·갈림길 등)을 앞 창이 닫힌 뒤 하나씩
            if (!exploring)
            {
                // 튜토리얼 안내 카드는 탐사 화면에서만 보입니다. 돌아오면 GameManager 가 세이브의 단계부터 다시 띄웁니다.
                if (HbTutorial.IsActive) HbTutorial.Stop();
                return;
            }

            FlushFeedback();
            FlushBanners(g);
            PushFast(g);
            PollLegendKey(g);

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
            PushFuel(g.HbFuel01);
            PushDrone(g);

            // 광물 칸 = 기지 창고 보유량
            for (int i = 0; i < 4; i++)
            {
                // 제출한 광물이 날아오는 동안은 그만큼 덜 보여 주다가, 닿는 순간 올립니다 (게임 값은 이미 올라가 있습니다).
                double w = Math.Max(0, g.HbWarehouse(i) - OreFlying(i));
                if (w == oreShown[i]) continue;
                oreShown[i] = w;
                HbHud.SetOre(i, GameManager.HbLong(w));
                // 키트의 숫자 줄임은 K, M 까지만 있습니다. 게임의 큰 수 표기(Balance.Format)로 글자를 맞춥니다.
                SetKitText("hud/ore/ore" + i + "/count", GameManager.HbNum(w));
            }

            double cap = g.HbCargoCap;
            double c = Math.Max(0, g.HbCargoTotal - CargoFlying());   // 캔 광물 아이콘이 화물칸에 닿을 때 숫자가 오릅니다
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
                SetKitText("hud/cargo/value", GameManager.HbNum(c) + " / " + GameManager.HbNum(cap));
            }
        }

        // 드론 재사용 대기 표시 (화물 패널 오른쪽 작은 아이콘, HbDroneBadge). 매 프레임: 바뀐 부분만 다시 그린다.
        // 상태는 Drone.cs 의 Hb... 값을 읽기만 한다 (게임 규칙 코드는 키트를 부르지 않는다)
        static string DroneKey;   // 준비 상태에 붙는 상호작용 키 글자 (키를 바꾸면 BuildKeyTexts 가 새로 적는다)

        static void PushDrone(GameManager g)
        {
            int mode = g.HbDroneMode;
            if (mode == 1 && DroneKey == null) DroneKey = GameManager.KeyLabel(GameManager.KeyInteract, "F");
            HbDroneBadge.Set((HbDroneState)mode, g.HbDroneCharge01, g.HbDroneLeft, DroneKey);
        }

        // ── 연료가 오르는 까닭:원인이 된 자리에서 연료 막대로 작은 빛이 날아갑니다 ──
        // 연료 값(GameState.FuelProgress)은 광물을 캘 때(단계 목표), 강화를 살 때, 기지를 세울 때 오릅니다. 제출만으로는 오르지 않습니다.
        // 그래서 '마지막으로 일어난 일의 자리'를 기억해 두었다가, 퍼센트 숫자가 실제로 오를 때에만 그 자리에서 날립니다.
        // 1%보다 작게 오를 때는 막대만 조용히 움직이고, 날아가는 동안 더 오른 값은 닿을 때 한꺼번에 올립니다(묶음).

        public static bool FuelFly = true;            // false 면 날아가는 연출 없이 값만 올립니다
        public static int FuelFlyPieces = 3;          // 날아가는 빛 조각 수
        public static float FuelFlySize = 18f;        // 조각 크기
        public static float FuelCauseLife = 30f;      // 원인이 된 자리를 기억하는 시간(초). 보상 고르기 창을 거쳐 돌아와도 이어지게 넉넉히 둡니다
        public static float FuelFlyTimeout = 1.5f;    // 이 시간 안에 닿지 못해도 값은 맞춥니다

        float fuelSeen = -1f;   // 마지막으로 읽은 게임 값 (-1 = 아직 없음: 불러온 직후)
        float fuelHud = -1f;    // HUD에 넘긴 값
        bool fuelFlying;
        float fuelFlyUntil;
        int fuelGen;            // HUD를 새로 만들거나 세이브를 바꾸면 올라갑니다: 그 전에 날린 조각이 닿아도 무시합니다

        static int causeKind;   // 0 없음, 1 월드의 한 지점, 2 광물 보유량 칸
        static Vector3 causeWorld;
        static int causeOre;
        static float causeAt;

        /// <summary>연료가 오를 만한 일이 월드의 한 지점(캔 광물, 세운 기지)에서 일어났습니다.</summary>
        public static void NoteFuelCause(Vector3 worldPos)
        {
            causeKind = 1; causeWorld = worldPos; causeAt = Time.unscaledTime;
        }

        static void NoteFuelCauseOre(int ore)
        {
            causeKind = 2; causeOre = ore; causeAt = Time.unscaledTime;
        }

        static int FuelPct(float v) { return Mathf.FloorToInt(v * 100f + 0.0001f); }

        void PushFuel(float v)
        {
            if (fuelSeen < 0f)
            {
                // 불러온 직후·새 HUD: 연출 없이 그대로
                fuelSeen = v; fuelHud = v;
                HbHud.SetFuel(v);
                return;
            }
            fuelSeen = v;
            if (fuelFlying)
            {
                if (Time.unscaledTime <= fuelFlyUntil) return;   // 닿을 때 가장 새 값으로 올립니다
                fuelFlying = false;
            }
            if (v == fuelHud) return;
            if (v > fuelHud && FuelPct(v) > FuelPct(fuelHud) && TryFuelFly(fuelHud)) return;
            fuelHud = v;
            HbHud.SetFuel(v);
        }

        bool TryFuelFly(float shown01)
        {
            if (!FuelFly || FuelFlyPieces <= 0 || !HbHud.IsBuilt || causeKind == 0) return false;
            if (Time.unscaledTime - causeAt > FuelCauseLife) { causeKind = 0; return false; }
            RectTransform layer = HbHud.FxLayer;
            var bar = HbHud.Canvas.transform.Find("hud/fuel/bar") as RectTransform;
            if (layer == null || bar == null) return false;

            Vector2 from;
            if (causeKind == 1)
            {
                if (!HbWorldFx.ToLocal(causeWorld, out from)) return false;   // 카메라 뒤: 날리지 않고 값만 올립니다
            }
            else
            {
                RectTransform icon = HbHud.OreIconRect(causeOre);
                if (icon == null) return false;
                from = layer.InverseTransformPoint(icon.position);
            }
            causeKind = 0;
            Rect lr = layer.rect;
            from.x = Mathf.Clamp(from.x, lr.xMin + 24f, lr.xMax - 24f);
            from.y = Mathf.Clamp(from.y, lr.yMin + 24f, lr.yMax - 24f);
            // 닿는 곳: 막대의 지금 채워진 끝
            Rect br = bar.rect;
            Vector2 to = layer.InverseTransformPoint(bar.TransformPoint(new Vector3(Mathf.Lerp(br.xMin, br.xMax, Mathf.Clamp01(shown01)), br.center.y, 0f)));

            fuelFlying = true;
            fuelFlyUntil = Time.unscaledTime + FuelFlyTimeout;
            int gen = fuelGen;
            int pieces = Mathf.Clamp(FuelFlyPieces, 1, 6);
            for (int i = 0; i < pieces; i++)
            {
                bool last = i == pieces - 1;
                var img = HbUI.Img("fuelFly", layer, HbSprites.Dot, HbTheme.Accent);
                RectTransform rt = img.rectTransform;
                HbUI.Place(rt, HbUI.MC, HbUI.MC, from, new Vector2(FuelFlySize, FuelFlySize));
                // 조각마다 조금씩 다른 곡선 (난수 없이 번호로 벌립니다)
                float side = (i - (pieces - 1) * 0.5f) * 46f;
                Vector2 burst = from + new Vector2(side, 36f + 10f * i);
                Vector2 ctrl = Vector2.Lerp(burst, to, 0.4f) + new Vector2(side * 1.4f, 70f);
                HbTween.Run(0.18f, k =>
                {
                    if (rt == null) return;
                    rt.anchoredPosition = Vector2.LerpUnclamped(from, burst, k);
                }, () =>
                {
                    HbTween.Run(0.45f, k =>
                    {
                        if (rt == null) return;
                        float u = 1f - k;
                        rt.anchoredPosition = u * u * burst + 2f * u * k * ctrl + k * k * to;
                        float s = Mathf.Lerp(1f, 0.6f, k);
                        rt.localScale = new Vector3(s, s, 1f);
                    }, () =>
                    {
                        if (rt != null) HbUI.Kill(rt.gameObject);
                        if (!last || gen != fuelGen) return;
                        fuelFlying = false;
                        fuelHud = fuelSeen;
                        HbHud.SetFuel(fuelSeen);   // 막대가 차오르고 퍼센트 숫자가 튑니다 (25/50/75/100% 축하도 이때)
                    }, HbEase.InQuad);
                }, HbEase.OutCubic, i * 0.06f);
            }
            return true;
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
            // 잠금 안내('기지·탐사선 Lv N 강화로 열림')는 기지 곁에서만: 들판에서는 채굴 안내·단축바와 화면 아래에 세 줄로 쌓였다 (7차 아트·디자인 점검)
            bool near = g.HbNearBase;
            if (near) mask |= 1 << 30;
            if (mask == pMask && cur == pIndex) return;
            pMask = mask; pIndex = cur;
            var planets = new HbPlanet[n + 1];
            for (int i = 0; i < n; i++)
                planets[i] = new HbPlanet(g.HbPlanetName(i), g.HbPlanetUnlocked(i), near ? "기지·탐사선 Lv " + i + " 강화로 열림" : null);
            planets[n] = new HbPlanet("지구", g.HbEndingReady, near ? "귀환 조건 미달" : null);
            HbHud.SetPlanets(planets, cur);
        }

        // 키 이름은 설정의 '조작 키 바꾸기'에서 정한 키를 따릅니다 (GameManager.KeyLabel, 기본은 원본 조작 그대로).
        static readonly HbKeyHint[] PromptNone = new HbKeyHint[0];
        static HbKeyHint[] PromptMine, PromptBuild, PromptBuildGo, PromptScan, Legend, LegendFolded;
        bool legendFoldedShown;   // 오른쪽 아래 조작 요약을 접어 둔 상태로 그렸는가 (H로 여닫는다)
        const string LegendFoldPref = "hb.legendFolded";
        static bool keyTextsDirty = true;
        const KeyCode LegendKey = KeyCode.H;   // 조작 요약 접기·펴기 (바꿀 수 없는 고정 키. 화면 글자도 이 값에서 만든다)
        string interactShown;                  // 지금 아래 가운데 행동 안내에 띄운 상호작용 글 (없으면 null)
        HbKeyHint[] interactHints;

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
                new HbKeyHint(GameManager.KeyLabel(GameManager.KeyInv, "I"), "인벤토리"), new HbKeyHint(HbKeys.KeyName(KeyCode.Escape), "메뉴"),
                new HbKeyHint(HbKeys.KeyName(LegendKey), "안내 접기")
            };
            LegendFolded = new[] { new HbKeyHint(HbKeys.KeyName(LegendKey), "조작 안내") };
            DroneKey = GameManager.KeyLabel(GameManager.KeyInteract, "F");
        }

        // 지금 할 수 있는 행동 하나만 크게 보여 줍니다. 조건은 원본의 판정을 그대로 씁니다.
        void PushPrompts(GameManager g)
        {
            if (keyTextsDirty || Legend == null)
            {
                keyTextsDirty = false;
                BuildKeyTexts();
                promptShown = -1; legendSet = false;   // 같은 안내라도 새 키 이름으로 다시 그립니다
                interactHints = null;
            }
            int which = 0;
            string interact = g.HbInteractHint;
            if (g.HbPanelOpen) which = 0;                                  // 강화 창·이동 목록이 열려 있으면 그 창의 안내만
            else if (HbChoice.IsVisible) which = 0;                        // 갈림길·보상 카드를 고르는 중: 카드 사이로 상호작용 안내가 비치지 않게
            else if (interact != null) which = 6;                          // 기지·탐사선 앞: 상호작용 키가 지금 하는 일 (Tutorial.cs)
            else if (g.HbHasBuildOre && g.HbAtBuildSpot) which = 3;        // 기지를 세울 수 있다
            else if (g.HbNearOre && !g.HbCargoFull) which = 2;             // 광물을 조준했다
            else if (g.HbHasBuildOre) which = 4;                           // 광석은 모았는데 착륙 지점이 아니다
            else if (g.HbScanReady && !g.HbNearOre) which = 5;             // 스캔할 수 있다
            // 기지·탐사선 앞의 상호작용 안내도 여기(아래 가운데) 한 곳에서 띄웁니다. 커서 옆의 옛 안내는 새 UI에서 끕니다.
            if (which == 6 && (interactHints == null || interact != interactShown))
            {
                interactShown = interact;
                interactHints = new[] { new HbKeyHint(GameManager.KeyLabel(GameManager.KeyInteract, "F"), interact) };
                promptShown = -1;
            }
            if (which != promptShown)
            {
                promptShown = which;
                HbHud.SetPrompts(which == 6 ? interactHints : which == 2 ? PromptMine : which == 3 ? PromptBuild : which == 4 ? PromptBuildGo
                    : which == 5 ? PromptScan : PromptNone);
            }
            // 조작 요약은 H로 접고 편다. 한 번도 고르지 않았으면 튜토리얼을 마친 뒤부터 접어 둔다 (늘 떠 있는 것을 줄인다)
            int pref = PlayerPrefs.GetInt(LegendFoldPref, -1);
            bool folded = pref < 0 ? g.HbTutorialDone : pref == 1;
            if (folded != legendFoldedShown) { legendFoldedShown = folded; legendSet = false; }
            if (!legendSet) { legendSet = true; HbHud.SetLegend(folded ? LegendFolded : Legend); }
        }

        // 매 프레임: H로 조작 요약 접기·펴기 (탐사 화면에서만)
        void PollLegendKey(GameManager g)
        {
            if (!g.HbExploring || !Input.GetKeyDown(LegendKey)) return;
            PlayerPrefs.SetInt(LegendFoldPref, legendFoldedShown ? 0 : 1);
            slowTimer = 0f;   // 다음 프레임에 바로 다시 그린다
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
            heldBanners.Clear();
            bannerBusyUntil = -1f;
            ApplyRunLabels();
            HbHud.Rebuild();
            pending.Clear();
            lastFeedback = null;
            ResetStaging();
            if (instance == null) return;
            instance.ForgetPushed();
            // 새로 만든 HUD는 숨긴 채로 두었다가, 탐사 화면이 열리면 값이 채워진 상태로 나타나게 합니다.
            HbHud.SetVisible(false, 0f);
            instance.hudState = 0;
        }

        /// <summary>
        /// 글자 크기 설정이 바뀌어 HUD가 새로 만들어졌을 때(HbSettings.SetLargeText). 알림·대사·연출 기억은 그대로 두고,
        /// HUD에 넘겼던 값만 잊어 다음 갱신 때 새 HUD를 다시 채웁니다. "+N" 표시와 연료 축하는 뜨지 않습니다.
        /// </summary>
        public static void OnThemeChanged()
        {
            keyTextsDirty = true;
            ApplyRunLabels();
            if (instance == null) return;
            instance.ForgetPushed();
            HbHud.SetVisible(false, 0f);   // 설정 창 뒤에서 조용히 새로 만들고, 탐사 화면으로 돌아오면 값이 채워진 채 나타납니다
            instance.hudState = 0;
        }

        // ── 알림 (원본의 ShowFeedback) ──

        struct Pending { public string msg; public float at; public HbToastKind? kind; public string caption; }
        static readonly List<Pending> pending = new List<Pending>();
        static string lastFeedback;
        static float lastFeedbackAt;
        const float SameGap = 1.5f;      // 같은 문구가 이 시간 안에 다시 오면 무시 (화물 가득 안내는 누르고 있는 동안 매 프레임 옵니다)
        const float PendingLife = 12f;   // 탐사 화면이 아닐 때 온 알림을 기억해 두는 시간
        const int PendingMax = 3;

        /// <summary>
        /// 원본의 ShowFeedback(msg) 이 부릅니다. 오른쪽 위 알림 카드로 띄웁니다.
        /// kind: 알림 종류를 부르는 쪽이 정합니다(GameManager.ShowFeedbackAs). 비우면 예전처럼 문구의 머리말·낱말로 고릅니다.
        /// caption: 카드 제목. 비우면 종류의 기본 제목(알림·확인·보상).
        /// </summary>
        public static void Feedback(string msg, HbToastKind? kind = null, string caption = null)
        {
            if (string.IsNullOrEmpty(msg) || instance == null) return;
            float now = Time.unscaledTime;
            if (msg == lastFeedback && now - lastFeedbackAt < SameGap) return;
            lastFeedback = msg; lastFeedbackAt = now;

            var g = GameManager.Hb;
            if (g != null && g.HbInTitle) return;
            if (g != null && g.HbExploring) { ShowFeedbackToast(msg, kind, caption); return; }
            // 이동·컷신·창이 떠 있는 동안 온 알림: 탐사 화면으로 돌아오면 띄웁니다 (예: "출발 전 화물 자동 보관")
            for (int i = pending.Count - 1; i >= 0; i--) if (pending[i].msg == msg) pending.RemoveAt(i);
            if (pending.Count >= PendingMax) pending.RemoveAt(0);
            pending.Add(new Pending { msg = msg, at = now, kind = kind, caption = caption });
        }

        static void FlushFeedback()
        {
            if (pending.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = 0; i < pending.Count; i++)
                if (now - pending[i].at <= PendingLife) ShowFeedbackToast(pending[i].msg, pending[i].kind, pending[i].caption);
            pending.Clear();
        }

        static readonly string[] WarnWords =
        {
            "없습니다", "부족", "필요합니다", "먹통", "가득", "잃", "화물 -", "열립니다", "준비 중", "충전 중", "아직", "근처에서"
        };

        static string DefaultCaption(HbToastKind kind)
        {
            return kind == HbToastKind.Reward ? "보상" : kind == HbToastKind.Warn ? "확인" : "알림";
        }

        static void ShowFeedbackToast(string msg, HbToastKind? kind = null, string caption = null)
        {
            // 부르는 쪽이 종류를 정했으면 그대로 쓴다
            if (kind.HasValue)
            {
                HbToast.Show(string.IsNullOrEmpty(caption) ? DefaultCaption(kind.Value) : caption, msg, kind.Value);
                return;
            }
            // 아래는 종류를 넘기지 않은 예전 호출: 머리말과 낱말로 고른다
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
            if (msg.StartsWith("새 항로: ", StringComparison.Ordinal))
            {
                HbToast.Show("새 항로", msg.Substring(6), HbToastKind.Reward);
                return;
            }
            // 오프닝 끝에 받는 광물 지도(Story.cs OpeningSequence). 엔딩에서 하모니 호가 보낸
            // 것으로 밝혀지는 복선이라, '알림'이 아닌 '수신' 제목으로 따로 띄워 눈에 남게 한다
            if (msg.StartsWith("수신: ", StringComparison.Ordinal))
            {
                HbToast.Show("수신", msg.Substring(4), HbToastKind.Info);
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

        // ── 창(모달) 차례 ──
        // 화면을 덮는 창이 두 개 동시에 뜨지 않게 합니다. 오프라인 보상·갈림길·회차 기록처럼 '창을 여는 함수'를 넘기면,
        // 지금 떠 있는 창(GameManager.HbModalUp)이 모두 닫히고 장면 전환(이동·컷신)이 끝난 뒤 하나씩 엽니다.
        // 창 사이에는 ModalGap초를 둡니다. 연 함수가 실제로 창을 띄우지 않아도(조건이 사라짐) 다음 차례로 넘어갑니다.
        const float ModalGap = 0.35f;
        static readonly List<Action> modalQueue = new List<Action>();
        static float modalNextAt;

        /// <summary>지금 화면을 덮는 창이 떠 있는가 (게임 쪽 판정 그대로).</summary>
        public static bool ModalOpen
        {
            get { var g = GameManager.Hb; return g != null && (g.HbModalUp || g.HbBusyScene); }
        }

        /// <summary>
        /// 창을 여는 함수 open 을 차례에 맞춰 부릅니다. 떠 있는 창이 없으면 바로, 있으면 닫힌 뒤에 부릅니다.
        /// 예: HomeboundUiBridge.ShowWhenNoModal(() => OfferOfflineReward(sec));
        /// 타이틀로 돌아가면 기다리던 것은 버립니다.
        /// </summary>
        public static void ShowWhenNoModal(Action open)
        {
            if (open == null) return;
            modalQueue.Add(open);
            var g = GameManager.Hb;
            if (g != null && instance != null) FlushModals(g);
        }

        /// <summary>창 차례에 기다리는 것이 있는가.</summary>
        public static bool ModalPending { get { return modalQueue.Count > 0; } }

        static void FlushModals(GameManager g)
        {
            if (modalQueue.Count == 0 || g.HbInTitle) return;
            if (Time.unscaledTime < modalNextAt) return;
            if (g.HbModalUp || g.HbBusyScene) { modalNextAt = Time.unscaledTime + ModalGap; return; }   // 닫힌 뒤 ModalGap만큼 쉬고 연다
            var open = modalQueue[0];
            modalQueue.RemoveAt(0);
            modalNextAt = Time.unscaledTime + ModalGap;
            try { open(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        // ── 연료 눈금 (HbHud.SetFuel 이 25/50/75/100% 를 넘을 때 알려 줍니다) ──

        static void OnFuelMilestone(int percent)
        {
            // 25/50/75%: 막대 연출과 축하음은 HUD가 스스로 냅니다. 대사는 원본의 NOVA 퍼센트 대사가 맡으므로 더하지 않습니다.
            if (percent < 100) return;
            // 100%: 귀환 준비 완료 (원본의 EndingReady). 안내 문구는 원본 알림("귀환 준비 완료! ...")이 함께 뜹니다.
            // 강화 창에서 마지막 강화를 사서 100%가 되면 창이 닫힌 뒤에 띄웁니다 (아래 차례)
            BannerNowOrLater(new HeldBanner { title = HbHud.FuelReadyLabel, hold = 2.2f, accent = HbTheme.Gold, kind = BannerFuel });
        }

        // ── 큰 제목 배너의 차례 ──
        // 배너가 강화·이동 창 위나 원본의 큰 안내 카드(재해 접근 등)와 겹쳐 뜨지 않게 합니다.
        //  - 강화·이동 창이 떠 있거나 탐사 화면이 아니거나 다른 배너가 떠 있으면 기다렸다가 하나씩 띄웁니다
        //  - 배너가 떠 있는 동안 원본의 큰 안내 카드는 잠깐 내려 두었다가 이어서 띄웁니다 (GameManager.BigNoticeBlocked)
        struct HeldBanner { public string title, sub; public float hold; public Color accent; public int kind; }
        const int BannerPlain = 0, BannerStage = 1, BannerFuel = 2;
        const int BannerGoal = 3;   // 튜토리얼 끝의 '집으로 가는 길' (OnHomeGoal). 귀환 연료 칸을 함께 튀긴다
        static readonly List<HeldBanner> heldBanners = new List<HeldBanner>();
        static float bannerBusyUntil = -1f;
        static HeldBanner lastBanner;
        static float lastBannerAt = -10f;
        const float BannerGap = 0.4f;   // 배너 사이 쉬는 시간

        /// <summary>큰 제목 배너가 떠 있는가 (나타남 0.55초 + 유지 + 사라짐). 원본의 큰 안내 카드가 이때 비켜 줍니다.</summary>
        public static bool BannerBusy { get { return Time.unscaledTime < bannerBusyUntil; } }

        static void BannerNowOrLater(HeldBanner b)
        {
            var g = GameManager.Hb;
            if (heldBanners.Count > 0 || BannerBusy || (g != null && (g.HbPanelUp || !g.HbExploring))) { heldBanners.Add(b); return; }
            ShowBanner(b);
        }

        static void ShowBanner(HeldBanner b)
        {
            if (b.kind == BannerFuel) HbScreenFx.Flash(HbTheme.Gold, 0.5f, 0.35f);
            HbScreenFx.Banner(b.title, b.sub, b.hold, b.accent);
            if (b.kind == BannerStage) HbStage.CelebrateScreen(new Vector2(Screen.width * 0.5f, Screen.height * 0.68f), 30, 300f);
            // '집으로 가는 길' 배너가 다 펼쳐질 즈음(0.55초) 위 가운데 귀환 연료 칸을 크게 한 번 튀겨,
            // 목표가 바로 저 막대라는 것을 눈으로 짚어 준다. 그 사이 HUD를 새로 만들었으면(칸 이동 등) 찾지 못해 건너뛴다
            if (b.kind == BannerGoal) HbTween.Delay(0.55f, PunchFuelPanel);
            NoteBannerShown(b);
        }

        static void PunchFuelPanel()
        {
            if (!HbHud.IsBuilt) return;
            Transform fuel = HbHud.Canvas.transform.Find("hud/fuel");   // HbHud.BuildFuel 이 만든 귀환 연료 칸
            if (fuel != null) HbUI.Punch(fuel, 0.12f, 0.6f);
        }

        /// <summary>
        /// 튜토리얼을 마쳤거나 건너뛴 뒤 한 번(1회차만, GameManager Tutorial.cs).
        /// 엔딩의 "자, 진짜 집으로 가요. 같이요."와 크레딧 부제 '집으로 가는 길'을 시작에서 먼저 약속해 두는 배너.
        /// 제목은 크레딧 부제와 같은 말로, 부제(제목 위 작은 줄)는 그 길의 목표인 귀환 연료 100%를 적는다
        /// </summary>
        public static void OnHomeGoal()
        {
            if (instance == null) return;
            BannerNowOrLater(new HeldBanner
            {
                title = "집으로 가는 길", sub = "목표: " + HbHud.FuelLabel + " 100%",
                hold = 2.8f, accent = HbTheme.Accent, kind = BannerGoal,
            });
        }

        static void NoteBannerShown(HeldBanner b)
        {
            lastBanner = b;
            lastBannerAt = Time.unscaledTime;
            bannerBusyUntil = Time.unscaledTime + 0.55f + b.hold + 0.6f;
        }

        // 탐사 화면에서 매 프레임: 창이 닫혔고 다른 배너가 끝났으면 기다리던 배너를 하나 띄웁니다
        static void FlushBanners(GameManager g)
        {
            if (heldBanners.Count == 0 || g.HbPanelUp) return;
            if (Time.unscaledTime < bannerBusyUntil + BannerGap) return;
            var b = heldBanners[0];
            heldBanners.RemoveAt(0);
            ShowBanner(b);
        }

        /// <summary>
        /// 엔딩(귀환 비행)이 시작될 때. 떠 있던 알림 카드·배너와 기다리던 알림을 모두 치웁니다
        /// ("귀환 준비 완료! … 5를 누르세요" 알림이 이륙 컷신 위에 남지 않게).
        /// </summary>
        public static void OnEndingStart()
        {
            HbToast.ClearAll();
            HbScreenFx.BannerHide();
            heldBanners.Clear();
            bannerBusyUntil = -1f;
            pending.Clear();
            lastFeedback = null;
        }

        // ── 행성 이동: 원본의 3D 비행 장면 위에 아래쪽 띠(목적지 + 진행 막대)만 얹습니다 ──

        public static void OnTravelStart(string label, string tip)
        {
            // 떠 있던 알림 카드는 비행 장면 위에 남기지 않는다.
            // 출발하며 생긴 알림(예: "출발 전 화물 자동 보관")은 pending에 있다가 착륙한 뒤에 뜨므로 지우지 않는다
            HbToast.ClearAll();
            HbScreenFx.BannerHide();
            heldBanners.Clear();   // 떠나기 전에 못 띄운 배너는 도착한 행성에서 뒤늦게 띄우지 않는다
            bannerBusyUntil = -1f;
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
        /// <param name="firstVisit">이번에 게임을 켠 뒤로 처음 내린 행성인가. 다시 온 행성은 배너를 짧게 보여 주고 흔들지 않습니다.</param>
        public static void OnTravelArrived(string planetName, string desc, bool firstVisit = true)
        {
            // 같은 내용의 "착륙: 이름 - 설명" 알림은 배너가 대신합니다.
            for (int i = pending.Count - 1; i >= 0; i--)
                if (pending[i].msg.StartsWith("착륙: ", StringComparison.Ordinal)) pending.RemoveAt(i);
            float hold = firstVisit ? ArriveHoldFirst : ArriveHoldAgain;
            HbScreenFx.Banner(planetName, desc, hold);
            NoteBannerShown(new HeldBanner { title = planetName, sub = desc, hold = hold, accent = HbTheme.Accent });   // 기다리던 배너와 큰 안내 카드는 이 배너 뒤에
            if (firstVisit) HbScreenFx.Shake(ArriveShake, ArriveShakeTime);
        }

        // ══ 4-2. 연출 (2단계) ═════════════════════════════════
        // 게임 값은 바꾸지 않습니다. 이미 일어난 일을 보여 주기만 합니다.
        // 시간을 늦추는 HitStop 은 쓰지 않습니다. 흔들림은 HbScreenFx.Shake 하나로만 내고,
        // 설정의 "화면 흔들림: 끔"이면 HbScreenFx.ShakeScale 이 0이라 전부 꺼집니다.

        // ── 조정 값 (숫자만 바꿔 다듬습니다) ──
        public static float MineShake = 0.05f, MineShakeTime = 0.18f;         // 채굴 타격 흔들림 (0.5초마다 옵니다: 약하게)
        public static float MineBreakShake = 0.10f, MineBreakShakeTime = 0.22f; // 광물이 깨지는 마지막 타격
        public static float MineSquash = 1f;                                  // 타격 때 광물이 찌그러지는 정도 (0 = 끔)
        public static int MineSparks = 5, MineBreakSparks = 14;               // 화면에 튀는 불꽃 조각 수
        public static float MineBreakRing = 240f;                             // 깨질 때 퍼지는 고리 크기 (0 = 끔)
        public static float MinePitchJitter = 0.015f;                         // 타격음 음높이 흔들림
        public static bool HarvestToast = false;                              // true 면 "+N 광석 (화물)" 알림 카드도 함께 띄웁니다
        public static int HarvestFlyPieces = 3;                               // 화물칸으로 날아가는 아이콘 수
        public static float CargoBlockGap = 1.0f;                             // 화물 가득: 화물 패널이 튕기는 최소 간격(초)
        public static float ScanVignette = 0.3f, ScanVignetteHold = 0.45f;    // 스캔 발사: 가장자리 어두워짐 세기, 유지 시간
        public static float ScanRing = 150f;                                  // 발견한 광물 자리의 고리 크기 (0 = 끔)
        public static float SubmitGap = 0.15f;                                // 제출: 광물 종류마다 날아가기 시작하는 간격(초)
        public static float SubmitFlashPeak = 0.18f, SubmitFlashTime = 0.4f;  // 화물칸을 거의 채워 제출했을 때의 금빛 번쩍임
        public static float UpgradeShake = 0.08f, UpgradeShakeTime = 0.3f;    // 기지·탐사선 모델이 바뀌는 순간
        public static float UpgradeRing = 420f;
        public static int UpgradeConfetti = 28;
        public static float StageBannerHold = 2.4f;                           // 단계 달성 배너가 머무는 시간
        public static float ArriveHoldFirst = 2.2f, ArriveHoldAgain = 1.2f;   // 도착 배너: 처음 온 행성 / 다시 온 행성
        public static float ArriveShake = 0.10f, ArriveShakeTime = 0.4f;      // 처음 온 행성에 내릴 때의 착륙 흔들림
        public static float RewardFlashPeak = 0.15f, RewardFlashTime = 0.35f; // 보상을 골랐을 때
        public static float BuildFxDelay = 0.5f;                              // 기지 건설: 카메라가 기지를 돌아본 뒤 고리를 띄웁니다
        public static float FlightTimeout = 2.5f;                             // 날아가는 아이콘이 이 시간 안에 닿지 못해도 숫자는 맞춥니다

        // ── 날아가는 중인 양 (HUD 숫자를 아이콘이 닿을 때 올리기 위한 표시용 값) ──
        static double cargoFlying;
        static float cargoFlyUntil;
        static readonly double[] oreFlying = new double[4];
        static readonly float[] oreFlyUntil = new float[4];

        static double CargoFlying()
        {
            if (cargoFlying > 0 && Time.unscaledTime > cargoFlyUntil) cargoFlying = 0;
            return cargoFlying;
        }

        static double OreFlying(int i)
        {
            if (oreFlying[i] > 0 && Time.unscaledTime > oreFlyUntil[i]) oreFlying[i] = 0;
            return oreFlying[i];
        }

        static void ResetStaging()
        {
            cargoFlying = 0;
            for (int i = 0; i < oreFlying.Length; i++) oreFlying[i] = 0;
            for (int i = 0; i < minedSum.Length; i++) { minedSum[i] = 0; minedCount[i] = 0; minedDirect[i] = false; }
            minedAny = false;
            causeKind = 0;
            HbScreenFx.Vignette(0f, 0.01f);
        }

        // ── 채굴 ──

        /// <summary>
        /// 곡괭이가 광물에 맞은 순간(hit 가 total 보다 작을 때)과 광물이 깨진 순간(hit == total).
        /// ore 는 찌그러뜨릴 광물(없으면 null), pos 는 불꽃이 튈 자리.
        /// </summary>
        public static void OnMineHit(Transform ore, Vector3 pos, Color color, int hit, int total)
        {
            if (instance == null) return;
            bool last = hit >= total;
            if (last)
            {
                // 깨지는 소리는 원본이 냅니다(Sfx.Harvest). 불꽃과 고리는 OnOreMined 가 "+N"과 함께 띄웁니다.
                HbScreenFx.Shake(MineBreakShake, MineBreakShakeTime);
                return;
            }
            if (ore != null && MineSquash > 0f) HbStage.Squash(ore, MineSquash);
            HbScreenFx.Shake(MineShake, MineShakeTime);
            // 같은 타격음을 칠수록 반음씩 올립니다 (원본의 두 가지 타격음을 번갈아 씁니다)
            HbStage.Sfx((hit & 1) == 1 ? "pick_hit" : "pick_hit_b", HbStage.Pitch(hit - 1, MinePitchJitter));
            if (MineSparks > 0) HbStage.Burst(pos, color, MineSparks, 70f);
        }

        // 한 프레임에 여러 곳이 함께 캐질 수 있습니다(광역 채굴). 광물 종류별로 모아 프레임 끝에 한 번만 보여 줍니다.
        static readonly double[] minedSum = new double[4];
        static readonly int[] minedCount = new int[4];
        static readonly bool[] minedDirect = new bool[4];
        static readonly Vector3[] minedPos = new Vector3[4];
        static readonly Color[] minedColor = new Color[4];
        static bool minedAny;

        /// <summary>광물을 다 캐서 화물에 담은 뒤. direct = 플레이어가 직접 치던 광물(광역 채굴로 함께 캐진 것은 false).</summary>
        public static void OnOreMined(int ore, double amount, Vector3 pos, Color color, bool direct)
        {
            if (instance == null || ore < 0 || ore >= minedSum.Length || amount <= 0) return;
            if (minedCount[ore] == 0 || (direct && !minedDirect[ore])) { minedPos[ore] = pos; minedColor[ore] = color; }
            minedSum[ore] += amount;
            minedCount[ore]++;
            minedDirect[ore] |= direct;
            minedAny = true;
            if (direct || causeAt != Time.unscaledTime) NoteFuelCause(pos);   // 캔 광물이 단계 목표를 채워 연료가 오릅니다 (같은 프레임이면 직접 캔 광물 자리가 우선)
        }

        void LateUpdate()
        {
            if (!minedAny) return;
            minedAny = false;
            for (int i = 0; i < minedSum.Length; i++)
            {
                if (minedCount[i] == 0) continue;
                double sum = minedSum[i];
                Vector3 pos = minedPos[i];
                Color col = minedColor[i];
                bool direct = minedDirect[i];
                minedSum[i] = 0; minedCount[i] = 0; minedDirect[i] = false;

                HbWorldFx.FloatText(pos, "+" + Balance.Format(sum), HbTheme.Gold, direct ? 30 : 26);
                if (direct)
                {
                    if (MineBreakSparks > 0) HbStage.Burst(pos, col, MineBreakSparks, 130f);
                    if (MineBreakRing > 0f) HbStage.Ring(pos, col, MineBreakRing);
                }
                cargoFlying += sum;
                cargoFlyUntil = Time.unscaledTime + FlightTimeout;
                HbWorldFx.FlyToCargo(i, pos, HarvestFlyPieces, () => cargoFlying = Math.Max(0, cargoFlying - sum));
            }
        }

        static float cargoBlockAt = -99f;

        /// <summary>화물칸이 가득 차서 캐지 못할 때. 누르고 있는 동안 매 프레임 불러도 됩니다(간격을 둡니다).</summary>
        public static void OnMineBlockedByCargo()
        {
            if (instance == null || Time.unscaledTime - cargoBlockAt < CargoBlockGap) return;
            cargoBlockAt = Time.unscaledTime;
            HbHud.PulseCargo();   // 경고음은 원본이 가득 찬 순간 한 번 냅니다
        }

        // ── 스캔 ──

        public static void OnScanFired()
        {
            if (instance == null || ScanVignette <= 0f) return;
            HbScreenFx.Vignette(ScanVignette, 0.12f);
            HbTween.Delay(ScanVignetteHold, () => HbScreenFx.Vignette(0f, 0.6f));   // 무슨 일이 있어도 다시 밝아집니다
        }

        /// <summary>스캔 고리가 광물에 닿아 드러난 프레임(한 프레임에 한 번). found = 이번 스캔에서 지금까지 찾은 수.</summary>
        public static void OnScanFound(Vector3 pos, int found)
        {
            if (instance == null) return;
            HbStage.Sfx("scan_find", HbStage.Pitch(Mathf.Max(0, found - 1)));
            if (ScanRing > 0f) HbStage.Ring(pos, HbTheme.Accent, ScanRing);
        }

        /// <summary>스캔이 끝났을 때. 새로 찾은 수와, 범위 안에 이미 보이던 수를 나눠 알립니다.</summary>
        public static void OnScanSummary(int newFound, int alreadyVisible)
        {
            if (instance == null) return;
            // 찾았을 때는 알림 카드 대신 조준점 아래에 잠깐 떠오르는 글자: 스캔마다 카드가 쌓여 오른쪽 위가 늘 두세 장으로 붐볐다 (7차 아트·디자인 점검).
            //   드러난 광물의 빛·고리가 이미 보이므로 수만 짧게 알린다. 못 찾았을 때만 카드로 다음 할 일을 알린다
            if (newFound > 0)
                HbWorldFx.FloatTextScreen(new Vector2(Screen.width * 0.5f, Screen.height * 0.42f), "광물 " + newFound + "곳 발견", HbTheme.Accent, 30);
            else if (alreadyVisible > 0)
                HbToast.Show("스캔 완료", "새로 찾은 자원은 없습니다 · 보이는 " + alreadyVisible + "곳을 캐세요", HbToastKind.Info);
            else
                HbToast.Show("스캔 완료", "근처에 자원이 없습니다 · 자리를 옮겨 다시 스캔하세요", HbToastKind.Warn);
        }

        // ── 제출 · 드론 운반 ──

        /// <summary>
        /// 화물이 창고로 들어간 뒤. gains[i] = 광물 i 가 창고에 늘어난 양. from = 광물이 튀어나올 자리(기지).
        /// big = 화물칸을 거의 채워 제출했다(금빛 번쩍임을 더합니다).
        /// </summary>
        public static void OnCargoSubmittedAll(double[] gains, Vector3 from, bool big)
        {
            if (instance == null || gains == null) return;
            var amounts = new int[oreFlying.Length];
            bool any = false;
            for (int i = 0; i < amounts.Length && i < gains.Length; i++)
            {
                if (gains[i] <= 0) continue;
                amounts[i] = Mathf.Max(1, GameManager.HbInt(gains[i]));
                oreFlying[i] += gains[i];
                oreFlyUntil[i] = Time.unscaledTime + FlightTimeout + amounts.Length * SubmitGap;
                any = true;
            }
            if (!any) return;
            HbStage.Staggered(amounts, i =>
            {
                double gain = gains[i];
                int pieces = gain >= 100 ? 5 : gain >= 20 ? 4 : gain >= 5 ? 3 : 2;
                HbWorldFx.FlyOre(i, from, pieces, () => oreFlying[i] = Math.Max(0, oreFlying[i] - gain));
            }, SubmitGap);
            if (!big) return;
            HbScreenFx.Flash(HbTheme.Gold, SubmitFlashTime, SubmitFlashPeak);
            HbStage.Burst(from, HbTheme.Gold, 14, 150f);
        }

        // ── 강화 ──

        /// <summary>강화를 사서 광물을 썼을 때. 그 광물 칸 아래에 "-N"이 뜹니다. (번쩍임·흔들림 없음: 자주 사는 순간입니다)</summary>
        public static void OnSpent(int ore, double cost)
        {
            if (instance == null || cost <= 0 || !HbHud.IsBuilt) return;
            if (ore < 0 || ore > 3) return;
            // 그 광물 칸 바로 아래의 정해진 자리("+N"과 같은 자리)에 띄운다. 예전: 아이콘 아래에서 80px 떠올라 그 칸 숫자('2.71K') 위에 '-4.92K'가 겹쳤다
            HbHud.ShowOreSpent(ore, "-" + Balance.Format(cost));
            HbHud.PulseOre(ore);
            NoteFuelCauseOre(ore);   // 강화 목표를 채워 연료가 오르면, 쓴 광물 칸에서 연료 막대로 날아갑니다
        }

        /// <summary>기지·탐사선 모델이 다음 단계로 바뀐 프레임. 원본의 축포·섬광 위에 고리와 폭죽, 약한 흔들림을 얹습니다.</summary>
        public static void OnModelUpgraded(Vector3 pos)
        {
            if (instance == null) return;
            HbScreenFx.Shake(UpgradeShake, UpgradeShakeTime);
            if (UpgradeRing > 0f) HbStage.Ring(pos, HbTheme.Gold, UpgradeRing);
            if (UpgradeConfetti > 0) HbStage.Celebrate(pos, UpgradeConfetti, 280f);
        }

        /// <summary>기지를 세운 직후. 카메라가 기지를 돌아본 다음에 고리가 퍼집니다(짓는 소리는 원본이 냅니다).</summary>
        public static void OnBaseBuilt(Vector3 pos)
        {
            if (instance == null) return;
            NoteFuelCause(pos);   // 기지를 세우면 단계 목표가 채워져 연료가 오릅니다
            HbTween.Delay(BuildFxDelay, () =>
            {
                var g = GameManager.Hb;
                if (g == null || !g.HbExploring) return;   // 그 사이 창이 떴거나 이동을 시작했으면 생략
                HbStage.Ring(pos, HbTheme.Accent, 320f);
                HbStage.Burst(pos, HbTheme.Accent, 12, 160f);
            });
        }

        // ── 단계 달성 · 보상 ──

        /// <summary>단계 목표를 채워 다음 단계로 넘어간 순간(드뭅니다: 큰 제목과 폭죽). nextTitle 은 다음 단계 이름.</summary>
        public static void OnStageCleared(int stageNumber, string nextTitle)
        {
            if (instance == null) return;
            // 기지에 화물을 내는 순간 강화 창이 함께 열리므로, 보통은 창을 닫은 뒤에 뜹니다 (BannerNowOrLater)
            BannerNowOrLater(new HeldBanner
            {
                title = stageNumber + "단계 완료", sub = string.IsNullOrEmpty(nextTitle) ? null : "다음: " + nextTitle,
                hold = StageBannerHold, accent = HbTheme.Gold, kind = BannerStage,
            });
        }

        /// <summary>보상을 골랐을 때. 이름은 알림 카드("보상: ...")가 알리고, 여기서는 약한 금빛만 더합니다.</summary>
        public static void OnReward()
        {
            if (instance == null) return;
            HbScreenFx.Flash(HbTheme.Gold, RewardFlashTime, RewardFlashPeak);
        }

        // ══ 5. 타이틀 ═════════════════════════════════════════

        /// <summary>
        /// 타이틀 메뉴를 띄웁니다. 로고와 배경은 원본 타이틀 화면이 그리고, 키트는 메뉴만 맡습니다.
        /// 세이브 칸이 2개라 "이어하기"와 "처음부터"는 원본의 칸 선택 창을 엽니다. 덮어쓰기 확인도 그 창이 합니다.
        /// 창이 열리면 GameManager 가 이 메뉴를 내리고(HbTitleMenu.Hide), 닫히면 다시 부릅니다.
        /// </summary>
        public static void ShowTitle(bool hasSave, string saveNote, Action onContinue, Action onNewGame, Action onSettings, Action onAchievements, Action onQuit)
        {
            var items = new[]
            {
                new HbMenuItem("이어하기", hasSave, hasSave ? saveNote : "저장된 게임 없음"),
                new HbMenuItem("처음부터"),
                new HbMenuItem("설정"),
                new HbMenuItem("도전 과제", true, HbAchievements.UnlockedCount + " / " + HbAchievements.All.Count),
                new HbMenuItem("종료"),
            };
            HbTitleMenu.Show(items, i =>
            {
                Action a = i == 0 ? onContinue : i == 1 ? onNewGame : i == 2 ? onSettings : i == 3 ? onAchievements : onQuit;
                if (a != null) a();
            }, "HOMEBOUND  v" + Application.version, hasSave ? 0 : 1);
        }
    }
}
