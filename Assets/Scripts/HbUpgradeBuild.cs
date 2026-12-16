using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using HbUiKit;

// 강화 창 (새 UI): 기지 근처에서 F를 누르면 전체 화면으로 띄우는 "빌드" 화면.
//  - 위에서부터: 제목 패널(제목 + 조작 키) → 상태 띠(자동 생산, 갈림길. 제목 패널 밖, 가운데 기준) → 두 패널 → 아래 설명 패널.
//    예전에는 상태 두 줄을 제목 패널 오른쪽에 왼쪽 기준으로 겹쳐 놓아, 화면 폭이 달라지면 제목과 겹쳤다 (2026-12-15).
//  - 탐사선 강화는 왼쪽, 탐사기지 강화는 오른쪽 패널에 놓인다. 두 패널은 각자 틀(HbHolo.Panel) 안에 줄을 쌓는다.
//    한 장짜리 틀 그림(ui_upgrade_screen_plate.png)은 그림 속 칸과 실제 줄이 어긋나 쓰지 않는다.
//  - 줄 카드: 왼쪽 썸네일 칸(아이콘) · 이름 · 레벨/목표 · 오른쪽 위 상태 표 · 오른쪽 아래 비용.
//    상태: 기본 / 선택(시안 빛 + 주사선) / 잠김(호박색 빗금) / 최대(금색 테두리). 살 수 없으면 상태 표에 모자란 양("37 부족")
//  - 아래 설명 패널: 고른 칸의 설명 · 다음 레벨 효과 · 보유/필요 광물, 오른쪽에 구매 버튼.
//  - 칸을 한 번 누르면 고르고 설명을 보여 주고, 같은 칸을 다시 누르거나 구매 버튼을 누르면 강화한다. 키보드 ↑↓ · 휠 · Enter 도 된다.
//  - 기지 패널 아래에는 광물 변환 칸 3개(청색→금빛, 금빛→보라, 보라→용암)가 붙는다 (GameState.Convert).
//    칸 번호 k: 0 ~ hbUpMap.Length-1 은 강화, 그 뒤 HbConvTiles개는 변환 (from = k - hbUpMap.Length)
//  - 캔버스는 세로 1080 기준(matchWidthOrHeight 1)으로 맞춘다: 16:10·21:9에서도 세로 자리가 같아 패널과 설명 패널이 겹치지 않는다.
// 키트 파일은 고치지 않는다. 데이터(레벨·비용·잠금)는 HbMenus.cs와 같은 GameState 함수에서 읽는다.
// 색은 HbTheme(TcText 등, HbBridgeAccess.cs), 글자 크기는 BF(설정의 글자 크기를 따른다). 본문은 24px 아래로 내리지 않는다.
public partial class GameManager
{
    GameObject hbBuildRoot;
    bool hbBuildShown;
    int hbBuildSel;
    Button[] hbBuildBtn;
    Image[] hbBuildBg, hbBuildIcon, hbBuildOre, hbBuildThumb, hbBuildHatch, hbBuildScan;
    Text[] hbBuildName, hbBuildLv, hbBuildCost, hbBuildTag;
    Text hbBuildInfo;
    Text hbBuildStatus;   // 제목 패널 아래 띠: 1분 생산량과 갈림길 (두 줄, 가운데 정렬)
    Image hbBuildBuyBg, hbBuildBuyOre;
    Text hbBuildBuyLabel;
    Text[] hbBuildHold;   // 제목 줄의 보유 광물 숫자
    Text hbBuildKeysText, hbBuildResLabel;   // 제목 줄 조작 안내, 연구 버튼 글 (키 이름이 바뀌면 다시 쓴다)
    bool hbResearchFromBuild;
    int hbResearchOpenFrame = -1;   // 강화 창에서 연구 창을 열었다: 연구 창을 닫으면 강화 창으로 돌아온다

    // 배치 (세로 1080 기준. 가로는 화면비에 따라 1440~2520)
    const float BuildColW = 640f;      // 패널 하나의 폭
    const float BuildColGap = 40f;     // 두 패널 사이
    const float BuildW = BuildColW * 2f + BuildColGap;   // 제목·상태·설명 패널 폭 (두 패널과 같은 폭)
    const float BuildPad = 16f;        // 패널 안쪽 여백
    const float BuildHeadH = 44f;      // 패널 머리글 높이
    const float BuildMargin = 24f;     // 화면 위·아래 여백
    const float BuildBlockGap = 8f;    // 제목 → 상태 띠 → 패널 → 설명 사이
    const float BuildBuyW = 280f, BuildBuyH = 64f;   // 구매 버튼
    const float BuildHoldW = 132f;     // 제목 줄의 보유 광물 한 칸 폭
    // 줄 카드 높이·줄 사이: 설정의 '글자 크기: 크게'(1.2배)에서는 카드를 키우고 간격을 줄여 같은 화면에 들어가게 한다
    static bool BuildLarge => HbTheme.FontScale > 1.01f;
    static float BuildRowHBase => BuildLarge ? 86f : 84f;
    static float BuildRowGap => BuildLarge ? 6f : 8f;
    static float BuildTitleH => BuildLarge ? 72f : 64f;
    static float BuildStatusH => BuildLarge ? 72f : 60f;   // 두 줄
    static float BuildInfoH => BuildLarge ? 136f : 128f;   // 세 줄 + 여백
    float hbBuildRowH = 84f;           // 실제 줄 높이 (줄 수가 많아 화면을 넘으면 줄인다, HbBuildEnsure)
    static int BF(int size) => HbTheme.Px(size);   // 글자 크기 설정을 따르는 글자 크기

    // 24px 이상 글자는 제목 글꼴(Do Hyeon, MakeText)로 그리는데, 이 글꼴은 원래 굵다. 여기에 <b>를 붙이면 유니티가 획을 억지로 부풀려
    // (가짜 굵게) 작은 한글이 뭉개진다. 제목 글꼴로 그리는 글자에는 <b>를 붙이지 않는다
    static string BoldFor(Text t, string s) => t != null && headFont != null && t.font == headFont ? s : "<b>" + s + "</b>";

    // 글꼴을 정해서 만든다: head = 제목 글꼴(Do Hyeon), 아니면 본문 글꼴(IBM Plex). MakeText는 크기로만 고르므로 24px 본문이 제목 글꼴이 된다.
    // 줄 높이보다 칸이 낮아도 글자가 통째로 사라지지 않게 세로 넘침을 허용한다
    static Text BText(Transform parent, int size, TextAnchor anchor, bool head)
    {
        var t = MakeText(parent, size, anchor);
        t.font = head ? HeadFont : UiFont;
        t.supportRichText = true;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    // 광물 변환 칸 수 (아래 광물 → 위 광물: 광물 종류 - 1). 변환을 끄면(ConvertRatio 0) 칸이 없다
    static int HbConvTiles => Balance.ConvertRatio > 0 ? Balance.OreName.Length - 1 : 0;
    // 칸 전체 수 (강화 + 변환)
    int HbBuildTileCount => hbUpMap != null ? hbUpMap.Length + HbConvTiles : 0;

    void HbBuildEnsure()
    {
        if (hbBuildRoot != null) return;
        if (hbUpMap == null || hbUpMap.Length != HbUpVisibleCount) HbUpgradeMap();
        int n = HbBuildTileCount;
        hbBuildBtn = new Button[n];
        hbBuildBg = new Image[n];
        hbBuildIcon = new Image[n];
        hbBuildOre = new Image[n];
        hbBuildThumb = new Image[n];
        hbBuildHatch = new Image[n];
        hbBuildScan = new Image[n];
        hbBuildName = new Text[n];
        hbBuildLv = new Text[n];
        hbBuildCost = new Text[n];
        hbBuildTag = new Text[n];

        // 전체 화면 캔버스 (키트 화면보다 위에 그린다)
        hbBuildRoot = new GameObject("HbUpgradeBuild", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = hbBuildRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 950;
        var scaler = hbBuildRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1f;   // 세로 기준: 위아래로 쌓는 화면이라 세로 자리를 늘 1080으로 둔다 (가로는 1320만 있으면 된다)

        // 바탕: 화면 전체를 짙은 남색으로 덮어 뒤의 탐사 화면 클릭을 막는다 (+ 아주 옅은 육각 격자)
        var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
        dim.transform.SetParent(hbBuildRoot.transform, false);
        var dimImg = dim.GetComponent<Image>();
        dimImg.color = new Color(HbHolo.NavyDeep.r, HbHolo.NavyDeep.g, HbHolo.NavyDeep.b, 0.90f);
        StretchFull(dimImg.rectTransform);
        var dimHex = HbHolo.Child(dim.transform, "Hex");
        HbHolo.Tiled(dimHex, HbHolo.Hex(), new Color(HbHolo.Cyan.r, HbHolo.Cyan.g, HbHolo.Cyan.b, 0.03f));
        StretchFull(dimHex.rectTransform);

        // 제목 패널: 왼쪽 제목, 오른쪽 조작 키 (두 패널과 같은 폭, 가운데 기준)
        float y = BuildMargin;
        var head = HbHolo.BuildPanel(dim.transform, "Header");
        PlaceRect(head.rectTransform, new Vector2(0, -y), new Vector2(BuildW, BuildTitleH), new Vector2(0.5f, 1f));
        var title = BText(head.transform, BF(36), TextAnchor.MiddleLeft, true);
        title.text = "강화";
        title.color = HbTheme.Text;
        var tr = title.rectTransform;
        tr.anchorMin = new Vector2(0f, 0f); tr.anchorMax = new Vector2(0.4f, 1f);
        tr.offsetMin = new Vector2(24f, 0f); tr.offsetMax = Vector2.zero;
        var keys = BText(head.transform, BF(24), TextAnchor.MiddleRight, false);
        hbBuildKeysText = keys;   // 바꾼 키 이름을 따라가게 HbBuildRefresh가 쓴다
        var kr = keys.rectTransform;
        kr.anchorMin = new Vector2(0.3f, 0f); kr.anchorMax = new Vector2(1f, 1f);
        kr.offsetMin = Vector2.zero; kr.offsetMax = new Vector2(-24f, 0f);
        // 연구 버튼 (제목 옆): 탐사 중에도 연구 창을 연다 (Prestige.cs OpenResearchPanel). 강화 창을 먼저 닫아 연구 창 뒤에 남지 않게 한다
        var res = new GameObject("Research", typeof(RectTransform), typeof(Image), typeof(Button));
        res.transform.SetParent(head.transform, false);
        var resBg = res.GetComponent<Image>();
        HbHolo.Sliced(resBg, HbHolo.CardSprite(HbHolo.Card.Normal));
        float resW = BF(24) * 5f + 40f;   // "연구 Q ▸"
        PlaceRect(resBg.rectTransform, new Vector2(136f, 0f), new Vector2(resW, BuildTitleH - 16f), new Vector2(0f, 0.5f));
        var resBtn = res.GetComponent<Button>();
        resBtn.transition = Selectable.Transition.None;
        resBtn.navigation = new Navigation { mode = Navigation.Mode.None };
        resBtn.onClick.AddListener(HbBuildOpenResearch);
        var resLabel = BText(res.transform, BF(24), TextAnchor.MiddleCenter, false);
        hbBuildResLabel = resLabel;
        StretchFull(resLabel.rectTransform);
        // 보유 광물 (제목 줄 가운데): 이 창에서 가장 중요한 값인데, 탐사 화면 오른쪽 위의 광물 칸은 이 창의 제목 줄에 가려진다
        float holdX = 136f + resW + 32f;
        hbBuildHold = new Text[Balance.OreName.Length];
        for (int o = 0; o < hbBuildHold.Length; o++)
        {
            var oi = HbHolo.Child(head.transform, "HoldOre" + o);
            oi.preserveAspect = true;
            oi.sprite = OreSprite(o);
            oi.enabled = oi.sprite != null;
            PlaceRect(oi.rectTransform, new Vector2(holdX + o * BuildHoldW, 0f), new Vector2(32f, 32f), new Vector2(0f, 0.5f));
            var ot = BText(head.transform, BF(26), TextAnchor.MiddleLeft, true);
            PlaceRect(ot.rectTransform, new Vector2(holdX + o * BuildHoldW + 38f, 0f), new Vector2(BuildHoldW - 44f, BuildTitleH - 8f), new Vector2(0f, 0.5f));
            hbBuildHold[o] = ot;
        }
        y += BuildTitleH + BuildBlockGap;

        // 상태 띠 (제목 패널 밖, 가운데 기준): 자동 생산 "지금 1분에 +N" / 이번 회차 갈림길. HbBuildRefresh가 값이 바뀔 때마다 고친다
        hbBuildStatus = BText(dim.transform, BF(24), TextAnchor.MiddleCenter, false);
        hbBuildStatus.lineSpacing = 1.1f;
        PlaceRect(hbBuildStatus.rectTransform, new Vector2(0, -y), new Vector2(BuildW, BuildStatusH), new Vector2(0.5f, 1f));
        y += BuildStatusH + BuildBlockGap;

        // 두 패널: 줄 수가 많은 쪽에 맞춰 같은 높이로 만든다 (줄은 위에서부터 쌓인다). 기지 패널은 강화 아래에 변환 칸이 붙는다
        int ups = hbUpMap.Length;
        int probeRows = hbUpProbeRows, baseRows = ups - hbUpProbeRows;
        int most = Mathf.Max(probeRows, baseRows + HbConvTiles);
        // 설명 패널 위까지 들어가게: 넘치면 줄 높이를 줄인다 (최소 72)
        float room = 1080f - y - (BuildMargin + BuildInfoH + BuildBlockGap);
        float fixedH = BuildPad + BuildHeadH + BuildRowGap + (most - 1) * BuildRowGap + BuildPad;
        hbBuildRowH = Mathf.Max(72f, Mathf.Min(BuildRowHBase, most > 0 ? Mathf.Floor((room - fixedH) / most) : BuildRowHBase));
        float colH = fixedH + most * hbBuildRowH;
        for (int c = 0; c < 2; c++)
        {
            var col = HbHolo.BuildPanel(dim.transform, c == 0 ? "Probe" : "Base");
            float x = (c == 0 ? -1f : 1f) * (BuildColW + BuildColGap) * 0.5f;
            PlaceRect(col.rectTransform, new Vector2(x, -y), new Vector2(BuildColW, colH), new Vector2(0.5f, 1f));

            // 머리글: 이름 + 아래 강조선
            var ht = BText(col.transform, BF(26), TextAnchor.MiddleLeft, true);
            ht.text = "<color=" + TcText + ">" + (c == 0 ? "탐사선" : "탐사기지") + "</color>  <size=" + BF(24) + "><color=" + TcDim + ">"
                    + (c == 0 ? probeRows : baseRows) + "종" + (c == 1 && HbConvTiles > 0 ? " · 광물 변환" : "") + "</color></size>";
            var htr = ht.rectTransform;
            htr.anchorMin = new Vector2(0f, 1f); htr.anchorMax = new Vector2(1f, 1f); htr.pivot = new Vector2(0.5f, 1f);
            htr.offsetMin = new Vector2(BuildPad + 8f, -(BuildPad + BuildHeadH));
            htr.offsetMax = new Vector2(-(BuildPad + 8f), -BuildPad);
            var line = HbHolo.Line(col.transform, "HeadLine");
            var lr = line.rectTransform;
            lr.anchorMin = new Vector2(0f, 1f); lr.anchorMax = new Vector2(1f, 1f); lr.pivot = new Vector2(0.5f, 1f);
            lr.offsetMin = new Vector2(BuildPad, -(BuildPad + BuildHeadH + 1.5f));
            lr.offsetMax = new Vector2(-BuildPad, -(BuildPad + BuildHeadH));

            // 줄 목록 (세로 쌓기: 여백 16, 줄 사이 8)
            var list = new GameObject("List", typeof(RectTransform), typeof(VerticalLayoutGroup));
            list.transform.SetParent(col.transform, false);
            var lrt = list.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(BuildPad, BuildPad);
            lrt.offsetMax = new Vector2(-BuildPad, -(BuildPad + BuildHeadH + BuildRowGap));
            var vlg = list.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = BuildRowGap;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            int from = c == 0 ? 0 : hbUpProbeRows;
            int to = c == 0 ? hbUpProbeRows : n;   // 기지 패널: 강화 뒤에 변환 칸까지 (k = ups ~ n-1)
            for (int k = from; k < to; k++) BuildBuildTile(list.transform, k);
        }

        // 아래 설명 패널: 왼쪽 설명(이름·설명 / 다음 레벨 효과 / 보유·필요), 오른쪽 구매 버튼
        var info = HbHolo.BuildPanel(dim.transform, "Info");
        PlaceRect(info.rectTransform, new Vector2(0, BuildMargin), new Vector2(BuildW, BuildInfoH), new Vector2(0.5f, 0f));
        hbBuildInfo = BText(info.transform, BF(24), TextAnchor.MiddleLeft, false);
        hbBuildInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
        hbBuildInfo.lineSpacing = 1.05f;
        var ir = hbBuildInfo.rectTransform;
        ir.anchorMin = Vector2.zero; ir.anchorMax = Vector2.one;
        ir.offsetMin = new Vector2(24f, 12f); ir.offsetMax = new Vector2(-(24f + BuildBuyW + 24f), -12f);

        var buy = new GameObject("Buy", typeof(RectTransform), typeof(Image), typeof(Button));
        buy.transform.SetParent(info.transform, false);
        hbBuildBuyBg = buy.GetComponent<Image>();
        HbHolo.Sliced(hbBuildBuyBg, HbHolo.CardSprite(HbHolo.Card.Selected));
        PlaceRect(hbBuildBuyBg.rectTransform, new Vector2(-24f, 0f), new Vector2(BuildBuyW, BuildBuyH), new Vector2(1f, 0.5f));
        var buyBtn = buy.GetComponent<Button>();
        buyBtn.transition = Selectable.Transition.None;
        buyBtn.navigation = new Navigation { mode = Navigation.Mode.None };
        buyBtn.onClick.AddListener(() => HbBuildBuy(hbBuildSel));
        hbBuildBuyOre = HbHolo.Child(buy.transform, "Ore");
        hbBuildBuyOre.preserveAspect = true;
        PlaceRect(hbBuildBuyOre.rectTransform, new Vector2(20f, 0f), new Vector2(32f, 32f), new Vector2(0f, 0.5f));
        hbBuildBuyLabel = BText(buy.transform, BF(26), TextAnchor.MiddleCenter, true);
        var blr = hbBuildBuyLabel.rectTransform;
        blr.anchorMin = Vector2.zero; blr.anchorMax = Vector2.one;
        blr.offsetMin = new Vector2(56f, 0f); blr.offsetMax = new Vector2(-12f, 0f);

        hbBuildRoot.SetActive(false);
    }

    void BuildBuildTile(Transform parent, int k)
    {
        var go = new GameObject("Tile" + k, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        var le = go.GetComponent<LayoutElement>();
        le.preferredHeight = hbBuildRowH;
        le.minHeight = hbBuildRowH;
        var bg = go.GetComponent<Image>();
        HbHolo.Sliced(bg, HbHolo.CardSprite(HbHolo.Card.Normal));
        hbBuildBg[k] = bg;
        var btn = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.navigation = new Navigation { mode = Navigation.Mode.None };
        hbBuildBtn[k] = btn;
        int kk = k;
        btn.onClick.AddListener(() => HbBuildClick(kk));

        // 상태 겹침: 잠김 빗금(호박색), 선택 주사선(시안, 깜빡임)
        hbBuildHatch[k] = HbHolo.Overlay(go.transform, "Hatch", HbHolo.Hatch(), HbUI.A(HbTheme.Warn, 0.07f));
        hbBuildScan[k] = HbHolo.Overlay(go.transform, "Scan", HbHolo.Scan(), new Color(HbHolo.Cyan.r, HbHolo.Cyan.g, HbHolo.Cyan.b, 0.08f));
        hbBuildScan[k].gameObject.AddComponent<HbHoloPulse>();

        // 썸네일 칸 + 아이콘
        float thumb = Mathf.Min(68f, hbBuildRowH - 16f);
        var th = HbHolo.Child(go.transform, "Thumb");
        HbHolo.Sliced(th, HbHolo.Slot());
        PlaceRect(th.rectTransform, new Vector2(8f, 0f), new Vector2(thumb, thumb), new Vector2(0f, 0.5f));
        hbBuildThumb[k] = th;
        var ii = HbHolo.Child(th.transform, "Icon");
        ii.preserveAspect = true;
        HbHolo.Inset(ii.rectTransform, 6f);
        hbBuildIcon[k] = ii;

        // 이름 · 레벨 (왼쪽), 상태 표 (오른쪽 위), 비용 + 광물 (오른쪽 아래). 칸 높이는 글자 크기에 맞춘다(크게 1.2배에서도 잘리지 않게)
        float lineH = Mathf.Ceil(BF(24) * 1.3f);
        float tx = thumb + 24f;
        hbBuildName[k] = BText(go.transform, BF(26), TextAnchor.UpperLeft, true);
        PlaceRect(hbBuildName[k].rectTransform, new Vector2(tx, -6f), new Vector2(330f, lineH), new Vector2(0f, 1f));
        hbBuildLv[k] = BText(go.transform, BF(24), TextAnchor.LowerLeft, false);
        PlaceRect(hbBuildLv[k].rectTransform, new Vector2(tx, 6f), new Vector2(340f, lineH), new Vector2(0f, 0f));
        hbBuildTag[k] = BText(go.transform, BF(24), TextAnchor.UpperRight, false);
        PlaceRect(hbBuildTag[k].rectTransform, new Vector2(-14f, -6f), new Vector2(200f, lineH), new Vector2(1f, 1f));
        hbBuildCost[k] = BText(go.transform, BF(26), TextAnchor.LowerRight, true);
        PlaceRect(hbBuildCost[k].rectTransform, new Vector2(-50f, 6f), new Vector2(170f, lineH), new Vector2(1f, 0f));
        var oim = HbHolo.Child(go.transform, "Ore");
        oim.preserveAspect = true;
        PlaceRect(oim.rectTransform, new Vector2(-14f, 10f), new Vector2(28f, 28f), new Vector2(1f, 0f));
        hbBuildOre[k] = oim;

        // 위에 올리면 고른 칸처럼 테두리만 밝아지지 않는다: 설명은 고른 칸 것만 보인다 (구매 버튼이 고른 칸을 사므로 설명과 버튼이 늘 같은 칸을 가리킨다)
        var trig = go.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => HbBuildHover(kk));
        trig.triggers.Add(enter);
    }

    // 전체 화면 (앵커 0~1)
    static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static void PlaceRect(RectTransform rt, Vector2 pos, Vector2 size, Vector2 anchor)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    void HbBuildShow()
    {
        HbBuildEnsure();
        hbBuildRoot.SetActive(true);
        hbBuildShown = true;
        // 마우스로 누를 수 있게 커서를 푼다 (새 UI는 기본적으로 시점을 잠가 두었다)
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (hbUpMap != null && (hbBuildSel < 0 || hbBuildSel >= HbBuildTileCount)) hbBuildSel = 0;
        HbBuildRefresh();
    }

    // 글자 크기 설정이 바뀌었다 (HbMenus.cs HbFontChanged): 새 크기로 다시 만든다. 떠 있었으면 바로 다시 띄운다
    void HbBuildRebuild()
    {
        if (hbBuildRoot == null) return;
        bool was = hbBuildShown;
        Destroy(hbBuildRoot);
        hbBuildRoot = null;
        hbBuildShown = false;
        if (was) HbBuildShow();
    }

    void HbBuildHide()
    {
        hbBuildShown = false;
        if (hbBuildRoot != null) hbBuildRoot.SetActive(false);
    }

    // 강화 i를 지금 살 수 없을 때 모자란 양과 그 광물. 모자라지 않으면 0
    //   본 비용(CostOre)이 먼저, 그다음 '위 광물 2개 추가'(NeedsUpper)
    double HbUpShort(int i, out int ore)
    {
        ore = state.CostOre(i);
        double need = state.Cost(i) - state.Data.warehouse[ore];
        if (need > 0) return System.Math.Ceiling(need);
        if (state.NeedsUpper(i))
        {
            int up = state.UpperOre(i);
            double upNeed = Balance.UpperAmount - state.Data.warehouse[up];
            if (upNeed > 0) { ore = up; return System.Math.Ceiling(upNeed); }
        }
        return 0;
    }

    // 레벨 표기: 최대를 넘어 적지 않는다 ("Lv 9 / 8" 대신 "Lv 9 · 최대").
    // 레벨이 최대보다 높은 경우: 화면 캡처(UiShots)가 시험용으로 넣은 값, 또는 회차 최대(RunLevelCap)가 생기기 전 세이브의 무한 강화
    string HbLvText(int lvl, int max)
    {
        if (lvl >= max) return "Lv " + lvl + " · 최대";
        return "Lv " + lvl + " / " + max;
    }

    // 값이 바뀔 때마다 칸을 다시 그린다 (구매·제출·드론 입고 등)
    void HbBuildRefresh()
    {
        if (hbBuildRoot == null || hbUpMap == null) return;
        if (hbBuildStatus != null) hbBuildStatus.text = HbBuildStatusLine();
        string rk = KeyLabel(KeyResearch, "Q");
        if (hbBuildKeysText != null) hbBuildKeysText.text = "<color=" + TcDim + ">↑↓ 고르기 · Enter 강화 · Esc 닫기</color>";
        if (hbBuildResLabel != null) hbBuildResLabel.text = "<color=" + TcAccent + ">연구</color> <color=" + TcDim + ">" + rk + "</color> <color=" + TcAccent + ">▸</color>";
        if (hbBuildHold != null)
            for (int o = 0; o < hbBuildHold.Length && o < state.Data.warehouse.Length; o++)
            {
                double have = state.Data.warehouse[o];
                hbBuildHold[o].text = "<color=" + (have > 0 ? TcText : TcMuted) + ">" + HbNum(have) + "</color>";
            }
        for (int k = 0; k < hbUpMap.Length; k++)
        {
            int i = hbUpMap[k];
            var def = Balance.Upgrades[i];
            bool locked = !state.IsUnlocked(i);
            bool maxed = !locked && state.IsMaxed(i);
            int lvl = state.Level((Balance.Up)i);
            bool sel = k == hbBuildSel;

            var look = sel ? HbHolo.Card.Selected : locked ? HbHolo.Card.Locked : maxed ? HbHolo.Card.Maxed : HbHolo.Card.Normal;
            hbBuildBg[k].sprite = HbHolo.CardSprite(look);
            hbBuildHatch[k].gameObject.SetActive(locked);
            hbBuildScan[k].gameObject.SetActive(sel);
            hbBuildBtn[k].interactable = true;   // 잠긴 칸도 눌러 이유를 본다

            var sp = LoadSpriteCached("Art/UI/icon_up_" + i + ".png");
            hbBuildIcon[k].sprite = sp;
            hbBuildIcon[k].enabled = sp != null;
            hbBuildIcon[k].color = locked ? new Color(0.30f, 0.32f, 0.38f, 1f) : Color.white;
            hbBuildThumb[k].color = locked ? new Color(0.55f, 0.55f, 0.62f, 1f) : Color.white;

            bool can = !locked && !maxed && state.CanBuy(i);
            // 살 수 없는 줄은 이름을 흐리게: 살 수 있는 줄이 한눈에 보이게 한다
            string nameColor = locked ? TcMuted : maxed ? TcGold : can ? TcText : TcDim;
            hbBuildName[k].text = "<color=" + nameColor + ">" + BoldFor(hbBuildName[k], def.name) + "</color>";

            if (locked)
            {
                hbBuildLv[k].text = "<color=" + TcWarn + ">" + HbUpLockNote(i) + "</color>";
                hbBuildTag[k].text = "<color=" + TcWarn + ">잠김</color>";
                hbBuildCost[k].text = "";
                hbBuildOre[k].enabled = false;
                continue;
            }

            int max = state.MaxLevelNow(i);   // 무한 강화도 회차별 최대가 있다
            if (maxed)
            {
                hbBuildLv[k].text = "<color=" + TcGold + ">" + HbLvText(lvl, max) + "</color>";
                hbBuildTag[k].text = "<color=" + TcGold + "><b>" + (HbUpRunCapped(i) ? "지금 최대" : "최대") + "</b></color>";
                hbBuildCost[k].text = "";
                hbBuildOre[k].enabled = false;
                continue;
            }
            hbBuildLv[k].text = "<color=" + TcDim + ">" + HbLvText(lvl, max) + "</color>";

            int shortOre;
            double lack = can ? 0 : HbUpShort(i, out shortOre);
            // 상태 표: 살 수 있음 / 모자란 양 (위 광물이 모자라면 그 광물 이름도)
            //   가격과 같은 광물이 모자라면 빨간 가격이 이미 말한다: "6 부족 / 7"처럼 숫자를 두 번 쓰지 않는다 (모자란 양은 아래 설명 패널의 '필요·보유'에)
            //   위 광물(변환·단계 광물)이 모자랄 때만 그 이름과 양을 적는다 (7차 아트·디자인 점검)
            if (can) hbBuildTag[k].text = "<color=" + TcGood + ">강화 가능</color>";
            else
            {
                HbUpShort(i, out shortOre);
                hbBuildTag[k].text = shortOre != state.CostOre(i)
                    ? "<color=" + TcBad + ">" + OreShort(shortOre) + " " + HbNum(lack) + " 부족</color>"
                    : "";
            }
            hbBuildCost[k].text = "<color=" + (can ? TcText : TcBad) + ">" + HbNum(state.Cost(i)) + "</color>";
            int ore = state.CostOre(i);
            hbBuildOre[k].sprite = oreIcon != null && ore >= 0 && ore < oreIcon.Length ? oreIcon[ore] : null;
            hbBuildOre[k].enabled = hbBuildOre[k].sprite != null;
        }
        for (int k = hbUpMap.Length; k < HbBuildTileCount && k < hbBuildBg.Length; k++) HbConvRefresh(k);
        HbBuildInfoFor(hbBuildSel);   // 설명·구매 버튼은 늘 고른 칸을 가리킨다 (보유량이 바뀌면 부족 표시도 바뀐다)
    }

    // ---------- 광물 변환 칸 ----------

    // "보라 성운 결정" → "보라": 칸 이름에 쓰는 짧은 광물 이름
    static string OreShort(int ore) => Balance.OreName[ore].Split(' ')[0];

    Sprite OreSprite(int ore) => oreIcon != null && ore >= 0 && ore < oreIcon.Length ? oreIcon[ore] : null;

    string HbConvLockNote(int from)
    {
        if (!state.ConvertOpenInRun) return "다음 탐사부터";   // 화면에 회차 숫자를 적지 않는다
        return Balance.Planets[System.Array.FindIndex(Balance.Planets, p => p.ore == from + 1)].name + "을 열면";
    }

    void HbConvRefresh(int k)
    {
        int from = k - hbUpMap.Length, to = from + 1;
        bool open = state.ConvertOpen(from);
        bool sel = k == hbBuildSel;
        bool fills = false;
        double gain = open ? state.ConvertGain(from, out fills) : 0;
        bool can = gain > 0;

        var look = sel ? HbHolo.Card.Selected : !open ? HbHolo.Card.Locked : HbHolo.Card.Normal;
        hbBuildBg[k].sprite = HbHolo.CardSprite(look);
        hbBuildHatch[k].gameObject.SetActive(!open);
        hbBuildScan[k].gameObject.SetActive(sel);
        hbBuildBtn[k].interactable = true;

        var sp = OreSprite(to);   // 썸네일: 받는 광물
        hbBuildIcon[k].sprite = sp;
        hbBuildIcon[k].enabled = sp != null;
        hbBuildIcon[k].color = !open ? new Color(0.30f, 0.32f, 0.38f, 1f) : Color.white;
        hbBuildThumb[k].color = !open ? new Color(0.55f, 0.55f, 0.62f, 1f) : Color.white;
        hbBuildName[k].text = "<color=" + (!open ? TcMuted : can ? TcText : TcDim) + ">" + BoldFor(hbBuildName[k], OreShort(from) + " → " + OreShort(to) + " 변환") + "</color>";

        if (!open)
        {
            hbBuildLv[k].text = "<color=" + TcWarn + ">" + HbConvLockNote(from) + "</color>";
            hbBuildTag[k].text = "<color=" + TcWarn + ">잠김</color>";
            hbBuildCost[k].text = "";
            hbBuildOre[k].enabled = false;
            return;
        }
        string ratio = Balance.ConvertRatio + " : 1";
        hbBuildLv[k].text = "<color=" + TcDim + ">" + ratio + (can ? "  ·  " + OreShort(to) + " +" + HbNum(gain) : "") + "</color>";
        double lack = can ? 0 : System.Math.Ceiling(Balance.ConvertRatio - state.Data.warehouse[from]);
        hbBuildTag[k].text = can ? "<color=" + TcGood + ">변환 가능</color>" : "<color=" + TcBad + ">" + HbNum(System.Math.Max(1, lack)) + " 부족</color>";
        double pay = can ? gain * Balance.ConvertRatio : Balance.ConvertRatio;
        hbBuildCost[k].text = "<color=" + (can ? TcText : TcBad) + ">" + HbNum(pay) + "</color>";
        hbBuildOre[k].sprite = OreSprite(from);   // 비용: 내는 광물
        hbBuildOre[k].enabled = hbBuildOre[k].sprite != null;
    }

    // 변환 칸의 설명 (세 줄) + 구매 버튼
    string HbConvInfo(int from)
    {
        int to = from + 1;
        string head = BoldFor(hbBuildInfo, OreShort(from) + " → " + OreShort(to) + " 변환") + "  <color=" + TcDim + ">"
                    + Balance.OreName[from] + " " + Balance.ConvertRatio + "개를 " + Balance.OreName[to] + " 1개로 바꿉니다</color>";
        string have = "\n<color=" + TcDim + ">보유  " + OreShort(from) + " " + HbNum(state.Data.warehouse[from]) + " · " + OreShort(to) + " " + HbNum(state.Data.warehouse[to]) + "</color>";
        if (!state.ConvertOpen(from))
        {
            HbBuyButton(false, "잠김", -1);
            return head + "\n<color=" + TcWarn + ">" + HbConvLockNote(from) + " 쓸 수 있습니다</color>" + have;
        }
        double gain = state.ConvertGain(from, out bool fills);
        if (gain <= 0)
        {
            double lack = System.Math.Max(1, System.Math.Ceiling(Balance.ConvertRatio - state.Data.warehouse[from]));
            HbBuyButton(false, HbNum(lack) + " 부족", from);
            return head + "\n<color=" + TcBad + ">" + Balance.OreName[from] + " " + Balance.ConvertRatio + "개부터 바꿀 수 있습니다</color>" + have;
        }
        HbBuyButton(true, "변환  +" + HbNum(gain), to);
        return head + "\n<color=" + TcGood + ">이번 변환  " + OreShort(from) + " " + HbNum(gain * Balance.ConvertRatio) + " → " + OreShort(to) + " +" + HbNum(gain)
             + (fills ? "  (모자란 강화 하나를 채우는 양)" : "  (바꿀 수 있는 양의 절반)") + "</color>" + have;
    }

    // 구매 버튼 모양: 누를 수 있으면 밝은 카드 + 흰 글자, 아니면 잠긴 카드 + 빨간(부족)·흐린(잠김·최대) 글자
    void HbBuyButton(bool can, string label, int ore, bool warn = true)
    {
        if (hbBuildBuyBg == null) return;
        hbBuildBuyBg.sprite = HbHolo.CardSprite(can ? HbHolo.Card.Selected : HbHolo.Card.Locked);
        string col = can ? TcText : warn ? TcBad : TcDim;
        hbBuildBuyLabel.text = "<color=" + col + ">" + label + "</color>";
        var sp = OreSprite(ore);
        hbBuildBuyOre.sprite = sp;
        hbBuildBuyOre.enabled = sp != null;
        hbBuildBuyOre.color = can ? Color.white : new Color(1f, 1f, 1f, 0.45f);
    }

    void HbConvBuy(int k)
    {
        int from = k - hbUpMap.Length;
        if (!state.ConvertOpen(from))
        {
            ShowFeedbackAs("광물 변환: " + HbConvLockNote(from) + " 쓸 수 있습니다", HbToastKind.Warn);
            Sfx.Play("fail", 0.6f);
            HbBuildRefresh();
            return;
        }
        double gain = state.Convert(from);
        if (gain <= 0)
        {
            ShowFeedbackAs("변환할 광물이 부족합니다: " + Balance.OreName[from] + " " + Balance.ConvertRatio + "개부터", HbToastKind.Warn);
            Sfx.Play("fail", 0.6f);
            HbBuildRefresh();
            return;
        }
        double paid = gain * Balance.ConvertRatio;
        HomeboundUiBridge.OnSpent(from, paid);   // 보유량 칸 아래 "-N" (강화 구매와 같은 표시)
        ShowFeedbackAs("변환: " + OreShort(from) + " " + HbNum(paid) + " → " + OreShort(from + 1) + " +" + HbNum(gain), HbToastKind.Info);
        Sfx.Play("upgrade", 0.7f);
        GameLog.Write("광물 변환: " + Balance.OreName[from] + " " + paid + " → " + Balance.OreName[from + 1] + " " + gain);
        state.Save();
        HbBuildRefresh();
    }

    // 칸을 한 번 누르면 고르고 설명을 보여 준다. 이미 고른 칸을 다시 누르면 강화한다 (두 번 누르기)
    void HbBuildClick(int k)
    {
        if (hbUpMap == null || k < 0 || k >= HbBuildTileCount) return;
        if (k != hbBuildSel)
        {
            hbBuildSel = k;
            Sfx.Play("ui_move", 0.6f);
            HbBuildRefresh();
            return;
        }
        HbBuildBuy(k);
    }

    // 고른 칸을 강화한다. 잠김·최대·자원 부족은 이유를 알린다
    void HbBuildBuy(int k)
    {
        if (hbUpMap == null || k < 0 || k >= HbBuildTileCount) return;
        if (k >= hbUpMap.Length) { HbConvBuy(k); return; }   // 광물 변환 칸
        int i = hbUpMap[k];
        if (!state.IsUnlocked(i))
        {
            ShowFeedbackAs(Balance.Upgrades[i].name + ": " + HbUpLockNote(i), HbToastKind.Warn);
            Sfx.Play("fail", 0.6f);
            HbBuildRefresh();
            return;
        }
        if (state.IsMaxed(i)) { HbBuildRefresh(); return; }
        if (!state.CanBuy(i))
        {
            double lack = HbUpShort(i, out int ore);
            ShowFeedbackAs(lack > 0 ? OreShort(ore) + " " + HbNum(lack) + " 부족합니다" : "자원이 부족합니다", HbToastKind.Warn);
            Sfx.Play("fail", 0.6f);
            HbBuildRefresh();
            return;
        }
        HbUpgradeBuy(k);   // 원본 구매 함수 (효과음·저장·보상 창). 끝나면 HbUpgradeSync가 다시 그린다
        HbBuildRefresh();
    }

    // 위에 올려도 설명은 바꾸지 않는다: 설명 패널의 구매 버튼이 고른 칸을 사므로, 설명과 버튼이 늘 같은 칸을 가리키게 한다
    void HbBuildHover(int k)
    {
    }

    // 설명 패널 (세 줄): 이름 + 설명 / 다음 레벨 효과(또는 잠긴 이유·최대) / 보유와 필요한 양. 오른쪽 구매 버튼도 함께 맞춘다
    void HbBuildInfoFor(int k)
    {
        if (hbBuildInfo == null || hbUpMap == null || k < 0 || k >= HbBuildTileCount) return;
        if (k >= hbUpMap.Length) { hbBuildInfo.text = HbConvInfo(k - hbUpMap.Length); return; }   // 광물 변환 칸
        int i = hbUpMap[k];
        var def = Balance.Upgrades[i];
        string head = BoldFor(hbBuildInfo, def.name) + "  <color=" + TcDim + ">" + HbUpDesc(i, def.desc) + "</color>";
        if (!state.IsUnlocked(i))
        {
            HbBuyButton(false, "잠김", -1, false);
            hbBuildInfo.text = head + "\n<color=" + TcWarn + ">" + HbUpLockNote(i) + "</color>";
            return;
        }
        int lvl = state.Level((Balance.Up)i);
        if (state.IsMaxed(i))
        {
            HbBuyButton(false, HbUpRunCapped(i) ? "지금 최대" : "최대", -1, false);
            hbBuildInfo.text = head + "\n<color=" + TcGold + ">" + (HbUpRunCapped(i) ? "지금 올릴 수 있는 최대 레벨 · 지구에 다녀오면 더 올릴 수 있습니다" : "최대 레벨입니다") + "</color>";
            return;
        }

        // 다음 레벨 효과: 숫자로 보이는 강화는 '지금 → 다음', 아니면 레벨만
        string effect = state.EffectPreview(i);
        string next = "<color=" + TcGood + ">다음 레벨  Lv " + lvl + " → " + (lvl + 1) + (effect != null ? "  ·  " + effect : "") + "</color>";
        if (state.IsOverGoal(i))
            next += "  <color=" + TcWarn + ">목표 초과: 비용 ×" + Balance.Ratio(System.Math.Pow(Balance.OverGoalCostMul, lvl - state.GoalLevel(i) + 1)) + "</color>";

        int ore = state.CostOre(i);
        string need = "<color=" + TcDim + ">필요  " + OreShort(ore) + " " + HbNum(state.Cost(i)) + " · 보유 " + HbNum(state.Data.warehouse[ore])
                    + (state.NeedsUpper(i) ? "  ·  " + OreShort(state.UpperOre(i)) + " " + Balance.UpperAmount + "개 추가 (보유 " + HbNum(state.Data.warehouse[state.UpperOre(i)]) + ")" : "")
                    + "</color>";
        bool can = state.CanBuy(i);
        if (can) HbBuyButton(true, "강화  " + HbNum(state.Cost(i)), ore);
        else
        {
            double lack = HbUpShort(i, out int lackOre);
            HbBuyButton(false, (lackOre != ore ? OreShort(lackOre) + " " : "") + HbNum(lack) + " 부족", lackOre);
        }
        hbBuildInfo.text = head + "\n" + next + "\n" + need;
    }

    // 제목 옆 '연구' 버튼: 강화 창을 닫고 연구 창을 연다. 열 수 없으면(다른 창이 떠 있음 등) 강화 창을 그대로 둔다
    void HbBuildOpenResearch()
    {
        if (!AtBase()) return;
        OpenUpgradePanel(false);
        if (!OpenResearchPanel())
        {
            OpenUpgradePanel(true);
            Sfx.Play("fail", 0.6f);
            return;
        }
        hbResearchFromBuild = true;
        hbResearchOpenFrame = Time.frameCount;   // 연 키가 같은 프레임에 연구 창을 다시 닫지 않게 (Prestige.cs UpdateExpeditionPanel)
        Sfx.Play("ui_confirm", 0.6f);
    }

    // 연구 창을 닫았다 (Prestige.cs CloseExpeditionScreen, 탐사 중에 연 창만): 강화 창에서 열었으면 강화 창으로 돌아온다
    void HbResearchClosed()
    {
        if (!hbResearchFromBuild) return;
        hbResearchFromBuild = false;
        if (AtBase()) OpenUpgradePanel(true);
    }

    // 키보드: ↑↓ 로 칸을 고르고 Enter 로 강화 (휠도 같다)
    void HbBuildKeys()
    {
        if (hbUpMap == null) return;
        int n = HbBuildTileCount;   // 강화 + 광물 변환 칸
        int dir = 0;
        if (Input.GetKeyDown(KeyCode.DownArrow)) dir = 1;
        if (Input.GetKeyDown(KeyCode.UpArrow)) dir = -1;
        float wheel = Input.mouseScrollDelta.y;
        if (wheel < -0.01f) dir = 1;
        else if (wheel > 0.01f) dir = -1;
        if (dir != 0)
        {
            hbBuildSel = (hbBuildSel + dir + n) % n;
            Sfx.Play("ui_move", 0.6f);
            HbBuildRefresh();
        }
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) HbBuildBuy(hbBuildSel);
        if (KeyDown(KeyResearch, KeyCode.Q)) HbBuildOpenResearch();   // 연구 창 (닫으면 강화 창으로 돌아온다)
    }

    // 상태 띠 두 줄: "자동 생산  지금 1분에 +N (기지 N곳)" / "갈림길  큰 화물칸 · …"
    string HbBuildStatusLine()
    {
        // 시추는 지금 서 있는 행성의 기지만 그 행성 광물을 쌓는다 (GameState.DrillTick)
        bool hereBase = planetIndex >= 0 && planetIndex < Balance.Planets.Length && state.IsBaseBuilt(planetIndex);
        double perMin = hereBase ? state.DrillPerMinute : 0;
        // 시추 설비가 없으면 자동 생산 줄을 비운다: 예전에는 늘 같은 안내 문장이 창 맨 위를 차지했다 (설명은 시추 설비 칸에 있다)
        string prod = perMin > 0
            ? "<color=" + TcDim + ">자동 생산</color>  지금 1분에 <color=" + TcGood + ">+" + HbNum(perMin) + " " + Balance.OreName[Balance.Planets[planetIndex].ore] + "</color>  <color=" + TcDim + ">(이 행성 기지)</color>"
            : state.HasDrill
                ? "<color=" + TcDim + ">자동 생산  이 행성에 기지가 없어 시추가 멈춰 있어요</color>"
                : "";
        bool anyFork = false;
        if (state.Data.forks != null) foreach (int f in state.Data.forks) if (f > 0) { anyFork = true; break; }
        string forks = anyFork ? "<color=" + TcDim + ">갈림길</color>  " + ForkSummary() : "";
        return prod.Length > 0 && forks.Length > 0 ? prod + "\n" + forks : prod + forks;
    }
}
