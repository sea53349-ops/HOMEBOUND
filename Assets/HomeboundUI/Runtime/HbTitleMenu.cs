using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>타이틀 메뉴의 한 줄.</summary>
    public struct HbMenuItem
    {
        public string label;
        /// <summary>false 면 흐리게 표시하고 선택을 건너뜁니다. (예: 저장이 없을 때의 "이어하기")</summary>
        public bool enabled;
        /// <summary>글자 아래의 작은 설명. (예: "2단계 · 얼음 행성 · 연료 27%")</summary>
        public string note;

        public HbMenuItem(string label, bool enabled = true, string note = null)
        {
            this.label = label;
            this.enabled = enabled;
            this.note = note;
        }
    }

    /// <summary>
    /// 타이틀 화면의 버튼 묶음 + 아래 키 안내 + 버전 표기.
    /// 로고와 배경 그림은 기존 타이틀 코드가 그대로 그리고, 버튼 부분만 이것으로 바꿉니다.
    ///
    ///   HbTitleMenu.Show(new[] {
    ///       new HbMenuItem("이어하기", hasSave, saveSummary),
    ///       new HbMenuItem("처음부터"),
    ///       new HbMenuItem("종료") },
    ///     index => { ... }, "v1.0.0");
    ///
    /// 키보드(↑↓ / W S, Enter / Space)와 마우스(올리면 선택, 누르면 확인)를 모두 받습니다.
    /// </summary>
    public static class HbTitleMenu
    {
        public static string HintSelect = "선택";
        public static string HintConfirm = "확인";
        /// <summary>버튼 묶음의 왼쪽 위치와 첫 버튼의 세로 위치(화면 위에서부터, 1080 기준).</summary>
        public static Vector2 Origin = new Vector2(106f, 432f);
        /// <summary>
        /// 키 안내 위에 한 줄로 적는 기록 (예: 무한 모드 최고 기록). 비우면 줄이 없습니다. Show 전에 정합니다.
        /// </summary>
        public static string Footnote;

        const float BtnW = 384f, BtnH = 70f, BtnGap = 14f;
        // 기록 줄 아래 끝의 높이(화면 아래에서), 마지막 버튼과 기록 줄 사이의 최소 간격
        const float FootY = 76f, FootGap = 16f;

        // 메뉴 캔버스의 세로 길이 (CanvasScaler와 같은 셈: 기준 해상도와 CanvasMatch로 화면 크기를 나눈다)
        static float CanvasHeight()
        {
            Vector2 r = HbTheme.ReferenceResolution;
            float sw = Mathf.Max(0.01f, Screen.width / Mathf.Max(1f, r.x));
            float sh = Mathf.Max(0.01f, Screen.height / Mathf.Max(1f, r.y));
            float scale = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(sw, 2f), Mathf.Log(sh, 2f), HbTheme.CanvasMatch));
            return Screen.height / Mathf.Max(0.01f, scale);
        }

        sealed class Btn
        {
            public RectTransform rt;
            public HbPanel panel;
            public Image marker;
            public Text label;
            public bool enabled;
            public float sel;
            public float baseLabelY;
        }

        static Canvas canvas;
        static CanvasGroup group;
        static readonly List<Btn> buttons = new List<Btn>();
        static Action<int> onSelect;
        static int selected = -1;
        static bool visible, locked;
        static int showFrame = -1;
#if ENABLE_LEGACY_INPUT_MANAGER
        static Vector2 lastMouse;
#endif

        public static bool IsVisible { get { return visible; } }
        public static int Selected { get { return selected; } }

        public static void Show(HbMenuItem[] items, Action<int> onSelected, string version = null, int initial = -1)
        {
            if (canvas != null) HbUI.Kill(canvas.gameObject);
            buttons.Clear();
            canvas = HbUI.CreateCanvas("HbTitleMenuCanvas", HbTheme.MenuSortingOrder);
            var root = HbUI.Rect("menu", canvas.transform);
            HbUI.Fill(root);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            onSelect = onSelected;
            visible = true; locked = false; selected = -1;
            showFrame = Time.frameCount;

            // 아래쪽을 어둡게 눌러 키 안내와 버전이 읽히게 합니다.
            var shade = HbUI.Img("shade", root, HbSprites.GradV, new Color(0f, 0f, 0f, 0.75f));
            var srt = shade.rectTransform;
            srt.anchorMin = new Vector2(0f, 0f); srt.anchorMax = new Vector2(1f, 0f); srt.pivot = new Vector2(0.5f, 0f);
            srt.anchoredPosition = Vector2.zero; srt.sizeDelta = new Vector2(0f, 190f);

            int n = items == null ? 0 : items.Length;
            // 기록 줄(Footnote) 높이. 버튼 묶음은 기록 줄과 FootGap 이상 떨어지게 둔다:
            // 세로가 짧은 화면(21:9, 캔버스 높이 약 935)에서 마지막 '종료' 버튼이 기록 첫 줄에 3px까지 붙었다. 그만큼 묶음을 올린다
            float fh = 0f;
            if (!string.IsNullOrEmpty(Footnote))
            {
                int lines = 1;
                for (int c = 0; c < Footnote.Length; c++) if (Footnote[c] == '\n') lines++;
                fh = lines * Mathf.Ceil(HbTheme.SizeSmall * 1.3f);
            }
            float originY = Origin.y;
            if (fh > 0f && n > 0)
            {
                float lastBottom = originY + (n - 1) * (BtnH + BtnGap) + BtnH * 0.5f;
                float limit = CanvasHeight() - FootY - fh - FootGap;
                if (lastBottom > limit) originY -= lastBottom - limit;
            }
            for (int i = 0; i < n; i++)
            {
                var b = new Btn { enabled = items[i].enabled };
                b.panel = HbUI.Panel("button" + i, root, false, true);
                b.rt = b.panel.rt;
                HbUI.Place(b.rt, HbUI.TL, HbUI.ML, new Vector2(Origin.x, -originY - i * (BtnH + BtnGap)), new Vector2(BtnW, BtnH));
                b.marker = HbUI.Img("marker", b.rt, HbSprites.IconTri, HbUI.A(HbTheme.Accent, 0f));
                HbUI.Place(b.marker.rectTransform, HbUI.ML, HbUI.MC, new Vector2(28f, 0f), new Vector2(20f, 20f));
                bool hasNote = !string.IsNullOrEmpty(items[i].note);
                b.baseLabelY = hasNote ? 11f : 0f;
                b.label = HbUI.Label("label", b.rt, items[i].label, 30, HbTheme.Text, TextAnchor.MiddleLeft, true);
                HbUI.Place(b.label.rectTransform, HbUI.ML, HbUI.ML, new Vector2(52f, b.baseLabelY), new Vector2(BtnW - 70f, 34f));
                if (hasNote)
                {
                    var note = HbUI.Label("note", b.rt, items[i].note, HbTheme.SizeTiny, HbTheme.TextDim);
                    HbUI.Place(note.rectTransform, HbUI.ML, HbUI.ML, new Vector2(57f, -17f), new Vector2(BtnW - 70f, 20f));
                }
                if (!b.enabled) b.panel.group.alpha = 0.38f;
                buttons.Add(b);

                // 등장: 왼쪽에서 차례로 미끄러져 들어옴
                Btn cb = b;
                float baseX = Origin.x, y = -originY - i * (BtnH + BtnGap);
                float targetAlpha = b.enabled ? 1f : 0.38f;
                cb.panel.group.alpha = 0f;
                HbTween.Run(0.4f, k =>
                {
                    cb.rt.anchoredPosition = new Vector2(baseX - 44f * (1f - k), y);
                    cb.panel.group.alpha = targetAlpha * k;
                }, null, HbEase.OutCubic, 0.08f + i * 0.07f, cb);
            }

            // 기록 한 줄 (키 안내 위, 버튼 묶음과 같은 왼쪽 선). 금색 = '이 화면에서 자랑할 값'
            if (fh > 0f)
            {
                // 여러 줄이면 위로 쌓는다 (아래 줄이 화면 아래에서 FootY에 오게). 줄마다 색을 다르게 하려면 리치 텍스트를 쓴다
                var fn = HbUI.Label("footnote", root, Footnote, HbTheme.SizeSmall, HbUI.A(HbTheme.Gold, 0.92f), TextAnchor.LowerLeft);
                fn.lineSpacing = 1.05f;
                HbUI.Place(fn.rectTransform, HbUI.BL, HbUI.BL, new Vector2(Origin.x, FootY), new Vector2(1000f, fh));
            }

            // 아래 키 안내
            float x = Origin.x;
            x = AddHint(root, "↑↓", HintSelect, x) + 30f;
            AddHint(root, "Enter", HintConfirm, x);

            if (!string.IsNullOrEmpty(version))
            {
                var v = HbUI.Label("version", root, version, HbTheme.SizeTiny, HbTheme.TextMuted, TextAnchor.MiddleRight);
                HbUI.Place(v.rectTransform, HbUI.BR, HbUI.BR, new Vector2(-44f, 34f), new Vector2(400f, 24f));
            }

            int start = initial;
            if (start < 0 || start >= n || !buttons[start].enabled)
            {
                start = -1;
                for (int i = 0; i < n; i++) if (buttons[i].enabled) { start = i; break; }
            }
            selected = start;
            if (selected >= 0) buttons[selected].sel = 1f;
            ApplyAll();
#if ENABLE_LEGACY_INPUT_MANAGER
            lastMouse = Input.mousePosition;
#endif
            HbRuntime.AddTicker(Tick);
        }

        static float AddHint(Transform root, string key, string label, float x)
        {
            float kw;
            var k = HbUI.KeyCap(root, key, 30f, out kw);
            HbUI.Place(k, HbUI.BL, HbUI.ML, new Vector2(x, 46f), new Vector2(kw, 30f));
            x += kw + 10f;
            var t = HbUI.Label("hint", root, label, HbTheme.SizeSmall, HbTheme.TextDim);
            float w = Mathf.Ceil(t.preferredWidth);
            HbUI.Place(t.rectTransform, HbUI.BL, HbUI.ML, new Vector2(x, 46f), new Vector2(w + 4f, 28f));
            return x + w;
        }

        public static void Hide(float duration = 0.3f)
        {
            if (canvas == null) return;
            visible = false;
            Canvas c = canvas;
            HbUI.Fade(group, 0f, duration, () => { if (c != null) HbUI.Kill(c.gameObject); });
            canvas = null;
        }

        /// <summary>선택을 위(-1)나 아래(+1)로 옮깁니다. 비활성 항목은 건너뜁니다.</summary>
        public static void MoveSelection(int dir)
        {
            if (!visible || locked || buttons.Count == 0 || selected < 0) return;
            int n = buttons.Count, i = selected;
            for (int step = 0; step < n; step++)
            {
                i = (i + dir + n) % n;
                if (buttons[i].enabled) break;
            }
            if (i != selected) { selected = i; HbTheme.Sfx(HbSfx.Move); }
        }

        /// <summary>현재 선택을 확정합니다.</summary>
        public static void Confirm()
        {
            if (!visible || locked || selected < 0) return;
            Btn b = buttons[selected];
            if (!b.enabled) { HbTheme.Sfx(HbSfx.Deny); return; }
            locked = true;
            HbTheme.Sfx(HbSfx.Confirm);
            HbUI.Punch(b.rt, 0.05f, 0.25f);
            int index = selected;
            Action<int> cb = onSelect;
            HbTween.Delay(0.14f, () => { if (cb != null) cb(index); });
        }

        /// <summary>확정 뒤 잠긴 입력을 다시 풉니다. (설정 창을 닫고 메뉴로 돌아올 때)</summary>
        public static void Unlock() { locked = false; }

        static void Tick(float dt)
        {
            if (canvas == null || !visible) return;

#if ENABLE_LEGACY_INPUT_MANAGER
            // 메뉴를 띄운 바로 그 프레임의 입력은 무시합니다. (타이틀로 돌아오게 만든 Enter 가 곧바로 "확인"이 되지 않도록)
            if (!locked && Time.frameCount != showFrame)
            {
                if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) MoveSelection(-1);
                if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) MoveSelection(1);
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space)) Confirm();

                Vector2 mouse = Input.mousePosition;
                bool moved = (mouse - lastMouse).sqrMagnitude > 1f;
                bool click = Input.GetMouseButtonDown(0);
                lastMouse = mouse;
                if (moved || click)
                {
                    for (int i = 0; i < buttons.Count; i++)
                    {
                        if (!RectTransformUtility.RectangleContainsScreenPoint(buttons[i].rt, mouse, canvas.worldCamera)) continue;
                        if (buttons[i].enabled && i != selected) { selected = i; HbTheme.Sfx(HbSfx.Move); }
                        if (click && i == selected) Confirm();
                        break;
                    }
                }
            }
#endif

            float lerp = 1f - Mathf.Exp(-dt * 16f);
            for (int i = 0; i < buttons.Count; i++)
            {
                Btn b = buttons[i];
                float target = i == selected ? 1f : 0f;
                if (Mathf.Abs(b.sel - target) < 0.001f) continue;
                b.sel = Mathf.Lerp(b.sel, target, lerp);
                if (Mathf.Abs(b.sel - target) < 0.004f) b.sel = target;
                Apply(b);
            }
        }

        static void ApplyAll()
        {
            for (int i = 0; i < buttons.Count; i++) Apply(buttons[i]);
        }

        static void Apply(Btn b)
        {
            float s = b.sel;
            b.panel.fill.color = Color.Lerp(HbTheme.PanelFill, HbTheme.PanelFillActive, s);
            b.panel.line.color = Color.Lerp(HbUI.A(HbTheme.Line, HbTheme.LineAlpha), HbTheme.Accent, s);
            if (b.panel.glow != null) b.panel.glow.color = HbUI.A(HbTheme.Accent, 0.5f * s);
            b.marker.color = HbUI.A(HbTheme.Accent, s);
            b.label.rectTransform.anchoredPosition = new Vector2(44f + 12f * s, b.baseLabelY);
            float sc = 1f + 0.03f * s;
            b.rt.localScale = new Vector3(sc, sc, 1f);
        }

        internal static void ResetStatics()
        {
            canvas = null; group = null;
            buttons.Clear();
            onSelect = null;
            selected = -1; visible = false; locked = false;
            showFrame = -1;
        }
    }
}
