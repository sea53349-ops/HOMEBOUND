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

        public HbChoiceCard(string title, string body, string tag = null)
        {
            this.title = title;
            this.body = body;
            this.tag = tag;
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

        public static bool IsVisible { get { return visible; } }
        public static int Selected { get { return selected; } }
        public static int Count { get { return cards.Count; } }

        const float CardW = 400f, CardH = 400f, Gap = 28f;

        sealed class Card
        {
            public RectTransform rt;
            public HbPanel panel;
            public Text title;
            public float sel;
        }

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

            var dim = HbUI.Img("dim", root, HbSprites.White, new Color(0f, 0.01f, 0.03f, 0.78f));
            HbUI.Fill(dim.rectTransform);

            var cap = HbUI.Label("caption", root, caption ?? "", HbTheme.SizeBody, HbTheme.Gold, TextAnchor.MiddleCenter, true);
            HbUI.Place(cap.rectTransform, HbUI.MC, HbUI.MC, new Vector2(0f, CardH * 0.5f + 108f), new Vector2(1200f, 30f));
            var head = HbUI.Label("heading", root, heading ?? "", 44, HbTheme.Text, TextAnchor.MiddleCenter, true);
            HbUI.Place(head.rectTransform, HbUI.MC, HbUI.MC, new Vector2(0f, CardH * 0.5f + 62f), new Vector2(1400f, 56f));

            int n = items.Length;
            float totalW = n * CardW + (n - 1) * Gap;
            for (int i = 0; i < n; i++)
            {
                var c = new Card();
                c.panel = HbUI.Panel("card" + i, root, true, true);
                c.rt = c.panel.rt;
                HbUI.Place(c.rt, HbUI.MC, HbUI.MC, new Vector2(-totalW * 0.5f + CardW * 0.5f + i * (CardW + Gap), -10f), new Vector2(CardW, CardH));

                var key = HbUI.Label("num", c.rt, (i + 1).ToString(), HbTheme.SizeSmall, HbTheme.TextMuted, TextAnchor.MiddleRight, true);
                HbUI.Place(key.rectTransform, HbUI.TR, HbUI.TR, new Vector2(-28f, -24f), new Vector2(60f, 24f));
                var tag = HbUI.Label("tag", c.rt, items[i].tag ?? "", HbTheme.SizeSmall, HbTheme.Gold, TextAnchor.MiddleLeft, true);
                HbUI.Place(tag.rectTransform, HbUI.TL, HbUI.TL, new Vector2(30f, -24f), new Vector2(CardW - 110f, 24f));
                c.title = HbUI.Label("title", c.rt, items[i].title ?? "", 34, HbTheme.Text, TextAnchor.MiddleLeft, true);
                HbUI.Place(c.title.rectTransform, HbUI.TL, HbUI.TL, new Vector2(30f, -62f), new Vector2(CardW - 60f, 44f));
                var rule = HbUI.Img("rule", c.rt, HbSprites.White, HbUI.A(HbTheme.Line, 0.6f));
                HbUI.Place(rule.rectTransform, HbUI.TL, HbUI.TL, new Vector2(30f, -118f), new Vector2(CardW - 60f, 2f));
                var body = HbUI.Label("body", c.rt, items[i].body ?? "", HbTheme.SizeBody, HbTheme.TextDim, TextAnchor.UpperLeft);
                body.horizontalOverflow = HorizontalWrapMode.Wrap;
                body.verticalOverflow = VerticalWrapMode.Overflow;
                body.lineSpacing = 1.25f;
                HbUI.Place(body.rectTransform, HbUI.TL, HbUI.TL, new Vector2(30f, -138f), new Vector2(CardW - 60f, CardH - 170f));
                cards.Add(c);
            }

            float x = -150f;
            x = Hint(root, "←→", HintSelect, x) + 30f;
            Hint(root, "Enter", HintConfirm, x);

            cards[selected].sel = 1f;
            for (int i = 0; i < cards.Count; i++) Apply(cards[i]);
            HbUI.Fade(group, 1f, 0.2f);
#if ENABLE_LEGACY_INPUT_MANAGER
            lastMouse = Input.mousePosition;
#endif
            HbRuntime.AddTicker(Tick);
        }

        static float Hint(Transform parent, string key, string label, float x)
        {
            float kw;
            float y = -CardH * 0.5f - 58f;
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
            float lerp = 1f - Mathf.Exp(-dt * 14f);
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
            float s = c.sel;
            c.panel.fill.color = Color.Lerp(HbTheme.PanelFill, HbTheme.PanelFillActive, s);
            c.panel.line.color = Color.Lerp(HbUI.A(HbTheme.Line, HbTheme.LineAlpha), HbTheme.Accent, s);
            if (c.panel.glow != null) c.panel.glow.color = HbUI.A(HbTheme.Accent, 0.5f * s);
            c.title.color = Color.Lerp(HbTheme.Text, HbTheme.Gold, s);
            c.rt.localScale = Vector3.one * (1f + 0.04f * s);
        }

        internal static void ResetStatics()
        {
            canvas = null; group = null;
            cards.Clear();
            onChosen = null;
            selected = 0; visible = false; froze = false; savedScale = 1f; showFrame = -1;
            FreezeTime = true;
        }
    }
}
