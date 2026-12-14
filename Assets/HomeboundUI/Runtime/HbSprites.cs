using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace HbUiKit
{
    /// <summary>
    /// UI에 쓰는 틀, 막대, 아이콘 스프라이트를 코드로 만들어 줍니다.
    /// 모두 흰색으로 만들어 두고 Image.color 로 색을 입히므로, 색은 HbTheme 만 고치면 됩니다.
    ///
    /// StreamingAssets/Art/UI/ 에 같은 이름의 PNG(예: hb_chamfer_fill.png)가 있으면 그 파일을 대신 씁니다.
    /// 즉 PNG 파일은 "직접 그린 그림으로 바꾸고 싶을 때"만 필요하고, 없어도 동작합니다.
    /// 바꿔 그릴 때는 원래 PNG와 같은 픽셀 크기를 지켜야 늘어나는 구간(9-slice)이 맞습니다.
    /// 주의: PNG가 있으면 아래 Generate 코드를 고쳐도 화면이 바뀌지 않습니다. 코드를 고칠 때는 PNG를 지우세요.
    /// </summary>
    public static class HbSprites
    {
        /// <summary>캔버스 1단위당 텍스처 픽셀 수. 2 = 4K 화면까지 선명.</summary>
        public const float Density = 2f;
        /// <summary>글로우 스프라이트가 본체 바깥으로 번지는 폭(캔버스 단위).</summary>
        public const float GlowPad = 9.5f;
        /// <summary>PNG 덮어쓰기를 찾는 폴더 (StreamingAssets 기준).</summary>
        public static string OverrideFolder = "Art/UI";
        public static bool UseOverrides = true;

        public static readonly string[] Names =
        {
            "hb_white", "hb_chamfer_fill", "hb_chamfer_line", "hb_chamfer_glow", "hb_brackets",
            "hb_round_fill", "hb_round_line", "hb_dot", "hb_ring", "hb_soft",
            "hb_grad_h", "hb_grad_v", "hb_vignette",
            "hb_ic_check", "hb_ic_lock", "hb_ic_tri", "hb_ic_down", "hb_ic_diamond"
        };

        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        static readonly Dictionary<string, Sprite> streamCache = new Dictionary<string, Sprite>();

        public static Sprite White { get { return Get("hb_white"); } }
        public static Sprite ChamferFill { get { return Get("hb_chamfer_fill"); } }
        public static Sprite ChamferLine { get { return Get("hb_chamfer_line"); } }
        public static Sprite ChamferGlow { get { return Get("hb_chamfer_glow"); } }
        public static Sprite Brackets { get { return Get("hb_brackets"); } }
        public static Sprite RoundFill { get { return Get("hb_round_fill"); } }
        public static Sprite RoundLine { get { return Get("hb_round_line"); } }
        public static Sprite Dot { get { return Get("hb_dot"); } }
        public static Sprite Ring { get { return Get("hb_ring"); } }
        public static Sprite Soft { get { return Get("hb_soft"); } }
        public static Sprite GradH { get { return Get("hb_grad_h"); } }
        public static Sprite GradV { get { return Get("hb_grad_v"); } }
        public static Sprite Vignette { get { return Get("hb_vignette"); } }
        public static Sprite IconCheck { get { return Get("hb_ic_check"); } }
        public static Sprite IconLock { get { return Get("hb_ic_lock"); } }
        public static Sprite IconTri { get { return Get("hb_ic_tri"); } }
        public static Sprite IconDown { get { return Get("hb_ic_down"); } }
        public static Sprite IconDiamond { get { return Get("hb_ic_diamond"); } }

        public static Sprite Get(string name)
        {
            Sprite s;
            if (cache.TryGetValue(name, out s) && s != null) return s;

            Vector4 border;
            Texture2D generated = Generate(name, out border);
            Texture2D tex = generated;

            if (UseOverrides)
            {
                Texture2D over = TryLoadTexture(OverrideFolder + "/" + name + ".png", false);
                if (over != null)
                {
                    tex = over;
                    if (generated != null) HbUI.Kill(generated); // 쓰지 않는 쪽은 바로 정리
                }
            }
            if (tex == null)
            {
                Debug.LogWarning("[HomeboundUI] 알 수 없는 스프라이트: " + name);
                return null;
            }

            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f),
                100f * Density, 0, SpriteMeshType.FullRect, border);
            s.name = name;
            cache[name] = s;
            return s;
        }

        /// <summary>
        /// StreamingAssets 아래의 PNG/JPG를 스프라이트로 읽습니다. 예: LoadStreaming("Art/UI/ore_icon_0.png")
        /// 작은 크기로 줄여 그려도 거칠어지지 않도록 밉맵을 켭니다. 파일이 없으면 null.
        /// </summary>
        public static Sprite LoadStreaming(string relativePath)
        {
            Sprite s;
            if (streamCache.TryGetValue(relativePath, out s)) return s;
            Texture2D tex = TryLoadTexture(relativePath, true);
            if (tex != null)
            {
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Trilinear;
                tex.anisoLevel = 4;
                s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                s.name = Path.GetFileNameWithoutExtension(relativePath);
            }
            streamCache[relativePath] = s;
            return s;
        }

        static Texture2D TryLoadTexture(string relativePath, bool mipmaps)
        {
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, relativePath);
                if (!File.Exists(path)) return null;
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipmaps);
                if (!tex.LoadImage(bytes, false)) return null;
                return tex;
            }
            catch (Exception)
            {
                // WebGL, Android 등 파일을 직접 읽을 수 없는 플랫폼에서는 코드로 만든 스프라이트를 씁니다.
                return null;
            }
        }

        // ── 코드로 그리기 ─────────────────────────────────────

        /// <summary>이름에 해당하는 텍스처를 코드로 만듭니다. PNG로 내보낼 때도 이 함수를 씁니다.</summary>
        public static Texture2D Generate(string name, out Vector4 border)
        {
            border = Vector4.zero;
            switch (name)
            {
                case "hb_white":
                    return Render(4, 4, (x, y) => 1f);

                // 모서리를 깎은 사각형: 기존 ui_hud_frame 과 같은 인상
                case "hb_chamfer_fill":
                    border = B(24);
                    return Render(64, 64, (x, y) => Cov(SdChamfer(x, y, 31f, 31f, 16f)));
                case "hb_chamfer_line":
                    border = B(24);
                    return Render(64, 64, (x, y) => Stroke(SdChamfer(x, y, 31f, 31f, 16f), 3f));
                case "hb_chamfer_glow":
                    border = B(43);
                    return Render(100, 100, (x, y) => Glow(SdChamfer(x, y, 31f, 31f, 16f), 8f));
                case "hb_brackets":
                    border = B(24);
                    return Render(64, 64, (x, y) =>
                    {
                        float ax = Mathf.Abs(x), ay = Mathf.Abs(y);
                        if (ax < 9f || ay < 9f) return 0f;
                        return Stroke(SdChamfer(x, y, 31f, 31f, 16f), 5f);
                    });

                // 둥근 사각형: 막대, 키 표시
                case "hb_round_fill":
                    border = B(12);
                    return Render(32, 32, (x, y) => Cov(SdRound(x, y, 15f, 15f, 8f)));
                case "hb_round_line":
                    border = B(12);
                    return Render(32, 32, (x, y) => Stroke(SdRound(x, y, 15f, 15f, 8f), 2.5f));

                case "hb_dot":
                    return Render(64, 64, (x, y) => Cov(Mathf.Sqrt(x * x + y * y) - 30f));
                case "hb_ring":
                    return Render(64, 64, (x, y) => Stroke(Mathf.Sqrt(x * x + y * y) - 30f, 4f));
                case "hb_soft":
                    return Render(64, 64, (x, y) =>
                    {
                        float r = Mathf.Sqrt(x * x + y * y) / 32f;
                        float a = Mathf.Clamp01(1f - r);
                        return a * a * (3f - 2f * a);
                    });

                // 가로: 양 끝이 사라지는 띠 / 세로: 아래가 진하고 위로 갈수록 사라짐
                case "hb_grad_h":
                    return Render(128, 4, (x, y) =>
                    {
                        float a = Mathf.Clamp01(1f - Mathf.Abs(x) / 64f);
                        return a * a * (3f - 2f * a);
                    });
                case "hb_grad_v":
                    return Render(4, 128, (x, y) =>
                    {
                        float a = Mathf.Clamp01(0.5f - y / 128f);
                        return a * a;
                    });
                case "hb_vignette":
                    return Render(128, 128, (x, y) =>
                    {
                        float r = Mathf.Sqrt(x * x + y * y) / 64f;
                        float a = Mathf.Clamp01((r - 0.45f) / 0.95f);
                        return a * a * (3f - 2f * a);
                    });

                // 아이콘 (48px = 24단위)
                case "hb_ic_check":
                    return Render(48, 48, (x, y) =>
                    {
                        float d = Mathf.Min(SdSegment(x, y, -12f, -1f, -4f, -9f), SdSegment(x, y, -4f, -9f, 12f, 9f));
                        return Cov(d - 2.8f);
                    });
                case "hb_ic_lock":
                    return Render(48, 48, (x, y) =>
                    {
                        float body = SdRound(x, y + 7f, 11.5f, 8.5f, 3f);
                        float hole = Mathf.Sqrt(x * x + (y + 7f) * (y + 7f)) - 2.6f;
                        float shackle;
                        if (y >= 3f) shackle = Mathf.Abs(Mathf.Sqrt(x * x + (y - 3f) * (y - 3f)) - 7.5f) - 1.9f;
                        else shackle = Mathf.Max(Mathf.Abs(Mathf.Abs(x) - 7.5f) - 1.9f, -y - 1f);
                        float a = Mathf.Max(Cov(body), Cov(shackle));
                        return a * (1f - Cov(hole));
                    });
                case "hb_ic_tri":   // 오른쪽을 가리키는 삼각형
                    return Render(48, 48, (x, y) => Cov(SdTriangle(x, y, -8f, -12f, 12f, 0f, -8f, 12f) - 1f));
                case "hb_ic_down":  // 아래를 가리키는 삼각형
                    return Render(48, 48, (x, y) => Cov(SdTriangle(x, y, -12f, 7f, 0f, -9f, 12f, 7f) - 1f));
                case "hb_ic_diamond":
                    return Render(48, 48, (x, y) => Stroke((Mathf.Abs(x) + Mathf.Abs(y) - 13f) * 0.70710678f, 3f));
            }
            return null;
        }

        static Vector4 B(float px) { return new Vector4(px, px, px, px); }

        static Texture2D Render(int w, int h, Func<float, float, float> alpha)
        {
            var px = new Color32[w * h];
            for (int j = 0; j < h; j++)
            {
                float y = j + 0.5f - h * 0.5f;
                for (int i = 0; i < w; i++)
                {
                    float x = i + 0.5f - w * 0.5f;
                    float a = Mathf.Clamp01(alpha(x, y));
                    px[j * w + i] = new Color32(255, 255, 255, (byte)(a * 255f + 0.5f));
                }
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        // 거리 함수: 음수 = 도형 안쪽
        static float SdChamfer(float x, float y, float hw, float hh, float c)
        {
            x = Mathf.Abs(x); y = Mathf.Abs(y);
            float box = Mathf.Max(x - hw, y - hh);
            float cut = (x + y - (hw + hh - c)) * 0.70710678f;
            return Mathf.Max(box, cut);
        }

        static float SdRound(float x, float y, float hw, float hh, float r)
        {
            float qx = Mathf.Abs(x) - hw + r, qy = Mathf.Abs(y) - hh + r;
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        static float SdSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float pax = px - ax, pay = py - ay, bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / (bax * bax + bay * bay));
            float dx = pax - bax * h, dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        // 볼록 삼각형(꼭짓점 순서 무관)의 근사 거리
        static float SdTriangle(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
            float sign = area < 0f ? -1f : 1f;
            float d0 = Edge(px, py, ax, ay, bx, by) * sign;
            float d1 = Edge(px, py, bx, by, cx, cy) * sign;
            float d2 = Edge(px, py, cx, cy, ax, ay) * sign;
            return Mathf.Max(d0, Mathf.Max(d1, d2));
        }

        // 선분 a→b 의 오른쪽이 양수인 부호 있는 거리
        static float Edge(float px, float py, float ax, float ay, float bx, float by)
        {
            float ex = bx - ax, ey = by - ay;
            float len = Mathf.Sqrt(ex * ex + ey * ey);
            return ((px - ax) * ey - (py - ay) * ex) / len;
        }

        static float Cov(float d) { return Mathf.Clamp01(0.5f - d); }

        // 도형 가장자리 안쪽으로 두께 t 인 선
        static float Stroke(float d, float t)
        {
            return Mathf.Clamp01(0.5f - (Mathf.Abs(d + t * 0.5f) - t * 0.5f));
        }

        static float Glow(float d, float sigma)
        {
            if (d <= 0f) return Mathf.Clamp01(1f + d / 5f) * 0.9f;
            return Mathf.Exp(-(d * d) / (2f * sigma * sigma)) * 0.9f;
        }

        internal static void ResetStatics()
        {
            cache.Clear();
            streamCache.Clear();
        }
    }
}
