using System;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>타격 판정. Miss 는 빗나감이 아니라 "보통 타격"입니다(광물은 그대로 캐집니다).</summary>
    public enum HbStrike { Miss, Good, Perfect }

    /// <summary>
    /// 채굴 타이밍 고리. 표시가 고리를 따라 돌고, 밝은 구간에서 치면 더 많이 캡니다.
    /// 누르고만 있어도 캐지되, 맞춰 치면 빨라지는 구조를 위한 것입니다(설계안 1장).
    ///
    ///   HbMineTiming.Begin(광물의_화면_좌표);          // 광물 앞에 섰을 때
    ///   HbStrike r = HbMineTiming.Strike();            // 채굴 키를 누른 순간
    ///   캐는_양 = 기본량 * HbMineTiming.Multiplier(r); // 보통 1배, 좋음 1.5배, 완벽 2배
    ///   HbMineTiming.End();                            // 광물이 깨지거나 멀어졌을 때
    ///
    /// 완벽을 이어 치면 Combo 가 오르고 표시가 조금씩 빨라집니다. 보통 타격이 나오면 Combo 는 0으로 돌아갑니다.
    /// 일시정지 중에는 표시가 멈춥니다.
    /// </summary>
    public static class HbMineTiming
    {
        /// <summary>고리 지름 (1920×1080 기준 픽셀).</summary>
        public static float Size = 150f;
        /// <summary>표시가 1초에 도는 바퀴 수.</summary>
        public static float Speed = 0.85f;
        /// <summary>완벽을 이어 칠 때마다 더해지는 속도와 그 한도.</summary>
        public static float SpeedPerCombo = 0.07f, MaxSpeed = 1.6f;
        /// <summary>좋음 구간과 그 안의 완벽 구간의 폭(도).</summary>
        public static float ZoneDegrees = 78f, PerfectDegrees = 24f;
        public static float MissMultiplier = 1f, GoodMultiplier = 1.5f, PerfectMultiplier = 2f;
        public static string TextGood = "좋아요", TextPerfect = "완벽!";
        /// <summary>효과음 id. 원본에 없으면 무시됩니다.</summary>
        public static string SfxGood = "mine_good", SfxPerfect = "mine_perfect";
        /// <summary>구간 위치를 정하는 난수의 씨앗. 0이면 매번 다릅니다.</summary>
        public static int Seed = 0;
        /// <summary>
        /// true 면 고리를 띄우지 않고 모든 타격을 "좋음"(1.5배)으로 칩니다.
        /// 박자 맞추기가 어려운 사람을 위한 설정입니다(설정의 "채굴 타이밍: 끔").
        /// </summary>
        public static bool Assist = false;

        /// <summary>칠 때마다 불립니다 (판정, 그 뒤의 Combo).</summary>
        public static event Action<HbStrike, int> Struck;

        public static bool IsActive { get { return active; } }
        /// <summary>완벽을 이어 친 횟수.</summary>
        public static int Combo { get { return combo; } }
        /// <summary>표시의 위치(위에서 시계 방향, 0~360도).</summary>
        public static float MarkerAngle { get { return marker; } }
        /// <summary>밝은 구간의 가운데(위에서 시계 방향, 0~360도).</summary>
        public static float ZoneCenter { get { return zone; } }
        public static float CurrentSpeed { get { return Mathf.Min(MaxSpeed, Speed + SpeedPerCombo * combo); } }

        const int DotCount = 60;

        static Canvas canvas;
        static RectTransform root;
        static CanvasGroup group;
        static readonly Image[] dots = new Image[DotCount];
        static Image markerImg;
        static Text resultText, comboText;
        static bool active;
        static float marker, zone;
        static int combo;
        static Func<Vector2> follow;
        static System.Random rng;
        static HbTweenHandle resultTween;

        /// <summary>고리를 화면의 한 점에 띄웁니다.</summary>
        public static void Begin(Vector2 screenPos)
        {
            follow = null;
            Open();
            MoveTo(screenPos);
        }

        /// <summary>고리를 띄우고, 매 프레임 주어진 함수가 돌려주는 화면 좌표를 따라가게 합니다(광물의 WorldToScreenPoint 등).</summary>
        public static void Begin(Func<Vector2> screenPosEachFrame)
        {
            follow = screenPosEachFrame;
            Open();
            if (follow != null) MoveTo(follow());
        }

        static void Open()
        {
            if (rng == null) rng = Seed != 0 ? new System.Random(Seed) : new System.Random();
            if (Assist)
            {
                active = true; combo = 0;
                if (group != null) group.alpha = 0f;
                return;
            }
            if (canvas == null) Build();
            active = true;
            combo = 0;
            marker = 0f;
            zone = 90f + (float)rng.NextDouble() * 180f;
            resultText.text = "";
            comboText.text = "";
            Paint();
            group.alpha = 0f;
            HbUI.Fade(group, 1f, 0.15f);
            HbRuntime.AddTicker(Tick);
        }

        static void Build()
        {
            canvas = HbUI.CreateCanvas("HbMineTimingCanvas", HbTheme.HudSortingOrder + 2);
            root = HbUI.Rect("ring", canvas.transform);
            HbUI.Place(root, HbUI.MC, HbUI.MC, Vector2.zero, new Vector2(Size, Size));
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;

            var back = HbUI.Img("back", root, HbSprites.Soft, new Color(0f, 0.02f, 0.05f, 0.7f));
            HbUI.Place(back.rectTransform, HbUI.MC, HbUI.MC, Vector2.zero, new Vector2(Size * 1.5f, Size * 1.5f));

            float radius = Size * 0.5f;
            for (int i = 0; i < DotCount; i++)
            {
                float a = i * (360f / DotCount) * Mathf.Deg2Rad;
                dots[i] = HbUI.Img("dot", root, HbSprites.Dot, HbTheme.TextMuted);
                HbUI.Place(dots[i].rectTransform, HbUI.MC, HbUI.MC, new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * radius, new Vector2(8f, 8f));
            }
            markerImg = HbUI.Img("marker", root, HbSprites.Dot, Color.white);
            HbUI.Place(markerImg.rectTransform, HbUI.MC, HbUI.MC, new Vector2(0f, radius), new Vector2(24f, 24f));

            resultText = HbUI.Label("result", root, "", HbTheme.SizeTitle, HbTheme.Gold, TextAnchor.MiddleCenter, true);
            HbUI.Place(resultText.rectTransform, HbUI.MC, HbUI.MC, new Vector2(0f, 4f), new Vector2(Size * 1.6f, 40f));
            comboText = HbUI.Label("combo", root, "", HbTheme.SizeSmall, HbTheme.Gold, TextAnchor.MiddleCenter);
            HbUI.Place(comboText.rectTransform, HbUI.BC, HbUI.TC, new Vector2(0f, -16f), new Vector2(Size * 1.6f, 24f));
        }

        /// <summary>고리를 다른 화면 좌표로 옮깁니다.</summary>
        public static void MoveTo(Vector2 screenPos)
        {
            if (canvas == null) return;
            Vector2 local;
            var rect = (RectTransform)canvas.transform;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPos, canvas.worldCamera, out local))
                root.anchoredPosition = local;
        }

        /// <summary>두 각도의 차이(0~180도).</summary>
        static float Gap(float a, float b) { return Mathf.Abs(Mathf.DeltaAngle(a, b)); }

        /// <summary>표시가 markerAngle, 구간 가운데가 zoneCenter 일 때의 판정.</summary>
        public static HbStrike Judge(float markerAngle, float zoneCenter)
        {
            float gap = Gap(markerAngle, zoneCenter);
            if (gap <= PerfectDegrees * 0.5f) return HbStrike.Perfect;
            return gap <= ZoneDegrees * 0.5f ? HbStrike.Good : HbStrike.Miss;
        }

        public static float Multiplier(HbStrike result)
        {
            return result == HbStrike.Perfect ? PerfectMultiplier : result == HbStrike.Good ? GoodMultiplier : MissMultiplier;
        }

        /// <summary>지금 치면 어떤 판정인지 정하고, 구간을 새 자리로 옮깁니다. 고리가 떠 있지 않으면 보통 타격.</summary>
        public static HbStrike Strike()
        {
            if (!active) return HbStrike.Miss;
            if (Assist) return HbStrike.Good;
            HbStrike result = Judge(marker, zone);
            if (result == HbStrike.Perfect) combo++;
            else if (result == HbStrike.Miss) combo = 0;

            // 다음 구간: 지금 표시보다 최소 1/4바퀴 앞, 최대 3/4바퀴 앞
            zone = Mathf.Repeat(marker + 90f + (float)rng.NextDouble() * 180f, 360f);

            if (canvas != null)
            {
                Paint();
                if (result != HbStrike.Miss)
                {
                    resultText.text = result == HbStrike.Perfect ? TextPerfect : TextGood;
                    resultText.color = result == HbStrike.Perfect ? HbTheme.Gold : HbTheme.Accent;
                    HbUI.Punch(resultText.transform, result == HbStrike.Perfect ? 0.35f : 0.18f, 0.25f);
                    HbUI.Punch(root, 0.08f, 0.2f);
                    HbTheme.Sfx(result == HbStrike.Perfect ? SfxPerfect : SfxGood);
                    if (resultTween != null) resultTween.Kill();
                    resultTween = HbTween.Delay(0.55f, () => { if (resultText != null) resultText.text = ""; }, resultText);
                }
                else resultText.text = "";
                comboText.text = combo >= 2 ? "× " + combo : "";
            }

            if (Struck != null)
            {
                try { Struck(result, combo); }
                catch (Exception e) { Debug.LogException(e); }
            }
            return result;
        }

        public static void End()
        {
            if (!active) return;
            active = false;
            follow = null;
            combo = 0;
            if (group != null) HbUI.Fade(group, 0f, HbUI.FadeOutTime);
        }

        static void Paint()
        {
            float step = 360f / DotCount;
            for (int i = 0; i < DotCount; i++)
            {
                float gap = Gap(i * step, zone);
                bool perfect = gap <= PerfectDegrees * 0.5f, good = gap <= ZoneDegrees * 0.5f;
                dots[i].color = perfect ? HbTheme.Gold : good ? HbTheme.Accent : HbUI.A(HbTheme.Text, 0.5f);
                float s = perfect ? 16f : good ? 13f : 7f;
                dots[i].rectTransform.sizeDelta = new Vector2(s, s);
            }
        }

        static void Tick(float dt)
        {
            if (!active || canvas == null || Assist) return;
            if (follow != null) MoveTo(follow());
            if (HbPause.IsVisible || HbSettings.IsVisible) return;
            marker = Mathf.Repeat(marker + CurrentSpeed * 360f * dt, 360f);
            float a = marker * Mathf.Deg2Rad;
            markerImg.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (Size * 0.5f);
            markerImg.color = Judge(marker, zone) == HbStrike.Miss ? Color.white : HbTheme.Gold;
        }

        /// <summary>테스트용: 표시를 원하는 각도에 놓습니다.</summary>
        internal static void SetMarker(float angle) { marker = Mathf.Repeat(angle, 360f); }

        internal static void ResetStatics()
        {
            canvas = null; root = null; group = null; markerImg = null; resultText = null; comboText = null;
            for (int i = 0; i < DotCount; i++) dots[i] = null;
            active = false; marker = 0f; zone = 0f; combo = 0;
            follow = null; rng = null; resultTween = null;
            Struck = null; Seed = 0;
        }
    }
}
