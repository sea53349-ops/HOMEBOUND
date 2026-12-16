using UnityEngine;
using UnityEngine.UI;

// 첫 화면 재구성 + 로딩 화면
//  - 로딩 화면: 게임을 켜면 에셋을 다 읽을 때까지 보인다. 배경(loading_bg), 작은 로고, 얇은 진행 바, 퍼센트, NOVA 팁.
//    다 읽으면 0.6초 동안 서서히 사라지며 타이틀이 드러난다.
//  - 타이틀: 오른쪽에 장면이 있는 키 아트(title_keyart_v2), 왼쪽은 어둡게 깔아 로고·메뉴를 왼쪽 세로로 둔다.
//    배경은 아주 천천히 확대·이동한다 (켄 번스). 아래쪽에 조작 안내와 버전.
public partial class GameManager
{
    GameObject loadingPanel;
    CanvasGroup loadingGroup;
    Image loadingBar;
    Text loadingPct, loadingTip;
    float loadingFadeT = -1f;
    float loadingTipT;
    int loadingTipIdx;
    RectTransform titleBgRt;

    // 로딩 팁: 두 문장까지. 0~3번과 11번은 키 이름이 들어 있어 HbInput.cs HbLoadingTip이 바꾼 키로 다시 적는다 (번호를 바꾸면 거기도 함께)
    static readonly string[] LoadingTips =
    {
        "E 스캔으로 숨은 광물을 찾아요. 한 번 찾은 광물은 계속 보여요.",
        "'광역 채굴'을 사 두면 R로 주변 광물을 한꺼번에 캘 수 있어요.",
        "화물칸이 차면 기지로 돌아가 F로 제출해요. 드론이 있으면 밖에서도 돼요.",
        "강화 창은 방향키나 마우스 휠로 고르고, Enter나 클릭으로 강화해요.",
        "크리스탈 행성에선 찾은 광물이 잠깐만 보여요. 보일 때 얼른 캐요.",           // CrystalRule.cs
        "캐낸 매장지는 시간이 지나면 다시 자라요. 다시 자란 곳은 다시 스캔해야 보여요.",   // Prestige.cs
        "화물칸·정제·시추 강화는 10레벨마다 효과가 두 배로 뛰어요.",   // GameState.Milestone을 곱하는 세 가지 (채집 증폭은 이제 레벨마다 +25%라 빠졌다). 1회차 최대 Lv8이라 2회차부터
        "항성 데이터는 다음 탐사 전체를 강하게 해요. 많이 캘수록 많이 받아요.",
        "탐사를 거듭할수록 광물이 단단해지지만 한 곳에서 나오는 양도 늘어요. 채굴 팔을 미리 올려 두세요.",   // Balance.RunHardness, BaseYield
        "기지·탐사선 강화를 1·2·3번째로 할 때마다 갈림길을 골라요. 고른 길은 그 탐사 동안 유지돼요.",   // GameState.ForkStep
        "지구까지 가는 길은 멀어요. 그래도 연료는 거짓말을 안 해요.",
        "E 스캔으로 숨은 광물을 찾아요. 찾은 광물은 계속 보이지만 크리스탈 행성에선 금방 숨어요.",   // 0번의 크리스탈 숨김 뒤 판 (CrystalRule.cs)
    };
    // 팁마다 보여 줄 최소 회차 (LoadingTips와 같은 순서). 세이브 칸 가운데 가장 앞선 회차와 비교해, 아직 겪지 않은 규칙은 미리 말하지 않는다.
    // 크리스탈 숨김·항성 데이터·단단해지는 광물은 2회차부터(Balance.CrystalHideFromRun), 광역 채굴은 3회차부터(강화 minExpedition).
    // 매장지는 1회차부터 다시 자란다(Prestige.ScheduleRegrow). 10레벨 두 배는 1회차 최대가 Lv8이라 2회차부터(Balance.RunLevelCap)
    static readonly int[] LoadingTipMinRun = { 1, 3, 1, 1, Balance.CrystalHideFromRun, 1, 2, 2, 2, 1, 1, Balance.CrystalHideFromRun };
    // 팁마다 보여 줄 최대 회차 (0 = 끝까지). 0번 "한 번 찾은 광물은 계속 보여요"는 크리스탈 숨김 규칙 전까지만, 그 뒤는 11번이 맡는다
    static readonly int[] LoadingTipMaxRun = { Balance.CrystalHideFromRun - 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
    int loadingTipRun = 1;   // 로딩 화면을 만들 때 세이브 칸에서 읽는다

    // 세이브 칸 가운데 가장 앞선 회차 (세이브가 없으면 1). 로딩 화면은 칸을 고르기 전에 뜨므로 파일을 직접 읽는다
    static int LoadingTipRunFromSaves()
    {
        int best = 1;
        for (int s = 1; s <= GameState.SlotCount; s++)
        {
            try
            {
                string p = GameState.SlotPath(s);
                if (!System.IO.File.Exists(p)) p += ".bak";
                if (!System.IO.File.Exists(p)) continue;
                var d = JsonUtility.FromJson<SaveData>(System.IO.File.ReadAllText(p));
                if (d != null) best = Mathf.Max(best, d.expedition);
            }
            catch (System.Exception) { }   // 읽지 못한 칸은 건너뛴다 (팁만 고르는 데 쓴다)
        }
        return best;
    }

    // 이 회차에 보여 줄 팁인가 (LoadingTipMinRun ~ LoadingTipMaxRun)
    static bool LoadingTipFits(int i, int run)
    {
        if (i < LoadingTipMinRun.Length && LoadingTipMinRun[i] > run) return false;
        if (i < LoadingTipMaxRun.Length && LoadingTipMaxRun[i] > 0 && LoadingTipMaxRun[i] < run) return false;
        return true;
    }

    // from 다음부터 지금 회차에 보여 줄 수 있는 팁 번호 (한 바퀴 돌아 없으면 0)
    int NextLoadingTip(int from)
    {
        int n = LoadingTips.Length;
        for (int k = 1; k <= n; k++)
        {
            int i = ((from + k) % n + n) % n;
            if (LoadingTipFits(i, loadingTipRun)) return i;
        }
        return 0;
    }

    // 타이틀 화면 (BuildMenus에서 부른다). 메뉴 버튼은 BuildMenus가 menuParent 아래에 만든다.
    Transform BuildTitleLayout(Transform canvas)
    {
        titlePanel = MakeScreen(canvas, new Color(0.01f, 0.02f, 0.05f, 1f));
        titlePanel.GetComponent<Image>().raycastTarget = true;

        // 배경 키 아트 (새 그림이 없으면 기본 그림)
        var art = LoadSpriteCached("Art/UI/title_keyart_v2.png");
        bool newArt = art != null;
        if (art == null) art = LoadSpriteCached("Art/UI/title_keyart.png");
        if (art != null)
        {
            var bgGo = new GameObject("TitleArt", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(titlePanel.transform, false);
            var bg = bgGo.GetComponent<Image>();
            bg.sprite = art;
            bg.raycastTarget = false;
            titleBgRt = bg.rectTransform;
            Stretch(titleBgRt);
        }

        // 왼쪽을 어둡게: 왼쪽 끝 진하게 → 화면 가운데쯤 투명 (메뉴 글자가 또렷하게)
        var shadeGo = new GameObject("TitleShade", typeof(RectTransform), typeof(RawImage));
        shadeGo.transform.SetParent(titlePanel.transform, false);
        var shade = shadeGo.GetComponent<RawImage>();
        shade.texture = HorizontalShade(newArt ? 0.82f : 0.9f);
        shade.raycastTarget = false;
        Stretch(shade.rectTransform);
        // 아래쪽도 살짝 어둡게 (안내 글자용)
        var bottom = new GameObject("TitleBottomShade", typeof(RectTransform), typeof(Image));
        bottom.transform.SetParent(titlePanel.transform, false);
        var bImg = bottom.GetComponent<Image>();
        bImg.color = new Color(0f, 0.01f, 0.03f, 0.55f);
        bImg.raycastTarget = false;
        var brt = bImg.rectTransform;
        brt.anchorMin = new Vector2(0, 0); brt.anchorMax = new Vector2(1, 0); brt.pivot = new Vector2(0.5f, 0);
        brt.anchoredPosition = Vector2.zero; brt.sizeDelta = new Vector2(0, 76);

        // 로고: 왼쪽 위
        var logo = LoadSpriteCached("Art/UI/title_logo.png");
        if (logo != null)
        {
            var logoGo = new GameObject("Logo", typeof(RectTransform), typeof(Image));
            logoGo.transform.SetParent(titlePanel.transform, false);
            var logoImg = logoGo.GetComponent<Image>();
            logoImg.sprite = logo;
            logoImg.preserveAspect = true;
            logoImg.raycastTarget = false;
            Place(logoImg.rectTransform, new Vector2(70, -70), new Vector2(760, 254), new Vector2(0f, 1f));
        }
        else
        {
            var logoText = MakeText(titlePanel.transform, 80, TextAnchor.MiddleLeft);
            logoText.text = "<b>HOMEBOUND</b>";
            AddReadable(logoText);
            Place(logoText.rectTransform, new Vector2(90, -110), new Vector2(760, 160), new Vector2(0f, 1f));
        }


        // 메뉴 자리: 왼쪽 세로
        var menu = new GameObject("TitleMenu", typeof(RectTransform), typeof(VerticalLayoutGroup));
        menu.transform.SetParent(titlePanel.transform, false);
        Place(menu.GetComponent<RectTransform>(), new Vector2(104, -400), new Vector2(360, 306), new Vector2(0f, 1f));   // 버튼 4개 (처음부터·이어하기·설정·종료)
        var mv = menu.GetComponent<VerticalLayoutGroup>();
        mv.spacing = 14;
        mv.childControlWidth = true;
        mv.childControlHeight = true;
        mv.childForceExpandWidth = true;
        mv.childForceExpandHeight = false;

        // 아래: 조작 안내(왼쪽)와 버전(오른쪽). 타이틀에서는 Esc가 하는 일이 없어 안내에서 뺐다.
        // 오른쪽 맨 아래 구석은 개발 빌드 표시가 겹치므로 글자 줄을 띠 가운데(바닥에서 조금 위)로 올렸다
        var help = MakeText(titlePanel.transform, 17, TextAnchor.MiddleLeft);
        help.text = "<color=#ffd76a>↑↓</color> <color=#9fb4c8>선택</color>     <color=#ffd76a>Enter</color> <color=#9fb4c8>확인</color>";
        AddSoftShadow(help);
        Place(help.rectTransform, new Vector2(104, 26), new Vector2(600, 32), new Vector2(0f, 0f));
        var ver = MakeText(titlePanel.transform, 16, TextAnchor.MiddleRight);
        ver.text = "<color=#7f93a8>HOMEBOUND  v" + Application.version + "</color>";
        Place(ver.rectTransform, new Vector2(-32, 26), new Vector2(300, 32), new Vector2(1f, 0f));
        // 새 UI에서는 이 셋(버튼 묶음·안내·버전)을 끄고 키트 타이틀 메뉴가 대신한다 (HbBridgeAccess.cs)
        hbTitleMenuGo = menu;
        hbTitleHelpGo = help.gameObject;
        hbTitleVerGo = ver.gameObject;

        BuildLoadingScreen(canvas);
        return menu.transform;
    }

    static Texture2D HorizontalShade(float maxAlpha)
    {
        var tex = new Texture2D(256, 1, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int x = 0; x < 256; x++)
        {
            float u = x / 255f;
            // 왼쪽 0~35% 진하게, 60%에서 투명
            float a = maxAlpha * (1f - Mathf.SmoothStep(0.3f, 0.62f, u));
            tex.SetPixel(x, 0, new Color(0.005f, 0.012f, 0.035f, a));
        }
        tex.Apply();
        return tex;
    }

    void BuildLoadingScreen(Transform canvas)
    {
        loadingPanel = MakeScreen(canvas, new Color(0.01f, 0.015f, 0.04f, 1f));
        loadingGroup = loadingPanel.AddComponent<CanvasGroup>();
        var bgSprite = LoadSpriteCached("Art/UI/loading_bg.png") ?? LoadSpriteCached("Art/UI/title_keyart.png");
        if (bgSprite != null)
        {
            var bgGo = new GameObject("LoadingArt", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(loadingPanel.transform, false);
            var bg = bgGo.GetComponent<Image>();
            bg.sprite = bgSprite;
            bg.raycastTarget = false;
            Stretch(bg.rectTransform);
        }
        // 아래쪽 띠: 진행 바 + 퍼센트 + 노바 팁
        var band = new GameObject("LoadingBand", typeof(RectTransform), typeof(Image));
        band.transform.SetParent(loadingPanel.transform, false);
        var bandImg = band.GetComponent<Image>();
        var pf = HbUiKit.HbTheme.PanelFill;
        bandImg.color = new Color(pf.r, pf.g, pf.b, 0.8f);   // 키트 패널 바탕색
        bandImg.raycastTarget = false;
        var brt = bandImg.rectTransform;
        brt.anchorMin = new Vector2(0, 0); brt.anchorMax = new Vector2(1, 0); brt.pivot = new Vector2(0.5f, 0);
        brt.anchoredPosition = Vector2.zero; brt.sizeDelta = new Vector2(0, 170);

        var logo = LoadSpriteCached("Art/UI/title_logo.png");
        if (logo != null)
        {
            var lg = new GameObject("LoadingLogo", typeof(RectTransform), typeof(Image));
            lg.transform.SetParent(loadingPanel.transform, false);
            var li = lg.GetComponent<Image>();
            li.sprite = logo; li.preserveAspect = true; li.raycastTarget = false;
            Place(li.rectTransform, new Vector2(48, -40), new Vector2(420, 140), new Vector2(0f, 1f));
        }

        // 노바 아이콘 + 팁
        var icon = LoadSpriteCached("Art/UI/nova_icon.png");
        if (icon != null)
        {
            var ig = new GameObject("LoadingNova", typeof(RectTransform), typeof(Image));
            ig.transform.SetParent(loadingPanel.transform, false);
            var ii = ig.GetComponent<Image>();
            ii.sprite = icon; ii.preserveAspect = true; ii.raycastTarget = false;
            Place(ii.rectTransform, new Vector2(60, 78), new Vector2(60, 60), new Vector2(0f, 0f));
        }
        // 본문 24px, 두 줄까지 (긴 팁은 줄바꿈). 노바 아이콘(가운데 높이 108)과 가운데를 맞춘다
        loadingTip = MakeText(loadingPanel.transform, HbUiKit.HbTheme.Px(24), TextAnchor.MiddleLeft);
        loadingTip.font = UiFont;   // 본문 글꼴 (MakeText는 24px부터 제목 글꼴을 고른다)
        loadingTip.supportRichText = true;
        loadingTip.horizontalOverflow = HorizontalWrapMode.Wrap;
        loadingTip.verticalOverflow = VerticalWrapMode.Overflow;
        loadingTip.color = HbUiKit.HbTheme.Text;
        AddReadable(loadingTip);
        Place(loadingTip.rectTransform, new Vector2(136, 72), new Vector2(1300, 72), new Vector2(0f, 0f));
        loadingTipRun = LoadingTipRunFromSaves();
        loadingTipIdx = NextLoadingTip(Random.Range(0, LoadingTips.Length) - 1);
        loadingTip.text = LoadingTipLine(loadingTipIdx);   // 새 UI: 바꾼 키 이름으로 (HbInput.cs)

        // 진행 바: 화면 폭 전체의 얇은 선
        var track = new GameObject("LoadingTrack", typeof(RectTransform), typeof(Image));
        track.transform.SetParent(loadingPanel.transform, false);
        var ti = track.GetComponent<Image>();
        ti.color = HbUiKit.HbTheme.BarBack;
        ti.raycastTarget = false;
        var trt = ti.rectTransform;
        trt.anchorMin = new Vector2(0, 0); trt.anchorMax = new Vector2(1, 0); trt.pivot = new Vector2(0.5f, 0);
        trt.offsetMin = new Vector2(60, 40); trt.offsetMax = new Vector2(-170, 46);
        var fill = new GameObject("LoadingFill", typeof(RectTransform), typeof(Image));
        fill.transform.SetParent(track.transform, false);
        loadingBar = fill.GetComponent<Image>();
        loadingBar.color = HbUiKit.HbTheme.Accent;
        loadingBar.raycastTarget = false;
        var frt = loadingBar.rectTransform;
        frt.anchorMin = Vector2.zero; frt.anchorMax = new Vector2(0f, 1f); frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;

        // 퍼센트: 칸 높이가 글자 줄 높이보다 낮으면 글자가 통째로 안 보인다
        loadingPct = MakeText(loadingPanel.transform, HbUiKit.HbTheme.Px(24), TextAnchor.MiddleRight);
        loadingPct.color = HbUiKit.HbTheme.TextDim;
        AddReadable(loadingPct);
        Place(loadingPct.rectTransform, new Vector2(-46, 22), new Vector2(110, 42), new Vector2(1f, 0f));
        loadingPanel.transform.SetAsLastSibling();
    }

    // 로딩 팁 한 줄: 말하는 이(NOVA, 키트 강조색) + 팁
    string LoadingTipLine(int i) => "<color=" + TcAccent + "><b>NOVA</b></color>  " + HbLoadingTip(i);

    // 매 프레임 (UpdateTitle에서 부른다)
    void UpdateLoadingAndTitleArt()
    {
        // 배경이 아주 천천히 확대·이동 (40초 주기)
        if (titleBgRt != null)
        {
            float t = Time.unscaledTime;
            float s = 1.04f + 0.03f * Mathf.Sin(t * 0.157f);
            titleBgRt.localScale = new Vector3(s, s, 1f);
            titleBgRt.anchoredPosition = new Vector2(-14f * Mathf.Sin(t * 0.11f), 6f * Mathf.Sin(t * 0.13f));
        }
        if (loadingPanel == null || !loadingPanel.activeSelf) return;

        float p = loadTotal > 0 ? Mathf.Clamp01((float)loadDone / loadTotal) : 0f;
        if (worldReady) p = 1f;
        if (loadingBar != null) loadingBar.rectTransform.anchorMax = new Vector2(p, 1f);
        if (loadingPct != null) loadingPct.text = Mathf.RoundToInt(p * 100f) + "%";

        loadingTipT += Time.unscaledDeltaTime;
        if (loadingTipT > 3.5f)
        {
            loadingTipT = 0f;
            loadingTipIdx = NextLoadingTip(loadingTipIdx);
            loadingTip.text = LoadingTipLine(loadingTipIdx);
        }

        // 다 읽었으면 0.5초 머문 뒤 0.6초 동안 사라진다
        if (worldReady)
        {
            if (loadingFadeT < 0f) loadingFadeT = 0f;
            loadingFadeT += Time.unscaledDeltaTime;
            float a = 1f - Mathf.Clamp01((loadingFadeT - 0.5f) / 0.6f);
            loadingGroup.alpha = a;
            loadingGroup.blocksRaycasts = a > 0.05f;
            if (a <= 0f) loadingPanel.SetActive(false);
        }
    }
}
