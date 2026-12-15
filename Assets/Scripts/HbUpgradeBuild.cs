using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using HbUiKit;

// 강화 창 (새 UI): 기지 근처에서 F를 누르면 전체 화면으로 띄우는 "빌드" 화면.
//  - 탐사선 강화는 왼쪽, 탐사기지 강화는 오른쪽 패널에 놓인다. 두 패널은 각자 틀(HbHolo.Panel) 안에 줄을 쌓는다.
//    한 장짜리 틀 그림(ui_upgrade_screen_plate.png)은 그림 속 칸과 실제 줄이 어긋나 쓰지 않는다.
//  - 줄 카드: 왼쪽 썸네일 칸(아이콘) · 이름 · 레벨/목표 · 오른쪽 위 상태 표 · 오른쪽 아래 비용.
//    상태: 기본 / 선택(시안 빛 + 주사선) / 잠김(호박색 빗금) / 최대(금색 테두리)
//  - 칸을 한 번 누르면 고르고 설명을 보여 주고, 같은 칸을 다시 누르면 강화한다. 키보드 ↑↓ · 휠 · Enter 도 된다.
//  - 기지 패널 아래에는 광물 변환 칸 3개(청색→금빛, 금빛→보라, 보라→용암)가 붙는다 (GameState.Convert).
//    칸 번호 k: 0 ~ hbUpMap.Length-1 은 강화, 그 뒤 HbConvTiles개는 변환 (from = k - hbUpMap.Length)
// 키트 파일은 고치지 않는다. 데이터(레벨·비용·잠금)는 HbMenus.cs와 같은 GameState 함수에서 읽는다.
public partial class GameManager
{
    GameObject hbBuildRoot;
    bool hbBuildShown;
    int hbBuildSel;
    Button[] hbBuildBtn;
    Image[] hbBuildBg, hbBuildIcon, hbBuildOre, hbBuildThumb, hbBuildHatch, hbBuildScan;
    Text[] hbBuildName, hbBuildLv, hbBuildCost, hbBuildTag;
    Text hbBuildInfo;
    Text hbBuildStatus;   // 제목 옆: 1분 생산량과 갈림길

    // 배치 (1920×1080 기준)
    const float BuildColW = 640f;      // 패널 하나의 폭
    const float BuildColGap = 40f;     // 두 패널 사이
    const float BuildPad = 16f;        // 패널 안쪽 여백
    const float BuildHeadH = 44f;      // 패널 머리글 높이
    // 줄 카드 높이·줄 사이: 설정의 '글자 크기: 크게'(1.2배)에서는 카드를 키우고 간격을 줄여 같은 화면에 들어가게 한다
    static bool BuildLarge => HbTheme.FontScale > 1.01f;
    static float BuildRowH => BuildLarge ? 96f : 84f;
    static float BuildRowGap => BuildLarge ? 6f : 8f;
    static int BF(int size) => HbTheme.Px(size);   // 글자 크기 설정을 따르는 글자 크기

    // 24px 이상 글자는 제목 글꼴(Do Hyeon, MakeText)로 그리는데, 이 글꼴은 원래 굵다. 여기에 <b>를 붙이면 유니티가 획을 억지로 부풀려
    // (가짜 굵게) 작은 한글이 뭉개진다. 제목 글꼴로 그리는 글자에는 <b>를 붙이지 않는다
    static string BoldFor(Text t, string s) => t != null && headFont != null && t.font == headFont ? s : "<b>" + s + "</b>";
    const float BuildTopY = 136f;      // 화면 위에서 패널 윗변까지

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
        scaler.matchWidthOrHeight = 0.5f;

        // 바탕: 화면 전체를 짙은 남색으로 덮어 뒤의 탐사 화면 클릭을 막는다 (+ 아주 옅은 육각 격자)
        var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
        dim.transform.SetParent(hbBuildRoot.transform, false);
        var dimImg = dim.GetComponent<Image>();
        dimImg.color = new Color(HbHolo.NavyDeep.r, HbHolo.NavyDeep.g, HbHolo.NavyDeep.b, 0.90f);
        StretchFull(dimImg.rectTransform);
        var dimHex = HbHolo.Child(dim.transform, "Hex");
        HbHolo.Tiled(dimHex, HbHolo.Hex(), new Color(HbHolo.Cyan.r, HbHolo.Cyan.g, HbHolo.Cyan.b, 0.03f));
        StretchFull(dimHex.rectTransform);

        // 제목 패널
        var head = HbHolo.BuildPanel(dim.transform, "Header");
        PlaceRect(head.rectTransform, new Vector2(0, -36), new Vector2(1000, 80), new Vector2(0.5f, 1f));
        var title = MakeText(head.transform, BF(40), TextAnchor.MiddleCenter);
        title.supportRichText = true;
        title.text = "<b>강화</b>   <size=21><color=" + HbHolo.TxtSub + ">한 번 누르면 설명 · 같은 칸을 다시 누르면 강화 · ↑↓ Enter · Esc 닫기</color></size>";
        HbHolo.Inset(title.rectTransform, 12f);

        // 제목 패널 오른쪽 두 줄: 자동 생산 "지금 1분에 +N"과 이번 회차 갈림길 (HbBuildRefresh가 값이 바뀔 때마다 고친다)
        hbBuildStatus = MakeText(dim.transform, BF(19), TextAnchor.MiddleLeft);
        hbBuildStatus.supportRichText = true;
        PlaceRect(hbBuildStatus.rectTransform, new Vector2(520, -36), new Vector2(420, 80), new Vector2(0f, 1f));

        // 두 패널: 줄 수가 많은 쪽에 맞춰 같은 높이로 만든다 (줄은 위에서부터 쌓인다). 기지 패널은 강화 아래에 변환 칸이 붙는다
        int ups = hbUpMap.Length;
        int probeRows = hbUpProbeRows, baseRows = ups - hbUpProbeRows;
        int most = Mathf.Max(probeRows, baseRows + HbConvTiles);
        float colH = BuildPad + BuildHeadH + BuildRowGap + most * BuildRowH + (most - 1) * BuildRowGap + BuildPad;
        for (int c = 0; c < 2; c++)
        {
            var col = HbHolo.BuildPanel(dim.transform, c == 0 ? "Probe" : "Base");
            float x = (c == 0 ? -1f : 1f) * (BuildColW + BuildColGap) * 0.5f;
            PlaceRect(col.rectTransform, new Vector2(x, -BuildTopY), new Vector2(BuildColW, colH), new Vector2(0.5f, 1f));

            // 머리글: 이름 + 아래 강조선
            var ht = MakeText(col.transform, BF(26), TextAnchor.MiddleLeft);
            ht.supportRichText = true;
            ht.text = BoldFor(ht, c == 0 ? "탐사선" : "탐사기지") + "  <size=17><color=" + HbHolo.TxtSub + ">"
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

        // 아래 설명 패널 (칸 위에 올리거나 고르면 그 강화의 설명)
        var info = HbHolo.BuildPanel(dim.transform, "Info");
        PlaceRect(info.rectTransform, new Vector2(0, 36), new Vector2(BuildColW * 2f + BuildColGap, 104), new Vector2(0.5f, 0f));
        hbBuildInfo = MakeText(info.transform, BF(24), TextAnchor.MiddleCenter);
        hbBuildInfo.supportRichText = true;
        HbHolo.Inset(hbBuildInfo.rectTransform, 18f);

        hbBuildRoot.SetActive(false);
    }

    void BuildBuildTile(Transform parent, int k)
    {
        var go = new GameObject("Tile" + k, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        var le = go.GetComponent<LayoutElement>();
        le.preferredHeight = BuildRowH;
        le.minHeight = BuildRowH;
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
        hbBuildHatch[k] = HbHolo.Overlay(go.transform, "Hatch", HbHolo.Hatch(), new Color(0.85f, 0.62f, 0.25f, 0.07f));
        hbBuildScan[k] = HbHolo.Overlay(go.transform, "Scan", HbHolo.Scan(), new Color(HbHolo.Cyan.r, HbHolo.Cyan.g, HbHolo.Cyan.b, 0.08f));
        hbBuildScan[k].gameObject.AddComponent<HbHoloPulse>();

        // 썸네일 칸 + 아이콘
        var th = HbHolo.Child(go.transform, "Thumb");
        HbHolo.Sliced(th, HbHolo.Slot());
        PlaceRect(th.rectTransform, new Vector2(8f, 0f), new Vector2(68f, 68f), new Vector2(0f, 0.5f));
        hbBuildThumb[k] = th;
        var ii = HbHolo.Child(th.transform, "Icon");
        ii.preserveAspect = true;
        HbHolo.Inset(ii.rectTransform, 6f);
        hbBuildIcon[k] = ii;

        // 이름 · 레벨 (왼쪽), 상태 표 (오른쪽 위), 비용 + 광물 (오른쪽 아래)
        hbBuildName[k] = MakeText(go.transform, BF(24), TextAnchor.UpperLeft);
        hbBuildName[k].supportRichText = true;
        PlaceRect(hbBuildName[k].rectTransform, new Vector2(92f, -8f), new Vector2(330f, 34f * HbTheme.FontScale), new Vector2(0f, 1f));
        hbBuildLv[k] = MakeText(go.transform, BF(19), TextAnchor.LowerLeft);
        hbBuildLv[k].supportRichText = true;
        PlaceRect(hbBuildLv[k].rectTransform, new Vector2(92f, 8f), new Vector2(330f, 30f * HbTheme.FontScale), new Vector2(0f, 0f));
        hbBuildTag[k] = MakeText(go.transform, BF(16), TextAnchor.UpperRight);
        hbBuildTag[k].supportRichText = true;
        PlaceRect(hbBuildTag[k].rectTransform, new Vector2(-14f, -8f), new Vector2(190f, 24f * HbTheme.FontScale), new Vector2(1f, 1f));
        hbBuildCost[k] = MakeText(go.transform, BF(24), TextAnchor.LowerRight);
        hbBuildCost[k].supportRichText = true;
        PlaceRect(hbBuildCost[k].rectTransform, new Vector2(-50f, 6f), new Vector2(170f, 34f * HbTheme.FontScale), new Vector2(1f, 0f));
        var oim = HbHolo.Child(go.transform, "Ore");
        oim.preserveAspect = true;
        PlaceRect(oim.rectTransform, new Vector2(-14f, 12f), new Vector2(28f, 28f), new Vector2(1f, 0f));
        hbBuildOre[k] = oim;

        // 위에 올리면 설명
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
        HbBuildInfoFor(hbBuildSel);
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

    // 값이 바뀔 때마다 칸을 다시 그린다 (구매·제출·드론 입고 등)
    void HbBuildRefresh()
    {
        if (hbBuildRoot == null || hbUpMap == null) return;
        if (hbBuildStatus != null) hbBuildStatus.text = HbBuildStatusLine();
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

            string nameColor = locked ? HbHolo.TxtDim : maxed ? "#fff2c2" : HbHolo.TxtMain;
            hbBuildName[k].text = "<color=" + nameColor + ">" + BoldFor(hbBuildName[k], def.name) + "</color>";

            if (locked)
            {
                hbBuildLv[k].text = "<color=" + HbHolo.TxtLockNote + ">" + HbUpLockNote(i) + "</color>";
                hbBuildTag[k].text = "<color=" + HbHolo.TxtLockNote + ">잠김</color>";
                hbBuildCost[k].text = "";
                hbBuildOre[k].enabled = false;
                continue;
            }

            string lv = "Lv " + lvl + " / " + state.MaxLevelNow(i);   // 무한 강화도 회차별 최대가 있다
            if (maxed)
            {
                hbBuildLv[k].text = "<color=" + HbHolo.TxtGold + ">" + lv + "</color>";
                hbBuildTag[k].text = "<color=" + HbHolo.TxtGold + "><b>" + (HbUpRunCapped(i) ? "지금 최대" : "최대") + "</b></color>";
                hbBuildCost[k].text = "";
                hbBuildOre[k].enabled = false;
                continue;
            }
            hbBuildLv[k].text = "<color=" + HbHolo.TxtSub + ">" + lv + "</color>";

            bool can = state.CanBuy(i);
            hbBuildTag[k].text = can ? "<color=" + HbHolo.TxtGood + ">강화 가능</color>"
                                     : "<color=" + HbHolo.TxtBad + ">자원 부족</color>";
            hbBuildCost[k].text = "<color=" + (can ? "#ffffff" : HbHolo.TxtBad) + "><b>" + Balance.Format(state.Cost(i)) + "</b></color>";
            int ore = state.CostOre(i);
            hbBuildOre[k].sprite = oreIcon != null && ore >= 0 && ore < oreIcon.Length ? oreIcon[ore] : null;
            hbBuildOre[k].enabled = hbBuildOre[k].sprite != null;
        }
        for (int k = hbUpMap.Length; k < HbBuildTileCount && k < hbBuildBg.Length; k++) HbConvRefresh(k);
    }

    // ---------- 광물 변환 칸 ----------

    // "보라 성운 결정" → "보라": 칸 이름에 쓰는 짧은 광물 이름
    static string OreShort(int ore) => Balance.OreName[ore].Split(' ')[0];

    Sprite OreSprite(int ore) => oreIcon != null && ore >= 0 && ore < oreIcon.Length ? oreIcon[ore] : null;

    string HbConvLockNote(int from)
    {
        if (!state.ConvertOpenInRun) return Balance.ConvertFromRun + "회차부터";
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
        hbBuildName[k].text = "<color=" + (open ? HbHolo.TxtMain : HbHolo.TxtDim) + ">" + BoldFor(hbBuildName[k], OreShort(from) + " → " + OreShort(to) + " 변환") + "</color>";

        if (!open)
        {
            hbBuildLv[k].text = "<color=" + HbHolo.TxtLockNote + ">" + HbConvLockNote(from) + "</color>";
            hbBuildTag[k].text = "<color=" + HbHolo.TxtLockNote + ">잠김</color>";
            hbBuildCost[k].text = "";
            hbBuildOre[k].enabled = false;
            return;
        }
        string ratio = Balance.ConvertRatio + " : 1";
        hbBuildLv[k].text = "<color=" + HbHolo.TxtSub + ">" + ratio + (can ? "  ·  " + OreShort(to) + " +" + Balance.Format(gain) + (fills ? " (모자란 만큼)" : " (절반)") : "") + "</color>";
        hbBuildTag[k].text = can ? "<color=" + HbHolo.TxtGood + ">변환 가능</color>" : "<color=" + HbHolo.TxtBad + ">광물 부족</color>";
        double pay = can ? gain * Balance.ConvertRatio : Balance.ConvertRatio;
        hbBuildCost[k].text = "<color=" + (can ? "#ffffff" : HbHolo.TxtBad) + "><b>" + Balance.Format(pay) + "</b></color>";
        hbBuildOre[k].sprite = OreSprite(from);   // 비용: 내는 광물
        hbBuildOre[k].enabled = hbBuildOre[k].sprite != null;
    }

    string HbConvInfo(int from)
    {
        int to = from + 1;
        string head = BoldFor(hbBuildInfo, OreShort(from) + " → " + OreShort(to) + " 변환") + "  <color=" + HbHolo.TxtSub + ">"
                    + Balance.OreName[from] + " " + Balance.ConvertRatio + "개를 " + Balance.OreName[to] + " 1개로 바꿉니다 · 남아도는 광물을 위 광물 강화에</color>";
        if (!state.ConvertOpen(from)) return head + "\n<color=" + HbHolo.TxtLockNote + ">" + HbConvLockNote(from) + " 쓸 수 있습니다</color>";
        double gain = state.ConvertGain(from, out bool fills);
        if (gain <= 0) return head + "\n<color=" + HbHolo.TxtBad + ">" + Balance.OreName[from] + " " + Balance.ConvertRatio + "개부터 바꿀 수 있습니다</color>";
        return head + "\n<color=" + HbHolo.TxtGood + ">이번 변환  " + OreShort(from) + " " + Balance.Format(gain * Balance.ConvertRatio) + " → " + OreShort(to) + " +" + Balance.Format(gain)
             + (fills ? "  (모자란 강화 하나를 채우는 양)" : "  (바꿀 수 있는 양의 절반)") + "</color>";
    }

    void HbConvBuy(int k)
    {
        int from = k - hbUpMap.Length;
        if (!state.ConvertOpen(from))
        {
            ShowFeedback("광물 변환: " + HbConvLockNote(from) + " 쓸 수 있습니다");
            Sfx.Play("fail", 0.6f);
            HbBuildRefresh();
            return;
        }
        double gain = state.Convert(from);
        if (gain <= 0)
        {
            ShowFeedback("변환할 광물이 부족합니다: " + Balance.OreName[from] + " " + Balance.ConvertRatio + "개부터");
            Sfx.Play("fail", 0.6f);
            HbBuildRefresh();
            return;
        }
        double paid = gain * Balance.ConvertRatio;
        if (UseNewUi) HomeboundUiBridge.OnSpent(from, paid);   // 보유량 칸 아래 "-N" (강화 구매와 같은 표시)
        ShowFeedback("변환: " + OreShort(from) + " " + Balance.Format(paid) + " → " + OreShort(from + 1) + " +" + Balance.Format(gain));
        Sfx.Play("upgrade", 0.7f);
        GameLog.Write("광물 변환: " + Balance.OreName[from] + " " + paid + " → " + Balance.OreName[from + 1] + " " + gain);
        state.Save();
        HbBuildInfoFor(k);
        HbBuildRefresh();
    }

    // 칸을 한 번 누르면 고르고 설명을 보여 준다. 이미 고른 칸을 다시 누르면 강화한다 (두 번 누르기)
    void HbBuildClick(int k)
    {
        if (hbUpMap == null || k < 0 || k >= HbBuildTileCount) return;
        if (k != hbBuildSel)
        {
            hbBuildSel = k;
            HbBuildInfoFor(k);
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
            ShowFeedback(Balance.Upgrades[i].name + ": " + HbUpLockNote(i));
            Sfx.Play("fail", 0.6f);
            HbBuildRefresh();
            return;
        }
        if (state.IsMaxed(i)) { HbBuildRefresh(); return; }
        if (!state.CanBuy(i))
        {
            ShowFeedback("자원이 부족합니다");
            Sfx.Play("fail", 0.6f);
            HbBuildRefresh();
            return;
        }
        HbUpgradeBuy(k);   // 원본 구매 함수 (효과음·저장·보상 창). 끝나면 HbUpgradeSync가 다시 그린다
        HbBuildInfoFor(k);
        HbBuildRefresh();
    }

    // 위에 올리면 설명만 보인다 (선택은 바꾸지 않는다: 두 번 누르기가 올바르게 동작하도록)
    void HbBuildHover(int k)
    {
        HbBuildInfoFor(k);
    }

    void HbBuildInfoFor(int k)
    {
        if (hbBuildInfo == null || hbUpMap == null || k < 0 || k >= HbBuildTileCount) return;
        if (k >= hbUpMap.Length) { hbBuildInfo.text = HbConvInfo(k - hbUpMap.Length); return; }   // 광물 변환 칸
        int i = hbUpMap[k];
        var def = Balance.Upgrades[i];
        string extra = state.IsUnlocked(i) && !state.IsMaxed(i) ? state.EffectPreview(i) : null;
        hbBuildInfo.text = BoldFor(hbBuildInfo, def.name) + "  <color=" + HbHolo.TxtSub + ">" + def.desc + "</color>"
                         + (extra != null ? "\n<color=" + HbHolo.TxtGood + ">효과  " + extra + "</color>" : "");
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
            HbBuildInfoFor(hbBuildSel);
            Sfx.Play("ui_move", 0.6f);
            HbBuildRefresh();
        }
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) HbBuildBuy(hbBuildSel);
    }

    // "자동 생산  지금 1분에 +N" / "갈림길  큰 화물칸 · — · —"
    string HbBuildStatusLine()
    {
        double perMin = state.DrillPerMinute * state.BaseCount;
        string prod = perMin > 0
            ? "<color=" + HbHolo.TxtSub + ">자동 생산</color>  지금 1분에 <color=" + HbHolo.TxtGood + ">+" + Balance.Format(perMin) + "</color>  <size=15><color=" + HbHolo.TxtSub + ">(기지 " + state.BaseCount + "곳)</color></size>"
            : "<color=" + HbHolo.TxtSub + ">자동 생산  시추 설비를 강화하면 기지가 스스로 캡니다</color>";
        return prod + "\n<color=" + HbHolo.TxtSub + ">갈림길</color>  " + ForkSummary();
    }
}
