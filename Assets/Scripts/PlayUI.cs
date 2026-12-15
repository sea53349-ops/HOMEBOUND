using UnityEngine;
using UnityEngine.UI;

// 플레이 화면 UI 다듬기
//  - 강화 창: 칸마다 [아이콘] 이름 Lv … [광물 아이콘 + 비용], 아래에 레벨 게이지(칸 하나 = 레벨 하나, 목표 레벨 칸은 호박색)
//  - 강화 창: 고른 칸만 펼쳐 설명·효과·추가 재료를 보여 준다 (모든 칸에 설명을 넣으면 글자가 잘리고 작아진다)
//  - 강화 창: 고른 칸은 밝은 청록 바탕 + 왼쪽 금색 막대, 구매하면 칸이 잠깐 튀어 오른다
//  - 화물: 왼쪽 위 HUD의 화물 줄 뒤에 채움 게이지 (가득 차면 주황)
public partial class GameManager
{
    const int MaxLevelCells = 20;
    const float PulseTime = 0.35f;
    static readonly Color CellEmpty = new Color(0.13f, 0.18f, 0.26f, 0.9f);
    static readonly Color CellFill = new Color(0.45f, 0.9f, 1f, 1f);
    static readonly Color CellGoal = new Color(1f, 0.8f, 0.35f, 0.9f);
    static readonly Color CargoFillNormal = new Color(0.25f, 0.72f, 0.95f, 0.55f);
    static readonly Color CargoFillFull = new Color(1f, 0.6f, 0.3f, 0.6f);
    static readonly Color HudLabelColor = new Color(0.62f, 0.91f, 1f);   // 왼쪽 위 줄 이름(화물·창고·연료) 색

    // 강화 창 치수 (1920x1080 기준). 글자 칸 높이는 글자 크기의 1.6배 이상으로 둔다 (본문 폰트는 줄 높이가 커서 낮으면 글자가 통째로 안 보인다)
    const float UpPanelW = 1200f;   // 화면 가운데 전체 강화 창 (탐사선·기지 두 묶음을 나란히)
    const float UpColGap = 24f;
    const float UpRowH = 46f;         // 접힌 칸
    const float UpRowOpenH = 142f;    // 고른 칸의 처음 높이 (설명 글이 정해지면 FitOpenRow가 글 길이에 맞춘다)
    const float UpRowOpenMax = 176f;
    const float UpDetailTop = 48f;    // 펼친 설명 위쪽 (이름·게이지 아래)
    const float UpDetailBottom = 10f;
    const float UpTextX = 54f;        // 이름·게이지 시작 (아이콘 오른쪽)
    const float UpCostW = 118f;       // 오른쪽 비용 자리

    Image[][] upLevelCells;
    GameObject[] upDecorRoot;
    Image[] upAccent, upIconImg, upBgImg;
    Text[] upDetail;
    LayoutElement[] upRowLe;
    int[] upLastLvl;
    float[] upPulse;
    int upOpenRow = -2;               // 지금 펼친 칸
    bool upPanelShown;
    Sprite upSprNormal, upSprSel;
    Image cargoFillImg;
    RectTransform cargoFillRt;

    // ---------- 화물 게이지 ----------

    void BuildCargoBar(Transform H, float x, float w, float yPos = -110f, float anchorY = 1f)
    {
        var bgGo = new GameObject("CargoBar", typeof(RectTransform), typeof(Image));
        bgGo.transform.SetParent(H, false);
        var bg = bgGo.GetComponent<Image>();
        bg.color = new Color(0.06f, 0.1f, 0.16f, 0.85f);
        bg.raycastTarget = false;
        Place(bgGo.GetComponent<RectTransform>(), new Vector2(x - 6f, yPos), new Vector2(w + 12f, 30f), new Vector2(0, anchorY));

        var fillGo = new GameObject("CargoFill", typeof(RectTransform), typeof(Image));
        fillGo.transform.SetParent(bgGo.transform, false);
        cargoFillImg = fillGo.GetComponent<Image>();
        cargoFillImg.color = CargoFillNormal;
        cargoFillImg.raycastTarget = false;
        cargoFillRt = fillGo.GetComponent<RectTransform>();
        cargoFillRt.anchorMin = Vector2.zero;
        cargoFillRt.anchorMax = new Vector2(0f, 1f);
        cargoFillRt.offsetMin = cargoFillRt.offsetMax = Vector2.zero;
    }

    void UpdateCargoBar(bool full)
    {
        if (cargoFillRt == null) return;
        double cap = state.CargoCap;
        float r = cap > 0 ? Mathf.Clamp01((float)(state.CargoTotal / cap)) : 0f;
        cargoFillRt.anchorMax = new Vector2(r, 1f);
        cargoFillImg.color = full ? CargoFillFull : CargoFillNormal;
    }

    // ---------- 강화 창 ----------

    // 맨 위 줄: 왼쪽 "강화" 제목, 오른쪽 조작 안내
    void BuildUpgradeHeader(Transform panel)
    {
        var row = new GameObject("UpHeader", typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(panel, false);
        row.GetComponent<LayoutElement>().preferredHeight = 42;

        var title = MakeText(row.transform, 26, TextAnchor.MiddleLeft);   // 제목 폰트
        title.text = "강화";
        title.color = new Color(0.93f, 0.97f, 1f);
        var trt = title.rectTransform;
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(6, 0); trt.offsetMax = new Vector2(-6, 0);

        var hint = MakeText(row.transform, 15, TextAnchor.MiddleRight);
        hint.supportRichText = true;
        hint.text = "<color=#ffd76a>↑↓</color> 선택    <color=#ffd76a>Enter</color> 강화";   // 나머지 조작은 Esc 메뉴에서 안내한다
        hint.color = new Color(0.72f, 0.8f, 0.88f);
        var hrt = hint.rectTransform;
        hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.one;
        hrt.offsetMin = new Vector2(6, 0); hrt.offsetMax = new Vector2(-8, 0);
    }

    // 묶음 제목: 탐사선 / 탐사기지
    void BuildUpgradeSectionHead(Transform panel, bool probe)
    {
        var head = MakeText(panel, 19, TextAnchor.LowerLeft);
        UseHeadFont(head);
        head.supportRichText = true;
        head.text = probe ? "<color=#9fe8ff>탐사선</color>" : "<color=#ffd76a>탐사기지</color>";
        var le = head.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = probe ? 26 : 34;   // 두 번째 묶음은 위쪽을 조금 띄운다
        var rt = head.rectTransform;
        rt.pivot = new Vector2(0f, 0.5f);
    }

    // 강화 칸 하나: [아이콘] 이름 Lv … [광물 아이콘 + 비용] / 레벨 게이지 / (고르면) 설명
    void BuildUpgradeRow(int i)
    {
        int n = Balance.Upgrades.Length;
        if (upLevelCells == null)
        {
            upLevelCells = new Image[n][];
            upDecorRoot = new GameObject[n];
            upAccent = new Image[n];
            upIconImg = new Image[n];
            upBgImg = new Image[n];
            upDetail = new Text[n];
            upRowLe = new LayoutElement[n];
            upLastLvl = new int[n];
            upPulse = new float[n];
            for (int k = 0; k < n; k++) upLastLvl[k] = -1;
            upSprNormal = LoadUiSprite("Art/UI/ui_button_fit.png", UiButtonBorder);
            upSprSel = LoadUiSprite("Art/UI/ui_button_hover_fit.png", UiButtonBorder) ?? upSprNormal;
        }

        var btn = upBtns[i];
        var bt = btn.transform;
        upRowLe[i] = btn.GetComponent<LayoutElement>();
        upBgImg[i] = btn.GetComponent<Image>();

        // 고른 칸 표시: 왼쪽 금색 막대
        var acc = new GameObject("UpAccent", typeof(RectTransform), typeof(Image));
        acc.transform.SetParent(bt, false);
        var ai = acc.GetComponent<Image>();
        ai.color = new Color(1f, 0.8f, 0.38f, 1f);
        ai.raycastTarget = false;
        var art = ai.rectTransform;
        art.anchorMin = new Vector2(0f, 0f); art.anchorMax = new Vector2(0f, 1f); art.pivot = new Vector2(0f, 0.5f);
        art.offsetMin = new Vector2(5f, 9f); art.offsetMax = new Vector2(8f, -9f);
        ai.enabled = false;
        upAccent[i] = ai;

        // 업그레이드 아이콘 (VARCO/Flow로 만든 Art/UI/icon_up_N.png). 없으면 글자만 쓴다
        var icon = LoadSpriteCached("Art/UI/icon_up_" + i + ".png");
        float left = icon != null ? UpTextX : 18f;
        if (icon != null)
        {
            var ig = new GameObject("UpIcon", typeof(RectTransform), typeof(Image));
            ig.transform.SetParent(bt, false);
            var im = ig.GetComponent<Image>();
            im.sprite = icon;
            im.preserveAspect = true;
            im.raycastTarget = false;
            var irt = im.rectTransform;
            irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(0f, 1f);
            irt.anchoredPosition = new Vector2(13f, -6f);
            irt.sizeDelta = new Vector2(34f, 34f);
            upIconImg[i] = im;
        }

        // 이름 줄 (칸 위쪽): 이름 + Lv. 오른쪽 비용 자리 앞까지만 쓴다
        var lab = upLabels[i];
        var lrt = lab.rectTransform;
        lrt.anchorMin = new Vector2(0f, 1f); lrt.anchorMax = new Vector2(1f, 1f); lrt.pivot = new Vector2(0.5f, 1f);
        lrt.offsetMin = new Vector2(left, -36f); lrt.offsetMax = new Vector2(-UpCostW, -5f);
        lab.alignment = TextAnchor.MiddleLeft;
        FitText(lab, 13);

        // 비용 (오른쪽 위): 광물 아이콘과 수량을 붙여서 오른쪽 정렬
        var costGo = new GameObject("CostRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        costGo.transform.SetParent(bt, false);
        var crt = costGo.GetComponent<RectTransform>();
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
        crt.anchoredPosition = new Vector2(-14f, -6f);
        crt.sizeDelta = new Vector2(UpCostW - 18f, 30f);
        var hl = costGo.GetComponent<HorizontalLayoutGroup>();
        hl.spacing = 5;
        hl.childAlignment = TextAnchor.MiddleRight;
        hl.childControlWidth = true;
        hl.childControlHeight = true;
        hl.childForceExpandWidth = false;
        hl.childForceExpandHeight = false;

        var icGo = new GameObject("CostIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        icGo.transform.SetParent(costGo.transform, false);
        upCostIcon[i] = icGo.GetComponent<Image>();
        upCostIcon[i].preserveAspect = true;
        upCostIcon[i].raycastTarget = false;
        var ile = icGo.GetComponent<LayoutElement>();
        ile.preferredWidth = 24; ile.preferredHeight = 24;

        upCostText[i] = MakeText(costGo.transform, 18, TextAnchor.MiddleRight);
        upCostText[i].fontStyle = FontStyle.Bold;

        // 레벨 게이지: 칸 하나가 레벨 하나 (최대 20칸). 이름 바로 아래에 고정한다 (칸이 펼쳐져도 게이지가 아래로 뛰지 않게)
        var root = new GameObject("LevelBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        root.transform.SetParent(bt, false);
        var rt = root.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0.5f, 1f);
        rt.offsetMin = new Vector2(left, -UpRowH + 7f); rt.offsetMax = new Vector2(-UpCostW, -UpRowH + 12f);
        var lg = root.GetComponent<HorizontalLayoutGroup>();
        lg.spacing = 2f;
        lg.childControlWidth = true;
        lg.childControlHeight = true;
        lg.childForceExpandWidth = true;
        lg.childForceExpandHeight = true;
        upDecorRoot[i] = root;

        int cells = Mathf.Clamp(Balance.Upgrades[i].maxLevel, 1, MaxLevelCells);
        upLevelCells[i] = new Image[cells];
        for (int c = 0; c < cells; c++)
        {
            var g = new GameObject("Cell" + c, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            g.transform.SetParent(root.transform, false);
            var im = g.GetComponent<Image>();
            im.raycastTarget = false;
            im.color = CellEmpty;
            g.GetComponent<LayoutElement>().flexibleWidth = 1f;
            upLevelCells[i][c] = im;
        }

        // 펼친 설명 (고른 칸에서만): 게이지 아래부터 칸 끝까지
        var det = MakeText(bt, 15, TextAnchor.UpperLeft);
        det.supportRichText = true;
        det.color = new Color(0.8f, 0.86f, 0.92f);
        det.lineSpacing = 1.05f;
        var drt = det.rectTransform;
        drt.anchorMin = new Vector2(0f, 0f); drt.anchorMax = new Vector2(1f, 1f);
        drt.offsetMin = new Vector2(left, UpDetailBottom); drt.offsetMax = new Vector2(-16f, -UpDetailTop);
        FitText(det, 12);
        det.gameObject.SetActive(false);
        upDetail[i] = det;
    }

    // 매 프레임 (강화 창이 보일 때만): 칸 높이·바탕·글자·비용·게이지
    void UpdateUpgradeRows(bool visible, bool textDue)
    {
        if (!visible || UseNewUi) { upPanelShown = false; return; }   // 새 UI: 옛 강화 창은 띄우지 않는다 (키트 강화 창, HbMenus.cs)
        if (!upPanelShown) { upPanelShown = true; textDue = true; }   // 창이 막 열렸으면 글자를 바로 새로 쓴다

        int n = Balance.Upgrades.Length;
        if (upOpenRow != upSel)
        {
            upOpenRow = upSel;
            for (int k = 0; k < n; k++) upRowLe[k].preferredHeight = k == upSel ? UpRowOpenH : UpRowH;
            textDue = true;
        }

        float dt = Time.deltaTime;
        for (int i = 0; i < n; i++)
        {
            var def = Balance.Upgrades[i];
            int lvl = state.Level((Balance.Up)i);
            bool sel = i == upSel;
            bool unlocked = state.IsUnlocked(i);
            bool maxed = state.IsMaxed(i);

            // 바탕: 고른 칸은 밝은 청록 + 금색 막대, 잠긴 칸은 흐리게
            var img = upBgImg[i];
            if (upSprNormal != null)
            {
                img.sprite = sel ? upSprSel : upSprNormal;
                img.color = unlocked || sel ? Color.white : new Color(1f, 1f, 1f, 0.55f);
            }
            else img.color = sel ? UpSelected : UpNormal;
            upAccent[i].enabled = sel;
            if (upIconImg[i] != null) upIconImg[i].color = unlocked ? Color.white : new Color(1f, 1f, 1f, 0.3f);
            if (upDetail[i].gameObject.activeSelf != sel) upDetail[i].gameObject.SetActive(sel);
            UpdateUpgradeDecor(i, unlocked, lvl, dt);
            upBtns[i].interactable = unlocked && state.CanBuy(i);

            var costRow = upCostText[i].transform.parent.gameObject;
            if (!unlocked)
            {
                if (costRow.activeSelf) costRow.SetActive(false);
                if (textDue)
                {
                    bool byRun = !state.IsOpenInRun(i);   // 회차가 모자라 잠긴 강화 (광역 채굴: 3회차부터)
                    string req = byRun ? "마지막 탐사부터" : Balance.Upgrades[(int)def.prereq].name + " Lv " + def.prereqLevel;
                    upLabels[i].text = "<color=#ffffff73><b>" + def.name + "</b>  <size=14>잠김 · " + req + "</size></color>";
                    if (sel) { upDetail[i].text = "<color=#ffb36b>" + req + (byRun ? " 열립니다" : " 이상이 되면 열립니다") + "</color>\n" + ShortDesc(def.desc); FitOpenRow(i); }
                }
                continue;
            }

            if (textDue)
            {
                // 무한 강화의 목표는 회차마다 3레벨씩 오른다 (1회차 목표를 그대로 보이면 2회차부터 '무한'으로 잘못 보인다)
                int goalLv = state.GoalLevel(i);
                int maxLv = state.MaxLevelNow(i);
                string lvText = !def.infinite ? lvl + " / " + maxLv
                              : lvl >= goalLv ? lvl + "  <color=#ffd76a>무한</color>"
                              : lvl + " / 목표 " + goalLv;
                upLabels[i].text = "<b>" + def.name + "</b>  <size=14><color=#9fb4c8>Lv " + lvText + "</color></size>";
                if (sel)
                {
                    string pv = maxed ? null : state.EffectPreview(i);
                    upDetail[i].text = ShortDesc(def.desc)
                        + (pv != null ? "\n<color=#8ff0c8>효과  " + pv + "</color>" : "")
                        + (!maxed && state.IsOverGoal(i) ? "\n<color=#ffb36b>목표를 넘은 레벨: 비용 ×" + Balance.Format(System.Math.Pow(Balance.OverGoalCostMul, lvl - goalLv + 1)) + "</color>" : "")
                        + (state.NeedsUpper(i) ? "\n<color=#ffd76a>다음 레벨: " + Balance.OreName[state.UpperOre(i)] + " " + Balance.UpperAmount + "개 추가 필요</color>" : "");
                    FitOpenRow(i);
                }
            }

            if (!costRow.activeSelf) costRow.SetActive(true);
            if (maxed)
            {
                upCostIcon[i].gameObject.SetActive(false);
                upCostText[i].color = new Color(1f, 0.84f, 0.42f);
                if (textDue) upCostText[i].text = "최대";
            }
            else
            {
                bool can = state.CanBuy(i);
                int ore = state.CostOre(i);
                var icon = oreIcon != null && ore < oreIcon.Length ? oreIcon[ore] : null;
                upCostIcon[i].gameObject.SetActive(icon != null);
                upCostIcon[i].sprite = icon;
                upCostText[i].color = can ? new Color(0.62f, 0.9f, 1f) : new Color(1f, 0.48f, 0.42f);   // 살 수 있으면 하늘색, 모자라면 빨강
                // 아이콘이 없으면 광물 이름을 글로 보인다 (창고와 같은 대체 방식)
                if (textDue) upCostText[i].text = (icon != null ? "" : Balance.OreName[ore] + " ") + Balance.Format(state.Cost(i));
            }
        }
    }

    // 펼친 칸 높이를 설명 글 길이에 맞춘다 (한 줄짜리 설명인데 칸 아래가 크게 비어 보였다)
    void FitOpenRow(int i)
    {
        var det = upDetail[i];
        float rowW = ((RectTransform)upBtns[i].transform).rect.width;
        if (rowW < 1f) rowW = (UpPanelW - UpColGap) * 0.5f - 24f;   // 아직 배치 전이면 한 칸의 너비
        float left = upIconImg[i] != null ? UpTextX : 18f;
        var st = det.GetGenerationSettings(new Vector2(rowW - left - 16f, 0f));
        st.resizeTextForBestFit = false;
        st.fontSize = det.fontSize;
        float h = det.cachedTextGeneratorForLayout.GetPreferredHeight(det.text ?? "", st) / Mathf.Max(0.01f, det.pixelsPerUnit);
        upRowLe[i].preferredHeight = Mathf.Clamp(Mathf.Ceil(h) + UpDetailTop + UpDetailBottom + 4f, UpRowH + 30f, UpRowOpenMax);
    }

    // 설명 앞의 [기지] [탐사선] 표시는 묶음 제목과 겹치므로 뺀다
    static string ShortDesc(string desc)
    {
        if (!string.IsNullOrEmpty(desc) && desc[0] == '[')
        {
            int end = desc.IndexOf("] ");
            if (end > 0) return desc.Substring(end + 2);
        }
        return desc;
    }

    // 레벨 게이지 칸 색과 구매 펄스
    void UpdateUpgradeDecor(int i, bool unlocked, int lvl, float dt)
    {
        if (upLevelCells == null || upLevelCells[i] == null) return;
        if (upDecorRoot[i].activeSelf != unlocked) upDecorRoot[i].SetActive(unlocked);

        // 레벨이 올랐으면 칸이 잠깐 커졌다 돌아온다
        if (upLastLvl[i] >= 0 && lvl > upLastLvl[i]) upPulse[i] = PulseTime;
        upLastLvl[i] = lvl;
        var brt = upBtns[i].GetComponent<RectTransform>();
        if (upPulse[i] > 0f)
        {
            upPulse[i] = Mathf.Max(0f, upPulse[i] - dt);
            float k = upPulse[i] / PulseTime;
            brt.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin(k * Mathf.PI));
        }
        else if (brt.localScale != Vector3.one) brt.localScale = Vector3.one;

        if (!unlocked) return;
        var cellsArr = upLevelCells[i];
        int goal = Mathf.Min(state.GoalLevel(i), cellsArr.Length);
        for (int c = 0; c < cellsArr.Length; c++)
        {
            bool filled = c < lvl;
            cellsArr[c].color = filled ? CellFill : (c == goal - 1 ? CellGoal : CellEmpty);
        }
    }

    static Sprite keycapSprite;

    // 키보드 키캡: 밝은 윗면 + 아래쪽 두꺼운 옆면 + 둥근 모서리 (코드로 그린다)
    static Sprite KeycapSprite()
    {
        if (keycapSprite != null) return keycapSprite;
        const int W = 48, H = 52, R = 9, side = 6;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "Keycap", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                // 전체 키 몸통 (둥근 사각형) 안인지: 가장자리 1px은 부드럽게
                float a = RoundRectAlpha(x, y, 0, 0, W, H, R);
                if (a <= 0f) { px[y * W + x] = new Color32(0, 0, 0, 0); continue; }
                Color c;
                float top = RoundRectAlpha(x, y, 2, side, W - 2, H - 1, R - 2);   // 윗면 (아래로 side만큼 올라가 있다)
                if (top > 0f)
                {
                    // 윗면: 위가 조금 더 밝은 은은한 그라데이션
                    float g = Mathf.Lerp(0.82f, 0.95f, (y - side) / (float)(H - side));
                    c = Color.Lerp(new Color(0.55f, 0.6f, 0.68f), new Color(g, g + 0.01f, g + 0.03f), top);
                }
                else c = new Color(0.5f, 0.55f, 0.63f);   // 옆면·테두리
                if (y < side) c *= 0.8f;                    // 아래 옆면은 더 어둡게
                c.a = a;
                px[y * W + x] = c;
            }
        tex.SetPixels32(px);
        tex.Apply();
        keycapSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        return keycapSprite;
    }

    static float RoundRectAlpha(int x, int y, int x0, int y0, int x1, int y1, int r)
    {
        float px = x + 0.5f, py = y + 0.5f;
        float cx = Mathf.Clamp(px, x0 + r, x1 - r), cy = Mathf.Clamp(py, y0 + r, y1 - r);
        float d = Vector2.Distance(new Vector2(px, py), new Vector2(cx, cy));
        if (px < x0 || px > x1 || py < y0 || py > y1) return 0f;
        return Mathf.Clamp01(r - d + 0.5f);
    }

    // ---------- 연료 줄 글자 (라벨 · 퍼센트) ----------

    Text fuelRowLabel, fuelRowPct;

    void BuildFuelRowText(Transform H, float x, float y, float w)
    {
        // 화물 글자와 같은 방식(같은 크기·정렬·높이)으로 만든다
        fuelRowLabel = MakeText(H, 18, TextAnchor.MiddleLeft);
        Place(fuelRowLabel.rectTransform, new Vector2(x, y + 4f), new Vector2(60, 30), new Vector2(0, 1));
        fuelRowPct = MakeText(H, 18, TextAnchor.MiddleRight);
        Place(fuelRowPct.rectTransform, new Vector2(x + w - 66f, y + 4f), new Vector2(66, 30), new Vector2(0, 1));
        fuelRowLabel.transform.SetAsLastSibling();
        fuelRowPct.transform.SetAsLastSibling();
        // Story.cs의 원래 연료 글자는 칸이 낮아 보이지 않는다. 겹쳐 그려지지 않게 끈다 (갱신 코드는 그대로 둔다)
        if (fuelLabel != null) fuelLabel.enabled = false;
        if (fuelPctText != null) fuelPctText.enabled = false;
    }

    void UpdateFuelRowText()
    {
        if (fuelRowLabel == null || UseNewUi) return;   // 새 UI: 연료 줄 글자는 꺼져 있다 (키트 HUD의 연료 칸이 대신한다, HbBridgeAccess.cs)
        bool full = fuelShown >= 99.5f;
        fuelRowLabel.text = state.Data.expedition > 1 ? "에너지" : "연료";
        fuelRowLabel.color = HudLabelColor;
        float shown = Mathf.Max(0f, fuelShown);
        fuelRowPct.text = Mathf.FloorToInt(shown) + "%";
        fuelRowPct.color = full ? new Color(1f, 0.84f, 0.42f) : Color.white;
    }
}
