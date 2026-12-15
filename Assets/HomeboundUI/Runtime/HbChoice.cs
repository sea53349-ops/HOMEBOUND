using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>고르기 화면의 카드 한 장.</summary>
    public struct HbChoiceCard
    {
        /// <summary>카드 위의 작은 글자. 예: "손으로 하는 쪽"</summary>
        public string tag;
        public string title;
        /// <summary>효과 설명. 여러 줄이어도 됩니다.</summary>
        public string body;
        /// <summary>카드 위쪽 그림 (StreamingAssets 기준 경로). 비우면 HbChoice.ResolveArt 로 찾고, 파일이 없으면 accent 색 그라데이션.</summary>
        public string art;
        /// <summary>카드 색 (그림이 없을 때의 그라데이션, 고른 카드의 테두리). a 가 0이면 테마 강조색.</summary>
        public Color accent;

        public HbChoiceCard(string title, string body, string tag = null)
        {
            this.title = title;
            this.body = body;
            this.tag = tag;
            art = null;
            accent = default(Color);
        }
    }

    /// <summary>
    /// 카드 두세 장 가운데 하나를 고르는 화면. 강화의 갈림길(HbForks)과 회차 보상(HbPerks)이 씁니다.
    /// 취소가 없습니다. 반드시 하나를 골라야 닫힙니다. 열려 있는 동안 게임 시간을 멈춥니다.
    ///
    ///   HbChoice.Show("기지 2단계", "나르는 방식을 고르세요", cards, index => { ... });
    ///
    /// 키보드: ←→ 고르기, Enter 확정. 마우스: 올리면 선택, 누르면 확정.
    /// </summary>
    public static class HbChoice
    {
        public static string HintSelect = "고르기", HintConfirm = "이걸로";
        /// <summary>true 면 열려 있는 동안 Time.timeScale 을 0으로 둡니다.</summary>
        public static bool FreezeTime = true;

        /// <summary>카드 그림·색을 게임 쪽에서 정해 주는 곳 (heading, 카드). 그림 경로를 돌려주고, accent 를 바꿔도 됩니다.</summary>
        public delegate string ArtResolver(string heading, ref HbChoiceCard card);
        public static ArtResolver ResolveArt;

        public static bool IsVisible { get { return visible; } }
        public static int Selected { get { return selected; } }
        public static int Count { get { return cards.Count; } }

        // 카드: 위쪽 그림(ArtH, 그림 4:3을 가운데 잘라 씀) + 꼬리표·제목 + 본문(340×230, 24px로 7줄). 그림을 넣으며 높이 400→556
        const float CardW = 400f, ArtInset = 8f, BodyH = 230f, Gap = 28f, MaxExtraH = 132f;
        // 그림 칸 높이: 카드가 4장(회차 보상: 연구 2 + 유물 2, 폭 1684)이면 그림을 낮춰 세로를 아낀다. 21:9처럼 세로가 짧은 화면에서 묶음을 덜 줄여 본문 글자가 작아지지 않게
        const float ArtH3 = 186f, ArtH4 = 150f;
        static float ArtH = ArtH3;
        static float BodyY { get { return ArtInset + ArtH + 114f; } }
        static float CardH0 { get { return BodyY + BodyH + 18f; } }
        // 지금 카드 높이: 본문이 7줄을 넘는 카드가 있으면 모든 카드를 함께 늘린다 (회차 보상의 연구 카드는 지금·받으면 두 줄이 길다)
        static float CardH = CardH0;
        const float HoverTime = 0.12f, HoverScale = 1.04f, PressScale = 0.95f;
        // 블록 위아래 폭 (카드 가운데 기준): 위로 안내·제목, 아래로 조작 안내
        const float AboveCard = 132f, BelowCard = 80f;
        // 아래쪽에 비워 둘 자리 (노바 말풍선: 화면 아래에서 약 260px)
        const float ReserveBottom = 270f, TopMargin = 24f;

        sealed class Card
        {
            public RectTransform rt;
            public HbPanel panel;
            public Text title;
            public RawImage art;
            public Image artShade;
            public Color accent;
            public float sel;
        }

        static RectTransform block;
        static Vector2Int fitScreen;

        static Canvas canvas;
        static CanvasGroup group;
        static readonly List<Card> cards = new List<Card>();
        static Action<int> onChosen;
        static int selected;
        static bool visible, froze;
        static float savedScale = 1f;
        static int showFrame = -1;
#if ENABLE_LEGACY_INPUT_MANAGER
        static Vector2 lastMouse;
#endif

        public static void Show(string caption, string heading, HbChoiceCard[] items, Action<int> chosen)
        {
            if (items == null || items.Length == 0) return;
            if (canvas != null) HbUI.Kill(canvas.gameObject);
            cards.Clear();
            onChosen = chosen;
            visible = true;
            selected = 0;
            showFrame = Time.frameCount;
            if (FreezeTime && !froze) { savedScale = Time.timeScale; Time.timeScale = 0f; froze = true; }

            canvas = HbUI.CreateCanvas("HbChoiceCanvas", HbTheme.MenuSortingOrder + 15);
            var root = HbUI.Rect("choice", canvas.transform);
            HbUI.Fill(root);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0f;

            // 바탕을 충분히 어둡게: 0.78이면 카드 사이 빈틈으로 밑의 HUD 안내·연구 창 글자가 읽힐 만큼 비쳤다
            var dim = HbUI.Img("dim", root, HbSprites.White, new Color(0f, 0.01f, 0.03f, 0.9f));
            HbUI.Fill(dim.rectTransform);

            ArtH = items.Length >= 4 ? ArtH4 : ArtH3;
            CardH = CardH0;
            float extraH = 0f;
            var bodies = new List<Text>();
            // 카드·안내 묶음: 화면 세로가 짧으면(21:9 등) 묶음 전체를 줄여 아래 노바 말풍선 자리를 비운다 (FitBlock)
            block = HbUI.Rect("block", root);
            HbUI.Place(block, HbUI.MC, HbUI.MC, Vector2.zero, new Vector2(10f, 10f));

            // 위쪽 안내 한 줄: 길면 두 줄로 접는다 (예전에는 1200px 한 줄이라 긴 첫 안내가 넘쳤다)
            var cap = HbUI.Label("caption", block, caption ?? "", HbTheme.SizeBody, HbTheme.Gold, TextAnchor.LowerCenter, true);
            cap.horizontalOverflow = HorizontalWrapMode.Wrap;
            cap.verticalOverflow = VerticalWrapMode.Overflow;
            HbUI.Place(cap.rectTransform, HbUI.MC, HbUI.BC, new Vector2(0f, CardH * 0.5f + 96f), new Vector2(1320f, 32f));
            var head = HbUI.Label("heading", block, heading ?? "", 44, HbTheme.Text, TextAnchor.MiddleCenter, true);
            HbUI.Place(head.rectTransform, HbUI.MC, HbUI.MC, new Vector2(0f, CardH * 0.5f + 58f), new Vector2(1400f, 56f));

            int n = items.Length;
            float totalW = n * CardW + (n - 1) * Gap;
            for (int i = 0; i < n; i++)
            {
                HbChoiceCard item = items[i];
                string artPath = item.art;
                if (ResolveArt != null)
                {
                    try { string p = ResolveArt(heading, ref item); if (string.IsNullOrEmpty(artPath)) artPath = p; }
                    catch (Exception e) { Debug.LogException(e); }
                }
                var c = new Card();
                c.accent = item.accent.a > 0.01f ? item.accent : HbTheme.Accent;
                c.panel = HbUI.Panel("card" + i, block, true, true);
                c.rt = c.panel.rt;
                HbUI.Place(c.rt, HbUI.MC, HbUI.MC, new Vector2(-totalW * 0.5f + CardW * 0.5f + i * (CardW + Gap), -10f), new Vector2(CardW, CardH));

                // 위쪽 그림 칸: 그림이 있으면 칸을 꽉 채워(가운데 잘라) 넣고, 없으면 카드 색 그라데이션
                c.art = new GameObject("art", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                c.art.transform.SetParent(c.rt, false);
                c.art.raycastTarget = false;
                HbUI.Place(c.art.rectTransform, HbUI.TC, HbUI.TC, new Vector2(0f, -ArtInset), new Vector2(CardW - 2f * ArtInset, ArtH));
                Texture2D tex = LoadArt(artPath);
                if (tex != null)
                {
                    c.art.texture = tex;
                    c.art.color = Color.white;
                    c.art.uvRect = CoverUv(tex, CardW - 2f * ArtInset, ArtH);
                }
                else
                {
                    var g = HbSprites.GradV;
                    c.art.texture = g != null ? g.texture : null;
                    c.art.color = HbUI.A(c.accent, 0.55f);
                }
                // 그림 아래쪽을 카드 바탕색으로 눌러 글자 칸과 자연스럽게 잇는다
                c.artShade = HbUI.Img("artShade", c.rt, HbSprites.GradV, HbUI.A(HbTheme.PanelFill, 0.9f));
                HbUI.Place(c.artShade.rectTransform, HbUI.TC, HbUI.TC, new Vector2(0f, -ArtInset - ArtH * 0.55f), new Vector2(CardW - 2f * ArtInset, ArtH * 0.45f));

                // 카드 번호(누를 숫자 키): 그림 위에 얹으면 그림의 밝은 부분과 겹쳐 읽히지 않았다. 그림 아래 꼬리표 줄 오른쪽에 키 모양으로 둔다
                float kw;
                var key = HbUI.KeyCap(c.rt, (i + 1).ToString(), 32f, out kw);   // 키 글자 18px (높이 × 0.56)
                HbUI.Place(key, HbUI.TR, HbUI.TR, new Vector2(-30f, -(ArtInset + ArtH + 4f)), new Vector2(kw, 32f));
                var tag = HbUI.Label("tag", c.rt, item.tag ?? "", HbTheme.SizeSmall, HbTheme.Gold, TextAnchor.MiddleLeft, true);
                HbUI.Place(tag.rectTransform, HbUI.TL, HbUI.TL, new Vector2(30f, -(ArtInset + ArtH + 6f)), new Vector2(CardW - 60f - kw - 8f, 28f));
                c.title = HbUI.Label("title", c.rt, item.title ?? "", 34, HbTheme.Text, TextAnchor.MiddleLeft, true);
                HbUI.Place(c.title.rectTransform, HbUI.TL, HbUI.TL, new Vector2(30f, -(ArtInset + ArtH + 34f)), new Vector2(CardW - 60f, 44f));
                var rule = HbUI.Img("rule", c.rt, HbSprites.White, HbUI.A(HbTheme.Line, 0.6f));
                HbUI.Place(rule.rectTransform, HbUI.TL, HbUI.TL, new Vector2(30f, -(BodyY - 14f)), new Vector2(CardW - 60f, 2f));
                var body = HbUI.Label("body", c.rt, item.body ?? "", HbTheme.SizeBody, HbTheme.TextDim, TextAnchor.UpperLeft);
                body.horizontalOverflow = HorizontalWrapMode.Wrap;
                body.verticalOverflow = VerticalWrapMode.Overflow;
                // 줄 간격 1.08: 1.25에서는 줄바꿈으로 넘어간 꼬리("+100%")가 따로 떨어진 줄처럼 보였다. 문단 사이는 본문의 빈 줄이 띄운다
                body.lineSpacing = 1.08f;
                HbUI.Place(body.rectTransform, HbUI.TL, HbUI.TL, new Vector2(30f, -BodyY), new Vector2(CardW - 60f, BodyH));
                // 7줄을 넘는 본문: 카드를 아래로 늘린다(최대 MaxExtraH). 그래도 넘치면 한 단계 작은 글자까지 줄인다
                float over = body.preferredHeight - BodyH;
                if (over > 2f)
                {
                    extraH = Mathf.Max(extraH, Mathf.Min(MaxExtraH, Mathf.Ceil(over)));
                    if (over > MaxExtraH)
                    {
                        body.verticalOverflow = VerticalWrapMode.Truncate;
                        body.resizeTextForBestFit = true;
                        body.resizeTextMinSize = HbTheme.SizeSmall;
                        body.resizeTextMaxSize = HbTheme.SizeBody;
                        Debug.LogWarning("[HbChoice] 카드 본문이 너무 깁니다: " + item.title);
                    }
                }
                bodies.Add(body);
                cards.Add(c);
            }

            if (extraH > 0f)
            {
                CardH = CardH0 + extraH;
                for (int i = 0; i < cards.Count; i++)
                {
                    cards[i].rt.sizeDelta = new Vector2(CardW, CardH);
                    bodies[i].rectTransform.sizeDelta = new Vector2(CardW - 60f, BodyH + extraH);
                }
                cap.rectTransform.anchoredPosition = new Vector2(0f, CardH * 0.5f + 96f);
                head.rectTransform.anchoredPosition = new Vector2(0f, CardH * 0.5f + 58f);
            }

            float x = -150f;
            x = Hint(block, "←→", HintSelect, x) + 30f;
            Hint(block, "Enter", HintConfirm, x);
            fitScreen = new Vector2Int(-1, -1);
            FitBlock();

            cards[selected].sel = 1f;
            for (int i = 0; i < cards.Count; i++) Apply(cards[i]);
            HbUI.Fade(group, 1f, 0.2f);
#if ENABLE_LEGACY_INPUT_MANAGER
            lastMouse = Input.mousePosition;
#endif
            HbRuntime.AddTicker(Tick);
        }

        static readonly Dictionary<string, Texture2D> artCache = new Dictionary<string, Texture2D>();

        // 카드 그림을 StreamingAssets 에서 한 번 읽어 둔다. 파일이 아직 없으면 캐시하지 않아, 나중에 생긴 파일을 다음 번에 쓴다
        static Texture2D LoadArt(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;
            Texture2D tex;
            if (artCache.TryGetValue(relativePath, out tex) && tex != null) return tex;
            try
            {
                string path = System.IO.Path.Combine(Application.streamingAssetsPath, relativePath);
                if (!System.IO.File.Exists(path)) return null;
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (!tex.LoadImage(System.IO.File.ReadAllBytes(path), false)) { UnityEngine.Object.Destroy(tex); return null; }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Trilinear;
                tex.name = System.IO.Path.GetFileNameWithoutExtension(relativePath);
                artCache[relativePath] = tex;
                return tex;
            }
            catch (Exception e) { Debug.LogWarning("[HbChoice] 카드 그림을 읽지 못했습니다: " + relativePath + " " + e.Message); return null; }
        }

        // 칸을 꽉 채우도록 가운데를 잘라 쓰는 uv (그림 비율이 칸과 달라도 늘어나지 않게)
        static Rect CoverUv(Texture tex, float w, float h)
        {
            float ta = (float)tex.width / Mathf.Max(1, tex.height), ba = w / h;
            if (ta > ba) { float u = ba / ta; return new Rect((1f - u) * 0.5f, 0f, u, 1f); }
            float v = ta / ba;
            return new Rect(0f, (1f - v) * 0.5f, 1f, v);
        }

        // 묶음 크기·자리: 위 여백 TopMargin, 아래로 노바 말풍선 자리(ReserveBottom)를 비우고 그 사이 가운데에 둔다. 모자라면 줄인다
        static void FitBlock()
        {
            if (block == null || canvas == null) return;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (size == fitScreen) return;
            fitScreen = size;
            Vector2 refRes = HbTheme.ReferenceResolution;
            float m = HbTheme.CanvasMatch;
            float scale = Mathf.Pow(Screen.width / refRes.x, 1f - m) * Mathf.Pow(Screen.height / refRes.y, m);
            float canvasH = Screen.height / Mathf.Max(0.01f, scale);
            float canvasW = Screen.width / Mathf.Max(0.01f, scale);
            float total = CardH + AboveCard + BelowCard;
            float avail = canvasH - TopMargin - ReserveBottom;
            int n = Mathf.Max(1, cards.Count);
            float wide = n * CardW + (n - 1) * Gap + 80f;
            float s = Mathf.Min(1f, avail / total, canvasW / wide);
            float topY = TopMargin + Mathf.Max(0f, (avail - total * s) * 0.5f);
            float centerFromTop = topY + s * (CardH * 0.5f + AboveCard);
            block.localScale = new Vector3(s, s, 1f);
            block.anchoredPosition = new Vector2(0f, canvasH * 0.5f - centerFromTop + s * 10f);
        }

        static float Hint(Transform parent, string key, string label, float x)
        {
            float kw;
            float y = -CardH * 0.5f - 52f;
            var k = HbUI.KeyCap(parent, key, 30f, out kw);
            HbUI.Place(k, HbUI.MC, HbUI.ML, new Vector2(x, y), new Vector2(kw, 30f));
            x += kw + 10f;
            var t = HbUI.Label("hint", parent, label, HbTheme.SizeSmall, HbTheme.TextDim);
            float w = Mathf.Ceil(t.preferredWidth);
            HbUI.Place(t.rectTransform, HbUI.MC, HbUI.ML, new Vector2(x, y), new Vector2(w + 4f, 28f));
            return x + w;
        }

        public static void MoveSelection(int dir)
        {
            if (!visible) return;
            selected = (selected + dir + cards.Count) % cards.Count;
            HbTheme.Sfx(HbSfx.Move);
        }

        /// <summary>지금 고른 카드로 확정하고 닫습니다.</summary>
        public static void Confirm()
        {
            if (!visible) return;
            HbTheme.Sfx(HbSfx.Confirm);
            int pick = selected;
            // 누른 카드가 살짝 눌렸다 돌아오며 사라진다
            if (pick >= 0 && pick < cards.Count)
            {
                Card pc = cards[pick];
                HbTween.Run(0.18f, k =>
                {
                    if (pc.rt == null) return;
                    float press = k < 0.4f ? Mathf.Lerp(1f, PressScale, k / 0.4f) : Mathf.Lerp(PressScale, 1f, (k - 0.4f) / 0.6f);
                    pc.rt.localScale = Vector3.one * press * HoverScale;
                }, null, HbEase.OutQuad, 0f, pc);
            }
            Action<int> cb = onChosen;
            Hide();
            if (cb != null) cb(pick);
        }

        /// <summary>고르지 않고 닫습니다(타이틀로 나갈 때 등). 콜백은 불리지 않습니다.</summary>
        public static void Hide()
        {
            if (froze) { Time.timeScale = savedScale; froze = false; }
            visible = false;
            onChosen = null;
            if (canvas == null) return;
            Canvas c = canvas;
            canvas = null;
            HbUI.Fade(group, 0f, HbUI.FadeOutTime, () => { if (c != null) HbUI.Kill(c.gameObject); });
        }

        static void Tick(float dt)
        {
            if (canvas == null || !visible) return;
            FitBlock();   // 창 크기가 바뀌면 다시 맞춘다
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Time.frameCount != showFrame && !HbPause.IsVisible && !HbSettings.IsVisible)
            {
                if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) MoveSelection(-1);
                if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) MoveSelection(1);
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) { Confirm(); return; }
                Vector2 mouse = Input.mousePosition;
                bool moved = (mouse - lastMouse).sqrMagnitude > 1f;
                bool click = Input.GetMouseButtonDown(0);
                lastMouse = mouse;
                if (moved || click)
                {
                    for (int i = 0; i < cards.Count; i++)
                    {
                        if (!RectTransformUtility.RectangleContainsScreenPoint(cards[i].rt, mouse, canvas.worldCamera)) continue;
                        if (i != selected) { selected = i; HbTheme.Sfx(HbSfx.Move); }
                        if (click) { Confirm(); return; }
                        break;
                    }
                }
            }
#endif
            // 올리기·고르기 반응은 약 0.12초 (HoverTime)
            float lerp = 1f - Mathf.Exp(-dt * (3f / HoverTime));
            for (int i = 0; i < cards.Count; i++)
            {
                Card c = cards[i];
                float target = i == selected ? 1f : 0f;
                if (Mathf.Abs(c.sel - target) < 0.001f) continue;
                c.sel = Mathf.Lerp(c.sel, target, lerp);
                if (Mathf.Abs(c.sel - target) < 0.004f) c.sel = target;
                Apply(c);
            }
        }

        static void Apply(Card c)
        {
            // 고른(마우스를 올린) 카드: 테두리·빛이 카드 색으로, 바탕이 그 색 쪽으로 조금 밝아지고, 살짝 커진다
            float s = c.sel;
            Color activeFill = Color.Lerp(HbTheme.PanelFill, c.accent, 0.16f);
            activeFill.a = HbTheme.PanelFillActive.a;
            c.panel.fill.color = Color.Lerp(HbTheme.PanelFill, activeFill, s);
            c.panel.line.color = Color.Lerp(HbUI.A(HbTheme.Line, HbTheme.LineAlpha), c.accent, s);
            if (c.panel.glow != null) c.panel.glow.color = HbUI.A(c.accent, 0.5f * s);
            c.title.color = Color.Lerp(HbTheme.Text, HbTheme.Gold, s);
            if (c.art != null && c.art.texture != null && c.art.color.a > 0.99f)
                c.art.color = Color.Lerp(new Color(0.78f, 0.80f, 0.86f, 1f), Color.white, s);   // 그림: 고르지 않은 카드는 조금 어둡게
            c.rt.localScale = Vector3.one * (1f + (HoverScale - 1f) * s);
        }

        internal static void ResetStatics()
        {
            canvas = null; group = null; block = null;
            cards.Clear();
            onChosen = null;
            selected = 0; visible = false; froze = false; savedScale = 1f; showFrame = -1;
            FreezeTime = true;
        }
    }
}
