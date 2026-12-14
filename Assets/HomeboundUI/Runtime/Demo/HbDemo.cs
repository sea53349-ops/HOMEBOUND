using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>
    /// 샘플 값으로 UI 전체를 돌려 보는 데모. 게임 코드와는 무관합니다.
    /// 빈 씬의 빈 오브젝트에 이 컴포넌트를 붙이고 실행하거나,
    /// 플레이 중에 메뉴 Tools ▸ Homebound UI ▸ 데모 실행 을 고르세요.
    ///
    ///   F1 타이틀   F2 탐사 HUD   F3 바쁜 상황(알림, 대사, 화물 가득)   F4 도착 배너
    ///   F5 행성 이동(누를 때마다 다음 행성)   F6 회차 요약 화면
    ///   M 채굴 한 번   V 기지에 제출   N 연료 +8%   T 알림   G 대사(누를 때마다 다른 표정)   H HUD 숨김/표시
    ///   F7 3D 행성 이동(누를 때마다 다음 행성, 네 번째는 지구)
    ///   F8 3D 작업장: M 광물 치기(네 번째에 깨짐)   E 스캔   U 기지 강화(모델 교체)   C 축하 폭죽   R NOVA 반응 한마디
    ///   F9 일시정지(안에서 설정으로 들어갈 수 있음)   F10 강화 창 켜기/끄기(↑↓ 고르기, Enter 강화)
    ///   F11 처음 안내(튜토리얼): W 이동, E 스캔, M 채굴, B 건설, V 제출, 강화 창에서 Enter 로 한 단계씩 넘어갑니다
    ///   K 채굴 타이밍 고리 켜기/끄기: 켠 채로 M 을 누르면 판정에 따라 캐는 양이 달라집니다
    ///   J 강화의 갈림길 고르기(누를 때마다 다음 갈림길)   P 회차 보상 고르기   O 도전 과제 목록
    ///   I 자리를 비운 동안의 보상 화면   L 열 +20%(용암 행성의 열 막대)
    ///
    /// 표정 그림(nova_face_*.png)과 요약 배경(ending_bg.png)은
    /// StreamingAssets/Art/UI 에 있으면 쓰이고, 없으면 기본 얼굴과 단색 배경으로 나옵니다.
    ///
    /// 원본에 붙일 때 "어떤 값을 어떤 함수에 넘기면 되는지"의 예시로도 읽을 수 있습니다.
    /// </summary>
    public class HbDemo : MonoBehaviour
    {
        /// <summary>데모 배경 그림(StreamingAssets 기준). 없으면 단색.</summary>
        public static string BackdropTitle = "Art/UI/title_keyart_v2.png";
        public static string BackdropGame = null;
        public static string BackdropTravel = "Art/UI/loading_bg.png";
        public static string LogoPath = "Art/UI/title_logo.png";
        /// <summary>false 면 배경 그림을 깔지 않습니다. 실제 게임 화면 위에 겹쳐 볼 때 끄세요.</summary>
        public static bool UseBackdrop = true;

        [Tooltip("끄면 배경 없이 지금 화면 위에 UI만 겹쳐 그립니다.")]
        public bool backdrop = true;

        static Canvas backCanvas;
        static Image backImage, logoImage;

        static int cargo = 12, cargoMax = 55;
        static float fuel = 0.27f;
        static readonly long[] ore = { 132, 64, 0, 0 };
        static int travelIndex = 2, lineIndex;

        static readonly string[] TravelNames = { "암석", "얼음", "크리스탈", "용암" };
        static readonly string[] TravelTips =
        {
            "암석 행성 · 처음 기지를 세운 곳입니다",
            "얼음 행성 · 금빛 광석은 얼음 기둥 아래에 모여 있습니다",
            "크리스탈 행성 · 보라 광석은 스캐너 2단계부터 보입니다",
            "용암 행성 · 붉은 광석은 채굴 팔 3단계부터 캘 수 있습니다"
        };
        static readonly string[] Lines =
        {
            "화물칸이 꽤 찼어요. 욕심내다 연료 떨어지면 저는 모릅니다?",
            "더 넣을 데가 없다니까요. 제 말이 맞았죠?",
            "연료가 간당간당해요. 슬슬 돌아갈 생각은 있으신 거죠?",
            "반 왔습니다! 지구가 조금 가까워졌어요."
        };
        static readonly string[] LineMoods = { HbMood.Normal, HbMood.Smug, HbMood.Worried, HbMood.Happy };
        static readonly string[] Travel3dNames = { "암석", "얼음", "크리스탈", "용암", "지구" };
        static int travel3dFrom;
#pragma warning disable 0414
        static int reactionIndex;
        static readonly string[] ReactionKeys = { HbNova.ScanEmpty, HbNova.CargoFullMine, HbNova.FuelHalf, HbNova.Idle, HbNova.Loaded };
#pragma warning restore 0414
#pragma warning disable 0414 // 새 Input System만 켠 프로젝트에서는 키 입력 부분이 빠져 이 값이 쓰이지 않습니다
        static bool hudVisible = true;
#pragma warning restore 0414

        void Start()
        {
            UseBackdrop = backdrop;
            ShowHud();
        }

        void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F1)) ShowTitle();
            if (Input.GetKeyDown(KeyCode.F2)) ShowHud();
            if (Input.GetKeyDown(KeyCode.F3)) ShowBusy();
            if (Input.GetKeyDown(KeyCode.F4)) ShowBanner();
            if (Input.GetKeyDown(KeyCode.F5)) ShowTravel();
            if (Input.GetKeyDown(KeyCode.F6)) ShowSummary();
            if (Input.GetKeyDown(KeyCode.F7)) ShowTravel3D();
            if (Input.GetKeyDown(KeyCode.F8)) ShowStage();
            if (Input.GetKeyDown(KeyCode.F9)) ShowPause();
            if (Input.GetKeyDown(KeyCode.F10)) ShowUpgrades();
            if (Input.GetKeyDown(KeyCode.F11)) ShowTutorial();
            if (HbPause.IsVisible || HbSettings.IsVisible || HbChoice.IsVisible || HbAchievements.IsVisible || HbIdle.IsVisible) return;
            if (Input.GetKeyDown(KeyCode.K)) ToggleTiming();
            if (Input.GetKeyDown(KeyCode.J)) ShowFork();
            if (Input.GetKeyDown(KeyCode.P)) ShowPerks();
            if (Input.GetKeyDown(KeyCode.O)) HbAchievements.Show();
            if (Input.GetKeyDown(KeyCode.I)) ShowIdle();
            if (Input.GetKeyDown(KeyCode.L)) AddHeat(0.2f);
            if (Input.GetKeyDown(KeyCode.W)) HbTutorial.Complete("move");
            if (Input.GetKeyDown(KeyCode.E)) HbTutorial.Complete("scan");
            if (Input.GetKeyDown(KeyCode.B)) HbTutorial.Complete("build");
            if (HbDemoStage.IsActive)
            {
                if (Input.GetKeyDown(KeyCode.M)) HbDemoStage.Mine();
                if (Input.GetKeyDown(KeyCode.E)) HbDemoStage.Scan();
                if (Input.GetKeyDown(KeyCode.U)) HbDemoStage.Upgrade();
                if (Input.GetKeyDown(KeyCode.C)) HbStage.CelebrateScreen(new Vector2(Screen.width * 0.5f, Screen.height * 0.6f));
                if (Input.GetKeyDown(KeyCode.R)) HbNova.React(ReactionKeys[reactionIndex++ % ReactionKeys.Length], true);
                return;
            }
            if (Input.GetKeyDown(KeyCode.M)) MineOnce(new Vector2(Screen.width * 0.62f, Screen.height * 0.45f));
            if (Input.GetKeyDown(KeyCode.V)) SubmitOnce(new Vector2(Screen.width * 0.46f, Screen.height * 0.52f));
            if (Input.GetKeyDown(KeyCode.N)) { fuel = Mathf.Min(1f, fuel + 0.08f); HbHud.SetFuel(fuel); }
            if (Input.GetKeyDown(KeyCode.T)) HbToast.Show("보상", "시추 가속 · 시추 설비 생산량 +30%", HbToastKind.Reward);
            if (Input.GetKeyDown(KeyCode.G)) SayNext();
            if (Input.GetKeyDown(KeyCode.H)) { hudVisible = !hudVisible; HbHud.SetVisible(hudVisible); }
#endif
        }

        // ── 장면 ─────────────────────────────────────────────

        public static void ShowTitle()
        {
            ResetAll();
            SetBackdrop(BackdropTitle, true);
            if (HbHud.IsBuilt) HbHud.SetVisible(false, 0f);
            HbTitleMenu.Show(new[]
            {
                new HbMenuItem("이어하기", true, "2단계 · 얼음 행성 · 귀환 연료 27%"),
                new HbMenuItem("처음부터"),
                new HbMenuItem("설정"),
                new HbMenuItem("종료")
            }, index =>
            {
                if (index == 2) { HbSettings.Show(HbTitleMenu.Unlock); return; }
                HbTitleMenu.Hide();
                HbScreenFx.FadeThrough(ShowHud);
            }, "HOMEBOUND v1.0.0");
            // 타이틀의 움직임: 배경이 아주 느리게 커지고, 별이 깜빡이고, 로고가 한 박자 늦게 떠오릅니다.
            if (UseBackdrop && backImage != null) HbTitleFx.Begin(backImage.transform, logoImage.enabled ? logoImage.transform : null);
            else HbTitleFx.Begin(null, null);
        }

        public static void ShowHud()
        {
            ResetAll();
            SetBackdrop(BackdropGame, false);
            cargo = 12; fuel = 0.27f;
            ore[0] = 132; ore[1] = 64; ore[2] = 0; ore[3] = 0;
            ApplyHud();
            HbHud.SetVisible(true, 0f);
            HbHud.SetPrompts(new HbKeyHint("좌클릭", "길게 눌러 채굴"), new HbKeyHint("E", "스캔"));
        }

        public static void ShowBusy()
        {
            ShowHud();
            cargo = cargoMax;
            ApplyHud();
            HbHud.SetPrompts(new HbKeyHint("F", "광물 제출"));
            HbToast.Show("새 항로", "얼음 행성으로 가는 길이 열렸습니다", HbToastKind.Info);
            HbToast.Show("보상", "시추 가속 · 시추 설비 생산량 +30%", HbToastKind.Reward);
            HbDialogue.Say("NOVA", "기지·탐사선 1단계 강화! 얼음 행성 항로가 열렸어요. 비 새는 곳도 하나 줄었고요.");
        }

        public static void ShowBanner()
        {
            ShowHud();
            HbHud.SetPrompts();
            HbScreenFx.Banner("얼음 행성", "2단계 탐사 시작");
        }

        /// <summary>행성 이동 화면. 부를 때마다 다음 행성으로 바뀝니다(처음은 용암).</summary>
        public static void ShowTravel()
        {
            ShowTravel((travelIndex + 1) % TravelNames.Length);
        }

        /// <summary>planet: 0 암석, 1 얼음, 2 크리스탈, 3 용암</summary>
        public static void ShowTravel(int planet)
        {
            travelIndex = Mathf.Clamp(planet, 0, TravelNames.Length - 1);
            ResetAll();
            SetBackdrop(BackdropTravel, false);
            if (HbHud.IsBuilt) HbHud.SetVisible(false, 0f);
            HbScreenFx.Letterbox(true, 0.4f, 70f);
            // 화면을 덮지 않습니다. 원본에서는 3D 이동 장면 위에 글자와 진행 막대만 얹힙니다.
            HbScreenFx.TravelBegin(TravelNames[travelIndex] + " 행성으로 비행 중", TravelTips[travelIndex]);
            HbScreenFx.TravelProgress(0.62f);
        }

        /// <summary>
        /// 3D 행성 이동. 부를 때마다 다음 행성으로 갑니다(암석 → 얼음 → 크리스탈 → 용암 → 지구 → 암석).
        /// 게임의 모델을 읽을 수 있으면 그 모델로, 아니면 표면 그림을 입힌 구와 도형 탐사선으로 나옵니다.
        /// </summary>
        public static void ShowTravel3D()
        {
            int from = travel3dFrom, to = (travel3dFrom + 1) % Travel3dNames.Length;
            travel3dFrom = to;
            ResetAll();
            HideBackdrop();
            if (HbHud.IsBuilt) HbHud.SetVisible(false, 0f);
            HbGltfLoader.Install();
            HbScreenFx.Letterbox(true, 0.4f, 70f);
            HbScreenFx.TravelBegin(to == 4 ? "지구로 귀환 중" : Travel3dNames[to] + " 행성으로 비행 중", to < TravelTips.Length ? TravelTips[to] : null);
            HbTravelScene.Play(from, to, 3 + from, to == 4 ? 10f : 7f, HbScreenFx.TravelProgress, () =>
            {
                HbScreenFx.TravelEnd();
                HbScreenFx.Flash(Color.white, 0.5f, 0.6f);
                HbScreenFx.Shake(0.18f, 0.45f);
                HbTravelScene.End();
                ShowHud();
                HbScreenFx.Banner(to == 4 ? "지구" : Travel3dNames[to] + " 행성", to == 4 ? "귀환 완료" : (to + 1) + "단계 탐사 시작");
            }, true);
        }

        /// <summary>3D 작업장. 광물, 기지, 숨은 광물을 세워 두고 채굴, 스캔, 강화 연출을 확인합니다.</summary>
        public static void ShowStage()
        {
            ShowHud();
            HideBackdrop();
            HbGltfLoader.Install();
            HbDemoStage.Show();
            HbHud.SetPrompts(new HbKeyHint("M", "채굴"), new HbKeyHint("E", "스캔"), new HbKeyHint("U", "강화"));
        }

        static void HideBackdrop()
        {
            // 화면을 덮는 데모 배경이 3D 장면을 가리지 않게 끕니다.
            if (backCanvas != null) backCanvas.gameObject.SetActive(false);
        }

        /// <summary>회차 요약 화면. Enter 를 누르면 타이틀로 넘어갑니다.</summary>
        /// <summary>일시정지 화면. "설정"을 고르면 설정 화면으로 들어갔다 돌아옵니다.</summary>
        public static void ShowPause()
        {
            HbPause.Show(choice => { if (choice != HbPauseChoice.Resume) ShowTitle(); });
        }

        // 강화 창 견본 값: 이름, 묶음, 최대 레벨, 첫 값, 값을 치르는 광물
        static readonly string[] UpNames = { "엔진", "스캐너", "심층 스캐너", "광맥 채굴", "채굴 팔", "화물칸", "정제 장치", "시추 설비", "다음 기지/탐사선 강화", "융합 코어", "채집 증폭", "드론" };
        static readonly string[] UpDesc =
        {
            "탐사선 이동 속도가 빨라집니다", "스캔 범위가 넓어집니다", null, null, "한 번에 캐는 양이 늘어납니다", "한 번에 나를 수 있는 양이 늘어납니다",
            "제출한 광물을 연료로 바꾸는 효율이 오릅니다", "기지가 스스로 광물을 캡니다", "기지와 탐사선의 단계를 올리고 다음 행성을 엽니다",
            "연료가 조금씩 저절로 찹니다", "채굴할 때 덤으로 얻는 양이 늘어납니다", "드론이 흩어진 광물을 모아 옵니다"
        };
        static readonly int[] UpMax = { 8, 20, 0, 0, 8, 12, 8, 20, 3, 8, 8, 2 };
        static readonly int[] UpCost = { 8, 13, 0, 0, 16, 20, 105, 140, 65, 88, 26, 187 };
        static readonly int[] UpOre = { 0, 0, 0, 0, 0, 0, 1, 1, 0, 3, 0, 2 };
        /// <summary>강화 창 견본의 현재 레벨.</summary>
        public static readonly int[] UpgradeLevels = { 1, 1, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0 };

        static long UpgradeCost(int i) { return Mathf.RoundToInt(UpCost[i] * (1f + 0.5f * UpgradeLevels[i])); }

        static HbUpgradeItem[] DemoUpgrades()
        {
            var list = new HbUpgradeItem[UpNames.Length];
            for (int i = 0; i < list.Length; i++)
            {
                string grp = i < 6 ? "탐사선" : "탐사기지";
                if (i == 2) list[i] = HbUpgradeItem.Locked(UpNames[i], grp, "스캐너 Lv 4 에서 열림");
                else if (i == 3) list[i] = HbUpgradeItem.Locked(UpNames[i], grp, "3회차부터 열림");
                else list[i] = new HbUpgradeItem(UpNames[i], grp, UpgradeLevels[i], UpMax[i], UpgradeCost(i), UpOre[i], ore[UpOre[i]] >= UpgradeCost(i), UpDesc[i]);
            }
            return list;
        }

        /// <summary>강화 창을 켜거나 끕니다. Enter 로 사면 광물이 줄고 레벨이 오릅니다.</summary>
        public static void ShowUpgrades()
        {
            if (HbUpgradePanel.IsVisible) { HbUpgradePanel.Hide(); return; }
            for (int i = 0; i < 4; i++) HbUpgradePanel.SetOreIcon(i, HbSprites.LoadStreaming("Art/UI/ore_icon_" + i + ".png"));
            HbUpgradePanel.Show(DemoUpgrades(), index =>
            {
                ore[UpOre[index]] -= UpgradeCost(index);
                UpgradeLevels[index]++;
                HbHud.SetOre(UpOre[index], ore[UpOre[index]]);
                HbUpgradePanel.SetItems(DemoUpgrades());
                HbTutorial.Complete("upgrade");
            });
        }

        /// <summary>처음 안내(튜토리얼)를 처음부터 다시 보여 줍니다.</summary>
        public static void ShowTutorial()
        {
            ShowHud();
            HbTutorial.Start(HbTutorial.DefaultSteps(), null, true);
        }

        static int forkIndex;
        static float demoHeat;

        /// <summary>강화의 갈림길 고르기. 부를 때마다 다음 갈림길을 보여 주고, 셋을 다 골랐으면 지우고 처음부터.</summary>
        public static void ShowFork()
        {
            string[] ids = { HbForks.Haul, HbForks.Dig, HbForks.Earn };
            if (HbForks.Picked(ids[0]) != 0 && HbForks.Picked(ids[1]) != 0 && HbForks.Picked(ids[2]) != 0) HbForks.ResetRun();
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[(forkIndex + i) % ids.Length];
                if (HbForks.Picked(id) != 0) continue;
                forkIndex = (forkIndex + i + 1) % ids.Length;
                HbForks.Offer(id);
                return;
            }
        }

        /// <summary>회차 보상 세 장 중 하나 고르기. 고른 것은 쌓입니다.</summary>
        public static void ShowPerks()
        {
            if (!HbPerks.Offer(3, id => HbToast.Show("귀환 보상", id + " · 지금 " + HbPerks.Level(id) + "단계", HbToastKind.Reward)))
                HbPerks.ResetAll();
        }

        /// <summary>자리를 비운 동안의 보상 화면을 견본 값으로 띄웁니다.</summary>
        public static void ShowIdle()
        {
            double sec = 2 * 3600 + 14 * 60;
            long[] gain = { HbIdle.Earned(13.7, sec), HbIdle.Earned(4.2, sec), 0, 0 };
            var icons = new Sprite[4];
            for (int i = 0; i < 4; i++) icons[i] = HbSprites.LoadStreaming("Art/UI/ore_icon_" + i + ".png");
            HbIdle.ShowReport(sec, new[] { "청색 결정", "금빛 광석", "보라 광석", "붉은 광석" }, gain, () =>
            {
                ore[0] += gain[0]; ore[1] += gain[1];
                ApplyHud();
            }, icons);
        }

        /// <summary>용암 행성의 열 막대를 견본으로 올립니다. 가득 찬 뒤 한 번 더 부르면 0으로 돌아갑니다.</summary>
        public static void AddHeat(float amount)
        {
            demoHeat = demoHeat >= 1f ? 0f : Mathf.Min(1f, demoHeat + amount);
            if (demoHeat <= 0f) HbFieldStatus.HideHeat();
            else HbFieldStatus.SetHeat(demoHeat);
        }

        /// <summary>채굴 타이밍 고리를 켜거나 끕니다. 켠 채로 MineOnce 를 부르면 판정이 캐는 양에 곱해집니다.</summary>
        public static void ToggleTiming()
        {
            if (HbMineTiming.IsActive) HbMineTiming.End();
            else HbMineTiming.Begin(new Vector2(Screen.width * 0.62f, Screen.height * 0.45f));
        }

        public static void ShowSummary()
        {
            ResetAll();
            SetBackdrop(null, false);
            if (HbHud.IsBuilt) HbHud.SetVisible(false, 0f);
            HbSummary.Show("1번째 탐사 완료", "지구 귀환", new[]
            {
                new HbStat("걸린 시간", "42:18"),
                new HbStat("캔 광물", 18240),
                new HbStat("들른 행성", 4, "곳"),
                new HbStat("탐사선 · 기지 강화", 37, "회"),
                new HbStat("NOVA의 잔소리", 126, "번")
            }, () => HbScreenFx.FadeThrough(() => { HbSummary.Hide(0f); ShowTitle(); }),
                HbSprites.LoadStreaming("Art/UI/ending_bg.png"));
        }

        /// <summary>대사 한 줄. 부를 때마다 다른 표정으로 말합니다(표정 그림이 없으면 기본 얼굴).</summary>
        public static void SayNext()
        {
            int i = lineIndex % Lines.Length;
            lineIndex++;
            HbDialogue.SayMood("NOVA", Lines[i], LineMoods[i]);
        }

        /// <summary>채굴 한 번을 흉내 냅니다. 화면의 한 점에서 광물이 튀어나와 화물칸으로 날아갑니다.</summary>
        public static void MineOnce(Vector2 screenPos)
        {
            // 타이밍 고리가 켜져 있으면 판정(보통 1배, 좋음 1.5배, 완벽 2배)을 캐는 양에 곱합니다.
            int gained = Mathf.RoundToInt(3 * HbMineTiming.Multiplier(HbMineTiming.Strike()));
            HbAchievements.Report(HbAchievements.Rhythm, HbMineTiming.Combo);
            HbTutorial.Complete("mine");
            if (cargo >= cargoMax)
            {
                HbToast.Show("화물", "화물칸이 가득 찼습니다. 기지에 제출하세요", HbToastKind.Warn);
                return;
            }
            HbScreenFx.Shake(0.05f, 0.18f);
            HbWorldFx.FloatTextScreen(screenPos + new Vector2(0f, 40f), "+" + gained, HbTheme.Gold);
            HbWorldFx.FlyToCargoScreen(1, screenPos, gained, () =>
            {
                cargo = Mathf.Min(cargoMax, cargo + gained);
                ApplyHud();
            });
        }

        /// <summary>기지에 화물을 제출하는 순간을 흉내 냅니다. 화물이 비고, 광물이 보유량 숫자로 날아갑니다.</summary>
        public static void SubmitOnce(Vector2 screenPos)
        {
            int amount = cargo;
            if (amount <= 0) return;
            HbTutorial.Complete("submit");
            cargo = 0;
            ApplyHud();
            HbWorldFx.FlyOreScreen(1, screenPos, Mathf.Clamp(amount / 3, 3, 8), () =>
            {
                ore[1] += amount;
                ApplyHud();
            });
        }

        static void ApplyHud()
        {
            HbHud.SetObjective("2단계 · 얼음 탐사",
                new HbGoal("금빛 광석", ore[1], 1200),
                new HbGoal("탐사선 레벨", 8, 3, "Lv 8 / 3"));
            HbHud.SetFuel(fuel);
            for (int i = 0; i < ore.Length; i++) HbHud.SetOre(i, ore[i]);
            HbHud.SetCargo(cargo, cargoMax);
            HbFieldStatus.SetSpeed(HbRules.CargoSpeed((float)cargo / cargoMax)); // 화물이 찰수록 느려지는 정도를 화물 패널 위에 보여 줍니다
            HbHud.SetPlanets(new[]
            {
                new HbPlanet("암석", true),
                new HbPlanet("얼음", true),
                new HbPlanet("크리스탈", false, "기지 3단계에서 열림"),
                new HbPlanet("용암", false),
                new HbPlanet("지구", false)
            }, 1);
            HbHud.SetLegend(new HbKeyHint("E", "스캔"), new HbKeyHint("F", "제출"), new HbKeyHint("B", "기지 건설"), new HbKeyHint("Esc", "메뉴"));
        }

        static void ResetAll()
        {
            HbTitleMenu.Hide(0f);
            HbTutorial.Stop();
            HbMineTiming.End();
            HbChoice.Hide();
            if (HbAchievements.IsVisible) HbAchievements.Hide();
            HbFieldStatus.Hide();
            demoHeat = 0f;
            HbPause.Hide();
            if (HbSettings.IsVisible) HbSettings.Hide();
            HbUpgradePanel.Hide();
            HbTitleFx.End();
            HbTravelScene.End();
            HbDemoStage.Hide();
            HbSummary.Hide(0f);
            HbToast.ClearAll();
            HbDialogue.Clear();
            HbScreenFx.TravelEnd();
            HbScreenFx.BannerHide();
            HbScreenFx.Letterbox(false, 0.01f);
        }

        static void SetBackdrop(string path, bool withLogo)
        {
            if (!UseBackdrop)
            {
                if (backCanvas != null) backCanvas.gameObject.SetActive(false);
                return;
            }
            if (backCanvas != null && !backCanvas.gameObject.activeSelf) backCanvas.gameObject.SetActive(true);
            if (backCanvas == null)
            {
                backCanvas = HbUI.CreateCanvas("HbDemoBackdrop", -100);
                backImage = HbUI.Img("image", backCanvas.transform, null, Color.white);
                HbUI.Fill(backImage.rectTransform);
                logoImage = HbUI.Img("logo", backCanvas.transform, null, Color.white);
                logoImage.preserveAspect = true;
                HbUI.Place(logoImage.rectTransform, HbUI.TL, HbUI.TL, new Vector2(92f, -70f), new Vector2(720f, 240f));
            }
            Sprite sp = string.IsNullOrEmpty(path) ? null : HbSprites.LoadStreaming(path);
            backImage.sprite = sp;
            backImage.color = sp != null ? Color.white : new Color32(18, 26, 40, 255);
            Sprite logo = withLogo ? HbSprites.LoadStreaming(LogoPath) : null;
            logoImage.sprite = logo;
            logoImage.enabled = logo != null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            backCanvas = null; backImage = null; logoImage = null;
            hudVisible = true;
            UseBackdrop = true;
            travelIndex = 2; lineIndex = 0; travel3dFrom = 0; reactionIndex = 0;
        }
    }
}
