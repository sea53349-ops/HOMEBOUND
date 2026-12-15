using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>요약 화면의 한 줄. 글자 그대로 보여 주거나, 0부터 올라가는 숫자로 보여 줍니다.</summary>
    public struct HbStat
    {
        public string label;
        /// <summary>표시할 글자. 숫자 줄에서는 숫자 뒤에 붙는 단위(예: "회").</summary>
        public string value;
        /// <summary>0 이상이면 0부터 이 값까지 올라가는 숫자로 보여 줍니다. 음수면 value 를 그대로 보여 줍니다.</summary>
        public long count;

        /// <summary>글자 줄. 예: new HbStat("걸린 시간", "12:34")</summary>
        public HbStat(string label, string value)
        {
            this.label = label;
            this.value = value;
            count = -1;
        }

        /// <summary>숫자 줄. 예: new HbStat("캔 광물", 1840) 또는 new HbStat("강화", 23, "회")</summary>
        public HbStat(string label, long count, string suffix = null)
        {
            this.label = label;
            value = suffix;
            this.count = Math.Max(0L, count);
        }
    }

    /// <summary>
    /// 한 회차(탐사)를 마쳤을 때의 요약 화면. 엔딩 직전의 기록 화면으로도 씁니다.
    /// 배경 그림 위 왼쪽에 제목과 기록을 한 줄씩 차례로 보여 주고, 다 나오면 "계속" 안내가 뜹니다.
    ///
    ///   HbSummary.Show("1번째 탐사 완료", "지구 귀환",
    ///       new[] { new HbStat("걸린 시간", "12:34"), new HbStat("캔 광물", 1840), new HbStat("강화", 23, "회") },
    ///       () => HbScreenFx.FadeThrough(() => { HbSummary.Hide(0f); /* 다음 회차 시작 */ }),
    ///       HbSprites.LoadStreaming("Art/UI/ending_bg.png"));
    ///
    /// Enter / Space / 클릭: 줄이 나오는 중이면 한 번에 다 보여 주고, 다 나온 뒤면 onContinue 를 부릅니다.
    /// 화면은 스스로 닫히지 않습니다. onContinue 안에서 Hide 를 부르세요.
    /// </summary>
    public static class HbSummary
    {
        public static string HintContinue = "계속";
        /// <summary>기록 묶음의 왼쪽 위치와 맨 위 작은 제목의 세로 위치(화면 위에서부터, 1080 기준).</summary>
        public static Vector2 Origin = new Vector2(106f, 168f);
        /// <summary>줄이 하나씩 나오는 간격(초).</summary>
        public static float RowInterval = 0.32f;
        /// <summary>배경 그림을 아주 느리게 확대합니다(초당 비율). 0 이면 멈춘 그림.</summary>
        public static float BackdropZoomPerSecond = 0.004f;

        const float PanelW = 660f, MaxTableW = 1500f, RowH = 62f, CountTime = 0.7f, WideRowW = 1600f;
        // 이름 칸과 값 칸 사이 최소 간격 (예전 32: 긴 값이 이름에 거의 붙어 보였다)
        const float LabelGap = 64f;

        sealed class Row
        {
            public RectTransform rt;
            public CanvasGroup group;
            public Text value;
            public long count;
            public string suffix;
            public float y;
        }

        static Canvas canvas;
        static CanvasGroup group, hintGroup;
        static Image back;
        static Sprite backSprite;
        static readonly List<Row> rows = new List<Row>();
        static Action onContinue;
        static bool visible, locked, allShown;
        static int showFrame = -1, nextRow;
        static float clock, backTime;

        public static bool IsVisible { get { return visible; } }
        /// <summary>줄이 모두 나와 "계속"을 받을 수 있는 상태인가.</summary>
        public static bool IsReady { get { return visible && allShown && !locked; } }

        public static void Show(string title, string subtitle, HbStat[] stats, Action onContinued, Sprite backdrop = null)
        {
            if (canvas != null) HbUI.Kill(canvas.gameObject);
            rows.Clear();
            canvas = HbUI.CreateCanvas("HbSummaryCanvas", HbTheme.MenuSortingOrder);
            var root = HbUI.Rect("summary", canvas.transform);
            HbUI.Fill(root);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0f;
            onContinue = onContinued;
            visible = true; locked = false; allShown = false;
            showFrame = Time.frameCount;
            clock = 0f; backTime = 0f; nextRow = 0;

            // 배경: 그림이 있으면 화면을 덮고, 없으면 짙은 남색
            var solid = HbUI.Img("solid", root, HbSprites.White, new Color32(6, 11, 20, 255));
            HbUI.Fill(solid.rectTransform);
            backSprite = backdrop;
            back = HbUI.Img("backdrop", root, backdrop, Color.white);
            back.enabled = backdrop != null;
            HbUI.Cover(back.rectTransform, backdrop);

            // 글자가 놓이는 왼쪽과 아래를 어둡게 눌러 줍니다.
            var left = HbUI.Img("shadeLeft", root, HbSprites.GradH, new Color(0f, 0f, 0f, 0.82f));
            var lrt = left.rectTransform;
            lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(0f, 1f); lrt.pivot = new Vector2(0.5f, 0.5f);
            lrt.anchoredPosition = Vector2.zero; lrt.sizeDelta = new Vector2(2f * 1150f, 0f);
            var bottom = HbUI.Img("shadeBottom", root, HbSprites.GradV, new Color(0f, 0f, 0f, 0.7f));
            var brt = bottom.rectTransform;
            brt.anchorMin = new Vector2(0f, 0f); brt.anchorMax = new Vector2(1f, 0f); brt.pivot = new Vector2(0.5f, 0f);
            brt.anchoredPosition = Vector2.zero; brt.sizeDelta = new Vector2(0f, 200f);

            float x = Origin.x, y = -Origin.y;

            // 작은 제목(강조색) + 큰 제목 + 밑줄
            bool hasSub = !string.IsNullOrEmpty(subtitle);
            if (hasSub)
            {
                var sub = HbUI.Label("subtitle", root, subtitle, HbTheme.SizeHeading, HbTheme.Accent, TextAnchor.MiddleLeft, true);
                HbUI.Place(sub.rectTransform, HbUI.TL, HbUI.ML, new Vector2(x + 2f, y), new Vector2(1000f, 34f));
                y -= 58f;
            }
            else y -= 18f;
            var head = HbUI.Label("title", root, title ?? "", HbTheme.SizeDisplay, HbTheme.Text, TextAnchor.MiddleLeft, true);
            HbUI.Place(head.rectTransform, HbUI.TL, HbUI.ML, new Vector2(x, y), new Vector2(1400f, 80f));
            y -= 58f;
            var rule = HbUI.Img("rule", root, HbSprites.White, HbUI.A(HbTheme.Accent, 0.9f));
            HbUI.Place(rule.rectTransform, HbUI.TL, HbUI.ML, new Vector2(x, y), new Vector2(PanelW, 2f));
            RectTransform ruleRt = rule.rectTransform;
            ruleRt.localScale = new Vector3(0f, 1f, 1f);
            HbTween.Run(0.6f, k => ruleRt.localScale = new Vector3(k, 1f, 1f), null, HbEase.OutCubic, 0.15f, ruleRt);
            y -= 30f;

            // 기록 줄
            int n = stats == null ? 0 : stats.Length;
            float tableW = PanelW;
            float maxLabW = 0f, maxValW = 0f;
            var labels = new List<Text>();
            for (int i = 0; i < n; i++)
            {
                var r = new Row { count = stats[i].count, suffix = stats[i].value, y = y - i * RowH - RowH * 0.5f };
                r.rt = HbUI.Rect("row" + i, root);
                HbUI.Place(r.rt, HbUI.TL, HbUI.ML, new Vector2(x, r.y), new Vector2(PanelW, RowH));
                r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
                r.group.blocksRaycasts = false;
                r.group.alpha = 0f;
                var mark = HbUI.Img("mark", r.rt, HbSprites.IconDiamond, HbUI.A(HbTheme.Accent, 0.9f));
                HbUI.Place(mark.rectTransform, HbUI.ML, HbUI.MC, new Vector2(12f, 0f), new Vector2(18f, 18f));
                var label = HbUI.Label("label", r.rt, stats[i].label, HbTheme.SizeTitle - 2, HbTheme.TextDim);
                // 값이 없는 글자 줄(기록 보관함의 긴 문장)은 이름 칸을 한 줄 전체로 넓힌다
                bool wide = r.count < 0 && string.IsNullOrEmpty(stats[i].value);
                HbUI.Place(label.rectTransform, HbUI.ML, HbUI.ML, new Vector2(38f, 0f), new Vector2(wide ? WideRowW : PanelW * 0.55f, 36f));
                r.value = HbUI.Label("value", r.rt, r.count >= 0 ? ValueText(0L, r.suffix) : (stats[i].value ?? ""),
                    HbTheme.SizeTitle + 4, HbTheme.Text, TextAnchor.MiddleRight, true);
                HbUI.Place(r.value.rectTransform, HbUI.MR, HbUI.MR, new Vector2(-6f, 0f), new Vector2(PanelW * 0.5f, 40f));
                var line = HbUI.Img("line", r.rt, HbSprites.White, HbUI.A(HbTheme.Line, 0.22f));
                HbUI.Place(line.rectTransform, HbUI.BL, HbUI.BL, Vector2.zero, new Vector2(PanelW, 1f));
                rows.Add(r);

                // 이름 칸 폭(가장 긴 이름)과 값 칸 폭(가장 긴 값, 셈이 끝난 값 기준)을 모은다.
                // 표 폭 = 이름 칸 + 간격 LabelGap + 값 칸: 긴 값('다음 무한 목표')도 모든 이름보다 LabelGap 이상 떨어진다
                if (!wide)
                {
                    string shown = r.value.text;
                    if (r.count >= 0) r.value.text = ValueText(r.count, r.suffix);
                    maxLabW = Mathf.Max(maxLabW, Mathf.Ceil(label.preferredWidth) + 8f);
                    maxValW = Mathf.Max(maxValW, Mathf.Ceil(r.value.preferredWidth));
                    r.value.text = shown;
                }
                labels.Add(wide ? null : label);
            }
            if (maxValW > 0f) tableW = Mathf.Max(tableW, 38f + maxLabW + LabelGap + maxValW + 6f);
            // 표 폭 맞추기 (최대 1500, 그래도 넘치면 값 글자를 줄인다)
            tableW = Mathf.Min(tableW, MaxTableW);
            if (tableW > PanelW + 0.5f)
            {
                ruleRt.sizeDelta = new Vector2(tableW, ruleRt.sizeDelta.y);
                for (int i = 0; i < rows.Count; i++)
                {
                    rows[i].rt.sizeDelta = new Vector2(tableW, RowH);
                    var ln = rows[i].rt.Find("line") as RectTransform;
                    if (ln != null) ln.sizeDelta = new Vector2(tableW, 1f);
                }
            }
            for (int i = 0; i < rows.Count && i < labels.Count; i++)
            {
                if (labels[i] == null) continue;
                float labW = Mathf.Ceil(labels[i].preferredWidth) + 8f;
                labels[i].rectTransform.sizeDelta = new Vector2(labW, labels[i].rectTransform.sizeDelta.y);
                float valW = tableW - 38f - maxLabW - LabelGap - 6f;   // 값 칸은 모든 줄이 같은 폭 (가장 긴 이름 뒤 LabelGap부터)
                rows[i].value.rectTransform.sizeDelta = new Vector2(valW, rows[i].value.rectTransform.sizeDelta.y);
                rows[i].value.resizeTextForBestFit = true;
                rows[i].value.resizeTextMinSize = HbTheme.SizeBody;
                rows[i].value.resizeTextMaxSize = HbTheme.SizeTitle + 4;
            }

            // "계속" 안내: 줄이 다 나온 뒤에 나타납니다.
            var hint = HbUI.Rect("hint", root);
            HbUI.Place(hint, HbUI.BL, HbUI.BL, new Vector2(x, 46f - 15f), new Vector2(400f, 30f));
            hintGroup = hint.gameObject.AddComponent<CanvasGroup>();
            hintGroup.blocksRaycasts = false;
            hintGroup.alpha = 0f;
            float kw;
            var key = HbUI.KeyCap(hint, "Enter", 30f, out kw);
            HbUI.Place(key, HbUI.ML, HbUI.ML, Vector2.zero, new Vector2(kw, 30f));
            var ht = HbUI.Label("label", hint, HintContinue, HbTheme.SizeSmall, HbTheme.TextDim);
            HbUI.Place(ht.rectTransform, HbUI.ML, HbUI.ML, new Vector2(kw + 10f, 0f), new Vector2(300f, 28f));

            HbUI.Fade(group, 1f, 0.5f);
            HbTheme.Sfx(HbSfx.Banner);
            HbRuntime.AddTicker(Tick);
        }

        /// <summary>화면을 닫습니다. duration 0 이면 즉시.</summary>
        public static void Hide(float duration = 0.4f)
        {
            if (canvas == null) return;
            visible = false;
            Canvas c = canvas;
            canvas = null;
            rows.Clear();
            onContinue = null;
            if (duration <= 0f || group == null) { HbUI.Kill(c.gameObject); return; }
            HbUI.Fade(group, 0f, duration, () => { if (c != null) HbUI.Kill(c.gameObject); });
        }

        /// <summary>
        /// "계속"을 누른 것과 같습니다. 줄이 나오는 중이면 한 번에 다 보여 주고, 다 나온 뒤면 onContinue 를 부릅니다.
        /// 새 Input System 만 쓰는 프로젝트에서는 원본의 입력 코드에서 이 함수를 부르세요.
        /// </summary>
        public static void Continue()
        {
            if (!visible || locked || canvas == null) return;
            if (!allShown) { RevealAll(); return; }
            locked = true;
            HbTheme.Sfx(HbSfx.Confirm);
            Action cb = onContinue;
            HbTween.Delay(0.14f, () => { if (cb != null) cb(); });
        }

        static string ValueText(long n, string suffix)
        {
            return string.IsNullOrEmpty(suffix) ? HbUI.Num(n) : HbUI.Num(n) + " " + suffix;
        }

        static void Reveal(Row r, bool instant)
        {
            HbTween.KillOwner(r);
            if (instant)
            {
                r.group.alpha = 1f;
                r.rt.anchoredPosition = new Vector2(Origin.x, r.y);
                if (r.count >= 0) r.value.text = ValueText(r.count, r.suffix);
                return;
            }
            HbTheme.Sfx(HbSfx.Move);
            float x = Origin.x;
            HbTween.Run(0.35f, k =>
            {
                r.group.alpha = k;
                r.rt.anchoredPosition = new Vector2(x - 28f * (1f - k), r.y);
            }, null, HbEase.OutCubic, 0f, r);
            if (r.count > 0)
            {
                long shown = -1;
                HbTween.Run(CountTime, k =>
                {
                    long v = (long)Math.Round(r.count * (double)k);
                    if (v == shown) return;
                    shown = v;
                    r.value.text = ValueText(v, r.suffix);
                }, null, HbEase.OutCubic, 0.1f, r);
            }
        }

        static void RevealAll()
        {
            for (int i = 0; i < rows.Count; i++) Reveal(rows[i], true);
            nextRow = rows.Count;
            Finish();
        }

        static void Finish()
        {
            if (allShown) return;
            allShown = true;
            if (hintGroup != null) HbUI.Fade(hintGroup, 1f, 0.35f, null, 0.25f);
        }

        static void Tick(float dt)
        {
            if (canvas == null || !visible) return;

            // 배경을 아주 느리게 확대합니다. 화면 크기가 바뀌어도 여기서 다시 맞춰집니다.
            if (back != null && back.enabled)
            {
                backTime += dt;
                HbUI.Cover(back.rectTransform, backSprite, 1f + Mathf.Min(0.1f, BackdropZoomPerSecond * backTime));
            }

            if (!allShown)
            {
                clock += dt;
                while (nextRow < rows.Count && clock >= 0.55f + nextRow * RowInterval)
                {
                    Reveal(rows[nextRow], false);
                    nextRow++;
                }
                if (nextRow >= rows.Count && clock >= 0.55f + Mathf.Max(0, rows.Count - 1) * RowInterval + CountTime) Finish();
            }

#if ENABLE_LEGACY_INPUT_MANAGER
            // 화면을 띄운 바로 그 프레임의 입력은 무시합니다. (이 화면으로 넘어오게 만든 키가 곧바로 "계속"이 되지 않도록)
            if (!locked && Time.frameCount != showFrame)
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)
                    || Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0)) Continue();
            }
#endif
        }

        internal static void ResetStatics()
        {
            canvas = null; group = null; hintGroup = null; back = null; backSprite = null;
            rows.Clear();
            onContinue = null;
            visible = false; locked = false; allShown = false;
            showFrame = -1; nextRow = 0;
            clock = 0f; backTime = 0f;
        }
    }
}
