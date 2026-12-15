using System.Collections.Generic;
using UnityEngine;

// 지면 품질 (코드로 만드는 요철·반복 깨기). Ground.shader 가 쓴다.
//  - 지표 그림(surface_*_v5.png)의 밝기를 높이로 보고 노멀 지도를 만든다: 밝은 알갱이는 솟고 어두운 틈은 패여 보인다.
//  - 잔자갈 무늬(GroundGrain)로도 잔요철 노멀을 만든다 (가까운 곳에만 입힌다).
//  - 반복 깨기 잡음: 바둑판처럼 이어지는 부드러운 잡음 (셰이더가 두 좌표를 섞는 비율로 쓴다).
//  - 행성별 값: 요철 세기, 잔요철 세기, 섞기 세기, 매끈함(얼음은 반들반들하게).
// 그림 파일을 새로 쓰지 않는다. 행성마다 처음 한 번 만들고 계속 쓴다.
public partial class GameManager
{
    //                                        암석   얼음   크리스탈 용암
    static readonly float[] GroundBump      = { 0.60f, 0.45f, 0.70f, 0.75f };   // 지표 그림 요철 세기
    static readonly float[] GroundGrainBump = { 0.32f, 0.18f, 0.35f, 0.30f };   // 잔자갈 잔요철 세기
    static readonly float[] GroundAntiTile  = { 0.85f, 0.75f, 0.85f, 0.65f };   // 반복 깨기 섞기 세기
    static readonly float[] GroundGloss     = { 0.04f, 0.38f, 0.16f, 0.07f };   // 매끈함
    static readonly float[] GroundHeightK   = { 3.0f, 2.5f, 3.0f, 3.5f };       // 밝기→높이 기울기 (노멀 지도의 경사)

    readonly Dictionary<string, Texture2D> groundNormal = new Dictionary<string, Texture2D>();
    static Texture2D grainNormal, antiTileNoise;

    // BuildTerrain 에서 부른다: 땅 재질에 요철·반복 깨기를 넣는다
    void ApplyGroundSurface(Material mat, int p, string path, Texture2D src)
    {
        if (mat == null || !mat.HasProperty("_BumpMap")) return;   // Standard 로 떨어졌으면 하지 않는다
        p = Mathf.Clamp(p, 0, 3);
        if (src != null)
        {
            mat.SetTexture("_BumpMap", GroundNormal(path, src, GroundHeightK[p]));
            mat.SetFloat("_BumpScale", GroundBump[p]);
            // 2048² 지표(서로 다른 4장을 이어 붙인 그림)는 한 장이 48m를 덮는다: 무늬 크기는 예전과 같고 반복 주기는 두 배
            if (src.width >= 2048)
            {
                mat.SetTextureScale("_MainTex", Vector2.one * 0.5f);
                mat.SetTextureScale("_DetailAlbedoMap", mat.GetTextureScale("_DetailAlbedoMap") * 0.5f);
            }
        }
        mat.SetTexture("_GrainBump", GrainNormalTexture());
        mat.SetFloat("_GrainBumpScale", GroundGrainBump[p]);
        mat.SetTexture("_NoiseTex", AntiTileNoise());
        mat.SetFloat("_AntiTile", GroundAntiTile[p]);
        mat.SetFloat("_Glossiness", GroundGloss[p]);
    }

    // 지표 그림 → 노멀 지도 (밝기를 살짝 흐린 뒤 소벨 경사). 그림이 이어 붙는 그림이라 가장자리도 감아서 계산한다
    Texture2D GroundNormal(string path, Texture2D src, float k)
    {
        if (groundNormal.TryGetValue(path, out var cached) && cached != null) return cached;
        int w = src.width, h = src.height;
        Color32[] px;
        try { px = src.GetPixels32(); }
        catch { return null; }   // 읽을 수 없는 그림이면 요철 없이 그린다
        var lum = new float[w * h];
        for (int i = 0; i < px.Length; i++) lum[i] = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f;
        // 그래픽 품질 낮음: 2048² 지표의 요철 지도는 절반(1024²)으로 만든다 (메모리 16MB·계산 시간 절약, 같은 UV로 읽으므로 무늬는 맞는다)
        if (GfxQuality() <= 0 && w >= 2048 && (w & 1) == 0 && (h & 1) == 0)
        {
            int w2 = w / 2, h2 = h / 2;
            var half = new float[w2 * h2];
            for (int y = 0; y < h2; y++)
                for (int x = 0; x < w2; x++)
                    half[y * w2 + x] = (lum[2 * y * w + 2 * x] + lum[2 * y * w + 2 * x + 1] + lum[(2 * y + 1) * w + 2 * x] + lum[(2 * y + 1) * w + 2 * x + 1]) * 0.25f;
            lum = half; w = w2; h = h2;
            k *= 0.5f;   // 한 칸이 두 배 넓어져 같은 밝기 차가 절반 기울기: 요철 세기를 맞춘다
        }
        lum = BoxBlurWrap(lum, w, h);
        var nm = NormalFromHeight(lum, w, h, k);
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, true) { name = "GroundNormal_" + path };
        tex.SetPixels32(nm);
        tex.Apply(true, true);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 16;
        groundNormal[path] = tex;
        return tex;
    }

    static Texture2D GrainNormalTexture()
    {
        if (grainNormal != null) return grainNormal;
        const int n = 512;
        var g = GroundGrain.Make(n, 4242, 0.13f);   // 잔자갈 무늬와 같은 씨앗: 색 무늬와 요철이 맞는다
        var hgt = new float[n * n];
        for (int i = 0; i < hgt.Length; i++) hgt[i] = g[i] / 255f;
        var nm = NormalFromHeight(hgt, n, n, 6f);
        grainNormal = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "GroundGrainNormal" };
        grainNormal.SetPixels32(nm);
        grainNormal.Apply(true, true);
        grainNormal.wrapMode = TextureWrapMode.Repeat;
        grainNormal.filterMode = FilterMode.Trilinear;
        grainNormal.anisoLevel = 16;
        return grainNormal;
    }

    // 바둑판처럼 이어지는 부드러운 잡음 (16칸 격자 값을 감아서 보간, 두 옥타브)
    static Texture2D AntiTileNoise()
    {
        if (antiTileNoise != null) return antiTileNoise;
        const int n = 256;
        var rnd = new System.Random(9157);
        float[] g1 = new float[16 * 16], g2 = new float[32 * 32];
        for (int i = 0; i < g1.Length; i++) g1[i] = (float)rnd.NextDouble();
        for (int i = 0; i < g2.Length; i++) g2[i] = (float)rnd.NextDouble();
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float v = WrapNoise(g1, 16, x * 16f / n, y * 16f / n) * 0.7f + WrapNoise(g2, 32, x * 32f / n, y * 32f / n) * 0.3f;
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
            px[y * n + x] = new Color32(b, b, b, 255);
        }
        antiTileNoise = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "GroundAntiTile" };
        antiTileNoise.SetPixels32(px);
        antiTileNoise.Apply(true, true);
        antiTileNoise.wrapMode = TextureWrapMode.Repeat;
        antiTileNoise.filterMode = FilterMode.Bilinear;
        return antiTileNoise;
    }

    static float WrapNoise(float[] grid, int g, float fx, float fy)
    {
        int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
        float tx = fx - x0, ty = fy - y0;
        tx = tx * tx * (3f - 2f * tx);
        ty = ty * ty * (3f - 2f * ty);
        int xa = ((x0 % g) + g) % g, xb = (xa + 1) % g;
        int ya = ((y0 % g) + g) % g, yb = (ya + 1) % g;
        float a = Mathf.Lerp(grid[ya * g + xa], grid[ya * g + xb], tx);
        float b = Mathf.Lerp(grid[yb * g + xa], grid[yb * g + xb], tx);
        return Mathf.Lerp(a, b, ty);
    }

    // 3x3 평균 (가장자리는 반대편과 이어서)
    static float[] BoxBlurWrap(float[] v, int w, int h)
    {
        var o = new float[v.Length];
        for (int y = 0; y < h; y++)
        {
            int ym = (y - 1 + h) % h, yp = (y + 1) % h;
            for (int x = 0; x < w; x++)
            {
                int xm = (x - 1 + w) % w, xp = (x + 1) % w;
                o[y * w + x] = (v[ym * w + xm] + v[ym * w + x] + v[ym * w + xp]
                              + v[y * w + xm] + v[y * w + x] + v[y * w + xp]
                              + v[yp * w + xm] + v[yp * w + x] + v[yp * w + xp]) / 9f;
            }
        }
        return o;
    }

    // 높이 → 접선 공간 노멀 (R = x, G = y, B = z, A = 1: Unity 의 UnpackNormal 이 RG 또는 AG 로 읽는다)
    static Color32[] NormalFromHeight(float[] hgt, int w, int h, float k)
    {
        var o = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            int ym = (y - 1 + h) % h, yp = (y + 1) % h;
            for (int x = 0; x < w; x++)
            {
                int xm = (x - 1 + w) % w, xp = (x + 1) % w;
                float tl = hgt[yp * w + xm], t = hgt[yp * w + x], tr = hgt[yp * w + xp];
                float l = hgt[y * w + xm], r = hgt[y * w + xp];
                float bl = hgt[ym * w + xm], b = hgt[ym * w + x], br = hgt[ym * w + xp];
                float dx = (tr + 2f * r + br) - (tl + 2f * l + bl);
                float dy = (tl + 2f * t + tr) - (bl + 2f * b + br);
                var n = new Vector3(-dx * k, -dy * k, 1f).normalized;
                o[y * w + x] = new Color32((byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f),
                                           (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                                           (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 255);
            }
        }
        return o;
    }
}
