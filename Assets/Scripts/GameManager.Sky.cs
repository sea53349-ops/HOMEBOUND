using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.World.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): 파노라마 하늘(ApplySky), 이음매 없는 하늘 그림, 별 찍기.
public partial class GameManager
{
    void ApplySky(Balance.PlanetDef def, bool space = false)
    {
        if (skyMat != null) Destroy(skyMat);
        skyMat = null;
        if (ApplyProceduralSky(def, space)) return;   // 절차적 하늘 (SkyProcedural.cs). 실패할 때만 아래 파노라마 그림

        var sprite = LoadSpriteCached(def.sky);
        var shader = Shader.Find("Skybox/Panoramic");
        if (sprite == null || shader == null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            return;
        }
        skyMat = new Material(shader);
        skyMat.SetTexture("_MainTex", SeamlessSky(def.sky, sprite.texture));
        RenderSettings.skybox = skyMat;
        cam.clearFlags = CameraClearFlags.Skybox;
    }

    readonly Dictionary<string, Texture2D> seamlessSky = new Dictionary<string, Texture2D>();
    readonly Dictionary<string, Color> skyHorizon = new Dictionary<string, Color>();

    // 파노라마 하늘은 한 바퀴 돌면 오른쪽 끝과 왼쪽 끝이 맞닿는데, 그림이 이어지지 않아 세로 경계선이 보였다.
    // 오른쪽 끝 1/8을 왼쪽 시작 부분에 서서히 겹쳐 섞어 이음매를 없앤다. 지평선 줄의 평균색도 함께 구해 안개색으로 쓴다.
    Texture2D SeamlessSky(string path, Texture2D src)
    {
        if (seamlessSky.TryGetValue(path, out var cached)) return cached;

        int w = src.width, h = src.height;
        int blend = w / 8;
        int nw = w - blend;
        var s = src.GetPixels32();
        var d = new Color32[nw * h];
        for (int y = 0; y < h; y++)
        {
            int row = y * w, nrow = y * nw;
            for (int x = 0; x < nw; x++)
            {
                if (x < blend) d[nrow + x] = Color32.Lerp(s[row + nw + x], s[row + x], (float)x / blend);
                else d[nrow + x] = s[row + x];
            }
        }

        var tex = SharpenSky(d, nw, h, path);
        tex.wrapModeU = TextureWrapMode.Repeat;   // 좌우가 이어지게
        tex.wrapModeV = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        seamlessSky[path] = tex;

        // 지평선(그림 세로 가운데) 띠의 평균색
        long r = 0, g = 0, b = 0, n = 0;
        int y0 = (int)(h * 0.47f), y1 = (int)(h * 0.53f);
        for (int y = y0; y <= y1; y++)
            for (int x = 0; x < nw; x += 4)
            {
                var c = d[y * nw + x];
                r += c.r; g += c.g; b += c.b; n++;
            }
        if (n > 0) skyHorizon[path] = new Color(r / (255f * n), g / (255f * n), b / (255f * n));
        return tex;
    }

    // 하늘 원본(약 1.5K)은 화면에서 4배 이상 늘어나 별이 뿌연 덩어리로 보인다.
    // 4K로 부드럽게 키운 뒤, 지평선 위쪽에 1~2픽셀짜리 선명한 별을 새로 찍어 넣는다.
    static Texture2D SharpenSky(Color32[] src, int w, int h, string seedKey)
    {
        int nw = 4096;
        int nh = Mathf.RoundToInt(h * (float)nw / w);
        var dst = new Color32[nw * nh];
        float sx = (float)w / nw, sy = (float)h / nh;
        for (int y = 0; y < nh; y++)
        {
            float fy = Mathf.Clamp((y + 0.5f) * sy - 0.5f, 0, h - 1);
            int y0 = (int)fy, y1 = Mathf.Min(y0 + 1, h - 1);
            float ty = fy - y0;
            for (int x = 0; x < nw; x++)
            {
                float fx = (x + 0.5f) * sx - 0.5f;
                if (fx < 0) fx += w;
                int x0 = (int)fx % w, x1 = (x0 + 1) % w;
                float tx = fx - (int)fx;
                var a = Color32.Lerp(src[y0 * w + x0], src[y0 * w + x1], tx);
                var b = Color32.Lerp(src[y1 * w + x0], src[y1 * w + x1], tx);
                var c = Color32.Lerp(a, b, ty);
                // 원본의 뿌연 별 덩어리를 살짝 눌러 새 별이 돋보이게
                dst[y * nw + x] = new Color32((byte)(c.r * 0.9f), (byte)(c.g * 0.9f), (byte)(c.b * 0.9f), 255);
            }
        }

        var rng = new System.Random(seedKey.GetHashCode());
        int stars = 3500;
        for (int i = 0; i < stars; i++)
        {
            int x = rng.Next(nw);
            // 위쪽(텍스처 v가 큰 쪽)일수록 많이: 지평선 근처는 대기에 가려 적다
            float v = 0.52f + 0.48f * Mathf.Sqrt((float)rng.NextDouble());
            int y = Mathf.Clamp((int)(v * nh), 0, nh - 1);
            float bright = 0.45f + 0.55f * (float)rng.NextDouble() * (float)rng.NextDouble();
            float tint = (float)rng.NextDouble();
            Color sc = tint < 0.2f ? new Color(0.75f, 0.85f, 1f) : tint < 0.3f ? new Color(1f, 0.9f, 0.75f) : Color.white;
            sc *= bright;
            AddStar(dst, nw, nh, x, y, sc, 1f);
            if (bright > 0.8f)   // 밝은 별은 십자로 살짝 번진다
            {
                AddStar(dst, nw, nh, x + 1, y, sc, 0.4f);
                AddStar(dst, nw, nh, x - 1, y, sc, 0.4f);
                AddStar(dst, nw, nh, x, y + 1, sc, 0.4f);
                AddStar(dst, nw, nh, x, y - 1, sc, 0.4f);
            }
        }

        var tex = new Texture2D(nw, nh, TextureFormat.RGBA32, false);
        tex.SetPixels32(dst);
        tex.Apply();
        return tex;
    }

    static void AddStar(Color32[] px, int w, int h, int x, int y, Color c, float k)
    {
        x = (x % w + w) % w;
        if (y < 0 || y >= h) return;
        int i = y * w + x;
        var o = px[i];
        px[i] = new Color32(
            (byte)Mathf.Min(255, o.r + c.r * k * 255f),
            (byte)Mathf.Min(255, o.g + c.g * k * 255f),
            (byte)Mathf.Min(255, o.b + c.b * k * 255f), 255);
    }
}
