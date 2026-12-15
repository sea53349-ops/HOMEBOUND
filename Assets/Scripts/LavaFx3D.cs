using System.Collections.Generic;
using UnityEngine;

// 용암 분출 3D 연출. 재해 '분출'(HazardFx.cs)과 용암 행성의 먼 화산·분출구(PlanetFx.cs)가 같이 쓴다.
//  - 용암 기둥: 코드로 만든 울퉁불퉁한 원기둥 메시를 위로 늘였다가 땅속으로 줄인다
//  - 용암 덩어리: 울퉁불퉁한 공 메시가 포물선으로 날아 떨어져 납작해지고, 흰 주황 → 검은 껍질로 식은 뒤 가라앉는다
//  - 작은 용암 방울(재해): 빛나는 늘어진 입자가 중력으로 포물선을 그리며 떨어진다 (lavaSpray). 경고 때는 작은 불티가 올라온다 (lavaSparks)
//    메시 방울(lavaDrops)은 먼 화산·분출구(PlanetFx)만 쓴다
//  - 땅 균열: 지형 높이를 따라 깐 갈라진 발광 링. 경고 동안 달아오르고 분출 뒤 천천히 식는다
//  - 연기: 부드러운 큰 알파 입자. 검은 연기가 분출 뒤 몇 초 동안 말리며 올라간다
//  - 용암 재질: Resources/Shaders/Lava.shader (빛을 받는 껍질 + 노이즈 틈 발광, 안개를 직접 계산)
// 연출만 한다. 판정 범위·시간·피해는 Hazard.cs와 Balance.Erupt* 값이 정한다
public partial class GameManager
{
    // ---------- 조정 값 ----------
    // 2026-12-15 재조정: 예전 기둥(반경×2.6, 열기 1)은 하얗게 타 버린 원통으로 보였고, 메시 방울은 검은 조각으로 보였다
    // 12-15 캡처 검수: 기둥이 노란 젤리 원통처럼 크고 매끈해 보였다 → 낮고 가늘고 어둡게 줄여 '분출구에서 솟는 용암'만 보이고, 방울 분수·연기가 주인공
    public static float LavaColumnHeightMul = 0.65f;  // 분출 기둥 높이 = 분출 반경 × 이 값 (반경 3.5 → 약 4m). 위로는 방울 분수가 더 솟는다
    public static float LavaColumnWidthMul = 0.28f;   // 기둥 굵기 = 반경 × 이 값
    public static float LavaColumnRise = 0.16f;       // 기둥이 솟는 시간(초)
    public static float LavaColumnHold = 0.55f;       // 기둥이 출렁이며 버티는 시간(초)
    public static float LavaColumnFall = 0.6f;        // 기둥이 땅속으로 꺼지는 시간(초)
    public static float LavaColumnHeat = 0.45f;       // 기둥 열기 (1이면 하얗게 날아간다. 이 값이면 주황 몸에 검붉은 껍질 줄이 위로 흐른다)
    public static int LavaBlobsPerBurst = 4;          // 분출 한 번에 튀는 큰 덩어리 수 (+ 조금 뒤 2개 더)
    public static int LavaDropsPerBurst = 70;         // 분출 순간 튀는 빛나는 방울 수
    public static float LavaSprayRate = 140f;          // 기둥이 서 있는 동안 꼭대기에서 뿜는 방울 (초당)
    public static float LavaSmokeTime = 3.2f;         // 분출 뒤 검은 연기가 오르는 시간(초)
    public static float LavaBlobCoolTime = 1.5f;      // 떨어진 덩어리가 식는 시간(초)
    public static float LavaBlobSinkTime = 1.1f;      // 식은 덩어리가 땅속으로 사라지는 시간(초)
    public static float LavaCrackCoolTime = 2.6f;     // 분출 뒤 균열이 식는 시간(초)
    public static float LavaBurstLight = 3.2f;        // 분출 순간 점광원 세기 (1.3초에 걸쳐 꺼진다. 6이면 땅이 하얗게 탔다)
    const int LavaSprayMax = 720;                     // 빛나는 방울 상한 (분출 3곳 동시 기준)
    const int LavaSmokeMax = 160;                     // 연기 상한
    // 용암 표면 그림 (VARCO nano-banana-3, 12-15 사용자 요청). 없으면 셰이더 노이즈만 쓴다
    public const string LavaSurfaceTex = "Art/VFX/fx_lava_surface.png";
    public static float LavaTexMix = 0.75f;           // 그림 섞는 비율 (0 = 노이즈만)
    public static float LavaTexScale = 0.35f;         // 그림 반복 크기 (1m에 0.35장)
    public static float LavaGlow = 2.2f;              // 용암 발광 세기 (셰이더 _Glow)
    const int LavaBlobMax = 80;                       // 한꺼번에 떠 있는 덩어리 상한

    class LavaBlob
    {
        public Transform t;
        public MeshRenderer mr;
        public Vector3 vel, spin, size, landScale;
        public float age, gravity, groundY;   // groundY가 NaN이면 지형 높이(SurfaceY)에 떨어진다
        public int phase;                     // 0 날아감, 1 떨어져 식음, 2 가라앉음
        public bool far;                      // 먼 화산: 안개 없는 재질, 떨어지면 바로 사라진다
    }

    class LavaBurst
    {
        public GameObject go;
        public Transform column, halo, crack;
        public MeshRenderer columnMr, haloMr, crackMr;
        public Mesh crackMesh;
        public Light light;
        public Vector3 pos;
        public float radius, warnK, age, smokeAcc, sprayAcc, crackHeat;
        public int phase;                     // 0 경고(달아오름), 1 분출, 2 경고가 끊김(빠르게 식음)
        public int lastFeed;                  // 경고 신호를 마지막으로 받은 프레임
        public bool secondWave;
    }

    readonly List<LavaBlob> lavaBlobs = new List<LavaBlob>();
    readonly Stack<LavaBlob> lavaBlobPool = new Stack<LavaBlob>();
    readonly List<LavaBurst> lavaBursts = new List<LavaBurst>();
    readonly Stack<LavaBurst> lavaBurstPool = new Stack<LavaBurst>();
    ParticleSystem lavaDrops, lavaSmoke, lavaSpray, lavaSparks;
    MaterialPropertyBlock lavaMpb;

    static Shader lavaShader;
    static Material lavaNearMat, lavaFarMat, crackGlowMat;
    static Mesh lavaColumnMesh, lavaBlobMesh;

    // ---------- 재질 ----------

    // far: 수백 m 밖 화산용 (안개를 받지 않는다)
    static Material LavaMat(bool far)
    {
        var cached = far ? lavaFarMat : lavaNearMat;
        if (cached != null) return cached;
        if (lavaShader == null) lavaShader = Resources.Load<Shader>("Shaders/Lava") ?? Shader.Find("Homebound/Lava");
        Material m;
        if (lavaShader != null && lavaShader.isSupported)
        {
            m = new Material(lavaShader) { name = far ? "LavaFar" : "LavaNear" };
            m.SetFloat("_FogMul", far ? 0f : 1f);
            m.SetFloat("_Glow", LavaGlow);
            var lt = LoadVfxTexture(LavaSurfaceTex);
            if (lt != null)
            {
                lt.wrapMode = TextureWrapMode.Repeat;   // 3면 투영으로 반복해 입힌다 (LoadVfxTexture 기본은 Clamp)
                m.SetTexture("_LavaTex", lt);
                m.SetFloat("_TexMix", LavaTexMix);
                m.SetFloat("_TexScale", LavaTexScale);
            }
        }
        else
        {
            // 셰이더가 없으면 Standard 발광으로 대신한다 (식는 색 변화는 없다)
            var sh = Shader.Find("Standard");
            if (sh == null) return null;
            m = new Material(sh) { name = "LavaFallback", color = new Color(0.12f, 0.07f, 0.05f) };
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(1f, 0.42f, 0.08f) * 1.6f);
        }
        if (far) lavaFarMat = m; else lavaNearMat = m;
        return m;
    }

    // 균열 빛: 정점 색(알파)으로 모양을 내고 _TintColor로 색·세기를 준다. 더하기 섞기
    static Material CrackGlowMat()
    {
        if (crackGlowMat != null) return crackGlowMat;
        if (EnsureSkyFxShaders())
        {
            crackGlowMat = new Material(skyFxShader) { name = "LavaCrackGlow", mainTexture = Texture2D.whiteTexture };
            crackGlowMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            crackGlowMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        }
        else
        {
            var sh = Shader.Find("Legacy Shaders/Particles/Additive");
            if (sh != null) crackGlowMat = new Material(sh) { name = "LavaCrackGlow", mainTexture = Texture2D.whiteTexture };
        }
        return crackGlowMat;
    }

    // ---------- 메시 ----------

    // 울퉁불퉁한 원기둥: 바닥 반지름 0.5, 높이 1 + 둥근 머리 0.12. 위로 갈수록 가늘다. 바닥은 땅에 묻혀 열려 있다
    static Mesh LavaColumnMesh()
    {
        if (lavaColumnMesh != null) return lavaColumnMesh;
        const int seg = 14, rows = 10, cap = 3;
        var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
        int ringCount = rows + cap + 1;
        for (int i = 0; i < ringCount; i++)
        {
            float y, r;
            if (i <= rows)
            {
                float k = i / (float)rows;
                y = k;
                r = 0.5f * Mathf.Lerp(1f, 0.55f, k);
            }
            else
            {
                float k = (i - rows) / (float)cap;
                y = 1f + 0.12f * Mathf.Sin(k * Mathf.PI * 0.5f);
                r = 0.5f * 0.55f * Mathf.Cos(k * Mathf.PI * 0.5f);
            }
            for (int j = 0; j <= seg; j++)
            {
                float a = j / (float)seg * Mathf.PI * 2f;
                float bump = 1f + 0.12f * Mathf.Sin(a * 3f + y * 7f) + 0.07f * Mathf.Sin(a * 5f - y * 11f);
                v.Add(new Vector3(Mathf.Sin(a) * r * bump, y, Mathf.Cos(a) * r * bump));
                c.Add(Color.white);
            }
        }
        for (int i = 0; i < ringCount - 1; i++)
            for (int j = 0; j < seg; j++)
            {
                int a0 = i * (seg + 1) + j, b0 = a0 + 1, c0 = a0 + seg + 1, d0 = c0 + 1;
                tri.Add(a0); tri.Add(b0); tri.Add(c0);
                tri.Add(b0); tri.Add(d0); tri.Add(c0);
            }
        var m = new Mesh { name = "LavaColumn" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        lavaColumnMesh = m;
        return m;
    }

    // 울퉁불퉁한 공 (지름 약 1)
    static Mesh LavaBlobMesh()
    {
        if (lavaBlobMesh != null) return lavaBlobMesh;
        const int lon = 12, lat = 8;
        var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
        for (int i = 0; i <= lat; i++)
        {
            float phi = Mathf.Lerp(-Mathf.PI * 0.5f, Mathf.PI * 0.5f, i / (float)lat);
            float y = Mathf.Sin(phi), rr = Mathf.Cos(phi);
            for (int j = 0; j <= lon; j++)
            {
                float a = j / (float)lon * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Sin(a) * rr, y, Mathf.Cos(a) * rr);
                float lump = 1f + 0.32f * Mathf.Sin(d.x * 5.1f + 1.3f) * Mathf.Sin(d.y * 4.3f + 0.7f) * Mathf.Sin(d.z * 3.7f + 2.1f);
                v.Add(d * (0.5f * lump));
                c.Add(Color.white);
            }
        }
        for (int i = 0; i < lat; i++)
            for (int j = 0; j < lon; j++)
            {
                int a0 = i * (lon + 1) + j, b0 = a0 + 1, c0 = a0 + lon + 1, d0 = c0 + 1;
                tri.Add(a0); tri.Add(b0); tri.Add(c0);
                tri.Add(b0); tri.Add(d0); tri.Add(c0);
            }
        var m = new Mesh { name = "LavaBlob" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        lavaBlobMesh = m;
        return m;
    }

    // 땅 균열: 가운데 웅덩이 빛 + 갈라진 고리 + 바깥으로 뻗는 틈 7줄. 정점 높이는 지형을 따른다 (중심 기준 로컬 좌표)
    void BuildCrackMesh(Mesh mesh, Vector3 center, float radius)
    {
        var v = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
        Vector3 P(float x, float z) => new Vector3(x, SurfaceY(center.x + x, center.z + z) - center.y + 0.07f, z);

        // 1) 가운데 웅덩이
        const int poolSeg = 16;
        int c0 = v.Count;
        v.Add(P(0f, 0f)); col.Add(new Color(1f, 1f, 1f, 0.9f));
        for (int i = 0; i <= poolSeg; i++)
        {
            float a = i / (float)poolSeg * Mathf.PI * 2f;
            float r = radius * 0.42f * (i == poolSeg ? 1f : Random.Range(0.8f, 1.15f));
            if (i == poolSeg) { v.Add(v[c0 + 1]); col.Add(new Color(1f, 1f, 1f, 0f)); continue; }
            v.Add(P(Mathf.Sin(a) * r, Mathf.Cos(a) * r)); col.Add(new Color(1f, 1f, 1f, 0f));
        }
        for (int i = 0; i < poolSeg; i++) { tri.Add(c0); tri.Add(c0 + 1 + i); tri.Add(c0 + 2 + i); }

        // 2) 갈라진 고리 (안쪽·바깥쪽은 투명, 가운데 줄만 밝다)
        const int ringSeg = 32;
        int r0 = v.Count;
        float[] radii = { 0.8f, 0.93f, 1.05f };
        float[] alphas = { 0f, 1f, 0f };
        var jitter = new float[ringSeg + 1];
        for (int i = 0; i < ringSeg; i++) jitter[i] = Random.Range(0.9f, 1.1f);
        jitter[ringSeg] = jitter[0];
        for (int i = 0; i <= ringSeg; i++)
        {
            float a = i / (float)ringSeg * Mathf.PI * 2f;
            for (int k = 0; k < 3; k++)
            {
                float r = radius * radii[k] * jitter[i];
                v.Add(P(Mathf.Sin(a) * r, Mathf.Cos(a) * r));
                col.Add(new Color(1f, 1f, 1f, alphas[k] * (k == 1 ? Random.Range(0.55f, 1f) : 0f)));
            }
        }
        for (int i = 0; i < ringSeg; i++)
            for (int k = 0; k < 2; k++)
            {
                int a0 = r0 + i * 3 + k, b0 = a0 + 3;
                tri.Add(a0); tri.Add(a0 + 1); tri.Add(b0);
                tri.Add(b0); tri.Add(a0 + 1); tri.Add(b0 + 1);
            }

        // 3) 바깥으로 뻗는 틈
        const int cracks = 7, pts = 6;
        for (int n = 0; n < cracks; n++)
        {
            float ang = (n + Random.Range(-0.3f, 0.3f)) / cracks * Mathf.PI * 2f;
            int l0 = v.Count;
            for (int i = 0; i < pts; i++)
            {
                float k = i / (float)(pts - 1);
                ang += Random.Range(-0.22f, 0.22f);
                float r = radius * Mathf.Lerp(0.12f, Random.Range(0.95f, 1.2f), k);
                var dir = new Vector2(Mathf.Sin(ang), Mathf.Cos(ang));
                var side = new Vector2(dir.y, -dir.x);
                float w = Mathf.Lerp(0.17f, 0.04f, k);
                Vector2 m = dir * r;
                v.Add(P(m.x - side.x * w, m.y - side.y * w)); col.Add(new Color(1f, 1f, 1f, 0f));
                v.Add(P(m.x, m.y)); col.Add(new Color(1f, 1f, 1f, Mathf.Lerp(1f, 0.35f, k)));
                v.Add(P(m.x + side.x * w, m.y + side.y * w)); col.Add(new Color(1f, 1f, 1f, 0f));
            }
            for (int i = 0; i < pts - 1; i++)
            {
                int a0 = l0 + i * 3, b0 = a0 + 3;
                tri.Add(a0); tri.Add(a0 + 1); tri.Add(b0);
                tri.Add(b0); tri.Add(a0 + 1); tri.Add(b0 + 1);
                tri.Add(a0 + 1); tri.Add(a0 + 2); tri.Add(b0 + 1);
                tri.Add(b0 + 1); tri.Add(a0 + 2); tri.Add(b0 + 2);
            }
        }

        mesh.Clear();
        mesh.SetVertices(v);
        mesh.SetColors(col);
        mesh.SetTriangles(tri, 0);
        mesh.RecalculateBounds();
    }

    // ---------- 파티클 ----------

    void EnsureLavaParticles()
    {
        if (lavaMpb == null) lavaMpb = new MaterialPropertyBlock();
        if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
        if (lavaDrops == null)
        {
            var mat = LavaMat(false);
            if (mat != null)
            {
                var go = new GameObject("LavaDrops");
                go.transform.SetParent(hazardRoot, false);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 400;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.32f);
                main.gravityModifier = 1.6f;
                main.startRotation3D = true;
                main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = Color.white;
                var em = ps.emission; em.enabled = false;
                var sh = ps.shape; sh.enabled = false;
                var rot = ps.rotationOverLifetime;
                rot.enabled = true;
                rot.separateAxes = true;
                rot.x = new ParticleSystem.MinMaxCurve(-6f, 6f);
                rot.y = new ParticleSystem.MinMaxCurve(-6f, 6f);
                rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
                // 정점 알파 = 열기: 날아가는 동안 식는다
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0.05f, 1f) });
                col.color = g;
                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 0.9f), new Keyframe(1f, 0f)));
                var pr = go.GetComponent<ParticleSystemRenderer>();
                pr.renderMode = ParticleSystemRenderMode.Mesh;
                pr.mesh = LavaBlobMesh();
                pr.alignment = ParticleSystemRenderSpace.World;
                pr.sharedMaterial = mat;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
                lavaDrops = ps;
            }
        }
        if (lavaSmoke == null)
        {
            var mat = SkyFxMat(false) ?? AmbientMat(false);
            var go = new GameObject("LavaSmoke");
            go.transform.SetParent(hazardRoot, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = LavaSmokeMax;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.8f, 6f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
            main.gravityModifier = -0.07f;   // 뜨거운 연기는 천천히 더 빨리 오른다
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            // 검은 연기지만 이 행성 하늘·땅이 어두워 너무 검으면 묻힌다: 짙은 잿빛, 갓 나올 때는 아래 용암빛을 받아 붉은 갈색
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.2f, 0.17f, 0.16f, 0.9f), new Color(0.32f, 0.27f, 0.25f, 0.8f));
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            var nz = ps.noise;
            nz.enabled = true; nz.strength = 0.8f; nz.frequency = 0.35f; nz.scrollSpeed = 0.25f; nz.quality = ParticleSystemNoiseQuality.Low;   // 말리며 오른다
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.62f, 0.42f), 0f), new GradientColorKey(Color.white, 0.35f), new GradientColorKey(new Color(0.8f, 0.8f, 0.8f), 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 2.2f)));
            var vel = ps.limitVelocityOverLifetime;   // 처음에 세게 솟고 곧 느려져 퍼진다
            vel.enabled = true; vel.limit = 1.4f; vel.dampen = 0.06f;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pr.maxParticleSize = 1.5f;
            lavaSmoke = ps;
        }
        if (lavaSpray == null)
            lavaSpray = MakeLavaGlowParticles("LavaSpray", 1.5f, new Vector2(0.8f, 1.5f), new Vector2(0.1f, 0.26f), LavaSprayMax, true);
        if (lavaSparks == null)
            lavaSparks = MakeLavaGlowParticles("LavaSparks", -0.08f, new Vector2(0.9f, 1.8f), new Vector2(0.09f, 0.2f), 200, false);
    }

    // 빛나는 용암 입자 (더하기 섞기, 부드러운 점). 흰 노랑 → 주황 → 검붉게 식으며 사라진다.
    // stretch: 날아가는 방향으로 늘여 방울이 떨어지는 궤적이 보이게 (빙글 도는 판이 아니다)
    ParticleSystem MakeLavaGlowParticles(string name, float gravity, Vector2 life, Vector2 size, int max, bool stretch)
    {
        var mat = SkyFxMat(true) ?? AmbientMat(true);
        if (mat == null) return null;
        var go = new GameObject(name);
        go.transform.SetParent(hazardRoot, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = max;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.gravityModifier = gravity;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.82f, 0.45f, 1f), new Color(1f, 0.5f, 0.12f, 1f));
        var em = ps.emission; em.enabled = false;
        var sh = ps.shape; sh.enabled = false;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.55f, 0.25f), 0.45f), new GradientColorKey(new Color(0.6f, 0.12f, 0.05f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.45f)));
        if (!stretch)
        {
            var nz = ps.noise;   // 불티는 열기에 흔들리며 오른다
            nz.enabled = true; nz.strength = 0.6f; nz.frequency = 0.8f; nz.quality = ParticleSystemNoiseQuality.Low;
        }
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mat;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        if (stretch) { pr.renderMode = ParticleSystemRenderMode.Stretch; pr.velocityScale = 0.045f; pr.lengthScale = 1.3f; }
        return ps;
    }

    // 경고 동안 균열에서 작은 불티가 흔들리며 오른다 (HazardFx.EruptWarnEmbers)
    void EmitLavaSparks(Vector3 at, float spread, int n)
    {
        EnsureLavaParticles();
        if (lavaSparks != null) EmitBurst(lavaSparks, at, n, spread, new Vector2(0.8f, 2.2f), new Vector2(0f, 0.4f));
    }

    void EmitLavaDrops(Vector3 at, int n, Vector2 up, Vector2 outSpeed)
    {
        EnsureLavaParticles();
        if (lavaDrops != null) EmitBurst(lavaDrops, at, n, 0.2f, up, outSpeed);
    }

    // ---------- 분출 (재해) ----------

    LavaBurst FindLavaBurst(Vector3 at)
    {
        foreach (var b in lavaBursts)
            if (b.phase == 0 && b.go != null && (b.pos - at).sqrMagnitude < 0.04f) return b;
        return null;
    }

    LavaBurst BuildLavaBurst()
    {
        var lavaMat = LavaMat(false);
        var crackMat = CrackGlowMat();
        if (lavaMat == null || crackMat == null) return null;
        var b = new LavaBurst { go = new GameObject("LavaBurst") };
        b.go.transform.SetParent(hazardRoot, false);

        var cg = new GameObject("Crack");
        cg.transform.SetParent(b.go.transform, false);
        b.crackMesh = new Mesh { name = "LavaCrack" };
        b.crackMesh.MarkDynamic();
        cg.AddComponent<MeshFilter>().sharedMesh = b.crackMesh;
        b.crackMr = cg.AddComponent<MeshRenderer>();
        b.crackMr.sharedMaterial = crackMat;
        b.crackMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        b.crackMr.receiveShadows = false;
        b.crack = cg.transform;

        var colGo = new GameObject("Column");
        colGo.transform.SetParent(b.go.transform, false);
        colGo.AddComponent<MeshFilter>().sharedMesh = LavaColumnMesh();
        b.columnMr = colGo.AddComponent<MeshRenderer>();
        b.columnMr.sharedMaterial = lavaMat;
        b.columnMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        b.columnMr.receiveShadows = false;
        b.column = colGo.transform;

        // 기둥 둘레의 빛 번짐 (카메라를 향한 판)
        b.halo = FxQuad(b.go.transform, SkyFxMat(true) ?? crackMat, out b.haloMr);
        b.halo.name = "Halo";

        var lg = new GameObject("BurstLight");
        lg.transform.SetParent(b.go.transform, false);
        b.light = lg.AddComponent<Light>();
        b.light.type = LightType.Point;
        b.light.color = new Color(1f, 0.5f, 0.18f);
        b.light.range = 16f;
        b.light.shadows = LightShadows.None;
        b.light.enabled = false;
        return b;
    }

    LavaBurst NewLavaBurst(Vector3 at, float radius)
    {
        EnsureLavaParticles();
        LavaBurst b = lavaBurstPool.Count > 0 ? lavaBurstPool.Pop() : null;
        if (b != null && b.go == null) b = null;
        if (b == null) b = BuildLavaBurst();
        if (b == null) return null;
        b.pos = at;
        b.radius = radius;
        b.warnK = 0f; b.age = 0f; b.smokeAcc = 0f; b.sprayAcc = 0f; b.crackHeat = 0f;
        b.phase = 0;
        b.lastFeed = Time.frameCount;
        b.secondWave = false;
        b.go.transform.position = at;
        b.go.SetActive(true);
        BuildCrackMesh(b.crackMesh, at, radius);
        b.crack.localScale = new Vector3(0.9f, 1f, 0.9f);
        b.crackMr.enabled = false;
        b.column.gameObject.SetActive(false);
        b.halo.gameObject.SetActive(false);
        b.light.enabled = false;
        lavaBursts.Add(b);
        return b;
    }

    // 경고 동안 매 프레임 (HazardFx.EruptWarnEmbers): 균열이 달아오른다. k = 0 → 1.
    // radius는 실제 판정 반경 (회차 변주로 Balance.EruptRadius보다 클 수 있다)
    void LavaBurstWarn(Vector3 at, float k, float radius)
    {
        var b = FindLavaBurst(at) ?? NewLavaBurst(at, radius);
        if (b == null) return;
        b.warnK = k;
        b.lastFeed = Time.frameCount;
    }

    // 분출 순간 (HazardFx.SpawnLavaFountain). 만들 수 없으면 false
    bool LavaBurstErupt(Vector3 at, float radius)
    {
        var b = FindLavaBurst(at) ?? NewLavaBurst(at, radius);
        if (b == null) return false;
        b.radius = radius;
        b.phase = 1;
        b.age = 0f;
        b.crackHeat = 1f;
        b.crack.localScale = Vector3.one;
        b.column.gameObject.SetActive(true);
        b.column.position = at + Vector3.down * 0.4f;
        b.column.rotation = Quaternion.Euler(Random.Range(-4f, 4f), Random.Range(0f, 360f), Random.Range(-4f, 4f));
        b.column.localScale = Vector3.one * 0.01f;
        b.halo.gameObject.SetActive(true);
        b.light.enabled = true;

        for (int i = 0; i < LavaBlobsPerBurst; i++)
        {
            Vector2 d = Random.insideUnitCircle;
            if (d.sqrMagnitude < 0.05f) d = Random.insideUnitCircle.normalized * 0.4f;
            float sp = Random.Range(1.5f, 4f);
            LaunchLavaBlob(at + Vector3.up * Random.Range(0.5f, 1.8f) + new Vector3(d.x, 0f, d.y) * 0.4f,
                           new Vector3(d.x * sp, Random.Range(5.5f, 9.5f), d.y * sp), Random.Range(0.22f, 0.42f), false, float.NaN, 1f);
        }
        // 터지는 순간: 빛나는 방울이 사방으로 튀고 (중력으로 떨어진다), 바닥에서 검은 연기가 확 피어난다
        if (lavaSpray != null) EmitBurst(lavaSpray, at + Vector3.up * 0.4f, LavaDropsPerBurst, radius * 0.22f, new Vector2(5f, 11f), new Vector2(1.5f, 5f));
        if (lavaSmoke != null) EmitBurst(lavaSmoke, at + Vector3.up * 0.8f, 6, radius * 0.45f, new Vector2(1.5f, 3f), new Vector2(0.3f, 1.2f));
        return true;
    }

    // 매 프레임 (HazardFx.UpdateMeteors에서 부른다: 재해가 없을 때도 남은 덩어리가 식고 가라앉는다)
    void UpdateLavaFx3D(float dt)
    {
        if (lavaBursts.Count == 0 && lavaBlobs.Count == 0) return;
        if (lavaMpb == null) lavaMpb = new MaterialPropertyBlock();
        for (int i = lavaBursts.Count - 1; i >= 0; i--)
        {
            var b = lavaBursts[i];
            if (b.go == null) { lavaBursts.RemoveAt(i); continue; }
            b.age += dt;
            if (UpdateLavaBurst(b, dt)) RetireLavaBurst(i);
        }
        for (int i = lavaBlobs.Count - 1; i >= 0; i--)
        {
            var o = lavaBlobs[i];
            if (o.t == null) { lavaBlobs.RemoveAt(i); continue; }
            if (UpdateLavaBlob(o, dt)) RetireLavaBlob(i);
        }
    }

    // 끝나면 true
    bool UpdateLavaBurst(LavaBurst b, float dt)
    {
        if (b.phase == 0)
        {
            // 경고 신호가 끊겼다 (재해가 끝남, 행성을 떠남): 남은 열기만 빠르게 식는다
            if (Time.frameCount - b.lastFeed > 3) { b.phase = 2; b.age = 0f; b.crackHeat = b.warnK * 0.8f; return false; }
            float k = b.warnK;
            float pulse = 0.65f + 0.35f * Mathf.Sin(b.age * (5f + 12f * k));
            float s = 0.9f + 0.1f * k;   // 균열은 처음부터 거의 판정 크기 (작게 시작하면 원이 좁아 보여 안쪽만 피했다)
            b.crack.localScale = new Vector3(s, 1f, s);
            SetCrackGlow(b, k * k * 1.3f * pulse + 0.08f * k);
            // 다 달아오를 무렵 열기 연기가 가늘게 오른다
            if (lavaSmoke != null && k > 0.5f && Random.value < dt * 3f * k)
                EmitBurst(lavaSmoke, b.pos + Vector3.up * 0.3f, 1, b.radius * 0.4f, new Vector2(0.4f, 1f), new Vector2(0f, 0.3f));
            // 균열에서 불티가 흔들리며 오른다 (달아오를수록 많이)
            if (lavaSparks != null && Random.value < dt * (2f + 22f * k * k))
                EmitBurst(lavaSparks, b.pos + Vector3.up * 0.1f, 1, b.radius * 0.8f, new Vector2(0.6f, 1.8f + 1.5f * k), new Vector2(0f, 0.4f));
            return false;
        }
        if (b.phase == 2)
        {
            b.crackHeat = Mathf.MoveTowards(b.crackHeat, 0f, dt * 2f);
            SetCrackGlow(b, b.crackHeat);
            return b.crackHeat <= 0f;
        }

        // 분출: 빠르게 솟고, 출렁이며 버티다가, 땅속으로 꺼진다
        float rise = Mathf.Max(0.02f, LavaColumnRise), hold = LavaColumnHold, fall = Mathf.Max(0.02f, LavaColumnFall);
        float a = b.age, hk;
        if (a < rise) { float u = a / rise; hk = 1f - (1f - u) * (1f - u); }
        else if (a < rise + hold) hk = 1f + 0.06f * Mathf.Sin(a * 23f);
        else { float u = Mathf.Clamp01((a - rise - hold) / fall); hk = 1f - u * u; }
        float h = b.radius * LavaColumnHeightMul, w = b.radius * LavaColumnWidthMul;
        bool colOn = hk > 0.01f;
        if (b.column.gameObject.activeSelf != colOn) b.column.gameObject.SetActive(colOn);
        if (colOn)
        {
            float wob = 1f + 0.1f * Mathf.Sin(a * 31f) + 0.05f * Mathf.Sin(a * 53f);
            // 솟을 때는 가늘고, 꺼질 때는 퍼지며 낮아진다
            float thick = a < rise ? 0.7f + 0.3f * hk : 1f + 0.25f * (1f - hk);
            float ww = w * wob * thick;
            b.column.localScale = new Vector3(ww, h * hk, ww);
            lavaMpb.Clear();
            lavaMpb.SetFloat("_Heat", a < rise + hold ? LavaColumnHeat : Mathf.Lerp(LavaColumnHeat * 0.55f, LavaColumnHeat, hk));
            lavaMpb.SetVector("_Flow", new Vector4(0f, -3.2f, 0f, 0f));
            b.columnMr.SetPropertyBlock(lavaMpb);
        }

        float glowK = Mathf.Clamp01(1f - a / (rise + hold + fall + 0.4f));
        bool haloOn = glowK > 0.01f;
        if (b.halo.gameObject.activeSelf != haloOn) b.halo.gameObject.SetActive(haloOn);
        if (haloOn)
        {
            float hh = Mathf.Max(hk, 0.3f);
            b.halo.position = b.pos + Vector3.up * (h * 0.45f * hh);
            if (cam != null) b.halo.rotation = cam.transform.rotation;
            b.halo.localScale = new Vector3(w * 4.5f, h * 1.3f * hh, 1f);
            lavaMpb.Clear();
            lavaMpb.SetColor("_TintColor", new Color(1f, 0.4f, 0.1f, 0.28f * glowK));
            b.haloMr.SetPropertyBlock(lavaMpb);
        }

        float lk = Mathf.Clamp01(1f - a / 1.3f);
        bool lightOn = lk > 0.01f;
        if (b.light.enabled != lightOn) b.light.enabled = lightOn;
        if (lightOn)
        {
            b.light.transform.position = b.pos + Vector3.up * (1.5f + h * 0.3f * Mathf.Max(0f, hk));
            b.light.intensity = LavaBurstLight * lk * (0.85f + 0.15f * Mathf.Sin(Time.time * 41f));
        }

        // 기둥이 다 솟은 뒤 몇 덩이 더 튄다
        if (!b.secondWave && a > rise + 0.1f)
        {
            b.secondWave = true;
            for (int i = 0; i < 2; i++)
            {
                Vector2 d = Random.insideUnitCircle.normalized;
                float sp = Random.Range(1f, 3f);
                LaunchLavaBlob(b.pos + Vector3.up * (h * Random.Range(0.6f, 0.95f)), new Vector3(d.x * sp, Random.Range(2f, 4.5f), d.y * sp),
                               Random.Range(0.22f, 0.38f), false, float.NaN, 1f);
            }
        }

        // 기둥이 서 있는 동안 꼭대기에서 방울 분수가 뿜어 나와 포물선으로 떨어진다 (꺼질 때는 줄어든다)
        if (colOn && lavaSpray != null && hk > 0.3f)
        {
            b.sprayAcc += dt * LavaSprayRate * Mathf.Clamp01(hk);
            int n = (int)b.sprayAcc;
            if (n > 0)
            {
                b.sprayAcc -= n;
                EmitBurst(lavaSpray, b.pos + Vector3.up * (h * hk * 0.95f), n, w * 0.35f, new Vector2(2.5f, 6.5f), new Vector2(1f, 3.2f));
            }
        }

        // 검은 연기: 분출 뒤 LavaSmokeTime초 동안 균열에서 말리며 올라간다 (처음에 짙고 점점 옅게)
        if (lavaSmoke != null && a < LavaSmokeTime)
        {
            float sk = 1f - a / LavaSmokeTime;
            b.smokeAcc += dt * 20f * sk;
            while (b.smokeAcc >= 1f)
            {
                b.smokeAcc -= 1f;
                float y = colOn ? h * hk * Random.Range(0.3f, 0.9f) : Random.Range(0.2f, 0.8f);
                EmitBurst(lavaSmoke, b.pos + Vector3.up * y, 1, b.radius * 0.35f, new Vector2(1f, 2.4f), new Vector2(0.1f, 0.8f));
            }
        }
        // 식는 균열 위로 남은 불티가 조금 오른다
        if (lavaSparks != null && b.crackHeat > 0.2f && Random.value < dt * 8f * b.crackHeat)
            EmitBurst(lavaSparks, b.pos + Vector3.up * 0.1f, 1, b.radius * 0.7f, new Vector2(0.6f, 1.6f), new Vector2(0f, 0.3f));

        // 균열: 분출 순간 가장 밝고 천천히 식는다
        b.crackHeat = Mathf.Clamp01(1f - a / Mathf.Max(0.1f, LavaCrackCoolTime));
        SetCrackGlow(b, 1.6f * b.crackHeat * Mathf.Sqrt(b.crackHeat));
        return a > Mathf.Max(LavaCrackCoolTime, rise + hold + fall + 0.4f);
    }

    // 뜨거울수록 노랗고 밝게, 식으면 검붉게
    void SetCrackGlow(LavaBurst b, float k)
    {
        bool on = k > 0.005f;
        if (b.crackMr.enabled != on) b.crackMr.enabled = on;
        if (!on) return;
        Color c = Color.Lerp(new Color(0.7f, 0.12f, 0.03f), new Color(1f, 0.62f, 0.2f), Mathf.Clamp01(k));
        float boost = Mathf.Max(1f, k);
        lavaMpb.Clear();
        lavaMpb.SetColor("_TintColor", new Color(c.r * boost, c.g * boost, c.b * boost, Mathf.Clamp01(k)));
        b.crackMr.SetPropertyBlock(lavaMpb);
    }

    void RetireLavaBurst(int i)
    {
        var b = lavaBursts[i];
        lavaBursts.RemoveAt(i);
        if (b.go == null) return;
        if (b.light != null) b.light.enabled = false;
        b.go.SetActive(false);
        lavaBurstPool.Push(b);
    }

    // ---------- 용암 덩어리 ----------

    // groundY: NaN이면 지형에 떨어진다. gravity: 중력 배율 (먼 화산은 크게 해서 커다란 포물선이 느려 보이지 않게)
    void LaunchLavaBlob(Vector3 from, Vector3 vel, float size, bool far, float groundY, float gravity)
    {
        if (lavaBlobs.Count >= LavaBlobMax) return;
        var mat = LavaMat(far);
        if (mat == null) return;
        if (lavaMpb == null) lavaMpb = new MaterialPropertyBlock();
        if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
        LavaBlob o = lavaBlobPool.Count > 0 ? lavaBlobPool.Pop() : null;
        if (o != null && o.t == null) o = null;
        if (o == null)
        {
            var go = new GameObject("LavaBlob");
            go.transform.SetParent(hazardRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = LavaBlobMesh();
            o = new LavaBlob { t = go.transform, mr = go.AddComponent<MeshRenderer>() };
            o.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            o.mr.receiveShadows = false;
        }
        o.mr.sharedMaterial = mat;
        o.far = far;
        o.vel = vel;
        o.groundY = groundY;
        o.gravity = gravity;
        o.size = new Vector3(Random.Range(0.8f, 1.2f), Random.Range(0.8f, 1.2f), Random.Range(0.8f, 1.2f)) * size;
        o.spin = Random.onUnitSphere * Random.Range(90f, 300f);
        o.age = 0f;
        o.phase = 0;
        o.t.position = from;
        o.t.rotation = Random.rotation;
        o.t.localScale = o.size;
        o.t.gameObject.SetActive(true);
        lavaBlobs.Add(o);
    }

    // 끝나면 true
    bool UpdateLavaBlob(LavaBlob o, float dt)
    {
        o.age += dt;
        float heat;
        if (o.phase == 0)
        {
            o.vel.y -= 9.81f * o.gravity * dt;
            var p = o.t.position + o.vel * dt;
            o.t.position = p;
            o.t.Rotate(o.spin * dt, Space.Self);
            // 가까운 덩어리는 0.72에서 시작 (1이면 하얗게 날아가 껍질 무늬가 안 보였다)
            heat = Mathf.Lerp(o.far ? 1f : 0.72f, o.far ? 0.5f : 0.6f, Mathf.Clamp01(o.age / (o.far ? 4f : 1.5f)));
            float ground = float.IsNaN(o.groundY) ? SurfaceY(p.x, p.z) : o.groundY;
            if (o.vel.y < 0f && p.y - o.size.y * 0.25f <= ground)
            {
                if (o.far) return true;   // 먼 화산: 언덕 너머로 떨어져 사라진다
                // 떨어져 납작하게 퍼진다
                o.phase = 1;
                o.age = 0f;
                float s = (o.size.x + o.size.z) * 0.5f;
                o.landScale = new Vector3(s * 1.4f, o.size.y * 0.5f, s * 1.3f);
                o.t.position = new Vector3(p.x, ground + o.landScale.y * 0.1f, p.z);
                o.t.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                o.t.localScale = o.landScale;
                // 떨어진 자리에서 작은 방울이 튄다 (예전 메시 방울은 검은 조각으로 보였다)
                if (lavaSpray != null) EmitBurst(lavaSpray, o.t.position + Vector3.up * 0.1f, 4, 0.1f, new Vector2(1.5f, 3f), new Vector2(0.8f, 2f));
            }
            else if (o.age > 12f) return true;   // 땅을 찾지 못했다
        }
        else if (o.phase == 1)
        {
            float k = Mathf.Clamp01(o.age / Mathf.Max(0.1f, LavaBlobCoolTime));
            heat = 0.65f * (1f - k) * (1f - k * 0.5f);
            if (k >= 1f) { o.phase = 2; o.age = 0f; }
        }
        else
        {
            // 검게 식은 덩어리가 땅속으로 가라앉으며 줄어 사라진다 (예전에는 납작한 검은 얼룩이 오래 남아 구멍처럼 보였다)
            heat = 0f;
            float k = Mathf.Clamp01(o.age / Mathf.Max(0.1f, LavaBlobSinkTime));
            o.t.position += Vector3.down * (dt * o.landScale.y / Mathf.Max(0.1f, LavaBlobSinkTime));
            o.t.localScale = o.landScale * (1f - k);
            if (k >= 1f) return true;
        }
        lavaMpb.Clear();
        lavaMpb.SetFloat("_Heat", heat);
        lavaMpb.SetVector("_Flow", new Vector4(0.2f, 0.15f, 0.1f, 0f));
        o.mr.SetPropertyBlock(lavaMpb);
        return false;
    }

    void RetireLavaBlob(int i)
    {
        var o = lavaBlobs[i];
        lavaBlobs.RemoveAt(i);
        if (o.t == null) return;
        o.t.gameObject.SetActive(false);
        lavaBlobPool.Push(o);
    }

    // 행성을 떠나거나 재해를 초기화할 때 (HazardFx.ClearMeteors): 남은 분출·덩어리·방울·연기를 모두 치운다
    void ClearLavaFx3D()
    {
        for (int i = lavaBursts.Count - 1; i >= 0; i--) RetireLavaBurst(i);
        for (int i = lavaBlobs.Count - 1; i >= 0; i--) RetireLavaBlob(i);
        if (lavaDrops != null) lavaDrops.Clear();
        if (lavaSmoke != null) lavaSmoke.Clear();
        if (lavaSpray != null) lavaSpray.Clear();
        if (lavaSparks != null) lavaSparks.Clear();
    }
}
