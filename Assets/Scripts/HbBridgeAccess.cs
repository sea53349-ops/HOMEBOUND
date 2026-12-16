using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using HbUiKit;

// 새 UI 키트(Assets/HomeboundUI)와 게임을 잇는 자리.
//  - 다리 스크립트(HomeboundUiBridge.cs)는 별도 클래스라 GameManager의 private 값을 볼 수 없다.
//    여기의 Hb... 함수·프로퍼티가 그 값을 읽기 전용으로 내준다 (게임 규칙과 세이브는 건드리지 않는다).
//  - 화면은 키트 UI 하나뿐이다. 예전 UI 분기(UseNewUi 스위치)는 커밋 7360332에서, 만든 뒤 끄던 옛 HUD 조각
//    (왼쪽 위 정보 상자·목표 글자·위쪽 알림 글자·연료 줄)은 그 다음 커밋에서 지웠다. 지우기 전 원문은 커밋 93d089b·7360332에 있다.
public partial class GameManager
{
    internal static GameManager Hb;   // 다리가 읽는 게임 본체 (Awake에서 넣는다)

    // 원본 UI가 붙는 캔버스 (BuildUI에서 넣는다). 키트가 캔버스를 여러 개 만들기 때문에
    // FindAnyObjectByType<Canvas>()로 찾으면 키트 캔버스가 잡힐 수 있어, 늦게 만들어지는 UI도 이 참조를 쓴다.
    Canvas uiCanvas;

    // 타이틀의 옛 버튼 묶음·안내 문구·버전 글자 (TitleScreen.cs에서 넣는다). 새 UI에서는 끈다
    GameObject hbTitleMenuGo, hbTitleHelpGo, hbTitleVerGo;

    // ---------- 시작: 다리 만들기 ----------

    // BuildUI·BuildMenus가 끝난 뒤 한 번 (Awake)
    void HbAfterBuildUi()
    {
        // 키트 HUD가 대신하는 옛 조각(정보 상자·목표·알림·연료 줄)은 BuildUI가 아예 만들지 않는다.
        // 인벤토리(I 키 창)는 BuildUI가 닫힌 채로, 키트 화물 패널을 피한 자리에 만든다 (GameManager.UiBuild.cs)

        // 남기는 옛 UI 가운데 새 HUD와 겹치는 것은 위치만 옮긴다
        //  - 튜토리얼 카드: 위 중앙의 연료 막대(바닥 98) 아래로
        if (tutBg != null) tutBg.rectTransform.anchoredPosition = new Vector2(0f, -112f);
        if (tutText != null) tutText.rectTransform.anchoredPosition = new Vector2(0f, -112f);
        //  - 아래 한 줄 상태(광역 채굴·드론): 행성 이동 바와 상황별 키 안내 위로
        if (signalBg != null) signalBg.rectTransform.anchoredPosition = new Vector2(0f, 198f);
        if (signalText != null) signalText.rectTransform.anchoredPosition = new Vector2(0f, 198f);

        // 타이틀: 로고와 배경은 그대로 두고 버튼·안내 문구·버전 글자만 끈다 (키트 타이틀 메뉴가 대신한다)
        if (hbTitleMenuGo != null) hbTitleMenuGo.SetActive(false);
        if (hbTitleHelpGo != null) hbTitleHelpGo.SetActive(false);
        if (hbTitleVerGo != null) hbTitleVerGo.SetActive(false);

        HomeboundUiBridge.Create();
        HbMenusInit();   // 일시정지·설정·강화 창 (HbMenus.cs)
        HbChoice.ResolveArt = HbChoiceArt;   // 갈림길 카드 그림·색 (아래)
    }

    // 갈림길 카드의 그림과 색. 그림: StreamingAssets/Art/UI/Cards/card_<갈림길>_<카드 번호>.png (없으면 갈림길 색 그라데이션)
    //   갈림길 이름은 Balance 번호 순서: haul, dig, earn, hazard, scan. 카드 번호는 그 갈림길의 1·2·3번 카드 (무한 모드에서 두 장만 나와도 같은 번호)
    static readonly string[] ForkArtKey = { "haul", "dig", "earn", "hazard", "scan" };
    // 갈림길 구분은 테두리 색으로 (그림의 배경 조명만으로는 약한 카드가 있다): 나르는 청록, 캐는 주황, 버는 금, 재해 빨강, 스캔 하늘
    static readonly Color[] ForkAccent =
    {
        new Color32(56, 226, 210, 255),   // 나르는: 청록
        new Color32(255, 150, 60, 255),   // 캐는: 주황
        new Color32(255, 200, 64, 255),   // 버는: 금
        new Color32(255, 92, 76, 255),    // 재해: 빨강
        new Color32(110, 190, 255, 255),  // 스캔: 하늘
    };
    static readonly Color RelicAccent = new Color32(176, 120, 255, 255);   // 유물: 보라
    static readonly string[] RelicArtKey = { "foresight", "supply", "expansion", "aegis", "twinpath", "shortcut", "datacore", "overload" };   // 그림 파일이 없으면 HbChoice가 보라 그라데이션   // Balance.RelicNames 순서
    static readonly string[] ResearchArtKey = { "mining", "refining", "drilling", "cargo", "landing" };   // Balance.Perks 순서
    static readonly Color ResearchAccent = new Color32(110, 120, 255, 255);   // 연구: 남보라 (유물 보라와 구분)
    // 연구 그림 (연구 창 줄 왼쪽 칸, 회차 보상 카드). 연구가 늘어 키가 없으면 null = 연구 색 칸
    public static string HbResearchArt(int k) => k >= 0 && k < ResearchArtKey.Length ? "Art/UI/Cards/research_" + ResearchArtKey[k] + ".png" : null;
    string HbChoiceArt(string heading, ref HbChoiceCard card)
    {
        // 회차 보상: 유물 카드는 relic_<이름>.png + 보라 테두리, 연구 카드는 research_<이름>.png + 남보라 테두리
        string cardTitle = card.title;
        int pk = System.Array.FindIndex(Balance.Perks, d => d.name == cardTitle);
        if (pk >= 0 && card.tag == "연구")
        {
            card.accent = ResearchAccent;
            return pk < ResearchArtKey.Length ? "Art/UI/Cards/research_" + ResearchArtKey[pk] + ".png" : null;
        }
        int r = System.Array.IndexOf(Balance.RelicNames, card.title);
        if (r >= 0 && card.tag == "유물")
        {
            card.accent = RelicAccent;
            return r < RelicArtKey.Length ? "Art/UI/Cards/relic_" + RelicArtKey[r] + ".png" : null;
        }
        int k = System.Array.IndexOf(ForkTitles, heading);
        if (k < 0) return null;
        card.accent = ForkAccent[k];
        var all = ForkAllCards(k, System.Math.Max(2, state.Data.expedition));
        for (int i = 0; i < all.Length; i++)
            if (all[i].title == card.title) return "Art/UI/Cards/card_" + ForkArtKey[k] + "_" + (i + 1) + ".png";
        return null;
    }

    // 세이브를 불러온 직후, 새 게임 직후, 다음 회차 출발 직후: HUD를 조용히 새로 그린다
    void HbGameLoaded()
    {
        hbNovaLine = null;   // HUD를 새로 만들면 키트 말풍선도 사라진다: 말하던 대사는 다음 프레임에 다시 띄운다
        HbStagingReset();    // 연출용 기억(다녀온 행성, 돌아보기, 새 항로 알림)을 비운다 (HbStaging.cs)
        HomeboundUiBridge.OnGameLoaded();
    }

    // ---------- 타이틀 ----------

    // 타이틀에 있는 동안 매 프레임 (Update). 키트 타이틀 메뉴는 칸 선택 창·설정 창·로딩 화면이 떠 있지 않을 때만 띄운다.
    // 그 창들이 열리면 메뉴를 내려, 한 번 누른 키를 메뉴와 창이 함께 받는 일이 없게 한다.
    void HbTitleSync()
    {
        bool want = inTitle && worldReady && (loadingPanel == null || !loadingPanel.activeSelf)
                    && slotMode == SlotMode.None && !HbSettings.IsVisible && !HbAchievements.IsVisible;
        if (want == HbTitleMenu.IsVisible) return;
        if (!want) { HbTitleMenu.Hide(0.12f); return; }

        // 세이브 칸이 2개다: 한 칸이라도 있으면 '이어하기'를 켠다. 어느 칸을 쓸지와 덮어쓰기 확인은 칸 선택 창이 맡는다
        int filled = 0;
        string note = null;
        for (int s = 1; s <= GameState.SlotCount; s++)
        {
            if (!GameState.SlotHasData(s)) continue;
            filled++;
            if (note == null) note = "세이브 " + s + " · " + GameState.SlotSummary(s);
        }
        if (filled > 1) note = "세이브 " + filled + "칸 · 불러올 칸을 고릅니다";
        ClearUiSelection();   // 꺼 둔 옛 버튼이 선택된 채로 남지 않게
        HbTitleMenu.Footnote = HbEndlessRecordRich();   // 무한 모드 최고 기록 두 줄 (기록이 없으면 줄이 없다)
        HomeboundUiBridge.ShowTitle(filled > 0, note,
            () => OpenSlotPicker(SlotMode.Continue),
            () => OpenSlotPicker(SlotMode.NewGame),
            OpenSettingsPanel,
            () => HbAchievements.Show(),   // 도전 과제 목록 (Achievements.cs). 닫으면 위 조건으로 타이틀 메뉴가 다시 뜬다
            QuitGame);
    }

    // 무한 모드 최고 기록 (두 줄, RunEnd.Records.cs EndlessRecordSummary, 메타 담당이 채운다). 기록이 없거나 읽다 실패하면 null = 표시 안 함.
    // 타이틀(HbTitleMenu.Footnote)과 연구 창(Prestige.cs) 두 곳이 같은 글을 쓴다
    internal string HbEndlessRecordLine()
    {
        string s;
        try { s = EndlessRecordSummary(); }
        catch (System.Exception e) { GameLog.Write("무한 모드 기록 읽기 실패: " + e.Message); return null; }
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    // 기록 두 줄을 화면용으로: 1줄(기록) 금색, 2줄(목표 n/7 · 다음) 흐린 글자. 없으면 null
    internal string HbEndlessRecordRich()
    {
        string s = HbEndlessRecordLine();
        if (s == null) return null;
        string[] parts = s.Split('\n');
        string r = "<color=" + TcGold + ">" + parts[0].Trim() + "</color>";
        for (int i = 1; i < parts.Length; i++) if (parts[i].Trim().Length > 0) r += "\n<color=" + TcDim + ">" + parts[i].Trim() + "</color>";
        return r;
    }

    void HbTitleHide()
    {
        if (HbTitleMenu.IsVisible) HbTitleMenu.Hide(0f);
    }

    // ---------- NOVA 대사: 큐와 시간은 Story.cs가 그대로 맡고, 그리는 곳만 고른다 ----------

    string hbNovaLine;   // 지금 키트 말풍선에 띄운 대사 (없으면 null)

    // 이 대사를 키트 말풍선에 그릴 수 있는가.
    // 키트 HUD 캔버스는 원본 캔버스 아래에 그려진다. 그래서 원본의 검은 화면·컷신 띠·보상 창·다음 탐사 창이
    // 떠 있는 동안에는 말풍선이 가려진다. 그때는 예전 대화 상자(원본 캔버스 맨 위)에 그린다.
    //   연구 창이 맨 위에 떠 있으면(HbResearchOnTop) 원본 HUD가 꺼져 있어도 키트 말풍선에 그린다: 말풍선은 창 왼쪽 바깥에 뜬다
    //   (HbCenterWindowPx → HbHud.SetCenterWindow). 예전에는 연구 창에서 원본 상자(화면 아래 가운데)가 무한 기록·조작 안내를 덮었다
    bool HbNovaOnKit()
    {
        bool screenOk = HbResearchOnTop || (hud != null && hud.activeSelf && !expeditionOpen);
        return screenOk
            && !traveling && !endingFlight && !openingPlaying
            && (fadeImage == null || fadeImage.color.a < 0.35f);
    }

    // 키트 말풍선에 그릴 차례인데 가운데 창(강화·연구) 바깥 자리가 모자라 숨겨 둔 중인가 (16:10의 강화 창 등).
    // 이때 원본 대사 줄은 새 대사를 꺼내지 않고 말하던 대사의 시간도 멈춘다: 창이 닫히면 이어서 말한다 (Story.cs UpdateNova)
    bool HbNovaHeld() => HbNovaOnKit() && HbDialogue.HeldByWindow;

    // 원본이 지금 말하는 대사(novaCur)를 키트 말풍선에 맞춘다. 닫는 때는 원본 타이머가 정한다.
    void HbNovaSync(bool onKit)
    {
        if (!onKit || novaCur == null)
        {
            if (hbNovaLine != null) { hbNovaLine = null; HbDialogue.Clear(); }
            return;
        }
        if (ReferenceEquals(hbNovaLine, novaCur)) return;
        bool replace = hbNovaLine != null && HbDialogue.IsBusy;
        hbNovaLine = novaCur;
        // 남은 시간보다 조금 길게 잡아 둔다: 원본 타이머가 먼저 끝나 말풍선을 닫는다 (HideNova)
        float left = novaCur.Length / NovaCharsPerSec + novaHold - novaT;
        HbDialogue.Say(novaSpeaker ?? "NOVA", novaCur, null, Mathf.Max(1f, left + 1.5f));
        // 앞 대사가 아직 떠 있으면(NovaSayNow로 바꿔 말할 때) 기다리지 않고 바로 이 대사로 넘긴다
        if (replace) { HbDialogue.Skip(); HbDialogue.Skip(); }
    }

    // 원본 대화 상자 자리: 이동 중(키트의 아래 띠가 떠 있을 때)에는 화면 위쪽으로 올린다.
    // 띠 바로 위(바닥에서 300)에 두면 화면 가운데 아래를 나는 우주선을 가린다
    void HbNovaPlace()
    {
        if (novaBoxRt == null) return;
        float y = 138f;
        if (hbTravelBand)
        {
            float h = uiCanvas != null ? ((RectTransform)uiCanvas.transform).rect.height : 1080f;
            y = Mathf.Max(300f, h - NovaH2 - 64f);
        }
        if (!Mathf.Approximately(novaBoxRt.anchoredPosition.y, y)) novaBoxRt.anchoredPosition = new Vector2(0f, y);
    }

    // ---------- 행성 이동: 원본 비행 장면 위에 키트의 띠와 진행 막대만 얹는다 ----------

    bool hbTravelBand;   // 키트의 이동 띠가 떠 있다

    void HbTravelBegin(string label, string tip)
    {
        hbTravelBand = true;
        HomeboundUiBridge.OnTravelStart(label, tip);
    }

    void HbTravelProgress(float k)
    {
        if (hbTravelBand) HomeboundUiBridge.OnTravelProgress(k);
    }

    // 비행이 끝났거나 예외로 끊겼을 때 (여러 번 불러도 된다)
    void HbTravelEnd()
    {
        if (!hbTravelBand) return;
        hbTravelBand = false;
        HomeboundUiBridge.OnTravelEnded();
    }

    // 행성에 내려 화면이 열리는 순간: 큰 제목
    void HbTravelLanded(int p)
    {
        // 이번에 켠 뒤로 처음 온 행성이면 길게(약한 착륙 흔들림 포함), 다시 온 행성이면 짧게 (HbStaging.cs)
        HomeboundUiBridge.OnTravelArrived(Balance.Planets[p].name, Balance.Planets[p].desc, HbFirstVisit(p));
    }

    // ---------- 다리가 읽는 값 ----------

    internal static Font HbBodyFont => UiFont;
    internal static Font HbTitleFont => HeadFont;

    // 지금 탐사 화면(조작 가능한 상태)인가. 원본이 hud를 켜고 끄는 것을 그대로 따른다
    internal bool HbExploring => !inTitle && worldReady && hud != null && hud.activeSelf && !paused
                                 && !traveling && !endingFlight && !expeditionOpen && !openingPlaying && !forkOpen && !KitModalUp
                                 && !HbSettings.IsVisible && slotMode == SlotMode.None;

    internal bool HbInTitle => inTitle;

    // 화면을 덮는 창(모달)이 하나라도 떠 있는가. 다리의 ShowWhenNoModal이 이 값이 false가 될 때까지 다음 창을 미룬다.
    // 갈림길·오프라인 보상·회차 기록·도전 과제(KitModalUp), 원본 보상·다음 탐사 창, 일시정지·설정·칸 선택, 강화 창·이동 목록
    internal bool HbModalUp => forkOpen || expeditionOpen || KitModalUp || paused
                               || HbSettings.IsVisible || HbPause.IsVisible || slotMode != SlotMode.None
                               || upPanelOpen || travelPanelOpen || hbBuildShown;
    internal bool HbBusyScene => traveling || endingFlight || openingPlaying;

    // 알림·노바 대사 층(HbHud 덧층)을 올릴 그리기 순서. 0이면 HUD 순서 그대로.
    //   강화 창(950) 위, 갈림길·오프라인 보상 카드 위. 일시정지·설정은 그대로 둔다(메뉴 위에 대사가 뜨지 않게)
    //   연구 창(원본 캔버스, 순서 0)도 그 위로: 예전에는 HUD 순서(-10) 그대로라 연구 창을 연 동안 대사·알림이 창 밑에 깔려 보이지 않았다
    internal int HbOverlayLift => hbBuildShown ? 960
                                : (HbChoice.IsVisible || HbIdle.IsVisible) && !paused && !HbSettings.IsVisible ? HbTheme.MenuSortingOrder + 18
                                : HbResearchOnTop ? HbTheme.MenuSortingOrder + 18 : 0;

    // 연구 창이 맨 위에 떠 있는가 (회차 기록·보상 카드·갈림길이 그 위에 있지 않다)
    bool HbResearchOnTop => expeditionOpen && expeditionPanel != null && expeditionPanel.activeSelf && !paused && !HbSettings.IsVisible
                            && !KitModalUp && !forkOpen && !HbChoice.IsVisible && !HbIdle.IsVisible;

    // 가운데 창의 폭(화면 픽셀). 0이면 없음. 다리가 HbHud.SetCenterWindow로 넘겨, 노바 말풍선과 알림이 창 바깥에 뜨게 한다
    //   강화 창: 세로 1080 기준 캔버스(matchWidthOrHeight 1)에서 BuildW → 화면 픽셀은 × Screen.height / 1080
    //   연구 창: 원본 캔버스(키트와 같은 0.5 기준)에서 ExpW → × 캔버스 배율
    internal float HbCenterWindowPx => hbBuildShown ? BuildW * Screen.height / 1080f
                                     : HbResearchOnTop ? ExpW * (uiCanvas != null && uiCanvas.scaleFactor > 0.01f ? uiCanvas.scaleFactor : 1f)
                                     : 0f;

    // 기지·탐사선 앞에서 상호작용 키가 지금 하는 일 (Tutorial.cs UpdateInteractPrompt가 정한다). 없으면 null.
    // 새 UI에서는 커서 옆 옛 안내 대신 키트의 아래 가운데 행동 안내로 띄운다 (HomeboundUiBridge.PushPrompts)
    internal string HbInteractHint => hbInteractHint;
    string hbInteractHint;

    // ---------- 테마 색·숫자 표기 (화면마다 값을 직접 적지 않는다) ----------

    // 리치 텍스트용 "#rrggbb". HbTheme 색을 그대로 쓴다
    internal static string ThemeHex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
    internal static string TcText => ThemeHex(HbTheme.Text);
    internal static string TcDim => ThemeHex(HbTheme.TextDim);
    internal static string TcMuted => ThemeHex(HbTheme.TextMuted);
    internal static string TcGold => ThemeHex(HbTheme.Gold);
    internal static string TcGood => ThemeHex(HbTheme.Good);
    internal static string TcWarn => ThemeHex(HbTheme.Warn);
    internal static string TcBad => ThemeHex(HbTheme.Danger);
    internal static string TcAccent => ThemeHex(HbTheme.Accent);

    // 화면에 적는 광물·비용 숫자: Balance.Format(= 키트 HbUI.Num)과 같은 함수다. 예전 이름을 쓰는 곳을 위해 남겨 둔다
    internal static string HbNum(double v) => Balance.Format(v);

    // 알림 종류를 부르는 쪽이 정한다 (문구 낱말로 짐작하지 않는다). caption이 없으면 종류의 기본 제목(알림·확인·보상)
    void ShowFeedbackAs(string msg, HbToastKind kind, string caption = null)
    {
        feedbackTimer = 2.5f;   // 원본 ShowFeedback과 같다 (시추 알림이 이 값을 보고 차례를 기다린다)
        HomeboundUiBridge.Feedback(msg, kind, caption);
    }
    internal bool HbTutorialDone => state.Data.tutorialStep >= TutorialDone;   // 튜토리얼 카드를 모두 지났다 (Tutorial.cs)
    // 강화 창·이동 목록이 떠 있는가. 이때 생긴 큰 제목 배너(단계 완료·귀환 준비)는 창이 닫힌 뒤에 띄운다 (HomeboundUiBridge)
    internal bool HbPanelUp => upPanelOpen || travelPanelOpen;
    // 화면을 덮는 창이 떠 있는가 (일시정지·설정·칸 선택·보상 고르기·다음 탐사). 이때는 큰 제목 배너를 바로 내린다: 배너가 창 위에 그려지기 때문
    internal bool HbOverlayUp => inTitle || paused || expeditionOpen || HbSettings.IsVisible || forkOpen || KitModalUp
                                 || HbPause.IsVisible || slotMode != SlotMode.None;
    internal int HbRun => state.Data.expedition;
    internal int HbPlanetIndex => planetIndex;
    internal int HbPlanetOre => planetIndex >= 0 && planetIndex < Balance.Planets.Length ? Balance.Planets[planetIndex].ore : 0;

    // 귀환 연료(에너지) 0~1: 화면 값은 FuelPercent()와 같은 규칙 (귀환 준비 전에는 99%에서 멈춘다)
    internal float HbFuel01 => EndingReady() ? 1f : Mathf.Clamp((float)state.FuelProgress, 0f, 0.99f);
    internal bool HbEndingReady => EndingReady();
    // 기지 곁(강화·이동을 정하는 자리)인가: 행성 이동 바의 잠금 안내는 이때만 보인다 (HomeboundUiBridge.PushPlanets)
    internal bool HbNearBase => probe != null && state.IsBaseBuilt(planetIndex) && AtBase();

    internal double HbWarehouse(int ore) => ore >= 0 && ore < state.Data.warehouse.Length ? state.Data.warehouse[ore] : 0;
    internal double HbCargoTotal => state.CargoTotal;
    internal double HbCargoCap => state.CargoCap;

    internal int HbPlanetCount => Balance.Planets.Length;
    internal string HbPlanetName(int p) => Balance.Planets[p].name.Replace(" 행성", "");
    internal bool HbPlanetUnlocked(int p) => state.IsPlanetUnlocked(p);

    // 상황별 키 안내에 쓰는 조건 (원본의 판정을 그대로 쓴다)
    internal bool HbPanelOpen => upPanelOpen || travelPanelOpen;
    internal bool HbNearOre => probe != null && TargetDeposit() != null;
    internal bool HbCargoFull => state.CargoTotal >= state.CargoCap;
    internal bool HbNoBaseHere => mode == Mode.Planet && probe != null && planetIndex >= 0 && !state.IsBaseBuilt(planetIndex);
    internal bool HbHasBuildOre => HbNoBaseHere && state.Data.cargo[Balance.Planets[planetIndex].ore] >= Balance.BaseBuildCost;
    internal bool HbAtBuildSpot => probe != null && Dist(probe.position, BaseOrigin) <= BaseReach;
    internal bool HbScanReady => scanCooldownLeft <= 0f && !scanActive && !DischargeActive;
    internal bool HbAreaUnlocked => state.Level(Balance.Up.Signal) >= 1;

    // double → long/int: 범위를 넘으면 최댓값에서 멈춘다 (넘침 방지)
    internal static long HbLong(double v)
    {
        if (double.IsNaN(v) || v <= 0) return 0L;
        return v >= 9.2e18 ? long.MaxValue : (long)v;
    }

    internal static int HbInt(double v)
    {
        if (double.IsNaN(v) || v <= 0) return 0;
        return v >= int.MaxValue ? int.MaxValue : (int)v;
    }

    // 목표 한 줄. 값이 long 범위를 넘어도 비율과 달성 여부가 맞게, 큰 값은 비율(0~10억)로 줄여 넘긴다. 글자는 Balance.Format
    static HbGoal HbGoalOf(string label, double cur, double target, string text = null)
    {
        if (text == null) text = Balance.Format(cur) + " / " + Balance.Format(target);
        if (cur < 4e18 && target < 4e18) return new HbGoal(label, HbLong(cur), HbLong(target), text);
        const long Unit = 1000000000L;
        long c = cur >= target ? Unit : System.Math.Min(Unit - 1, HbLong(cur / target * Unit));
        return new HbGoal(label, c, Unit, text);
    }

    // 지금 단계의 목표 패널 (제목 + 줄). StageText()와 같은 조건을 쓴다:
    //  - 광물 목표는 누적 채굴량(state.Mined)으로 잰다 (창고가 아니다)
    //  - 4단계는 광물 목표가 없다 (기지 4곳 + 기지/탐사선 강화)
    //  - 모든 단계를 끝내면 CurrentStage가 Balance.Stages 범위를 벗어난다: 남은 귀환 조건(강화 목표)을 보여 준다
    //  - 2회차부터는 목표량에 회차 배율이 붙고(state.StageGoal), 제목 앞에 회차를 적는다
    internal void HbBuildObjective(out string title, List<HbGoal> rows)
    {
        rows.Clear();
        int cur = state.CurrentStage;
        int run = state.Data.expedition;
        string runTag = "";   // 회차는 화면에 적지 않는다
        bool baseHintMerged = false;

        if (cur >= Balance.Stages.Length)
        {
            title = runTag + "모든 행성 탐사기지 완성";
            // 귀환 조건(용암 결정 채굴)을 다 채웠다: 지구로 출발하라는 한 줄
            // 실제 흐름: 탐사선 앞에서 상호작용 키로 행성 목록을 열고 5 (GameManager EndingKeyNumber)
            rows.Add(HbGoalOf("지구 귀환 준비 완료", 1, 1, "탐사선 앞 " + KeyLabel(KeyInteract, "F") + " → 5"));
        }
        else
        {
            var st = Balance.Stages[cur];
            bool last = cur == Balance.Stages.Length - 1;
            int needPlanet = Mathf.Min(cur, Balance.Planets.Length - 1);
            if (!state.IsPlanetUnlocked(needPlanet))
            {
                // 이 단계의 행성이 아직 잠겨 있다: 이름은 가리고, 기지 강화부터 하라고 알린다
                int evo = state.Level(Balance.Up.BaseEvolve);
                title = runTag + (cur + 1) + "단계 · " + (last ? "용암 채굴" : "???");
                rows.Add(HbGoalOf("기지/탐사선 강화 (행성 해금)", evo, needPlanet, "Lv " + evo + " / " + needPlanet));
            }
            else
            {
                int sp = st.title.IndexOf(' ');
                title = runTag + (sp > 0 ? st.title.Substring(0, sp) + " ·" + st.title.Substring(sp) : st.title);
                if (st.ore >= 0 && !last)
                {
                    rows.Add(HbGoalOf(Balance.OreName[st.ore] + " 채굴", state.Mined(st.ore), state.StageGoal(cur)));
                    // 탐사선 레벨 = 기지/탐사선 강화 레벨 (강화 1번에 +1, 최대 12)
                    {
                        int evoLv = state.Level(Balance.Up.BaseEvolve);
                        rows.Add(HbGoalOf("기지·탐사선 레벨", evoLv, state.EvolveCap, "Lv " + evoLv + " / " + state.EvolveCap));
                    }
                    if (cur == 0)
                    {
                        // 1단계는 첫 기지 건설까지가 목표다
                        if (state.IsBaseBuilt(0)) rows.Add(HbGoalOf("탐사기지 건설", 1, 1, "완료"));
                        else if (planetIndex == 0) { rows.Add(HbBaseHintRow("탐사기지 건설")); baseHintMerged = true; }
                        else rows.Add(HbGoalOf("탐사기지 건설", 0, 1, Balance.Planets[0].name + "에서 " + KeyLabel(KeyBuild, "B")));
                    }
                }
                else
                {
                    if (st.ore >= 0) rows.Add(HbGoalOf(Balance.OreName[st.ore] + " 채굴", state.Mined(st.ore), state.StageGoal(cur)));   // 마지막 단계도 용암 결정을 직접 캔다
                    rows.Add(HbGoalOf("탐사기지", state.BasesBuilt, Balance.Planets.Length, state.BasesBuilt + " / " + Balance.Planets.Length));
                    int lv = state.Level(Balance.Up.BaseEvolve);
                    rows.Add(HbGoalOf("기지·탐사선 레벨", lv, state.EvolveCap, "Lv " + lv + " / " + state.EvolveCap));
                }
            }
        }

        // 화면 가운데의 "이 행성에는 탐사기지가 없습니다" 상자(BaseHint.cs)가 하던 안내: 목표 패널의 맨 아래 한 줄로 옮겼다
        if (HbNoBaseHere && !baseHintMerged) rows.Add(HbBaseHintRow("이 행성 기지 건설"));
    }

    // 기지가 없는 행성의 건설 안내 한 줄: 화물에 든 이 행성 광석 / 필요한 수. 다 모아도 세우기 전에는 '달성'으로 보이지 않게 한 칸을 남긴다
    HbGoal HbBaseHintRow(string label)
    {
        int ore = Balance.Planets[planetIndex].ore;
        double have = state.Data.cargo[ore];
        int cost = Balance.BaseBuildCost;
        bool ready = have >= cost;
        // 가장 긴 광물 이름(보라 성운 결정)에서 이름과 값이 겹치지 않게 값은 짧게 적는다. 글자 크기 '크게'에서는 이름도 줄인다
        string text = ready ? "착륙 지점 " + KeyLabel(KeyBuild, "B") : "화물 " + Balance.Format(have) + " / " + cost;
        if (HbTheme.FontScale > 1f) label = "기지 건설";
        return new HbGoal(label + " · " + Balance.OreName[ore], ready ? cost : HbLong(have), cost + 1, text);
    }
}
