using System;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>
    /// 설계안 2장과 5장의 숫자를 계산하는 함수 모음. 화면은 없고 값만 돌려줍니다.
    /// 원본의 이동·채굴 코드가 이 값을 곱해 쓰면 됩니다. 숫자는 모두 공개 값이라 여기서 고칠 수 있습니다.
    ///
    ///   속도 = 기본속도 * HbRules.CargoSpeed(화물 / 화물한도);
    ///   캔양 = 기본량 * HbRules.DistanceYield(기지까지의_거리);
    /// </summary>
    public static class HbRules
    {
        /// <summary>화물이 가득일 때 줄어드는 속도의 비율. 0.35 면 가득 찼을 때 65%.</summary>
        public static float CargoSlow = 0.35f;
        /// <summary>거리 구간의 경계(m)와 구간별 광물 배수.</summary>
        public static float[] DistanceEdges = { 40f, 90f };
        public static float[] DistanceYields = { 1f, 1.6f, 2.5f };
        /// <summary>얼음 행성: 평소 대비 감속 비율(화물 0일 때, 가득일 때).</summary>
        public static float IceBrakeEmpty = 0.25f, IceBrakeFull = 1f / 6f;
        /// <summary>회차마다 목표량에 곱해지는 값.</summary>
        public static float GoalGrowthPerRun = 1.4f;

        /// <summary>화물 비율(0~1)에 따른 이동 속도 배수. 제곱이라 절반까지는 거의 티가 나지 않습니다.</summary>
        public static float CargoSpeed(float fill01) { return CargoSpeed(fill01, CargoSlow); }

        public static float CargoSpeed(float fill01, float slow)
        {
            float f = Mathf.Clamp01(fill01);
            return 1f - Mathf.Clamp01(slow) * f * f;
        }

        /// <summary>기지에서의 거리(m)가 속한 구간. 0 가까움, 1 중간, 2 멂.</summary>
        public static int DistanceTier(float meters)
        {
            int t = 0;
            while (t < DistanceEdges.Length && meters >= DistanceEdges[t]) t++;
            return t;
        }

        /// <summary>기지에서의 거리(m)에 따른 광물 배수.</summary>
        public static float DistanceYield(float meters)
        {
            return DistanceYields[Mathf.Min(DistanceTier(meters), DistanceYields.Length - 1)];
        }

        /// <summary>얼음 행성에서의 감속 배수. 화물이 무거울수록 더 밀립니다.</summary>
        public static float IceBrake(float fill01) { return Mathf.Lerp(IceBrakeEmpty, IceBrakeFull, Mathf.Clamp01(fill01)); }

        /// <summary>n 회차(1부터)의 목표량. 1회차는 baseGoal 그대로.</summary>
        public static long RunGoal(long baseGoal, int run)
        {
            return (long)Math.Round(baseGoal * Math.Pow(GoalGrowthPerRun, Math.Max(0, run - 1)));
        }
    }

    /// <summary>
    /// 용암 행성의 열(설계안 5장). 기지 밖에 있으면 차고, 가득 차면 일정 간격으로 화물을 잃습니다.
    ///
    ///   int burns = HbHeat.Step(Time.deltaTime, 기지_근처인가);
    ///   for (int i = 0; i < burns; i++) 화물 -= Mathf.CeilToInt(화물 * HbHeat.BurnFraction);
    ///   HbFieldStatus.SetHeat(HbHeat.Value01);
    /// </summary>
    public static class HbHeat
    {
        /// <summary>기지 밖에서 가득 차기까지의 시간(초).</summary>
        public static float FillSeconds = 60f;
        /// <summary>기지 근처에서 식는 속도(차는 속도의 몇 배인가).</summary>
        public static float CoolMultiplier = 3f;
        /// <summary>가득 찬 동안 화물을 잃는 간격(초)과 한 번에 잃는 비율.</summary>
        public static float BurnInterval = 5f, BurnFraction = 0.1f;

        public static float Value01 { get { return value; } }
        public static bool Overheated { get { return value >= 1f; } }
        /// <summary>이번 방문에서 화물을 잃은 횟수. "식지 않는" 도전 과제의 판정에 씁니다.</summary>
        public static int Burns { get { return burns; } }

        static float value, burnTimer;
        static int burns;

        /// <summary>한 프레임 진행합니다. 이번 프레임에 화물을 잃어야 하는 횟수(보통 0, 가끔 1)를 돌려줍니다.</summary>
        public static int Step(float dt, bool nearBase)
        {
            float rate = 1f / Mathf.Max(0.01f, FillSeconds);
            value = Mathf.Clamp01(value + (nearBase ? -rate * CoolMultiplier : rate) * dt);
            if (value < 1f) { burnTimer = 0f; return 0; }
            burnTimer += dt;
            int n = 0;
            while (burnTimer >= BurnInterval) { burnTimer -= BurnInterval; n++; }
            burns += n;
            return n;
        }

        /// <summary>행성에 도착했을 때: 열과 기록을 0으로.</summary>
        public static void Reset() { value = 0f; burnTimer = 0f; burns = 0; }

        internal static void ResetStatics()
        {
            Reset();
            FillSeconds = 60f; CoolMultiplier = 3f; BurnInterval = 5f; BurnFraction = 0.1f;
        }
    }

    /// <summary>
    /// 화물 패널 바로 위의 작은 상태 줄: 지금 이동 속도("이동 78%")와 열 막대.
    /// 둘 다 필요할 때만 보입니다.
    ///
    ///   HbFieldStatus.SetSpeed(HbRules.CargoSpeed(화물비율));   // 99% 이상이면 숨습니다
    ///   HbFieldStatus.SetHeat(HbHeat.Value01);                  // 용암 행성에서만. 다른 곳에서는 HideHeat()
    /// </summary>
    public static class HbFieldStatus
    {
        public static string SpeedText = "이동 {0}%", HeatLabel = "열", HeatFullText = "화물이 녹고 있습니다";

        static Canvas canvas;
        static RectTransform root;
        static CanvasGroup speedGroup, heatGroup;
        static Text speedLabel, heatNote;
        static HbBar heatBar;
        static int speedShown = -1;
        static float heatShown = -1f;
        static bool heatOn, speedOn;

        static void Ensure()
        {
            if (canvas != null) return;
            canvas = HbUI.CreateCanvas("HbFieldStatusCanvas", HbTheme.HudSortingOrder + 1);
            root = HbUI.Rect("status", canvas.transform);
            // 화물 패널(왼쪽 아래 400×84) 바로 위
            HbUI.Place(root, HbUI.BL, HbUI.BL, new Vector2(HbTheme.Margin, HbTheme.Margin + 92f), new Vector2(400f, 64f));

            var sp = HbUI.Rect("speed", root);
            HbUI.Place(sp, HbUI.BL, HbUI.BL, Vector2.zero, new Vector2(400f, 26f));
            speedGroup = sp.gameObject.AddComponent<CanvasGroup>();
            speedGroup.alpha = 0f;
            speedLabel = HbUI.Label("label", sp, "", HbTheme.SizeSmall, HbTheme.Warn, TextAnchor.MiddleLeft, true);
            HbUI.Place(speedLabel.rectTransform, HbUI.ML, HbUI.ML, new Vector2(HbTheme.Pad, 0f), new Vector2(300f, 26f));

            var ht = HbUI.Rect("heat", root);
            HbUI.Place(ht, HbUI.BL, HbUI.BL, new Vector2(0f, 30f), new Vector2(400f, 30f));
            heatGroup = ht.gameObject.AddComponent<CanvasGroup>();
            heatGroup.alpha = 0f;
            var cap = HbUI.Label("caption", ht, HeatLabel, HbTheme.SizeSmall, HbTheme.TextDim, TextAnchor.MiddleLeft);
            HbUI.Place(cap.rectTransform, HbUI.ML, HbUI.ML, new Vector2(HbTheme.Pad, 0f), new Vector2(40f, 26f));
            heatBar = HbUI.Bar("bar", ht, HbTheme.Warn);
            HbUI.Place(heatBar.rt, HbUI.ML, HbUI.ML, new Vector2(HbTheme.Pad + 40f, 0f), new Vector2(150f, 10f));
            heatNote = HbUI.Label("note", ht, "", HbTheme.SizeSmall, HbTheme.Danger, TextAnchor.MiddleLeft);
            HbUI.Place(heatNote.rectTransform, HbUI.ML, HbUI.ML, new Vector2(HbTheme.Pad + 202f, 0f), new Vector2(200f, 26f));
        }

        /// <summary>이동 속도 배수(0~1). 0.995 이상이면 숨깁니다.</summary>
        public static void SetSpeed(float factor)
        {
            int pct = Mathf.RoundToInt(Mathf.Clamp01(factor) * 100f);
            bool on = pct < 100;
            if (!on && canvas == null) return;
            Ensure();
            if (pct != speedShown)
            {
                speedShown = pct;
                speedLabel.text = string.Format(SpeedText, pct);
                speedLabel.color = pct <= 80 ? HbTheme.Danger : HbTheme.Warn;
            }
            if (on != speedOn) { speedOn = on; HbUI.Fade(speedGroup, on ? 1f : 0f, 0.2f); }
        }

        /// <summary>열(0~1)을 보여 줍니다. 가득 차면 빨강과 경고 문구.</summary>
        public static void SetHeat(float value01)
        {
            Ensure();
            float v = Mathf.Clamp01(value01);
            if (!heatOn) { heatOn = true; HbUI.Fade(heatGroup, 1f, 0.2f); }
            if (Mathf.Abs(v - heatShown) < 0.002f) return;
            bool wasFull = heatShown >= 1f;
            heatShown = v;
            heatBar.Set(v, true);
            heatBar.fill.color = v >= 1f ? HbTheme.Danger : v >= 0.75f ? HbTheme.Warn : HbTheme.Gold;
            heatNote.text = v >= 1f ? HeatFullText : "";
            if (v >= 1f && !wasFull) HbUI.Punch(heatBar.rt, 0.12f, 0.3f);
        }

        public static void HideHeat()
        {
            if (!heatOn) return;
            heatOn = false; heatShown = -1f;
            if (heatGroup != null) HbUI.Fade(heatGroup, 0f, 0.2f);
        }

        /// <summary>둘 다 숨깁니다(타이틀, 이동 화면).</summary>
        public static void Hide()
        {
            HideHeat();
            if (speedOn) { speedOn = false; if (speedGroup != null) HbUI.Fade(speedGroup, 0f, 0.2f); }
        }

        internal static void ResetStatics()
        {
            canvas = null; root = null; speedGroup = null; heatGroup = null;
            speedLabel = null; heatNote = null; heatBar = null;
            speedShown = -1; heatShown = -1f; heatOn = false; speedOn = false;
        }
    }
}
