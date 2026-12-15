using UnityEngine;
using UnityEngine.UI;
using HbUiKit;

// 탐사선 앞에서 F를 누르면 열리는 행성 이동 목록 (화면 가운데). 1~4는 행성, 5는 지구 귀환 (HandleEndingKey)
public partial class GameManager
{
    GameObject shipListRoot;
    Image[] travelRowBg;
    Image[] travelRowIcon;     // 행성 썸네일 (Art/UI/ui_planet_*.png). 잠기면 어둡게
    Image[] travelRowThumb;    // 썸네일 칸 틀
    Image[] travelRowHatch;    // 잠김 빗금
    Image[] travelRowScan;     // 지구 귀환 준비 완료일 때 주사선
    Text[] travelRowText;
    Text[] travelRowTag;       // 오른쪽 상태 표 (현재 위치 / 이동 가능 / 잠김 …)
    // 배치 (1920×1080 기준). 틀은 코드로 만든 9분할 홀로그램 패널 (HbHolo.cs).
    // 16:9 틀 그림을 세로로 늘려 깔면 줄이 그림 속 칸과 어긋나고 틀 밖으로 넘치므로 쓰지 않는다.
    const float TravelPanelW = 600f;
    const float TravelPad = 16f;
    const float TravelHeadH = 44f;
    static float TravelRowH => HbTheme.FontScale > 1.01f ? 84f : 72f;   // 글자 크기 '크게'에서는 줄을 키운다
    const float TravelRowGap = 8f;
    static float TravelTagW => 150f * HbTheme.FontScale;   // 오른쪽 상태 표 ("현재 위치", "조건 미달") 폭
    const float TravelListMaxH = 600f;   // 줄이 더 늘어나면 이 높이에서 멈추고 스크롤한다
    static readonly string[] TravelIconPaths =
    {
        "Art/UI/ui_planet_rock.png", "Art/UI/ui_planet_ice.png", "Art/UI/ui_planet_crystal.png",
        "Art/UI/ui_planet_lava.png", "Art/UI/ui_planet_earth.png",
    };
    bool travelPanelOpen;
    const float TravelPanelReach = 16f;   // 탐사선에서 이 거리를 넘어가면 목록이 닫힌다

    void BuildTravelPanel(Transform H)
    {
        int rows = Balance.Planets.Length + 1;
        float contentH = rows * TravelRowH + (rows - 1) * TravelRowGap;
        float viewH = Mathf.Min(contentH, TravelListMaxH);
        float panelH = TravelPad + TravelHeadH + TravelRowGap + viewH + TravelPad;

        var frame = HbHolo.BuildPanel(H, "TravelPanel");
        shipListRoot = frame.gameObject;
        var rt = frame.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(TravelPanelW, panelH);

        // 머리글 + 강조선
        // 제목은 제목 글꼴(원래 굵다)이라 <b>를 붙이지 않는다. 조작 안내는 한 단계 작게(SizeSmall, 예전 17px)
        var title = MakeText(shipListRoot.transform, HbTheme.Px(28), TextAnchor.MiddleLeft);
        title.supportRichText = true;
        title.text = "행성 이동   <size=" + HbTheme.SizeSmall + "><color=" + HbHolo.TxtSub + ">숫자 키로 출발 · Esc 닫기</color></size>";
        var tr = title.rectTransform;
        tr.anchorMin = new Vector2(0f, 1f); tr.anchorMax = new Vector2(1f, 1f); tr.pivot = new Vector2(0.5f, 1f);
        tr.offsetMin = new Vector2(TravelPad + 8f, -(TravelPad + TravelHeadH));
        tr.offsetMax = new Vector2(-(TravelPad + 8f), -TravelPad);
        var line = HbHolo.Line(shipListRoot.transform, "HeadLine");
        var lr = line.rectTransform;
        lr.anchorMin = new Vector2(0f, 1f); lr.anchorMax = new Vector2(1f, 1f); lr.pivot = new Vector2(0.5f, 1f);
        lr.offsetMin = new Vector2(TravelPad, -(TravelPad + TravelHeadH + 1.5f));
        lr.offsetMax = new Vector2(-TravelPad, -(TravelPad + TravelHeadH));

        // 스크롤 영역: 보이는 칸(Viewport, 가림) 안에 줄 목록(Content). 줄이 모자라면 스크롤 막대는 숨는다
        var view = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(ScrollRect));
        view.transform.SetParent(shipListRoot.transform, false);
        var vrt = view.GetComponent<RectTransform>();
        vrt.anchorMin = Vector2.zero; vrt.anchorMax = Vector2.one;
        vrt.offsetMin = new Vector2(TravelPad, TravelPad);
        vrt.offsetMax = new Vector2(-TravelPad, -(TravelPad + TravelHeadH + TravelRowGap));

        var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup));
        content.transform.SetParent(view.transform, false);
        var crt = content.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0f, 1f); crt.anchorMax = new Vector2(1f, 1f); crt.pivot = new Vector2(0.5f, 1f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = new Vector2(contentH > viewH ? -14f : 0f, contentH);   // 넘칠 때만 오른쪽 스크롤 홈 자리를 비운다
        var vlg = content.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = TravelRowGap;
        vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true; vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

        var sr = view.GetComponent<ScrollRect>();
        sr.viewport = vrt;
        sr.content = crt;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 24f;
        if (contentH > viewH)
        {
            // 시안 홀로그램 스크롤 막대 (오른쪽 홈)
            var bar = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            bar.transform.SetParent(view.transform, false);
            var brt = bar.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(1f, 0f); brt.anchorMax = new Vector2(1f, 1f); brt.pivot = new Vector2(1f, 0.5f);
            brt.sizeDelta = new Vector2(6f, 0f);
            bar.GetComponent<Image>().color = new Color(HbHolo.Cyan.r, HbHolo.Cyan.g, HbHolo.Cyan.b, 0.12f);
            var handle = HbHolo.Child(bar.transform, "Handle");
            handle.color = new Color(HbHolo.Cyan.r, HbHolo.Cyan.g, HbHolo.Cyan.b, 0.8f);
            HbHolo.Inset(handle.rectTransform, 0f);
            var sb = bar.GetComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.handleRect = handle.rectTransform;
            sb.targetGraphic = handle;
            sr.verticalScrollbar = sb;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        }

        travelRowBg = new Image[rows];
        travelRowText = new Text[rows];
        travelRowTag = new Text[rows];
        travelRowIcon = new Image[rows];
        travelRowThumb = new Image[rows];
        travelRowHatch = new Image[rows];
        travelRowScan = new Image[rows];
        for (int k = 0; k < rows; k++)
        {
            var row = new GameObject("Row" + k, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            row.transform.SetParent(content.transform, false);
            var le = row.GetComponent<LayoutElement>();
            le.preferredHeight = TravelRowH;
            le.minHeight = TravelRowH;
            travelRowBg[k] = row.GetComponent<Image>();
            HbHolo.Sliced(travelRowBg[k], HbHolo.CardSprite(HbHolo.Card.Normal));
            travelRowBg[k].raycastTarget = false;

            travelRowHatch[k] = HbHolo.Overlay(row.transform, "Hatch", HbHolo.Hatch(), new Color(0.85f, 0.62f, 0.25f, 0.07f));
            travelRowScan[k] = HbHolo.Overlay(row.transform, "Scan", HbHolo.Scan(), new Color(HbHolo.Cyan.r, HbHolo.Cyan.g, HbHolo.Cyan.b, 0.08f));
            travelRowScan[k].gameObject.AddComponent<HbHoloPulse>();

            // 키캡 (숫자)
            var key = new GameObject("Keycap", typeof(RectTransform), typeof(Image));
            key.transform.SetParent(row.transform, false);
            var ki = key.GetComponent<Image>();
            ki.sprite = KeycapSprite();
            ki.raycastTarget = false;
            PlaceRect(ki.rectTransform, new Vector2(12f, 0f), new Vector2(30f, 34f), new Vector2(0f, 0.5f));
            var kt = MakeText(key.transform, HbTheme.Px(22), TextAnchor.MiddleCenter);
            kt.text = k < rows - 1 ? (k + 1).ToString() : EndingKeyNumber.ToString();
            kt.color = new Color(0.12f, 0.14f, 0.18f);
            kt.fontStyle = FontStyle.Bold;
            var ktr = kt.rectTransform;
            ktr.anchorMin = Vector2.zero;
            ktr.anchorMax = Vector2.one;
            ktr.offsetMin = new Vector2(0f, 2f);
            ktr.offsetMax = Vector2.zero;

            // 행성 썸네일 칸 + 그림
            var th = HbHolo.Child(row.transform, "Thumb");
            HbHolo.Sliced(th, HbHolo.Slot());
            PlaceRect(th.rectTransform, new Vector2(52f, 0f), new Vector2(58f, 58f), new Vector2(0f, 0.5f));
            travelRowThumb[k] = th;
            var ii = HbHolo.Child(th.transform, "Planet");
            ii.preserveAspect = true;
            ii.sprite = LoadSpriteCached(TravelIconPaths[Mathf.Min(k, TravelIconPaths.Length - 1)]);
            ii.enabled = ii.sprite != null;
            HbHolo.Inset(ii.rectTransform, 5f);
            travelRowIcon[k] = ii;

            // 이름 (가운데 왼쪽), 상태 표 (오른쪽)
            travelRowText[k] = MakeText(row.transform, HbTheme.Px(26), TextAnchor.MiddleLeft);
            travelRowText[k].verticalOverflow = VerticalWrapMode.Overflow;   // 두 줄(이름 + 귀환 안내)이 줄 높이에 딱 맞아도 통째로 사라지지 않게
            travelRowText[k].supportRichText = true;
            var trt = travelRowText[k].rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(124f, 0f);
            trt.offsetMax = new Vector2(-(TravelTagW + 24f), 0f);
            travelRowTag[k] = MakeText(row.transform, HbTheme.Px(24), TextAnchor.MiddleRight);
            travelRowTag[k].supportRichText = true;
            travelRowTag[k].font = UiFont;   // 상태 표는 본문 글꼴 (24px라 MakeText가 제목 글꼴을 고른다)
            PlaceRect(travelRowTag[k].rectTransform, new Vector2(-16f, 0f), new Vector2(TravelTagW, 34f * HbTheme.FontScale), new Vector2(1f, 0.5f));
        }
        shipListRoot.SetActive(false);
    }

    // 글자 크기 설정이 바뀌었다 (HbMenus.cs HbFontChanged): 같은 자리에 새 크기로 다시 만든다
    void RebuildTravelPanel()
    {
        if (shipListRoot == null) return;
        var parent = shipListRoot.transform.parent;
        int index = shipListRoot.transform.GetSiblingIndex();
        Destroy(shipListRoot);
        shipListRoot = null;
        BuildTravelPanel(parent);
        shipListRoot.transform.SetSiblingIndex(index);
    }

    void ToggleTravelPanel()
    {
        travelPanelOpen = !travelPanelOpen;
        Sfx.Play("ui_move", 0.6f);
    }

    // 목록 표시·자동 닫기 (기지로 가거나, 이동 중이거나, 탐사선에서 멀어지면 닫는다)
    void UpdateTravelPanel()
    {
        if (shipListRoot == null) return;
        if (travelPanelOpen && (traveling || endingFlight || mode != Mode.Planet || parkedProbe == null || probe == null
                                || Dist(probe.position, parkedProbe.transform.position) > TravelPanelReach))
            travelPanelOpen = false;
        if (shipListRoot.activeSelf != travelPanelOpen) shipListRoot.SetActive(travelPanelOpen);
        if (!travelPanelOpen) return;

        int n = travelRowText.Length;
        for (int p = 0; p < n - 1; p++)
        {
            string name = Balance.Planets[p].name.Replace(" 행성", "");
            if (p == planetIndex)
                TravelRowLook(p, HbHolo.Card.Maxed, "#fff2c2", name, "<color=" + HbHolo.TxtGold + "><b>현재 위치</b></color>", false);
            else if (state.IsPlanetUnlocked(p))
                TravelRowLook(p, HbHolo.Card.Normal, HbHolo.TxtMain, name, "<color=" + HbHolo.TxtGood + ">이동 가능</color>", false);
            else
                TravelRowLook(p, HbHolo.Card.Locked, HbHolo.TxtDim, "???", "<color=" + HbHolo.TxtLockNote + ">잠김</color>", true);
        }
        bool ready = EndingReady();
        int last = n - 1;
        // 준비가 끝나면 이름 아래에 다음 탐사 비용 배율과 지금 살 수 있는 강화 수를 적는다 (귀환하면 창고가 비워진다)
        if (ready) TravelRowLook(last, HbHolo.Card.Selected, HbHolo.TxtMain, "지구 귀환", "<color=" + HbHolo.TxtGood + "><b>준비 완료</b></color>", false, ReturnRowNote());
        else TravelRowLook(last, HbHolo.Card.Locked, HbHolo.TxtDim, "지구 귀환", "<color=" + HbHolo.TxtLockNote + ">조건 미달</color>", true);
    }

    // 줄 하나의 모양: 카드 상태, 글자, 상태 표, 썸네일 밝기. 바뀐 것만 다시 넣는다 (매 프레임 불린다). sub: 이름 아래 작은 글 (없으면 한 줄)
    void TravelRowLook(int k, HbHolo.Card look, string nameColor, string name, string tag, bool dark, string sub = null)
    {
        var sp = HbHolo.CardSprite(look);
        if (travelRowBg[k].sprite != sp) travelRowBg[k].sprite = sp;
        bool hatch = look == HbHolo.Card.Locked, scan = look == HbHolo.Card.Selected;
        if (travelRowHatch[k].gameObject.activeSelf != hatch) travelRowHatch[k].gameObject.SetActive(hatch);
        if (travelRowScan[k].gameObject.activeSelf != scan) travelRowScan[k].gameObject.SetActive(scan);
        string s = "<color=" + nameColor + ">" + BoldFor(travelRowText[k], name) + "</color>";
        if (!string.IsNullOrEmpty(sub)) s += "\n<size=" + HbTheme.SizeSmall + "><color=" + HbHolo.TxtSub + ">" + sub + "</color></size>";
        if (travelRowText[k].text != s) travelRowText[k].text = s;
        if (travelRowTag[k].text != tag) travelRowTag[k].text = tag;
        travelRowIcon[k].color = dark ? new Color(0.25f, 0.27f, 0.32f, 1f) : Color.white;
        travelRowThumb[k].color = dark ? new Color(0.55f, 0.55f, 0.62f, 1f) : Color.white;
    }
}
