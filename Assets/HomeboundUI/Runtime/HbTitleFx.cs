using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>
    /// 타이틀 화면의 움직임입니다. 정지 그림인 배경을 아주 느리게 확대하고, 별 몇 개를 깜빡이게 하고,
    /// 로고를 한 박자 늦게 떠오르게 합니다.
    ///
    ///   HbTitleFx.Begin(배경, 로고);   // 타이틀에 들어갈 때. 배경과 로고는 원본이 그리는 물체(Transform)
    ///   HbTitleFx.End();               // 타이틀을 떠날 때 (크기를 원래대로 돌려놓습니다)
    ///
    /// 배경이나 로고가 없으면 null 을 넘기면 됩니다. 별만 쓰려면 Begin(null, null).
    /// </summary>
    public static class HbTitleFx
    {
        /// <summary>배경을 얼마나(0.03 = 3%) 몇 초에 걸쳐 키울지. 다 커지면 같은 속도로 되돌아옵니다.</summary>
        public static float ZoomAmount = 0.03f, ZoomSeconds = 20f;
        /// <summary>깜빡이는 별의 수. 0 이면 그리지 않습니다.</summary>
        public static int StarCount = 22;
        /// <summary>별을 뿌리는 영역(화면 비율, 왼쪽 아래가 0,0). 기본은 화면 위쪽 절반.</summary>
        public static Rect StarArea = new Rect(0.04f, 0.5f, 0.92f, 0.46f);

        class Star
        {
            public Image img;
            public float phase, speed, peak;
        }

        static readonly List<Star> stars = new List<Star>();
        static readonly System.Random rng = new System.Random(3);
        static Canvas canvas;
        static Transform backdrop, logo;
        static Vector3 backdropScale, logoScale, logoPos;
        static float time;
        static bool active, registered;

        public static bool IsActive { get { return active; } }

        static float Rand(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

        public static void Begin(Transform backdropTransform, Transform logoTransform)
        {
            End();
            active = true;
            time = 0f;
            backdrop = backdropTransform;
            logo = logoTransform;
            if (backdrop != null) backdropScale = backdrop.localScale;
            if (logo != null)
            {
                logoScale = logo.localScale;
                logoPos = logo.localPosition;
                // 로고: 배경보다 0.3초 늦게, 조금 아래에서 떠오르며 커집니다.
                Transform l = logo;
                Vector3 s = logoScale, p = logoPos;
                l.localScale = Vector3.zero;
                HbTween.Run(0.7f, k =>
                {
                    if (l == null) return;
                    l.localScale = s * Mathf.LerpUnclamped(0.92f, 1f, k);
                    l.localPosition = p + new Vector3(0f, -18f * (1f - k) * Mathf.Max(0.01f, Mathf.Abs(s.y)), 0f);
                }, () => { if (l != null) { l.localScale = s; l.localPosition = p; } }, HbEase.OutCubic, 0.3f, stars);
            }

            if (StarCount > 0)
            {
                canvas = HbUI.CreateCanvas("HbTitleFxCanvas", HbTheme.MenuSortingOrder - 1);
                var root = HbUI.Rect("stars", canvas.transform);
                HbUI.Fill(root);
                Vector2 size = HbTheme.ReferenceResolution;
                for (int i = 0; i < StarCount; i++)
                {
                    var st = new Star { phase = Rand(0f, 6.28f), speed = Rand(0.5f, 1.6f), peak = Rand(0.35f, 0.95f) };
                    st.img = HbUI.Img("star", root, HbSprites.Soft, HbUI.A(Color.white, 0f));
                    st.img.raycastTarget = false;
                    float d = Rand(6f, 16f) * (i % 7 == 0 ? 2f : 1f);
                    Vector2 pos = new Vector2((StarArea.x + Rand(0f, 1f) * StarArea.width) * size.x, (StarArea.y + Rand(0f, 1f) * StarArea.height) * size.y);
                    HbUI.Place(st.img.rectTransform, HbUI.BL, HbUI.MC, pos, new Vector2(d, d));
                    stars.Add(st);
                }
            }
            if (!registered) { registered = true; HbRuntime.AddTicker(Tick); }
        }

        public static void End()
        {
            if (!active) return;
            active = false;
            HbTween.KillOwner(stars);
            if (backdrop != null) backdrop.localScale = backdropScale;
            if (logo != null) { logo.localScale = logoScale; logo.localPosition = logoPos; }
            backdrop = null; logo = null;
            stars.Clear();
            if (canvas != null) HbUI.Kill(canvas.gameObject);
            canvas = null;
        }

        static void Tick(float dt)
        {
            if (!active) return;
            time += dt;
            if (backdrop != null)
            {
                // 0 → 1 → 0 을 부드럽게 오갑니다.
                float k = 0.5f - 0.5f * Mathf.Cos(time / Mathf.Max(0.1f, ZoomSeconds) * Mathf.PI);
                backdrop.localScale = backdropScale * (1f + ZoomAmount * k);
            }
            float fadeIn = Mathf.Clamp01((time - 0.4f) / 1.2f);
            for (int i = 0; i < stars.Count; i++)
            {
                Star s = stars[i];
                if (s.img == null) continue;
                float tw = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(s.phase + time * s.speed), 3f);
                s.img.color = HbUI.A(Color.white, fadeIn * s.peak * (0.15f + 0.85f * tw));
            }
        }

        internal static void ResetStatics()
        {
            stars.Clear();
            canvas = null; backdrop = null; logo = null;
            active = false; registered = false; time = 0f;
            ZoomAmount = 0.03f; ZoomSeconds = 20f; StarCount = 22;
            StarArea = new Rect(0.04f, 0.5f, 0.92f, 0.46f);
        }
    }
}
