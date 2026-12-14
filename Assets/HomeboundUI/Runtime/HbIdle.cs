using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>
    /// 자리를 비운 동안의 보상(설계안 4장): 꺼져 있던 시간을 재고, 그동안 쌓인 양을 한 화면으로 보여 줍니다.
    ///
    ///   HbIdle.Stamp();                                    // 저장할 때마다 (지금 시각을 적어 둡니다)
    ///   double sec = HbIdle.ElapsedSeconds();              // 이어하기 직후: 꺼져 있던 시간(초), 최대 CapSeconds
    ///   long gain = HbIdle.Earned(분당_생산량, sec);       // 그동안 쌓인 양
    ///   HbIdle.ShowReport(sec, names, amounts, () => 광물에_더하기());   // Enter 로 받기
    ///
    /// 60초 미만이거나 쌓인 것이 없으면 ShowReport 는 화면 없이 바로 collected 를 부릅니다.
    /// </summary>
    public static class HbIdle
    {
        /// <summary>이 시간(초)보다 오래 비워도 더 쌓이지 않습니다. 기본 2시간.</summary>
        public static double CapSeconds = 7200;
        /// <summary>이보다 짧게 비웠으면 화면을 띄우지 않습니다.</summary>
        public static double MinSeconds = 60;
        public static string Caption = "자리를 비운 동안", ButtonText = "받기";
        public static string CapNote = "기지는 최대 {0}까지만 쌓아 둡니다";
        /// <summary>지금 시각을 돌려주는 함수. 테스트에서 바꿔 끼웁니다.</summary>
        public static Func<DateTime> Clock = () => DateTime.UtcNow;

        public static bool IsVisible { get { return visible; } }

        const string Pref = "hb.idle.stamp";

        static Canvas canvas;
        static CanvasGroup group;
        static Action onCollected;
        static bool visible;
        static int showFrame = -1;

        /// <summary>지금 시각을 적어 둡니다. 저장할 때와 게임을 끌 때 부르세요.</summary>
        public static void Stamp()
        {
            PlayerPrefs.SetString(Pref, Clock().Ticks.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>마지막 Stamp 뒤로 지난 시간(초). 기록이 없거나 시계가 거꾸로 갔으면 0. CapSeconds 를 넘지 않습니다.</summary>
        public static double ElapsedSeconds()
        {
            long ticks;
            if (!long.TryParse(PlayerPrefs.GetString(Pref, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks)) return 0;
            double sec = (Clock() - new DateTime(ticks, DateTimeKind.Utc)).TotalSeconds;
            return sec <= 0 ? 0 : Math.Min(sec, CapSeconds);
        }

        /// <summary>분당 생산량으로 seconds 동안 쌓인 양(내림).</summary>
        public static long Earned(double perMinute, double seconds)
        {
            return perMinute <= 0 || seconds <= 0 ? 0 : (long)Math.Floor(perMinute * seconds / 60.0);
        }

        /// <summary>"2시간 14분", "45분", "30초"</summary>
        public static string Duration(double seconds)
        {
            int s = (int)Math.Floor(seconds);
            if (s < 60) return s + "초";
            int h = s / 3600, m = (s % 3600) / 60;
            if (h == 0) return m + "분";
            return m == 0 ? h + "시간" : h + "시간 " + m + "분";
        }

        /// <summary>
        /// 쌓인 양을 보여 주고 Enter(또는 클릭)로 받게 합니다. names 와 amounts 는 같은 길이, 0인 줄은 빠집니다.
        /// icons 는 없어도 됩니다. 화면을 띄웠으면 true.
        /// </summary>
        public static bool ShowReport(double seconds, string[] names, long[] amounts, Action collected, Sprite[] icons = null)
        {
            int shown = 0;
            if (names != null && amounts != null)
                for (int i = 0; i < names.Length && i < amounts.Length; i++) if (amounts[i] > 0) shown++;
            if (seconds < MinSeconds || shown == 0)
            {
                if (collected != null) collected();
                return false;
            }
            if (canvas != null) HbUI.Kill(canvas.gameObject);
            onCollected = collected;
            visible = true;
            showFrame = Time.frameCount;

            canvas = HbUI.CreateCanvas("HbIdleCanvas", HbTheme.MenuSortingOrder + 12);
            var root = HbUI.Rect("idle", canvas.transform);
            HbUI.Fill(root);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0f;
            var dim = HbUI.Img("dim", root, HbSprites.White, new Color(0f, 0.01f, 0.03f, 0.7f));
            HbUI.Fill(dim.rectTransform);

            bool capped = seconds >= CapSeconds - 0.5;
            const float W = 620f, RowH = 54f;
            float h = 150f + shown * RowH + (capped ? 34f : 0f) + 96f;
            var panel = HbUI.Panel("panel", root, true, true);
            HbUI.Place(panel.rt, HbUI.MC, HbUI.MC, Vector2.zero, new Vector2(W, h));
            if (panel.glow != null) panel.glow.color = HbUI.A(HbTheme.Gold, 0.3f);

            var cap = HbUI.Label("caption", panel.rt, Caption, HbTheme.SizeBody, HbTheme.Gold, TextAnchor.MiddleCenter, true);
            HbUI.Place(cap.rectTransform, HbUI.TC, HbUI.TC, new Vector2(0f, -28f), new Vector2(W - 60f, 28f));
            var time = HbUI.Label("time", panel.rt, Duration(seconds), 50, HbTheme.Text, TextAnchor.MiddleCenter, true);
            HbUI.Place(time.rectTransform, HbUI.TC, HbUI.TC, new Vector2(0f, -62f), new Vector2(W - 60f, 64f));

            int row = 0;
            for (int i = 0; i < names.Length && i < amounts.Length; i++)
            {
                if (amounts[i] <= 0) continue;
                float y = -150f - row * RowH;
                Sprite sp = icons != null && i < icons.Length ? icons[i] : null;
                if (sp != null)
                {
                    var ic = HbUI.Img("icon", panel.rt, sp, Color.white);
                    ic.preserveAspect = true;
                    HbUI.Place(ic.rectTransform, HbUI.TL, HbUI.ML, new Vector2(70f, y - RowH * 0.5f + 6f), new Vector2(40f, 40f));
                }
                var n = HbUI.Label("name", panel.rt, names[i], HbTheme.SizeHeading, HbTheme.Text, TextAnchor.MiddleLeft);
                HbUI.Place(n.rectTransform, HbUI.TL, HbUI.ML, new Vector2(sp != null ? 122f : 70f, y - RowH * 0.5f + 6f), new Vector2(300f, 34f));
                var a = HbUI.Label("amount", panel.rt, "+" + HbUI.Num(amounts[i]), HbTheme.SizeTitle, HbTheme.Gold, TextAnchor.MiddleRight, true);
                HbUI.Place(a.rectTransform, HbUI.TR, HbUI.MR, new Vector2(-70f, y - RowH * 0.5f + 6f), new Vector2(220f, 36f));
                Text aa = a;
                HbUI.Fade(aa.gameObject.AddComponent<CanvasGroup>(), 1f, 0.3f, null, 0.15f + 0.12f * row);
                aa.GetComponent<CanvasGroup>().alpha = 0f;
                row++;
            }
            if (capped)
            {
                var note = HbUI.Label("cap", panel.rt, string.Format(CapNote, Duration(CapSeconds)), HbTheme.SizeTiny, HbTheme.TextMuted, TextAnchor.MiddleCenter);
                HbUI.Place(note.rectTransform, HbUI.BC, HbUI.BC, new Vector2(0f, 96f), new Vector2(W - 60f, 22f));
            }

            var btn = HbUI.Panel("button", panel.rt, false, true);
            HbUI.Place(btn.rt, HbUI.BC, HbUI.BC, new Vector2(0f, 28f), new Vector2(300f, 58f));
            btn.fill.color = HbTheme.PanelFillActive;
            btn.line.color = HbTheme.Accent;
            if (btn.glow != null) btn.glow.color = HbUI.A(HbTheme.Accent, 0.4f);
            float kw;
            var k = HbUI.KeyCap(btn.rt, "Enter", 30f, out kw);
            var lbl = HbUI.Label("label", btn.rt, ButtonText, HbTheme.SizeTitle, HbTheme.Text, TextAnchor.MiddleLeft, true);
            float lw = Mathf.Ceil(lbl.preferredWidth);
            float start = -(kw + 12f + lw) * 0.5f;
            HbUI.Place(k, HbUI.MC, HbUI.ML, new Vector2(start, 0f), new Vector2(kw, 30f));
            HbUI.Place(lbl.rectTransform, HbUI.MC, HbUI.ML, new Vector2(start + kw + 12f, 0f), new Vector2(lw + 4f, 36f));

            HbUI.Fade(group, 1f, 0.2f);
            HbRuntime.AddTicker(Tick);
            return true;
        }

        /// <summary>화면을 닫고 collected 를 부릅니다.</summary>
        public static void Collect()
        {
            if (!visible) return;
            visible = false;
            HbTheme.Sfx(HbSfx.Confirm);
            Canvas c = canvas;
            canvas = null;
            HbUI.Fade(group, 0f, HbUI.FadeOutTime, () => { if (c != null) HbUI.Kill(c.gameObject); });
            Action cb = onCollected;
            onCollected = null;
            if (cb != null) cb();
        }

        static void Tick(float dt)
        {
            if (canvas == null || !visible) return;
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Time.frameCount != showFrame &&
                (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetMouseButtonDown(0)))
                Collect();
#endif
        }

        internal static void ResetStatics()
        {
            canvas = null; group = null; onCollected = null;
            visible = false; showFrame = -1;
            CapSeconds = 7200; MinSeconds = 60;
            Clock = () => DateTime.UtcNow;
        }
    }
}
