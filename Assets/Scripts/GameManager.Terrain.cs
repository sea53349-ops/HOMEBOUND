using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.World.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): 지형 메시(BuildTerrain), 지표 텍스처 만들기·캐시(GroundTextures).
public partial class GameManager
{
    GameObject BuildTerrain(Balance.PlanetDef def)
    {
        // 땅을 맵 밖 120m까지 넓히고 가장자리를 언덕처럼 들어 올려, 지평선에서 땅이 뚝 끊기지 않게 한다
        float maxR = def.half + 120f;
        float rimStart = def.half + 15f;
        const int rings = 64;
        const int segs = 128;
        int n = 1 + rings * segs;
        var verts = new Vector3[n];
        var uvs = new Vector2[n];
        verts[0] = new Vector3(0f, SurfaceY(0f, 0f), 0f);
        uvs[0] = Vector2.zero;   // 중심 (0,0)의 UV도 x/24, z/24 규칙을 따른다 (0.5였을 때 기지 주변에 소용돌이 무늬가 생겼다)
        for (int i = 1; i <= rings; i++)
        {
            float r = maxR * i / rings;
            for (int j = 0; j < segs; j++)
            {
                float a = j * Mathf.PI * 2f / segs;
                float x = Mathf.Cos(a) * r;
                float z = Mathf.Sin(a) * r;
                int idx = 1 + (i - 1) * segs + j;
                float rim = r > rimStart ? Mathf.SmoothStep(0f, 1f, (r - rimStart) / (maxR - rimStart)) : 0f;
                float bump = 0.6f + 0.4f * Mathf.Sin(a * 5f + r * 0.03f) * Mathf.Sin(a * 3f + 1.7f);
                verts[idx] = new Vector3(x, SurfaceY(x, z) + rim * 34f * bump, z);
                // 지표 텍스처를 24m마다 반복해 붙인다. 가까운 곳의 잔무늬는 디테일 텍스처가 채운다.
                uvs[idx] = new Vector2(x / 24f, z / 24f);
            }
        }

        // 위를 향하는 면만 넣는다 (Unity는 시계 방향 면이 앞면). 뒤집힌 면을 함께 넣으면 음영이 깨진다.
        var tris = new List<int>();
        for (int j = 0; j < segs; j++)
        {
            int a = 1 + j, b = 1 + (j + 1) % segs;
            tris.Add(0); tris.Add(b); tris.Add(a);
        }
        for (int i = 1; i < rings; i++)
        {
            for (int j = 0; j < segs; j++)
            {
                int a = 1 + (i - 1) * segs + j;
                int b = 1 + (i - 1) * segs + (j + 1) % segs;
                int c = 1 + i * segs + j;
                int d = 1 + i * segs + (j + 1) % segs;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }
        }

        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris.ToArray();
        // 넓은 얼룩 (EnvDetail.cs): 정점 색으로 수십 m 크기의 밝고 어두운 땅을 섞는다 (지면 셰이더가 곱한다)
        int pIdx = System.Array.IndexOf(Balance.Planets, def);
        if (pIdx < 0) pIdx = planetIndex;
        var cols = new Color[n];
        for (int i = 0; i < n; i++) cols[i] = MacroTint(pIdx, verts[i].x, verts[i].z);
        mesh.colors = cols;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();   // 요철(노멀) 지도용 (GroundSurface.cs)

        var go = new GameObject("Terrain_" + def.name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        var sprite = LoadSpriteCached(def.mapFile);
        var mat = MakeGroundMaterial(pIdx);   // 지면 셰이더: 잔자갈 무늬 + 넓은 얼룩 (EnvDetail.cs). 셰이더가 없으면 Standard
        mat.SetFloat("_Glossiness", 0.08f);
        if (sprite != null)
        {
            var (main, detail) = GroundTextures(def.mapFile, sprite.texture);
            mat.mainTexture = main;
            mat.color = Color.white;
            // 발밑이 뭉개져 보이지 않도록 같은 무늬의 회색 디테일을 5배 촘촘히 겹친다
            mat.SetTexture("_DetailAlbedoMap", detail);
            // 용암 행성(광석 3)은 균열 무늬가 강해서 디테일을 크게 펴 번잡함을 줄인다
            float detailTile = def.ore == 3 ? 2f : 5f;
            mat.SetTextureScale("_DetailAlbedoMap", new Vector2(detailTile, detailTile));
            mat.EnableKeyword("_DETAIL_MULX2");
        }
        else mat.color = def.tint;
        // 요철·반복 깨기·행성별 매끈함 (GroundSurface.cs). 지면 셰이더가 없으면 아무것도 하지 않는다
        ApplyGroundSurface(mat, pIdx, def.mapFile, sprite != null ? sprite.texture : null);
        mr.sharedMaterial = mat;
        return go;
    }

    readonly Dictionary<string, (Texture2D, Texture2D)> groundTex = new Dictionary<string, (Texture2D, Texture2D)>();

    // 떠난 행성의 지표 텍스처(바탕·디테일·요철 지도, 2048²이면 장마다 약 21MB)를 지운다. 지금 행성(keep)과 지표 그림이 다른 행성은 모두.
    // 캐시가 들고 있어 UnloadUnusedAssets로는 내려가지 않는다. 지우는 일은 ReleaseGroundCache(GroundSurface.cs, 환경 담당)가 한다.
    // ApplyPlanetGround가 이전 땅 재질을 지운 뒤 부른다 (EnterPlanet: ClearPlanet이 잔돌을 먼저 지운다). 다시 그 행성에 가면 검은 화면 뒤에서 새로 만든다
    void ReleaseGroundTextures(string keep)
    {
        for (int i = 0; i < Balance.Planets.Length; i++)
            if (Balance.Planets[i].mapFile != keep) ReleaseGroundCache(i);
    }

    // 지면 텍스처: 밉맵 + 비등방 필터로 멀리서 반짝이지 않고 비스듬히 봐도 선명하게.
    // 디테일 텍스처는 밝기만 남겨 평균을 회색(0.5)으로 맞춘다 (MULX2라서 평균 밝기가 그대로 유지된다).
    (Texture2D, Texture2D) GroundTextures(string path, Texture2D src)
    {
        if (groundTex.TryGetValue(path, out var cached)) return cached;
        var (mpx, dpx) = GroundPixels(path, src.GetPixels32());
        var res = (MakeGroundTex(src.width, src.height, mpx), MakeGroundTex(src.width, src.height, dpx));
        groundTex[path] = res;
        return res;
    }

    static Texture2D MakeGroundTex(int w, int h, Color32[] px)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true);
        t.SetPixels32(px);
        t.Apply(true, true);   // 읽기 전용으로 올려 CPU 사본을 버린다 (메모리 절약)
        t.wrapMode = TextureWrapMode.Repeat;
        t.filterMode = FilterMode.Trilinear;
        t.anisoLevel = 16;
        return t;
    }

    // 바탕·디테일 픽셀 계산 (유니티 API를 쓰지 않아 작업 스레드에서도 부를 수 있다: GroundPrewarm.cs). px는 바꿔 쓴다
    static (Color32[], Color32[]) GroundPixels(string path, Color32[] px)
    {
        // 크리스탈 행성: 땅이 광물과 같은 보라라서 광물이 묻혔다. 땅 채도를 35% 낮추고 조금 어둡게 해 광물이 튀어 보이게 한다.
        if (path.Contains("crystal"))
        {
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                float l = (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f);
                px[i] = new Color32((byte)(Mathf.Lerp(c.r, l, 0.7f) * 0.6f), (byte)(Mathf.Lerp(c.g, l, 0.7f) * 0.6f), (byte)(Mathf.Lerp(c.b, l, 0.7f) * 0.6f), c.a);
            }
        }

        double sum = 0;
        var lum = new float[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            lum[i] = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f;
            sum += lum[i];
        }
        float mean = Mathf.Max(0.05f, (float)(sum / px.Length));
        var dpx = new Color32[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            // 대비를 조금 줄여(0.6) 반복 무늬가 튀지 않게
            byte v = (byte)Mathf.Clamp(Mathf.RoundToInt((0.5f + (lum[i] / mean - 1f) * 0.5f * 0.6f) * 255f), 0, 255);
            dpx[i] = new Color32(v, v, v, 255);
        }
        return (px, dpx);
    }
}
