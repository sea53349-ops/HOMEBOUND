using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): UI 생성(BuildUI)과 UI 부품 헬퍼(MakeText·MakeButton·MakePanel·Place 등), 3D 헬퍼
public partial class GameManager
{
    // ---------- UI ----------

    void BuildUI()
    {
        var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        uiCanvas = canvas;   // 원본 UI는 모두 이 캔버스에 붙는다 (HbBridgeAccess.cs)
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        if (FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
        {
            new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.EventSystems.StandaloneInputModule));
        }

        // HUD는 한 묶음으로 켜고 끈다 (타이틀·일시정지 중에는 숨긴다)
        hud = new GameObject("HUD", typeof(RectTransform));
        hud.transform.SetParent(canvasGo.transform, false);
        Stretch(hud.GetComponent<RectTransform>());
        var H = hud.transform;

        // 좌상단 HUD: 목표(가장 크게) → 화물 → 창고(흐리게) → 행성 이동
        // 얇은 테두리 틀(16px). 글자는 틀 안쪽 여백 HudPad 안에만 놓는다.
        const float HudX = 16f, HudW = 580f, HudH = 168f, HudPad = 20f;   // 내용에 맞춰 바닥 여백을 줄였다
        const float TX = HudX + HudPad, TW = HudW - HudPad * 2f;
        hudBg = MakePanel(H, new Vector2(HudX, -16), new Vector2(HudW, HudH), new Vector2(0, 1));
        hudBg.raycastTarget = false;
        if (hudBg.sprite == null) hudBg.color = new Color(0.02f, 0.04f, 0.08f, 0.65f);

        // 목표는 최대 3줄. 길면 글자를 줄여서 틀 밖으로 나가지 않게 한다.
        stageText = MakeText(H, 22, TextAnchor.UpperLeft);
        Place(stageText.rectTransform, new Vector2(TX, -30), new Vector2(TW, 74), new Vector2(0, 1));
        stageText.lineSpacing = 1.05f;
        FitText(stageText, 14);

        // 인벤토리는 처음부터 보이고, I 키로 숨기고 다시 켠다. 아래 요소는 모두 invRoot 밑에 둔다
        invRoot = new GameObject("Inventory", typeof(RectTransform));
        invRoot.transform.SetParent(H, false);
        var invRt = invRoot.GetComponent<RectTransform>();
        invRt.anchorMin = Vector2.zero;
        invRt.anchorMax = Vector2.one;
        invRt.offsetMin = invRt.offsetMax = Vector2.zero;
        var invH = invRoot.transform;
        // 왼쪽 아래 인벤토리: 화물 게이지 + 창고 광물. 지금 가진(창고에 1개 이상) 광물은 크게, 나머지는 작게 보인다
        const float InvX = 16f, InvW = 580f, InvH = 230f;
        var invBg = MakePanel(invH, new Vector2(InvX, 16f), new Vector2(InvW, InvH), new Vector2(0, 0));
        invBg.raycastTarget = false;
        if (invBg.sprite == null) invBg.color = new Color(0.02f, 0.04f, 0.08f, 0.65f);
        const float InvTop = 16f + InvH;   // 아래쪽 기준 좌표 (앵커 0)
        var invTitle = MakeText(invH, 16, TextAnchor.MiddleLeft);
        invTitle.text = "인벤토리  <size=13><color=#9fb4c8>탐사선이 가진 광물</color></size>";
        invTitle.supportRichText = true;
        invTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
        invTitle.color = HudLabelColor;
        Place(invTitle.rectTransform, new Vector2(TX, InvTop - 34f), new Vector2(200f, 26f), new Vector2(0, 0));

        BuildCargoBar(invH, TX, TW, InvTop - 70f, 0f);   // 화물 게이지 (PlayUI.cs)
        cargoText = MakeText(invH, 18, TextAnchor.MiddleLeft);
        Place(cargoText.rectTransform, new Vector2(TX, InvTop - 70f), new Vector2(TW, 30), new Vector2(0, 0));
        FitText(cargoText, 13);

        warehouseText = MakeText(invH, 18, TextAnchor.UpperLeft);
        warehouseText.gameObject.SetActive(false);   // 창고는 아래 인벤토리 칸으로 보여 준다

        const float OreIconSmall = 34f;
        float oreStep = TW / Balance.OreName.Length;
        float oreRowY = InvTop - 150f;
        oreStepW = oreStep;
        oreIcon = new Sprite[Balance.OreName.Length];
        oreIconImg = new Image[Balance.OreName.Length];
        oreCellX = new float[Balance.OreName.Length];
        oreAmtText = new Text[Balance.OreName.Length];
        oreWhText = new Text[Balance.OreName.Length];
        for (int k = 0; k < Balance.OreName.Length; k++)
        {
            float x = TX + k * oreStep;
            oreCellX[k] = x;
            oreIcon[k] = LoadSpriteCached("Art/UI/ore_icon_" + k + ".png");
            if (oreIcon[k] != null)
            {
                var ic = new GameObject("OreIcon" + k, typeof(RectTransform), typeof(Image));
                ic.transform.SetParent(invH, false);
                var im = ic.GetComponent<Image>();
                im.sprite = oreIcon[k];
                im.preserveAspect = true;
                im.raycastTarget = false;
                oreIconImg[k] = im;
                Place(ic.GetComponent<RectTransform>(), new Vector2(x, oreRowY), new Vector2(OreIconSmall, OreIconSmall), new Vector2(0, 0));
            }
            oreAmtText[k] = MakeText(invH, 18, TextAnchor.MiddleLeft);
            oreAmtText[k].color = new Color(0.5f, 0.56f, 0.64f);
            Place(oreAmtText[k].rectTransform, new Vector2(x + OreIconSmall + 8f, oreRowY), new Vector2(oreStep - OreIconSmall - 12f, 60f), new Vector2(0, 0));
            // 그 아래 작은 줄: 기지 창고에 쌓인 양 (강화 재료)
            oreWhText[k] = MakeText(invH, 15, TextAnchor.MiddleLeft);
            oreWhText[k].color = new Color(0.55f, 0.62f, 0.7f);
            Place(oreWhText[k].rectTransform, new Vector2(x, oreRowY - 44f), new Vector2(oreStep - 6f, 22f), new Vector2(0, 0));
        }

        invRoot.SetActive(true);   // 처음부터 왼쪽 아래에 보인다 (I 키로 숨기고 다시 켠다)

        // 행성 이동 목록: 열린 행성은 밝게, 현재 행성은 강조, 잠긴 행성은 흐리게
        travelText = MakeText(H, 18, TextAnchor.UpperLeft);
        travelText.gameObject.SetActive(false);   // 이동 목록은 행성 칩으로 보여 준다 (PlayUI.cs)

        BuildFuelGauge(H, TX, -110f, TW);
        BuildFuelRowText(H, TX, -110f, TW);   // 연료 글자 (PlayUI.cs)   // 스토리: 지구로 돌아갈 연료 (Story.cs)

        // 상단 중앙: 피드백 메시지 (잠깐만 뜬다). 배경 폭은 글자 길이에 맞춘다. 배경이 있으므로 글자 외곽선은 쓰지 않는다
        feedbackBg = MakePanel(H, new Vector2(0, -16), new Vector2(400, 40), new Vector2(0.5f, 1));
        feedbackText = MakeText(H, 19, TextAnchor.MiddleCenter);
        Place(feedbackText.rectTransform, new Vector2(0, -16), new Vector2(900, 40), new Vector2(0.5f, 1));
        AddSoftShadow(feedbackText);

        // 조준점: 코드로 그린 십자(가운데 점 + 짧은 네 갈래, 검은 테두리). 밝은 눈밭에서도 보인다.
        // 캘 수 있는 광물이 손 닿는 거리에 있으면 금색으로 바뀌며 살짝 커진다 (UpdateCrosshair)
        var chGo = new GameObject("Crosshair", typeof(RectTransform), typeof(Image));
        chGo.transform.SetParent(H, false);
        crosshair = chGo.GetComponent<Image>();
        crosshair.sprite = MakeCrosshairSprite(64);
        crosshair.raycastTarget = false;
        crosshair.color = CrossNormal;
        Place(crosshair.rectTransform, Vector2.zero, new Vector2(34, 34), new Vector2(0.5f, 0.5f));

        // 채굴 진행 링: 채굴하는 동안에만 조준점 둘레에 작게 차오른다 (평소에는 안 보임)
        var ringGo = new GameObject("MineRing", typeof(RectTransform), typeof(Image));
        ringGo.transform.SetParent(H, false);
        mineRing = ringGo.GetComponent<Image>();
        // 채굴 고리: Flow로 만든 황금빛 고리 이미지 (없으면 코드로 만든 고리)
        var ringSp = LoadSpriteCached("Art/VFX/fx_mine_ring_v2.png");
        mineRing.sprite = ringSp != null ? ringSp : MakeRingSprite(64, 0.78f);
        mineRing.preserveAspect = true;   // 고리가 찌그러지지 않게 원래 비율 유지
        mineRing.type = Image.Type.Filled;
        mineRing.fillMethod = Image.FillMethod.Radial360;
        mineRing.fillOrigin = (int)Image.Origin360.Top;
        mineRing.fillClockwise = true;
        mineRing.raycastTarget = false;
        mineRing.color = ringSp != null ? new Color(1f, 1f, 1f, 0.95f) : new Color(1f, 0.85f, 0.45f, 0.9f);
        Place(mineRing.rectTransform, Vector2.zero, new Vector2(46, 46), new Vector2(0.5f, 0.5f));
        mineRing.gameObject.SetActive(false);

        // 하단 신호 텍스트: 알약 배경 (내용이 없으면 숨김). 위쪽 알림과 같은 모양
        signalBg = MakePanel(H, new Vector2(0, 86), new Vector2(360, 36), new Vector2(0.5f, 0));
        signalBg.color = PillTint;
        signalBg.raycastTarget = false;
        signalText = MakeText(H, 18, TextAnchor.MiddleCenter);
        Place(signalText.rectTransform, new Vector2(0, 86), new Vector2(700, 36), new Vector2(0.5f, 0));
        AddSoftShadow(signalText);

        // Exchange.cs(광물 교환)는 남아 있지만 부르지 않는다
        BuildHazardBanner(H);    // 환경 재해 경고 띠 (Hazard.cs)
        BuildTutorial(H);        // 초반 튜토리얼 카드 (위쪽)

        SortOldHudUnderKit();
    }

    // 새 UI: 원본 캔버스(정렬 0)는 키트 HUD 캔버스(HbTheme.HudSortingOrder, -10)보다 위에 그려져, 옛 HUD 조각(재해 띠·F 안내·튜토리얼 카드 등)이
    // 새 HUD 패널 위에 겹쳤다. 옛 HUD 묶음(hud)만 따로 정렬하는 캔버스로 만들어 키트 HUD 바로 아래에 둔다.
    // 원본 캔버스 자체는 그대로 둔다: 이동 페이드·컷신 막·연구 창·로딩·세이브 칸·미지의 행성 안내는 지금처럼 키트 HUD를 덮어야 한다
    void SortOldHudUnderKit()
    {
        if (hud == null) return;
        var c = hud.GetComponent<Canvas>();
        if (c == null) c = hud.AddComponent<Canvas>();
        c.overrideSorting = true;
        c.sortingOrder = HbUiKit.HbTheme.HudSortingOrder - 1;
        if (hud.GetComponent<GraphicRaycaster>() == null) hud.AddComponent<GraphicRaycaster>();   // 하위 캔버스는 자기 레이캐스터가 있어야 클릭을 받는다 (행성 이동 목록)
    }

    static GameObject MakeScreen(Transform parent, Color c)
    {
        var go = new GameObject("Screen", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = c;
        Stretch(go.GetComponent<RectTransform>());
        return go;
    }

    static Transform MakeBox(Transform parent, Vector2 size)
    {
        var go = new GameObject("Box", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = new Color(0.04f, 0.07f, 0.12f, 0.95f);
        // 강화 창·이동 목록과 같은 홀로그램 틀 (HbHolo.cs)
        HbHolo.Skin(go.GetComponent<Image>(), 1.3f);
        Place(go.GetComponent<RectTransform>(), Vector2.zero, size, new Vector2(0.5f, 0.5f));
        var vlg = go.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(40, 40, 40, 40);
        vlg.spacing = 16;
        vlg.childAlignment = TextAnchor.MiddleCenter;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        return go.transform;
    }

    static Text MakeLabel(Transform parent, string text, int size, float height)
    {
        var t = MakeText(parent, size, TextAnchor.MiddleCenter);
        t.text = text;
        t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
        return t;
    }

    static Button MakeMenuButton(Transform parent, string label, System.Action onClick, out Text text)
    {
        var btn = MakeButton(parent, out text, 64, 28, TextAnchor.MiddleCenter);
        text.text = label;
        // 키보드로 고른 버튼이 잘 보이게 (선택 = 금색)
        var cb = btn.colors;
        cb.selectedColor = new Color(1f, 0.8f, 0.4f, 1f);
        cb.highlightedColor = new Color(0.85f, 0.92f, 1f, 1f);
        btn.colors = cb;
        var nav = btn.navigation;
        nav.mode = Navigation.Mode.Vertical;
        btn.navigation = nav;
        btn.onClick.AddListener(() => { Sfx.Play("ui_confirm"); onClick(); });
        return btn;
    }

    static void Stretch(RectTransform rt, float pad = 0)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }

    bool upPanelOpen;   // F(또는 U)로 연 강화 창. 열려 있는 동안 커서를 풀어 마우스로 칸을 누른다
    // 마우스로 누른 칸이 선택 상태로 남아 스페이스(점프)·Enter가 다시 눌러 버리지 않게 선택을 푼다
    static void ClearUiSelection()
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null) es.SetSelectedGameObject(null);
    }

    // 조준점 그림: 가운데 점 + 네 갈래 짧은 막대, 바깥에 검은 테두리 (밉맵을 만들어 작게 그려도 깨끗하다)
    static Sprite MakeCrosshairSprite(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Trilinear;
        float c = (size - 1) * 0.5f;
        float s = size / 64f;
        float dotR = 4.2f * s, t0 = 11f * s, t1 = 23f * s, hw = 2.1f * s, ol = 2.4f * s;
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - c, dy = y - c;
                float ax = Mathf.Abs(dx), ay = Mathf.Abs(dy);
                float d = Mathf.Sqrt(dx * dx + dy * dy) - dotR;           // 가운데 점
                d = Mathf.Min(d, CapsuleDist(ax, ay, t0, t1, hw));         // 좌우 막대
                d = Mathf.Min(d, CapsuleDist(ay, ax, t0, t1, hw));         // 위아래 막대
                float fill = Mathf.Clamp01(0.5f - d);                      // 안쪽 (가장자리 1px 부드럽게)
                float edge = Mathf.Clamp01(0.5f - (d - ol));               // 테두리까지
                float a = Mathf.Max(fill, edge * 0.7f);
                float v = a > 0f ? fill / a : 0f;                          // 안쪽 흰색, 테두리 검정
                byte g = (byte)(255f * v);
                px[y * size + x] = new Color32(g, g, g, (byte)(255f * a));
            }
        tex.SetPixels32(px);
        tex.Apply(true, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    // 축 위의 끝이 둥근 막대(along 방향 t0~t1, 두께 반 hw)까지의 거리
    static float CapsuleDist(float along, float across, float t0, float t1, float hw)
    {
        float qa = Mathf.Max(Mathf.Max(t0 - along, along - t1), 0f);
        return Mathf.Sqrt(qa * qa + across * across) - hw;
    }

    // 배경이 있는 글자: 무거운 외곽선 대신 옅은 그림자만 (작은 글자가 뭉개지지 않게)
    static void AddSoftShadow(Text t)
    {
        var s = t.gameObject.AddComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.55f);
        s.effectDistance = new Vector2(1.2f, -1.2f);
    }

    Image signalBg;

    // 글자를 밝은 배경에서도 읽히게: 검은 외곽선 + 그림자
    static void AddReadable(Text t)
    {
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.8f);
        o.effectDistance = new Vector2(1.5f, -1.5f);
        var s = t.gameObject.AddComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.5f);
        s.effectDistance = new Vector2(2f, -2f);
    }

    // ---------- 헬퍼 ----------

    static float Dist(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // 색별 재질은 한 번만 만들어 같이 쓴다. .material은 호출마다 새 재질을 만들고, 오브젝트를 지워도 재질은 남아 누수가 된다.
    static readonly Dictionary<Color, Material> primMats = new Dictionary<Color, Material>();

    static GameObject MakePrim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Color color, Quaternion rot)
    {
        var go = GameObject.CreatePrimitive(type);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.transform.localRotation = rot;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        var rend = go.GetComponent<Renderer>();
        if (!primMats.TryGetValue(color, out var pm) || pm == null)
        {
            pm = new Material(rend.sharedMaterial);   // 기본 재질을 복제해 색만 바꾼다 (보이는 결과는 .material과 같다)
            pm.color = color;
            primMats[color] = pm;
        }
        rend.sharedMaterial = pm;
        return go;
    }

    static void SetSize(SpriteRenderer sr, float width, float height)
    {
        if (sr.sprite == null) return;
        Vector3 nat = sr.sprite.bounds.size;
        if (nat.x <= 0 || nat.y <= 0) return;
        sr.transform.localScale = new Vector3(width / nat.x, height / nat.y, 1f);
    }

    // 한글 폰트 (모두 OFL, Assets/Resources/Fonts)
    //  본문·HUD: IBM Plex Sans KR Medium (작은 크기에서도 또렷하고 숫자가 반듯하다). 없으면 Noto Sans KR → 기본 폰트.
    //  제목·버튼·큰 글자: Do Hyeon (각진 기하학 형태라 우주 탐사 분위기에 맞다). 없으면 본문 폰트.
    static Font uiFont, headFont;
    static Font UiFont
    {
        get
        {
            if (uiFont == null) uiFont = Resources.Load<Font>("Fonts/IBMPlexSansKR-Medium");
            if (uiFont == null) uiFont = Resources.Load<Font>("Fonts/NotoSansKR-Regular");
            if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return uiFont;
        }
    }
    static Font HeadFont
    {
        get
        {
            if (headFont == null) headFont = Resources.Load<Font>("Fonts/DoHyeon-Regular");
            return headFont != null ? headFont : UiFont;
        }
    }
    const int HeadFontMinSize = 24;   // 이 크기 이상의 글자(제목·메뉴 버튼·비행 문구)는 제목 폰트로 쓴다

    static void UseHeadFont(Text t) { if (t != null) t.font = HeadFont; }

    // 글자가 칸보다 길면 minSize까지 줄여서 칸 안에 넣는다 (틀 밖으로 튀어나가지 않게)
    static void FitText(Text t, int minSize)
    {
        if (t == null) return;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.resizeTextForBestFit = true;
        t.resizeTextMaxSize = t.fontSize;
        t.resizeTextMinSize = Mathf.Min(minSize, t.fontSize);
    }

    // 얇은 테두리 틀의 9-슬라이스 크기 (Tools/make_thin_frames.ps1로 그린 이미지와 맞춘다)
    const int UiFrameBorder = 16;
    const int UiButtonBorder = 12;

    static Text MakeText(Transform parent, int size, TextAnchor anchor)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = size >= HeadFontMinSize ? HeadFont : UiFont;
        t.fontSize = size;
        t.alignment = anchor;
        t.color = Color.white;
        t.raycastTarget = false;
        return t;
    }

    // selectFx: 메뉴용 선택 연출(마우스를 올리면 선택, 선택하면 왼쪽 금색 막대). 강화 칸처럼 직접 그리는 버튼은 끈다.
    static Button MakeButton(Transform parent, out Text label, float height = 60f, int font = 20, TextAnchor align = TextAnchor.MiddleLeft, bool selectFx = true)
    {
        var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        var btnImg = go.GetComponent<Image>();
        // 홀로그램 카드 (기본 / 고르면 밝은 시안)
        var btnSprite = HbHolo.CardSprite(HbHolo.Card.Normal);
        {
            HbHolo.Sliced(btnImg, btnSprite);
            var hb = go.GetComponent<Button>();
            hb.transition = Selectable.Transition.SpriteSwap;
            var sel = HbHolo.CardSprite(HbHolo.Card.Selected);
            var ss = hb.spriteState;
            ss.highlightedSprite = selectFx ? btnSprite : sel;
            ss.selectedSprite = sel;
            ss.pressedSprite = sel;
            ss.disabledSprite = HbHolo.CardSprite(HbHolo.Card.Locked);
            hb.spriteState = ss;
        }
        go.GetComponent<LayoutElement>().preferredHeight = height;
        label = MakeText(go.transform, font, align);
        var rt = label.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(16, 4);
        rt.offsetMax = new Vector2(-16, -4);
        FitText(label, 12);

        if (selectFx)
        {
            var acc = new GameObject("SelAccent", typeof(RectTransform), typeof(Image));
            acc.transform.SetParent(go.transform, false);
            var ai = acc.GetComponent<Image>();
            ai.color = HbHolo.Cyan;
            ai.raycastTarget = false;
            var art = ai.rectTransform;
            art.anchorMin = new Vector2(0f, 0f);
            art.anchorMax = new Vector2(0f, 1f);
            art.pivot = new Vector2(0f, 0.5f);
            art.offsetMin = new Vector2(6f, 11f);
            art.offsetMax = new Vector2(10f, -11f);
            ai.enabled = false;
            var fx = go.AddComponent<UiButtonFx>();
            fx.button = go.GetComponent<Button>();
            fx.label = label;
            fx.accent = ai;
        }
        return go.GetComponent<Button>();
    }

    // 반투명 어두운 패널: 글자 뒤에 깔아 HUD를 읽기 쉽게 한다
    static Image MakePanel(Transform parent, Vector2 pos, Vector2 size, Vector2 anchor)
    {
        var go = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = new Color(0.02f, 0.04f, 0.08f, 0.55f);
        img.raycastTarget = false;
        // 큰 판은 홀로그램 틀 (강화 창·이동 목록과 같은 모양), 얇은 띠(알림 배너)는 홀로그램 카드, 작은 띠는 색 그대로
        if (size.x >= 120f && size.y >= 120f)
        {
            Place(go.GetComponent<RectTransform>(), pos, size, anchor);
            HbHolo.Skin(img, 1.3f);
            return img;
        }
        if (size.x >= 200f && size.y <= 60f) { img.sprite = HbHolo.CardSprite(HbHolo.Card.Normal); img.type = Image.Type.Sliced; img.color = Color.white; }
        Place(go.GetComponent<RectTransform>(), pos, size, anchor);
        return img;
    }

    static void Place(RectTransform rt, Vector2 pos, Vector2 size, Vector2 anchor)
    {
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static Sprite MakeGlowSprite(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float r = size / 2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - r) / r, dy = (y - r) / r;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                tex.SetPixel(x, y, new Color(1, 1, 1, a * a));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }
}
