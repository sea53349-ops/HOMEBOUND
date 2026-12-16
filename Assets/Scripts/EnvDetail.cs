using System.Collections.Generic;
using UnityEngine;

// 환경 밀도 (그래픽 개선). 행성마다 세 가지를 더한다:
//  1) 지면: Resources/Shaders/Ground 셰이더로 기존 지표 텍스처 + 디테일 위에
//     - 잔자갈 무늬(GroundGrain, 2.4m마다 반복)를 곱해 발밑이 가까이서도 뭉개져 보이지 않게 하고
//     - 넓은 얼룩(정점 색, 수십 m 크기, 행성별 두 색)으로 한 장의 무늬가 끝없이 반복되는 느낌을 깬다.
//     셰이더를 찾지 못하면 예전 Standard 재질 그대로 그린다.
//  2) 잔돌: 행성별 모양(암석 자갈 / 얼음 조각·깨진 얼음판 / 어두운 돌·흰 수정 싹 / 현무암·불씨 돌)을 수천 개 흩는다.
//     충돌 없음(걸어서 지나간다). 40m 구역마다 메시 하나로 합쳐 그려서 그리기 호출이 적고, 그림자는 받기만 한다.
//     바위·장식·기지(가장 큰 크기)·탐사선 자리와 광물 매장지 주변은 피한다.
//     크리스탈 행성의 싹은 일부러 보라가 아닌 흰 수정빛: 보라 광물과 헷갈리지 않게.
//  3) 대기 파티클: 암석 먼지, 얼음 눈발, 크리스탈 빛 알갱이, 용암 불씨와 재. 1인칭 카메라 주변 32m 상자 안에서만 생긴다.
public partial class GameManager
{
    // ================= 1) 지면 =================

    static Shader groundShader;
    static bool groundShaderTried;
    static Texture2D grainTex;

    // 행성별 잔자갈 무늬 세기 (얼음은 매끈한 얼음이라 약하게: 세면 물방울 무늬처럼 보였다. 용암은 균열 빛이 지저분해지지 않게 약하게)
    //  용암 0.6 → 0.35: 잔자갈 결이 현무암 판을 갈색 모래처럼 덮었다
    static readonly float[] GrainStrength = { 1f, 0.32f, 0.85f, 0.35f };

    // 넓은 얼룩의 두 색 (1 = 원래 색). A: 어두운 쪽, B: 밝은 쪽
    //  암석: 푸른 그늘의 암반 / 흙먼지 (키아트처럼 대비를 크게: 0.6~1.2),  얼음: 푸른 맨얼음 / 눈,  크리스탈: 회보라 / 보라 기운,  용암: 식은 현무암 / 달궈진 땅
    static readonly Color[] MacroA = { new Color(0.6f, 0.63f, 0.68f), new Color(0.84f, 0.92f, 1.06f), new Color(0.86f, 0.84f, 0.95f), new Color(0.64f, 0.62f, 0.64f) };
    static readonly Color[] MacroB = { new Color(1.2f, 1.17f, 1.12f), new Color(1.08f, 1.08f, 1.08f), new Color(1.08f, 0.95f, 1.16f), new Color(1.05f, 1.00f, 0.97f) };   // 용암 B: 예전 (1.10,0.98,0.90)은 땅을 갈색으로 물들였다

    static Shader GroundShader()
    {
        if (!groundShaderTried)
        {
            groundShaderTried = true;
            groundShader = Resources.Load<Shader>("Shaders/Ground");
            if (groundShader == null) groundShader = Shader.Find("Homebound/Ground");
            if (groundShader != null && !groundShader.isSupported) groundShader = null;
            if (groundShader == null) Debug.LogWarning("[EnvDetail] 지면 셰이더를 찾지 못해 Standard로 그립니다");
        }
        return groundShader;
    }

    // BuildTerrain에서 부른다: 지면 재질 (지면 셰이더가 있으면 그것, 없으면 예전처럼 Standard)
    Material MakeGroundMaterial(int p)
    {
        var sh = GroundShader();
        if (sh == null) return new Material(Shader.Find("Standard"));
        var mat = new Material(sh) { name = "Ground_" + p };
        mat.SetTexture("_GrainTex", GrainTexture());
        mat.SetTextureScale("_GrainTex", new Vector2(10f, 10f));   // 땅 UV는 24m에 1이라 10배면 2.4m마다 반복
        mat.SetFloat("_GrainStrength", GrainStrength[Mathf.Clamp(p, 0, 3)]);
        mat.SetFloat("_MacroStrength", 1f);
        return mat;
    }

    static Texture2D GrainTexture()
    {
        if (grainTex != null) return grainTex;
        const int n = 512;
        var g = GroundGrain.Make(n, 4242, 0.13f);
        var px = new Color32[n * n];
        for (int i = 0; i < px.Length; i++) { byte v = g[i]; px[i] = new Color32(v, v, v, 255); }
        grainTex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "GroundGrain" };
        grainTex.SetPixels32(px);
        grainTex.Apply(true, true);
        grainTex.wrapMode = TextureWrapMode.Repeat;
        grainTex.filterMode = FilterMode.Trilinear;
        grainTex.anisoLevel = 16;
        return grainTex;
    }

    // 지면 정점 색 (0.5 = 원래 색, 셰이더가 2배로 곱한다)
    static Color MacroTint(int p, float x, float z)
    {
        p = Mathf.Clamp(p, 0, 3);
        float n1 = Mathf.PerlinNoise(x * 0.026f + 311.7f + p * 57f, z * 0.026f + 127.3f);
        float n2 = Mathf.PerlinNoise(x * 0.075f + 51.1f, z * 0.075f + 913.9f + p * 31f);
        float t = Mathf.Clamp01((n1 * 0.68f + n2 * 0.32f - 0.5f) * 2.2f + 0.5f);   // 대비를 키워 얼룩 경계가 보이게
        Color c = Color.Lerp(MacroA[p], MacroB[p], t);
        return new Color(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f, 0.5f);
    }

    // ================= 2) 잔돌 =================

    // 합치기 전의 원본 모양 (위치·법선·UV)
    class ShapeData { public Vector3[] v; public Vector3[] n; public Vector2[] uv; public int[] t; }

    static ShapeData[] stoneShapes;   // 울퉁불퉁한 돌 (작은 것 20면 5종, 큰 것 80면 3종)
    static ShapeData[] spikeShapes;   // 뾰족한 수정 싹 (4·5·6각 기둥)
    readonly List<Mesh> scatterMeshes = new List<Mesh>();
    readonly Dictionary<int, Material> scatterMats = new Dictionary<int, Material>();   // [행성 * 4 + 종류]

    // 행성별 잔돌 밀도 (㎡당 개수). 암석 행성은 들판이 가장 비어 보여서 가장 많이
    // 크리스탈 0.055 → 0.09: 보라 바닥 한 장이 평평하게 비어 보였다 (7차 아트 점검)
    static readonly float[] ScatterDensity = { 0.1f, 0.055f, 0.09f, 0.065f };

    const float ScatterChunk = 40f;

    // 잔돌 재질: kind 0 = 돌, 1 = 수정 싹(크리스탈) · 깨진 얼음판(얼음), 2 = 불씨 돌
    Material ScatterMaterial(int p, int kind)
    {
        int key = p * 4 + kind;
        if (scatterMats.TryGetValue(key, out var m) && m != null) return m;
        var sh = GroundShader();
        if (sh == null) sh = Shader.Find("Standard");
        m = new Material(sh) { name = "Scatter_" + p + "_" + kind };
        var def = Balance.Planets[p];
        Texture2D main = null;
        if (groundTex.TryGetValue(def.mapFile, out var gt)) main = gt.Item1;   // 지면과 같은 무늬를 돌에 입힌다
        m.SetTexture("_GrainTex", GrainTexture());
        m.SetTextureScale("_GrainTex", new Vector2(3f, 3f));
        m.SetFloat("_GrainStrength", 0.6f);
        m.SetFloat("_MacroStrength", 1f);
        Color col, glow = Color.black;
        float gloss;
        if (kind == 1)
        {
            main = null;   // 싹·얼음판은 단색 (반짝이는 표면)
            // 크리스탈 행성의 싹은 흰 수정빛: 보라색으로 하면 보라 광물(OreGlow[2])과 헷갈린다
            if (p == 2) { col = new Color(0.7f, 0.74f, 0.88f); glow = new Color(0.07f, 0.1f, 0.17f); gloss = 0.8f; }
            else if (p == 0) { col = new Color(0.5f, 0.6f, 0.46f); glow = Color.black; gloss = 0.45f; }   // 회녹색 돌 싹: 빛을 빼고 초록 쪽으로 옮겨 청색 광물 빛(OreGlow[0])과 헷갈리지 않게
            else { col = new Color(0.82f, 0.93f, 1f); glow = new Color(0.07f, 0.13f, 0.19f); gloss = 0.55f; }   // 깨진 얼음판 (매끈하면 어두운 하늘을 비춰 회색으로 보였다)
        }
        else if (kind == 2) { col = new Color(0.25f, 0.2f, 0.2f); glow = new Color(1f, 0.38f, 0.08f); gloss = 0.2f; }
        else
        {
            switch (p)
            {
                case 1: col = new Color(0.86f, 0.94f, 1.04f); gloss = 0.6f; break;   // 얼음 조각
                case 2: col = new Color(0.62f, 0.58f, 0.68f); gloss = 0.2f; break;   // 어두운 회보라 돌
                case 3: col = new Color(0.32f, 0.3f, 0.3f); gloss = 0.18f; break;    // 현무암
                default: col = new Color(0.82f, 0.81f, 0.8f); gloss = 0.12f; break;  // 회색 자갈
            }
        }
        if (main != null) m.mainTexture = main; else m.mainTexture = Texture2D.whiteTexture;
        m.color = col;
        m.SetFloat("_Glossiness", gloss);
        m.SetColor("_EmissionColor", glow);
        scatterMats[key] = m;
        return m;
    }

    class ScatterBatch
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<Color> c = new List<Color>();
        public readonly List<int> t = new List<int>();
    }

    void SpawnGroundScatter(Balance.PlanetDef def, int p)
    {
        FreeScatterMeshes();
        if (planetRoot == null) return;
        EnsureScatterShapes();
        p = Mathf.Clamp(p, 0, 3);
        var rng = new System.Random(5100 + p * 733);
        float half = def.half;

        // 광물 매장지 주변 2m 칸은 비운다 (광물 모델에 돌이 박혀 보이지 않게)
        var oreCells = new HashSet<long>();
        foreach (var d in deposits)
        {
            int gx = Mathf.FloorToInt(d.pos.x / 2f), gz = Mathf.FloorToInt(d.pos.z / 2f);
            for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) oreCells.Add(CellKey(gx + i, gz + j));
        }

        // 기지 자리는 가장 큰 기지 크기만큼 비운다: Blocked()는 지금 기지 크기만 보므로, 나중에 기지를 짓거나 키우면 잔돌이 바닥을 뚫고 보인다
        float baseClear = BaseMaxR(p) * 1.32f + 0.3f;   // 큰 기지의 대각선 모서리(반경의 약 1.3배)까지 비운다 (BaseFootprint.cs)
        float baseClear2 = baseClear * baseClear;

        var batches = new Dictionary<long, ScatterBatch>();
        // 그래픽 품질 낮음 40%, 보통 70% (Settings.cs GfxScale)
        int target = Mathf.RoundToInt(Mathf.PI * half * half * ScatterDensity[p] * GfxScale(0.4f, 0.7f));
        int placed = 0;
        var grid = BuildObstacleGrid(half);
        for (int tries = 0; tries < target * 4 && placed < target; tries++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float r = Mathf.Sqrt((float)rng.NextDouble()) * (half - 1f);
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            // 무리 지어 흩어진다: 저주파 노이즈가 높은 곳에 많고, 낮은 곳은 드문드문
            float dens = Mathf.PerlinNoise(x * 0.05f + 77f + p * 13f, z * 0.05f + 19f);
            if (rng.NextDouble() > dens * dens * 1.6f + 0.12f) continue;
            if (x * x + z * z < baseClear2) continue;
            if (ScatterBlocked(grid, x, z)) continue;   // = Blocked(x, z), 칸으로 나눠 빠르게
            if (oreCells.Contains(CellKey(Mathf.FloorToInt(x / 2f), Mathf.FloorToInt(z / 2f)))) continue;

            int kind = 0;
            bool plate = false;
            double roll = rng.NextDouble();
            if (p == 1 && roll < 0.2) { kind = 1; plate = true; }   // 깨진 얼음판 (가는 얼음 싹은 나뭇가지처럼 보였다)
            else if (p == 2 && roll < 0.38) kind = 1;   // 흰 수정 싹 (22% → 38%: 크리스탈 들판에 결정이 자라 보이게)
            else if (p == 0 && roll < 0.03) kind = 1;   // 회녹색 돌 싹 (발광 없음). 작고 어둡게: 청색 광물과 헷갈리지 않게
            else if (p == 3 && roll < 0.07) kind = 2;   // 불씨 돌

            if (kind == 1 && !plate)
            {
                // 싹은 2~4개가 한 뿌리에서 바깥으로 기울어 자란다
                int count = 2 + rng.Next(3);
                // 크리스탈 행성: 다섯 무리에 하나는 무릎 높이의 큰 결정 무리 (4~6개, 1.8배)
                float grow = p == 2 && rng.NextDouble() < 0.2 ? 1.8f : 1f;
                if (grow > 1f) count += 2;
                float yaw0 = (float)(rng.NextDouble() * 360.0);
                for (int k = 0; k < count; k++)
                {
                    float ang = yaw0 + k * 360f / count + (float)(rng.NextDouble() * 40.0 - 20.0);
                    float off = 0.06f + (float)rng.NextDouble() * 0.12f;
                    float sx = x + Mathf.Cos(ang * Mathf.Deg2Rad) * off, sz = z + Mathf.Sin(ang * Mathf.Deg2Rad) * off;
                    float h = ((p == 0 ? 0.1f : 0.2f) + (float)rng.NextDouble() * (p == 0 ? 0.16f : 0.35f)) * grow;
                    float w = h * (0.22f + (float)rng.NextDouble() * 0.12f);
                    float tilt = 12f + (float)rng.NextDouble() * 26f;
                    var rot = Quaternion.Euler(0f, -ang, 0f) * Quaternion.Euler(0f, 0f, -tilt);   // 바깥쪽으로 기운다
                    var m = Matrix4x4.TRS(new Vector3(sx, SurfaceY(sx, sz) - 0.04f, sz), rot, new Vector3(w, h, w));
                    float bright = 0.8f + (float)rng.NextDouble() * 0.35f;
                    float glow = 0.3f + (float)rng.NextDouble() * 0.7f;
                    AddScatter(Batch(batches, x, z, half, 1), spikeShapes[rng.Next(spikeShapes.Length)], m,
                        new Color(bright * 0.5f, bright * 0.5f, bright * 0.5f, glow * 0.5f), Vector2.zero, 1f);
                }
            }
            else
            {
                // 작은 돌이 많고 큰 돌은 드물다 (암석 행성은 중간 크기 돌을 조금 더)
                float u = (float)rng.NextDouble();
                float size = kind == 2 ? 0.1f + u * 0.16f : 0.1f + Mathf.Pow(u, p == 0 ? 2f : 2.4f) * 0.48f;
                bool big = size > 0.34f;
                var shape = big ? stoneShapes[5 + rng.Next(3)] : stoneShapes[rng.Next(5)];
                float flat = p == 1 ? 0.45f + (float)rng.NextDouble() * 0.25f : 0.55f + (float)rng.NextDouble() * 0.3f;
                float stretch = 0.85f + (float)rng.NextDouble() * 0.4f;
                var rot = Quaternion.Euler((float)(rng.NextDouble() * 16.0 - 8.0), (float)(rng.NextDouble() * 360.0), (float)(rng.NextDouble() * 16.0 - 8.0));
                var scale = new Vector3(size * stretch, size * flat, size);
                float y = SurfaceY(x, z) - size * flat * 0.12f;   // 아래쪽은 땅에 묻는다 (경사에서 떠 보이지 않게)
                if (plate)
                {
                    // 깨진 얼음판: 얇고 긴 판이 15~38도 기울어, 한쪽 끝은 땅에 묻히고 반대쪽 끝이 솟는다
                    size = 0.3f + u * 0.35f;
                    shape = stoneShapes[5 + rng.Next(3)];
                    scale = new Vector3(size * (0.8f + (float)rng.NextDouble() * 0.3f), size * 0.16f, size * (1.2f + (float)rng.NextDouble() * 0.5f));
                    rot = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f) * Quaternion.Euler(15f + (float)rng.NextDouble() * 23f, 0f, (float)(rng.NextDouble() * 16.0 - 8.0));
                    y = SurfaceY(x, z) + size * 0.04f;
                }
                var m = Matrix4x4.TRS(new Vector3(x, y, z), rot, scale);
                float bright = 0.72f + (float)rng.NextDouble() * 0.4f;
                if (plate) bright = 0.9f + (float)rng.NextDouble() * 0.2f;
                Color tint = new Color(bright, bright, bright);
                if (p == 1) tint = Color.Lerp(tint, new Color(0.8f, 0.9f, 1.1f), (float)rng.NextDouble() * 0.6f);   // 얼음은 푸른 기운을 섞는다
                float glow = kind == 2 ? 0.5f + (float)rng.NextDouble() * 0.5f : plate ? 0.4f + (float)rng.NextDouble() * 0.6f : 0f;
                AddScatter(Batch(batches, x, z, half, kind), shape, m,
                    new Color(tint.r * 0.5f, tint.g * 0.5f, tint.b * 0.5f, glow * 0.5f),
                    new Vector2((float)rng.NextDouble(), (float)rng.NextDouble()), 0.06f);
            }
            placed++;
        }

        foreach (var kv in batches)
        {
            var b = kv.Value;
            if (b.v.Count == 0) continue;
            int kind = (int)(kv.Key & 3);
            var mesh = new Mesh { name = "Scatter", indexFormat = b.v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(b.v);
            mesh.SetNormals(b.n);
            mesh.SetUVs(0, b.uv);
            mesh.SetColors(b.c);
            mesh.SetTriangles(b.t, 0);
            mesh.RecalculateBounds();
            scatterMeshes.Add(mesh);
            var go = new GameObject("GroundScatter");
            go.transform.SetParent(planetRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = ScatterMaterial(p, kind);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // 작은 돌은 그림자를 받기만 한다 (가볍게)
            mr.receiveShadows = true;
        }
    }

    static long CellKey(int x, int z) => ((long)x << 32) ^ (uint)z;

    // 잔돌 수천 개 자리를 고를 때마다 Blocked()가 바위·소품 상자 200여 개를 처음부터 끝까지 훑었다 (행성 진입 잔돌 생성 116~166ms의 큰 몫).
    // 상자마다 막는 범위를 4m 칸에 미리 나눠 두고, 후보 자리가 든 칸에 걸친 상자만 본다. 판정식은 Blocked()와 같아서 결과가 바뀌지 않는다
    const float ObstacleGridCell = 4f;

    sealed class ObstacleGrid
    {
        public float min;
        public int n;
        public int[] start;   // 칸 i의 장애물 번호는 items[start[i] .. start[i + 1])
        public int[] items;
    }

    ObstacleGrid BuildObstacleGrid(float half)
    {
        var g = new ObstacleGrid { min = -half - 2f };
        g.n = Mathf.CeilToInt((2f * half + 4f) / ObstacleGridCell) + 1;
        int cells = g.n * g.n;
        var count = new int[cells + 1];
        // 두 번 훑는다: 칸마다 개수를 센 뒤 자리를 잡고 채운다
        for (int pass = 0; pass < 2; pass++)
        {
            if (pass == 1)
            {
                g.start = new int[cells + 1];
                for (int i = 0; i < cells; i++) g.start[i + 1] = g.start[i] + count[i];
                g.items = new int[g.start[cells]];
                System.Array.Copy(g.start, count, cells);   // 이제 count는 칸마다 다음에 채울 자리
            }
            for (int k = 0; k < obstacles.Count; k++)
            {
                var b = obstacles[k];
                float rx = b.extents.x * ShrinkOf(b) + BlockProbeR, rz = b.extents.z * ShrinkOf(b) + BlockProbeR;
                int x0 = ObstacleCell(g, b.center.x - rx), x1 = ObstacleCell(g, b.center.x + rx);
                int z0 = ObstacleCell(g, b.center.z - rz), z1 = ObstacleCell(g, b.center.z + rz);
                for (int cx = x0; cx <= x1; cx++)
                    for (int cz = z0; cz <= z1; cz++)
                    {
                        int c = cx * g.n + cz;
                        if (pass == 0) count[c]++;
                        else g.items[count[c]++] = k;
                    }
            }
        }
        return g;
    }

    static int ObstacleCell(ObstacleGrid g, float v) => Mathf.Clamp(Mathf.FloorToInt((v - g.min) / ObstacleGridCell), 0, g.n - 1);

    bool ScatterBlocked(ObstacleGrid g, float x, float z)
    {
        if (BlockedByBaseOrParked(x, z)) return true;
        float fx = (x - g.min) / ObstacleGridCell, fz = (z - g.min) / ObstacleGridCell;
        if (fx < 0f || fz < 0f || fx >= g.n || fz >= g.n) return Blocked(x, z);   // 칸 밖(올 일 없음)은 예전 방식으로
        int c = (int)fx * g.n + (int)fz;
        for (int i = g.start[c]; i < g.start[c + 1]; i++)
            if (ObstacleBlocks(obstacles[g.items[i]], x, z)) return true;
        return false;
    }

    static ScatterBatch Batch(Dictionary<long, ScatterBatch> batches, float x, float z, float half, int kind)
    {
        int cx = Mathf.FloorToInt((x + half) / ScatterChunk), cz = Mathf.FloorToInt((z + half) / ScatterChunk);
        long key = ((long)(cx * 64 + cz) << 2) | (long)kind;
        if (!batches.TryGetValue(key, out var b)) { b = new ScatterBatch(); batches[key] = b; }
        return b;
    }

    static void AddScatter(ScatterBatch b, ShapeData s, Matrix4x4 m, Color col, Vector2 uvOff, float uvScale)
    {
        int i0 = b.v.Count;
        var nm = m.inverse.transpose;
        for (int i = 0; i < s.v.Length; i++)
        {
            b.v.Add(m.MultiplyPoint3x4(s.v[i]));
            b.n.Add(nm.MultiplyVector(s.n[i]).normalized);
            b.uv.Add(s.uv[i] * uvScale + uvOff);
            b.c.Add(col);
        }
        for (int i = 0; i < s.t.Length; i++) b.t.Add(i0 + s.t[i]);
    }

    void FreeScatterMeshes()
    {
        foreach (var m in scatterMeshes) if (m != null) Destroy(m);
        scatterMeshes.Clear();
    }

    static void EnsureScatterShapes()
    {
        if (stoneShapes != null) return;
        stoneShapes = new ShapeData[8];
        for (int i = 0; i < 8; i++) stoneShapes[i] = BuildStone(900 + i * 17, i >= 5);
        spikeShapes = new[] { BuildSpike(4, 31), BuildSpike(5, 47), BuildSpike(6, 59) };
    }

    // 울퉁불퉁한 돌: 정이십면체(fine이면 한 번 쪼갠 80면)의 꼭짓점을 무작위로 밀고 당긴다. 면마다 꼭짓점을 따로 둬서 각진 음영.
    static ShapeData BuildStone(int seed, bool fine)
    {
        var r = new System.Random(seed);
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var pts = new List<Vector3>
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        for (int i = 0; i < pts.Count; i++) pts[i] = pts[i].normalized;
        var faces = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        if (fine)
        {
            var mid = new Dictionary<long, int>();
            var nf = new List<int>();
            for (int f = 0; f < faces.Count; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                int ab = Mid(pts, mid, a, b), bc = Mid(pts, mid, b, c), ca = Mid(pts, mid, c, a);
                nf.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            faces = nf;
        }
        // 꼭짓점마다 반지름을 흔들어 울퉁불퉁하게, 한쪽을 조금 늘여 둥근 공처럼 보이지 않게
        float sx = 0.9f + (float)r.NextDouble() * 0.3f, sz = 0.9f + (float)r.NextDouble() * 0.3f;
        for (int i = 0; i < pts.Count; i++)
        {
            float k = 1f + ((float)r.NextDouble() - 0.5f) * (fine ? 0.35f : 0.45f);
            var p = pts[i] * k * 0.5f;
            pts[i] = new Vector3(p.x * sx, p.y, p.z * sz);
        }
        var s = new ShapeData { v = new Vector3[faces.Count], n = new Vector3[faces.Count], uv = new Vector2[faces.Count], t = new int[faces.Count] };
        // 면 순서를 뒤집어 Unity의 앞면(시계 방향)이 바깥을 향하게
        for (int f = 0; f < faces.Count; f += 3)
        {
            Vector3 a = pts[faces[f]], b = pts[faces[f + 2]], c = pts[faces[f + 1]];
            var nrm = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(nrm, (a + b + c) / 3f) < 0f) { var tmp = b; b = c; c = tmp; nrm = -nrm; }
            s.v[f] = a; s.v[f + 1] = b; s.v[f + 2] = c;
            s.n[f] = s.n[f + 1] = s.n[f + 2] = nrm;
            s.uv[f] = new Vector2(a.x + 0.5f, a.z + 0.5f);
            s.uv[f + 1] = new Vector2(b.x + 0.5f, b.z + 0.5f);
            s.uv[f + 2] = new Vector2(c.x + 0.5f, c.z + 0.5f);
            s.t[f] = f; s.t[f + 1] = f + 1; s.t[f + 2] = f + 2;
        }
        return s;
    }

    static int Mid(List<Vector3> pts, Dictionary<long, int> cache, int a, int b)
    {
        long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        if (cache.TryGetValue(key, out int i)) return i;
        pts.Add(((pts[a] + pts[b]) * 0.5f).normalized);
        cache[key] = pts.Count - 1;
        return pts.Count - 1;
    }

    // 뾰족한 싹: n각 기둥(아래는 땅에 묻힌다) + 끝이 뾰족한 머리. 높이 1, 반지름 0.5
    static ShapeData BuildSpike(int sides, int seed)
    {
        var r = new System.Random(seed);
        var v = new List<Vector3>();
        var tris = new List<int>();
        float twist = (float)r.NextDouble() * 0.4f;
        var tip = new Vector3(((float)r.NextDouble() - 0.5f) * 0.12f, 1f, ((float)r.NextDouble() - 0.5f) * 0.12f);
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            var b0 = new Vector3(Mathf.Cos(a0) * 0.5f, -0.15f, Mathf.Sin(a0) * 0.5f);
            var b1 = new Vector3(Mathf.Cos(a1) * 0.5f, -0.15f, Mathf.Sin(a1) * 0.5f);
            var s0 = new Vector3(Mathf.Cos(a0 + twist) * 0.42f, 0.68f, Mathf.Sin(a0 + twist) * 0.42f);
            var s1 = new Vector3(Mathf.Cos(a1 + twist) * 0.42f, 0.68f, Mathf.Sin(a1 + twist) * 0.42f);
            Quad(v, tris, b0, b1, s1, s0);
            Tri(v, tris, s0, s1, tip);
        }
        var s = new ShapeData { v = v.ToArray(), t = tris.ToArray(), n = new Vector3[v.Count], uv = new Vector2[v.Count] };
        for (int f = 0; f < s.t.Length; f += 3)
        {
            var nrm = Vector3.Cross(s.v[f + 1] - s.v[f], s.v[f + 2] - s.v[f]).normalized;
            s.n[f] = s.n[f + 1] = s.n[f + 2] = nrm;
        }
        for (int i = 0; i < s.uv.Length; i++) s.uv[i] = new Vector2(s.v[i].x + 0.5f, s.v[i].y);
        return s;
    }

    // 바깥에서 볼 때 시계 방향이 되도록 넣는다 (Unity 앞면)
    static void Tri(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c)
    {
        var nrm = Vector3.Cross(b - a, c - a);
        var center = (a + b + c) / 3f;
        var outward = new Vector3(center.x, 0f, center.z);
        if (outward.sqrMagnitude < 1e-6f) outward = Vector3.up;
        if (Vector3.Dot(nrm, outward) < 0f) { var tmp = b; b = c; c = tmp; }
        int i = v.Count;
        v.Add(a); v.Add(b); v.Add(c);
        t.Add(i); t.Add(i + 1); t.Add(i + 2);
    }

    static void Quad(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Tri(v, t, a, b, c);
        Tri(v, t, a, c, d);
    }

    // ================= 3) 대기 파티클 =================

    Transform ambientRoot;
    readonly List<ParticleSystem> ambientFx = new List<ParticleSystem>();
    Vector3 ambientLast;
    static Texture2D softDot;
    static Material ambAddMat, ambAlphaMat;

    static Texture2D SoftDot()
    {
        if (softDot != null) return softDot;
        const int n = 64;
        softDot = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "SoftDot" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        softDot.SetPixels32(px);
        softDot.Apply(true, true);
        softDot.wrapMode = TextureWrapMode.Clamp;
        softDot.filterMode = FilterMode.Trilinear;
        return softDot;
    }

    // 대기 파티클 스프라이트 (Flow로 만든 이미지, StreamingAssets/Art/VFX). 파일이 없으면 코드로 그린 흐린 점을 쓴다
    const string AmbDustTex = "Art/VFX/fx_amb_dust.png", AmbSnowTex = "Art/VFX/fx_amb_snow.png",
        AmbSparkleTex = "Art/VFX/fx_amb_sparkle.png", AmbEmberTex = "Art/VFX/fx_amb_ember.png", AmbAshTex = "Art/VFX/fx_amb_ash.png";
    static readonly Dictionary<string, Material> ambTexMats = new Dictionary<string, Material>();

    static Material AmbientMat(bool additive, string texPath)
    {
        var tex = texPath != null ? LoadVfxTexture(texPath) : null;
        if (tex == null) return AmbientMat(additive);
        string key = (additive ? "add:" : "alpha:") + texPath;
        if (ambTexMats.TryGetValue(key, out var m) && m != null) return m;
        var sh = additive ? Shader.Find("Legacy Shaders/Particles/Additive") : null;
        if (sh == null) sh = Shader.Find("Sprites/Default");
        m = new Material(sh) { name = "Ambient_" + tex.name, mainTexture = tex };
        ambTexMats[key] = m;
        return m;
    }

    static Material AmbientMat(bool additive)
    {
        if (additive)
        {
            if (ambAddMat == null)
            {
                var sh = Shader.Find("Legacy Shaders/Particles/Additive");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                ambAddMat = new Material(sh) { name = "AmbientAdd", mainTexture = SoftDot() };
            }
            return ambAddMat;
        }
        if (ambAlphaMat == null)
        {
            var sh = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            ambAlphaMat = new Material(sh) { name = "AmbientAlpha", mainTexture = SoftDot() };
        }
        return ambAlphaMat;
    }

    void SpawnAmbientParticles(int p)
    {
        ambientFx.Clear();
        ambientRoot = null;
        if (planetRoot == null || probe == null) return;
        var root = new GameObject("AmbientFx").transform;
        root.SetParent(planetRoot, false);
        root.position = probe.position;
        ambientRoot = root;
        ambientLast = probe.position;
        // 1인칭 카메라(탐사선 눈높이)를 둘러싼 상자. 넓게 펴면 알갱이가 성겨 화면에 거의 안 보였다 (44m 상자, ㎥당 0.04개)
        var box = new Vector3(32f, 12f, 32f);
        var boxPos = new Vector3(0f, 4.5f, 0f);
        switch (Mathf.Clamp(p, 0, 3))
        {
            case 0:   // 암석: 햇빛에 반짝이는 먼지 알갱이가 천천히 떠다닌다
                // 스프라이트는 가장자리가 흐린 빛 번짐까지 담고 있어 점보다 크게 찍는다
                AddAmbient(root, "Dust", true, 900, 10f, new Vector2(0.05f, 0.1f),
                    new Color(1f, 0.95f, 0.85f, 0.45f), new Color(0.85f, 0.85f, 0.85f, 0.3f), box, boxPos,
                    new Vector3(0.15f, 0.02f, 0.05f), new Vector3(0.15f, 0.08f, 0.15f), 0.25f, false, AmbDustTex);
                break;
            case 1:   // 얼음: 바람에 비스듬히 날리는 눈송이
                AddAmbient(root, "Snow", false, 3000, 8f, new Vector2(0.07f, 0.14f),
                    new Color(1f, 1f, 1f, 0.95f), new Color(0.85f, 0.92f, 1f, 0.75f), box, boxPos,
                    new Vector3(0.6f, -1.3f, 0.25f), new Vector3(0.3f, 0.3f, 0.3f), 0.35f, false, AmbSnowTex);
                break;
            case 2:   // 크리스탈: 반짝이며 천천히 떠오르는 보라·하늘색 별빛
                AddAmbient(root, "Motes", true, 1100, 8f, new Vector2(0.08f, 0.18f),
                    new Color(0.8f, 0.55f, 1f, 0.9f), new Color(0.6f, 0.85f, 1f, 0.8f), box, boxPos,
                    new Vector3(0f, 0.12f, 0f), new Vector3(0.12f, 0.1f, 0.12f), 0.3f, true, AmbSparkleTex);
                break;
            case 3:   // 용암: 땅에서 솟는 불씨 + 천천히 내리는 재
                AddAmbient(root, "Embers", true, 450, 5f, new Vector2(0.06f, 0.12f),
                    new Color(1f, 0.75f, 0.5f, 1f), new Color(1f, 0.9f, 0.7f, 0.9f), new Vector3(32f, 3f, 32f), new Vector3(0f, 1f, 0f),
                    new Vector3(0.1f, 0.85f, 0.05f), new Vector3(0.3f, 0.4f, 0.3f), 0.6f, true, AmbEmberTex);
                AddAmbient(root, "Ash", false, 1600, 9f, new Vector2(0.06f, 0.11f),
                    new Color(0.28f, 0.25f, 0.24f, 0.85f), new Color(0.45f, 0.41f, 0.38f, 0.75f), box, boxPos,   // 재 스프라이트가 밝은 회색이라 색을 곱해 어둡게
                    new Vector3(0.2f, -0.35f, 0.1f), new Vector3(0.2f, 0.15f, 0.2f), 0.3f, false, AmbAshTex);
                break;
        }
    }

    // count: 상자 안에 늘 떠 있는 알갱이 수 (수명이 0.7~1배로 흩어지므로 평균 수명 0.85배로 나눠 초당 생성 수를 정한다)
    void AddAmbient(Transform root, string name, bool additive, int count, float life, Vector2 size,
        Color c0, Color c1, Vector3 box, Vector3 boxPos, Vector3 vel, Vector3 velRand, float noise, bool twinkle, string tex = null)
    {
        count = Mathf.Max(1, Mathf.RoundToInt(count * GfxScale(0.35f, 0.65f)));   // 그래픽 품질 낮음 35%, 보통 65%
        int max = Mathf.CeilToInt(count * 1.15f);
        float rate = count / (life * 0.85f);
        var go = new GameObject(name);
        go.SetActive(false);   // 설정을 마친 뒤 켜야 미리 채우기(prewarm)가 먹는다
        go.transform.SetParent(root, false);
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.duration = life;
        main.prewarm = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startColor = new ParticleSystem.MinMaxGradient(c0, c1);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;   // 플레이어가 움직여도 알갱이는 제자리에서 떠다닌다
        main.maxParticles = max;
        var em = ps.emission;
        em.rateOverTime = rate;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = box;
        sh.position = boxPos;
        var v = ps.velocityOverLifetime;
        v.enabled = true;
        v.space = ParticleSystemSimulationSpace.World;
        v.x = new ParticleSystem.MinMaxCurve(vel.x - velRand.x, vel.x + velRand.x);
        v.y = new ParticleSystem.MinMaxCurve(vel.y - velRand.y, vel.y + velRand.y);
        v.z = new ParticleSystem.MinMaxCurve(vel.z - velRand.z, vel.z + velRand.z);
        if (noise > 0f)
        {
            var nz = ps.noise;
            nz.enabled = true;
            nz.strength = noise;
            nz.frequency = 0.35f;
            nz.scrollSpeed = 0.15f;
            nz.quality = ParticleSystemNoiseQuality.Low;
        }
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        var ck = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) };
        GradientAlphaKey[] ak = twinkle
            ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.3f, 0.3f), new GradientAlphaKey(1f, 0.45f),
                      new GradientAlphaKey(0.35f, 0.62f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) }
            : new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) };
        grad.SetKeys(ck, ak);
        col.color = new ParticleSystem.MinMaxGradient(grad);
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.sharedMaterial = AmbientMat(additive, tex);
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        go.SetActive(true);
        ambientFx.Add(ps);
    }

    // 매 프레임: 파티클 상자가 플레이어를 따라간다. 순간이동처럼 크게 움직이면 새 자리를 바로 채운다
    void UpdateEnvDetail()
    {
        if (ambientRoot == null || probe == null) return;
        var pos = probe.position;
        bool jump = (pos - ambientLast).sqrMagnitude > 15f * 15f;
        ambientRoot.position = pos;
        ambientLast = pos;
        if (!jump) return;
        foreach (var ps in ambientFx)
        {
            if (ps == null) continue;
            ps.Simulate(ps.main.duration, true, true, true);
            ps.Play(true);
        }
    }

    // EnterPlanet 끝에서 부른다 (광물·기지·탐사선 자리가 정해진 뒤)
    void SpawnEnvDetail(Balance.PlanetDef def, int p)
    {
        SpawnGroundScatter(def, p);
        SpawnAmbientParticles(p);
        SpawnPlanetFx(p);   // 행성별 하늘·지형 특수효과 (PlanetFx.cs)
    }
}
