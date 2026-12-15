using System.Collections.Generic;
using UnityEngine;

// 행성별 하늘·지형 특수효과 (코드로 만든다. 그림 파일 없음)
//  - 암석 행성(0): 멀리(50~150m) 낮게 깔린 먼지 바람 띠가 한 방향으로 흐르고, 하늘에 가끔 먼 유성이 하나씩 긋는다.
//    먼지는 안개를 받는 재질이라 먼 곳에서만 은은하다 (가까운 광물·길잡이를 가리지 않게 50m 안에는 만들지 않는다)
//  - 얼음 행성(1): 하늘에 천천히 물결치는 오로라 커튼 세 장 (Resources/Shaders/Aurora.shader)
//  - 크리스탈 행성(2): 장면을 어둡게 하고(GameManager의 SunIntensity·Amb* 값) 반딧불이 같은 큰 빛 덩어리들이
//    결정 무리 둘레와 플레이어 주변을 천천히 떠다닌다 (CrystalWisps.cs). 결정 장식 자체 발광은 약하게만 남겼다.
//    먼 하늘에서 번개가 지직거리며 갈라진다 (가지 친 선, 깜빡일 때마다 모양이 바뀐다) + 하늘 전체가 잠깐 밝아진다
//  - 용암 행성(3): 지평선 너머 화산이 가끔 3D 용암 기둥과 덩어리·연기를 뿜고 (LavaFx3D.cs),
//    가까운 용암 분출구에서 불씨·연기가 계속 오르며 가끔 작은 용암 덩어리를 튀긴다
//  - 하늘 효과는 안개를 받지 않는 셰이더(SkyFx, Aurora)를 쓴다. 수백 m 밖이라 행성 안개에 묻히면 안 보인다
//  - 모든 오브젝트는 planetRoot 아래에 두어 행성을 떠나면 같이 지워진다. 재질·텍스처·메시는 처음 한 번만 만든다
public partial class GameManager
{
    // ---------- 조정 값 ----------
    public static float AuroraIntensity = 1.15f;          // 오로라 밝기
    public static float CrystalDecorGlow = 0.18f;         // 크리스탈 장식 자체 발광 세기 (약하게: 분위기는 떠다니는 빛이 만든다). 0이면 끈다
    public static float CrystalOreGlowBoost = 1.6f;       // 크리스탈 행성에서 광물 빛 배율 (장면이 어두워진 만큼)
    public static Vector2 SkyBoltInterval = new Vector2(2.5f, 7f);   // 번개 간격(초)
    public static Vector2 EruptionInterval = new Vector2(6f, 13f);   // 먼 화산 분출 간격(초)
    public static Vector2 EruptColumnHeight = new Vector2(70f, 120f); // 먼 화산 용암 기둥 높이(m)
    public static int EruptFarBlobs = 7;                             // 먼 화산이 던지는 큰 용암 덩어리 수
    public static Vector2 VentSpurtInterval = new Vector2(2f, 5f);   // 가까운 분출구가 작은 덩어리를 튀기는 간격(초)

    Transform planetFxRoot;
    int planetFxIndex = -1;
    float skyBoltTimer, eruptionTimer;
    Light skyFlash;
    float skyFlashLevel;
    readonly List<(int kind, Transform t)> decorSpawned = new List<(int, Transform)>();   // SpawnDecor가 채운다
    readonly List<Transform> lavaVents = new List<Transform>();
    readonly List<Vector3> ventTops = new List<Vector3>();   // 분출구 입구 위치 (작은 덩어리를 튀기는 곳)
    float ventSpurtTimer;
    readonly Light[] ventLights = new Light[3];
    static readonly List<Material> crystalGlowMats = new List<Material>();

    static Shader skyFxShader, auroraShader;
    static Material skyFxAdd, skyFxAlpha, boltMat;
    static Mesh auroraMesh;
    ParticleSystem eruptEmbers, eruptSmoke;
    ParticleSystem rockDust;
    LineRenderer meteorLine;
    float rockDustAcc, meteorTimer;
    static readonly Vector3 RockWind = new Vector3(0.83f, 0f, -0.55f);   // 먼지 바람 방향 (수평)
    public static Vector2 MeteorInterval = new Vector2(20f, 45f);        // 먼 유성 간격(초). 잦으면 재해(유성우)와 헷갈린다

    // ---------- 만들기 / 지우기 ----------

    // SpawnEnvDetail 끝에서 부른다 (장식이 놓인 뒤)
    void SpawnPlanetFx(int p)
    {
        planetFxIndex = p;
        planetFxRoot = null;
        lavaVents.Clear();
        ventTops.Clear();
        ventSpurtTimer = Random.Range(1f, 3f);
        ResetCrystalWisps();
        for (int i = 0; i < ventLights.Length; i++) ventLights[i] = null;
        eruptEmbers = null; eruptSmoke = null;
        rockDust = null; meteorLine = null;
        skyFlash = null; skyFlashLevel = 0f;
        if (planetRoot == null) { decorSpawned.Clear(); return; }
        planetFxRoot = new GameObject("PlanetFx").transform;
        planetFxRoot.SetParent(planetRoot, false);

        switch (p)
        {
            case 0:
                SpawnRockDust();
                meteorTimer = Random.Range(4f, 8f);   // 첫 유성은 착륙 뒤 조금 있다가 (첫인상)
                break;
            case 1: SpawnAurora(); break;
            case 2:
                SetupCrystalDecorGlow();
                SpawnCrystalWisps();   // 떠다니는 빛 덩어리 + 따라다니는 점광원 (CrystalWisps.cs)
                skyBoltTimer = Random.Range(1f, 3f);
                break;
            case 3:
                SetupLavaVents();
                eruptionTimer = Random.Range(2f, 5f);
                break;
        }
        decorSpawned.Clear();
    }

    // 매 프레임 (UpdateEnvDetail 옆에서). 행성 밖(이동·타이틀)에서는 planetFxRoot가 없어 바로 돌아간다
    void UpdatePlanetFx()
    {
        ApplyBlizzardCamSway();   // 눈보라의 약한 카메라 흔들림: UpdateCamera가 시선을 정한 뒤에 얹는다 (HazardFx.cs)
        SyncSkySun();             // 하늘에 그린 해를 실제 태양광 방향에 맞춘다 (SkyProcedural.cs)
        if (planetFxRoot == null || probe == null) return;
        Vector3 pp = probe.position;
        float dt = Time.deltaTime;
        switch (planetFxIndex)
        {
            case 0:
                UpdateRockDust(pp, dt);
                // 재해 경고·진행 중에는 평소 유성을 멈춘다 (재해 단계는 읽기만 한다)
                if (hazardPhase == HazardPhase.Idle) meteorTimer -= dt;
                if (meteorTimer <= 0f)
                {
                    meteorTimer = Random.Range(MeteorInterval.x, MeteorInterval.y);
                    StartCoroutine(MeteorRun(pp));
                }
                break;
            case 1:
                // 오로라는 하늘에 붙어 있다: 플레이어를 따라 수평으로만 움직인다 (가까워지지 않게)
                planetFxRoot.position = new Vector3(pp.x, 0f, pp.z);
                break;
            case 2:
                UpdateCrystalWisps(pp, dt);
                skyBoltTimer -= dt;
                if (skyBoltTimer <= 0f)
                {
                    skyBoltTimer = Random.Range(SkyBoltInterval.x, SkyBoltInterval.y);
                    StartCoroutine(SkyBoltRun(pp));
                }
                UpdateSkyFlash(dt);
                break;
            case 3:
                eruptionTimer -= dt;
                if (eruptionTimer <= 0f)
                {
                    eruptionTimer = Random.Range(EruptionInterval.x, EruptionInterval.y);
                    StartCoroutine(EruptionRun(pp));
                }
                UpdateVentLights(pp);
                UpdateVentSpurts(pp, dt);
                break;
        }
    }

    // ---------- 공용 재질 ----------

    static bool EnsureSkyFxShaders()
    {
        if (skyFxShader == null) skyFxShader = Resources.Load<Shader>("Shaders/SkyFx") ?? Shader.Find("Homebound/SkyFx");
        if (auroraShader == null) auroraShader = Resources.Load<Shader>("Shaders/Aurora") ?? Shader.Find("Homebound/Aurora");
        return skyFxShader != null && skyFxShader.isSupported;
    }

    static Material SkyFxMat(bool additive)
    {
        if (!EnsureSkyFxShaders()) return null;
        if (additive && skyFxAdd != null) return skyFxAdd;
        if (!additive && skyFxAlpha != null) return skyFxAlpha;
        var m = new Material(skyFxShader) { name = additive ? "SkyFxAdd" : "SkyFxAlpha", mainTexture = SoftDot() };
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        if (additive) skyFxAdd = m; else skyFxAlpha = m;
        return m;
    }

    // ---------- 0. 암석 행성: 먼지 바람 띠 + 먼 유성 ----------

    void SpawnRockDust()
    {
        var mat = AmbientMat(false);   // 안개를 받는 알파 입자: 멀수록 하늘색에 녹는다
        if (mat == null) return;
        var go = new GameObject("RockDust");
        go.SetActive(false);
        go.transform.SetParent(planetFxRoot, false);
        var ps = go.AddComponent<ParticleSystem>();
        var m = ps.main;
        m.loop = true; m.playOnAwake = false; m.maxParticles = 220;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var em = ps.emission; em.enabled = false;   // 코드가 플레이어 둘레 고리에 직접 뿌린다 (UpdateRockDust)
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0.8f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.7f), new Keyframe(1f, 1.4f)));
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Stretch;   // 바람 방향으로 길게 늘어진 띠
        pr.velocityScale = 0.9f;
        pr.lengthScale = 2.2f;
        pr.sharedMaterial = mat;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        pr.maxParticleSize = 0.6f;
        go.SetActive(true);
        ps.Play();
        rockDust = ps;
        rockDustAcc = 0f;
        // 처음부터 띠가 떠 있게 미리 뿌려 둔다
        if (probe != null) for (int i = 0; i < 40; i++) EmitRockDust(probe.position, Random.Range(0f, 0.8f));
    }

    void UpdateRockDust(Vector3 pp, float dt)
    {
        if (rockDust == null) return;
        rockDustAcc += dt * 9f * GfxScale(0.3f, 0.6f);   // 초당 9개 (품질 낮음 30%, 보통 60%)
        while (rockDustAcc >= 1f) { rockDustAcc -= 1f; EmitRockDust(pp, 0f); }
    }

    void EmitRockDust(Vector3 pp, float age01)
    {
        float a = Random.Range(0f, Mathf.PI * 2f);
        float r = Random.Range(50f, 150f);   // 50m 안쪽은 비운다: 광물·빛 기둥·화살표를 가리지 않게
        float x = pp.x + Mathf.Cos(a) * r, z = pp.z + Mathf.Sin(a) * r;
        float life = Random.Range(8f, 12f) * (1f - age01);   // 미리 뿌린 입자는 남은 수명만큼만 산다 (처음 화면에 띠가 고르게)
        var ep = new ParticleSystem.EmitParams
        {
            position = new Vector3(x, SurfaceY(x, z) + Random.Range(0.8f, 6f), z),
            velocity = RockWind * Random.Range(7f, 13f) + Vector3.up * Random.Range(-0.2f, 0.3f),
            startSize = Random.Range(9f, 22f),
            startLifetime = Mathf.Max(1.5f, life),
            startColor = new Color(0.62f, 0.66f, 0.74f, Random.Range(0.2f, 0.35f)),   // 예전 0.1~0.2는 화면에서 거의 안 보였다 (50m 안은 비워 광물은 가리지 않는다)
        };
        rockDust.Emit(ep, 1);
    }

    // 먼 하늘에 유성 하나가 0.6~1초 동안 비스듬히 긋고 사라진다. 선 하나를 다시 쓴다 (안개 없는 SkyFx 재질)
    System.Collections.IEnumerator MeteorRun(Vector3 around)
    {
        if (planetFxRoot == null) yield break;
        if (meteorLine == null)
        {
            var mat = SkyFxMat(true);
            if (mat == null) yield break;
            var go = new GameObject("Meteor");
            go.transform.SetParent(planetFxRoot, false);
            meteorLine = go.AddComponent<LineRenderer>();
            meteorLine.sharedMaterial = mat;
            meteorLine.useWorldSpace = true;
            meteorLine.positionCount = 2;
            meteorLine.textureMode = LineTextureMode.Stretch;
            meteorLine.widthCurve = new AnimationCurve(new Keyframe(0f, 0.15f), new Keyframe(1f, 1f));   // 꼬리는 가늘고 머리는 굵게
            meteorLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meteorLine.receiveShadows = false;
        }
        var line = meteorLine;
        float yaw = Random.Range(0f, Mathf.PI * 2f);
        var outDir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
        var side = Vector3.Cross(outDir, Vector3.up);
        Vector3 start = around + outDir * Random.Range(380f, 560f) + Vector3.up * Random.Range(170f, 280f) + side * Random.Range(-150f, 150f);
        Vector3 dir = (side * (Random.value < 0.5f ? -1f : 1f) + Vector3.down * Random.Range(0.35f, 0.7f)).normalized;
        float speed = Random.Range(260f, 380f), dur = Random.Range(0.6f, 1f), tail = Random.Range(45f, 80f);
        line.widthMultiplier = Random.Range(1.6f, 2.6f);
        line.enabled = true;
        for (float t = 0f; t < dur; t += Time.deltaTime)
        {
            if (line == null) yield break;
            float k = t / dur;
            Vector3 head = start + dir * speed * t;
            line.SetPosition(0, head - dir * tail * Mathf.Clamp01(k * 3f));
            line.SetPosition(1, head);
            float al = Mathf.Clamp01(k * 6f) * (1f - k * k);
            line.startColor = new Color(0.7f, 0.85f, 1f, 0f);
            line.endColor = new Color(1f, 0.95f, 0.85f, al);
            yield return null;
        }
        if (line != null) line.enabled = false;
    }

    // ---------- 1. 오로라 (얼음 행성) ----------

    void SpawnAurora()
    {
        if (!EnsureSkyFxShaders() || auroraShader == null || !auroraShader.isSupported) return;
        if (auroraMesh == null) auroraMesh = BuildAuroraMesh();
        // 방향(도), 반지름, 바닥 높이, 높이, 아래 색, 위 색, 물결 세기, 씨앗
        AddAuroraCurtain(20f, 1f, new Color(0.25f, 1f, 0.6f), new Color(0.35f, 0.45f, 1f), 1.0f, 0.3f);
        AddAuroraCurtain(-70f, 1.12f, new Color(0.2f, 0.95f, 0.85f), new Color(0.6f, 0.3f, 1f), 0.75f, 5.1f);
        AddAuroraCurtain(140f, 0.92f, new Color(0.35f, 1f, 0.45f), new Color(0.2f, 0.7f, 1f), 0.6f, 9.7f);
    }

    void AddAuroraCurtain(float yaw, float scale, Color lower, Color upper, float strength, float seed)
    {
        var go = new GameObject("Aurora");
        go.transform.SetParent(planetFxRoot, false);
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one * scale;
        go.AddComponent<MeshFilter>().sharedMesh = auroraMesh;
        var mr = go.AddComponent<MeshRenderer>();
        var m = new Material(auroraShader) { name = "Aurora" };
        m.SetColor("_ColorA", lower);
        m.SetColor("_ColorB", upper);
        m.SetFloat("_Intensity", AuroraIntensity * strength);
        m.SetFloat("_Speed", Random.Range(0.8f, 1.2f));
        m.SetFloat("_Wave", 28f);
        m.SetFloat("_Seed", seed);
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        // 커튼이 지워질 때 재질도 같이 지운다 (메시는 모든 행성 방문이 같이 쓴다)
        go.AddComponent<DestroyMaterialOnDestroy>().mat = m;
    }

    // 플레이어(원점) 둘레의 호 모양 띠: 반지름 560m, 120°, 바닥 120m ~ 꼭대기 360m. 법선은 원 중심 바깥쪽 (물결 방향)
    static Mesh BuildAuroraMesh()
    {
        const int seg = 120, rows = 6;
        const float radius = 560f, span = 120f * Mathf.Deg2Rad, bottom = 120f, top = 360f;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float u = i / (float)seg;
            float a = (u - 0.5f) * span;
            // 띠가 완전한 원호가 아니라 S자로 살짝 휘게 (반지름이 띠를 따라 바뀐다)
            float r = radius * (1f + 0.12f * Mathf.Sin(u * Mathf.PI * 2f));
            var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            for (int j = 0; j <= rows; j++)
            {
                float k = j / (float)rows;
                v.Add(dir * r + Vector3.up * Mathf.Lerp(bottom, top, k));
                n.Add(dir);
                uv.Add(new Vector2(u, k));
            }
        }
        for (int i = 0; i < seg; i++)
            for (int j = 0; j < rows; j++)
            {
                int a0 = i * (rows + 1) + j, b0 = a0 + rows + 1;
                tri.Add(a0); tri.Add(a0 + 1); tri.Add(b0);
                tri.Add(b0); tri.Add(a0 + 1); tri.Add(b0 + 1);
            }
        var mesh = new Mesh { name = "AuroraCurtain" };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
        mesh.bounds = new Bounds(Vector3.up * 240f, Vector3.one * 1600f);   // 물결로 정점이 움직여도 잘리지 않게 넉넉히
        return mesh;
    }

    // ---------- 2. 크리스탈 행성: 은은한 결정 + 떠다니는 빛(CrystalWisps.cs) + 하늘 번개 ----------

    // 결정 장식(군집·결정 식물) 재질에 약한 자체 발광을 켠다: 표면 그림을 그대로 빛으로도 써서 결정 무늬대로 은은하게.
    // 발광을 깜빡이며 키워도 재질 빛은 잘 드러나지 않는다. 그래서 밝기는 고정하고 약하게만 두며,
    // 점광원 6개도 떠다니는 빛 덩어리가 대신 쓴다 (점광원 수 예산).
    // 장식 템플릿 재질은 크리스탈 행성에서만 쓰므로 템플릿 재질을 직접 바꾼다 (한 번만)
    void SetupCrystalDecorGlow()
    {
        if (crystalGlowMats.Count == 0 && decorTemplates[2] != null)
        {
            foreach (var t in decorTemplates[2])
            {
                if (t == null) continue;
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                    {
                        if (m == null || crystalGlowMats.Contains(m)) continue;
                        if (m.HasProperty("_EmissionColor"))
                        {
                            m.EnableKeyword("_EMISSION");
                            if (m.HasProperty("_EmissionMap") && m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null)
                                m.SetTexture("_EmissionMap", m.GetTexture("_MainTex"));
                        }
                        else if (m.HasProperty("emissiveFactor"))
                        {
                            if (m.HasProperty("emissiveTexture") && m.HasProperty("baseColorTexture") && m.GetTexture("baseColorTexture") != null)
                                m.SetTexture("emissiveTexture", m.GetTexture("baseColorTexture"));
                        }
                        else continue;
                        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                        crystalGlowMats.Add(m);
                    }
            }
        }
        // 밝기는 한 번만 정한다 (매 프레임 바꾸지 않는다)
        Color c = new Color(0.75f, 0.55f, 1f) * Mathf.Max(0f, CrystalDecorGlow);
        foreach (var m in crystalGlowMats)
        {
            if (m == null) continue;
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c);
            else if (m.HasProperty("emissiveFactor")) m.SetColor("emissiveFactor", c);
        }
    }

    static Material BoltMat()
    {
        if (boltMat != null) return boltMat;
        if (!EnsureSkyFxShaders()) return null;
        // 선 폭 방향(v)으로 가운데가 밝고 가장자리가 흐린 4x32 그림
        var tex = new Texture2D(4, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "BoltProfile" };
        var px = new Color32[4 * 32];
        for (int y = 0; y < 32; y++)
        {
            float d = Mathf.Abs((y + 0.5f) / 32f - 0.5f) * 2f;
            float core = Mathf.Clamp01(1f - d * 3.2f);
            float glow = Mathf.Pow(Mathf.Clamp01(1f - d), 2.2f) * 0.55f;
            byte a = (byte)(255f * Mathf.Clamp01(core + glow));
            byte w = (byte)(255f * Mathf.Lerp(0.75f, 1f, core));
            for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color32(w, w, 255, a);
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        boltMat = new Material(skyFxShader) { name = "SkyBolt", mainTexture = tex };
        boltMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        boltMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        return boltMat;
    }

    // 먼 하늘의 번개 한 번: 0.5초 동안 4~6번 지직거리며, 깜빡일 때마다 갈라진 모양이 조금씩 바뀐다
    System.Collections.IEnumerator SkyBoltRun(Vector3 around)
    {
        var mat = BoltMat();
        if (mat == null || planetFxRoot == null) yield break;
        float yaw = Random.Range(0f, Mathf.PI * 2f);
        float dist = Random.Range(330f, 560f);
        var dir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
        Vector3 start = around + dir * dist + Vector3.up * Random.Range(230f, 330f);
        bool toGround = Random.value < 0.6f;   // 땅으로 떨어지는 번개 / 구름 사이를 옆으로 기는 번개
        Vector3 side = Vector3.Cross(dir, Vector3.up);
        Vector3 end = toGround
            ? around + dir * (dist + Random.Range(-40f, 40f)) + side * Random.Range(-60f, 60f) + Vector3.up * Random.Range(10f, 40f)
            : start + side * Random.Range(-260f, 260f) + Vector3.up * Random.Range(-60f, 20f);

        var lines = new List<LineRenderer>();
        var holder = new GameObject("SkyBolt");
        holder.transform.SetParent(planetFxRoot, true);
        int branches = Random.Range(1, 4);
        for (int i = 0; i < 1 + branches; i++) lines.Add(MakeBoltLine(holder.transform, mat, i == 0 ? 3.2f : 1.6f));

        int flickers = Random.Range(4, 7);
        float stepT = 0.5f / flickers;
        Color baseCol = new Color(0.78f, 0.7f, 1f);
        // 흔들림·번쩍임을 끈 설정(HbShakeMul 0)이면 깜빡이지 않는다: 한 번 그리고 0.7초에 걸쳐 서서히 사라진다 (광과민 배려)
        if (HbShakeOff || HbShakeMul <= 0.001f)
        {
            ShapeBolt(lines[0], start, end, 18, toGround ? 26f : 34f);
            for (int b = 1; b < lines.Count; b++)
            {
                Vector3 from = lines[0].GetPosition(Random.Range(4, 13));
                ShapeBolt(lines[b], from, from + (end - start).normalized * Random.Range(40f, 110f) + side * Random.Range(-90f, 90f), 9, 14f);
            }
            SkyFlashKick(0.1f);
            for (float t = 0f; t < 0.7f; t += Time.deltaTime)
            {
                if (holder == null) yield break;
                float a0 = 0.6f * (1f - t / 0.7f);
                foreach (var l in lines) { l.startColor = l.endColor = new Color(baseCol.r, baseCol.g, baseCol.b, a0); l.enabled = true; }
                yield return null;
            }
            if (holder != null) Destroy(holder);
            yield break;
        }
        for (int f = 0; f < flickers; f++)
        {
            if (holder == null) yield break;
            bool bright = f == 0 || Random.value < 0.55f;
            ShapeBolt(lines[0], start, end, 18, toGround ? 26f : 34f);
            for (int b = 1; b < lines.Count; b++)
            {
                // 가지: 본줄기 중간에서 시작해 옆으로 짧게
                Vector3 from = lines[0].GetPosition(Random.Range(4, 13));
                Vector3 to = from + (end - start).normalized * Random.Range(40f, 110f) + side * Random.Range(-90f, 90f);
                ShapeBolt(lines[b], from, to, 9, 14f);
            }
            float a = bright ? 1f : 0.45f;
            foreach (var l in lines) { l.startColor = l.endColor = new Color(baseCol.r, baseCol.g, baseCol.b, a); l.enabled = true; }
            SkyFlashKick(bright ? 0.32f : 0.12f);   // 세기를 낮췄다 (예전 0.5/0.2: 화면 전체가 너무 번쩍였다)
            float hold = stepT * Random.Range(0.4f, 0.8f);
            yield return new WaitForSeconds(hold);
            if (holder == null) yield break;
            foreach (var l in lines) l.enabled = Random.value < 0.25f;   // 사이사이 꺼졌다 켜진다 (가끔 잔상)
            yield return new WaitForSeconds(stepT - hold);
        }
        if (holder != null) Destroy(holder);
    }

    static LineRenderer MakeBoltLine(Transform parent, Material mat, float width)
    {
        var go = new GameObject("Bolt");
        go.transform.SetParent(parent, false);
        var l = go.AddComponent<LineRenderer>();
        l.sharedMaterial = mat;
        l.useWorldSpace = true;
        l.widthMultiplier = width;
        l.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.35f));
        l.textureMode = LineTextureMode.Stretch;
        l.numCapVertices = 2;
        l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        l.receiveShadows = false;
        l.enabled = false;
        return l;
    }

    static void ShapeBolt(LineRenderer l, Vector3 a, Vector3 b, int points, float jitter)
    {
        l.positionCount = points;
        Vector3 d = b - a;
        Vector3 s1 = Vector3.Cross(d, Vector3.up).normalized;
        if (s1.sqrMagnitude < 0.01f) s1 = Vector3.right;
        Vector3 s2 = Vector3.Cross(d, s1).normalized;
        for (int i = 0; i < points; i++)
        {
            float k = i / (float)(points - 1);
            float env = Mathf.Sin(k * Mathf.PI);   // 끝은 고정, 가운데일수록 크게 꺾인다
            Vector3 p = a + d * k + (s1 * Random.Range(-1f, 1f) + s2 * Random.Range(-0.5f, 0.5f)) * jitter * env;
            l.SetPosition(i, p);
        }
    }

    // 번개가 칠 때 장면 전체가 잠깐 보랏빛으로 밝아진다 (방향광 하나를 재사용)
    void SkyFlashKick(float level)
    {
        if (skyFlash == null)
        {
            var go = new GameObject("SkyFlash");
            go.transform.SetParent(planetFxRoot, false);
            go.transform.rotation = Quaternion.Euler(65f, Random.Range(0f, 360f), 0f);
            skyFlash = go.AddComponent<Light>();
            skyFlash.type = LightType.Directional;
            skyFlash.color = new Color(0.72f, 0.65f, 1f);
            skyFlash.shadows = LightShadows.None;
            skyFlash.intensity = 0f;
        }
        skyFlashLevel = Mathf.Max(skyFlashLevel, level);
    }

    void UpdateSkyFlash(float dt)
    {
        if (skyFlash == null) return;
        // 번쩍임을 끈 설정이면 천천히 가라앉는다 (깜빡임 없이 한 번)
        skyFlashLevel = Mathf.MoveTowards(skyFlashLevel, 0f, dt * (HbShakeOff || HbShakeMul <= 0.001f ? 0.4f : 2.2f));
        skyFlash.intensity = skyFlashLevel;
        skyFlash.enabled = skyFlashLevel > 0.001f;
    }

    // ---------- 3. 용암 행성: 먼 화산 분출 + 가까운 분출구 ----------

    void EnsureEruptionParticles()
    {
        if (eruptEmbers != null || planetFxRoot == null) return;
        var add = SkyFxMat(true);
        var alpha = SkyFxMat(false);
        if (add == null || alpha == null) return;
        eruptEmbers = MakeBurstPs("EruptEmbers", add, 500);
        var m = eruptEmbers.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(28f, 62f);
        m.startSize = new ParticleSystem.MinMaxCurve(1.8f, 5f);
        m.gravityModifier = 1.1f;
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.15f, 1f), new Color(1f, 0.85f, 0.4f, 1f));
        var sh = eruptEmbers.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 16f; sh.radius = 6f;
        var col = eruptEmbers.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.25f, 0.1f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        eruptSmoke = MakeBurstPs("EruptSmoke", alpha, 200);
        m = eruptSmoke.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(7f, 11f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(6f, 14f);
        m.startSize = new ParticleSystem.MinMaxCurve(22f, 45f);
        m.gravityModifier = -0.05f;
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.16f, 0.12f, 0.11f, 0.75f), new Color(0.3f, 0.2f, 0.17f, 0.6f));
        sh = eruptSmoke.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 12f; sh.radius = 10f;
        col = eruptSmoke.colorOverLifetime; col.enabled = true;
        g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.55f, 0.35f), 0f), new GradientColorKey(Color.white, 0.25f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = eruptSmoke.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 1.6f)));
    }

    ParticleSystem MakeBurstPs(string name, Material mat, int max)
    {
        var go = new GameObject(name);
        go.transform.SetParent(planetFxRoot, false);
        go.transform.rotation = Quaternion.LookRotation(Vector3.up);   // 원뿔이 하늘을 향한다
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main;
        m.playOnAwake = false; m.loop = false; m.maxParticles = max;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var em = ps.emission; em.enabled = false;
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mat;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        pr.maxParticleSize = 2f;   // 화면 비율 상한: 멀리 있는 큰 연기가 잘리지 않게
        return ps;
    }

    // 지평선 쪽 화산 하나가 3D 용암 기둥을 솟구치고(LavaFx3D.cs의 메시·재질, 안개 없는 재질), 큰 용암 덩어리를 던진다.
    // 불씨와 연기가 오래 남고, 분화구 자리는 붉게 빛난다
    System.Collections.IEnumerator EruptionRun(Vector3 around)
    {
        EnsureEruptionParticles();
        if (eruptEmbers == null) yield break;
        float yaw = Random.Range(0f, Mathf.PI * 2f);
        var at = around + new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw)) * Random.Range(300f, 480f);
        at.y = Random.Range(25f, 45f);   // 맵 가장자리 언덕 너머 (언덕에 가려지지 않게 조금 띄운다)

        var glowGo = new GameObject("EruptGlow");
        glowGo.transform.SetParent(planetFxRoot, true);
        glowGo.transform.position = at;
        glowGo.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
        var gmr = glowGo.AddComponent<MeshRenderer>();
        gmr.sharedMaterial = SkyFxMat(true);
        gmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var mpb = new MaterialPropertyBlock();

        // 3D 용암 기둥: 0.35초에 솟고, 1.6초까지 출렁이며 버티다가, 1.3초에 걸쳐 땅속으로 줄어든다
        float colH = Random.Range(EruptColumnHeight.x, EruptColumnHeight.y), colW = colH * 0.16f;
        Transform col = null;
        MeshRenderer colMr = null;
        var farMat = LavaMat(true);
        if (farMat != null)
        {
            var cg = new GameObject("EruptColumn");
            cg.transform.SetParent(planetFxRoot, true);
            cg.transform.position = at + Vector3.down * 6f;
            cg.transform.rotation = Quaternion.Euler(Random.Range(-5f, 5f), Random.Range(0f, 360f), Random.Range(-5f, 5f));
            cg.transform.localScale = Vector3.one * 0.01f;
            cg.AddComponent<MeshFilter>().sharedMesh = LavaColumnMesh();
            colMr = cg.AddComponent<MeshRenderer>();
            colMr.sharedMaterial = farMat;
            colMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            colMr.receiveShadows = false;
            col = cg.transform;
        }
        var cmpb = new MaterialPropertyBlock();
        bool blobsThrown = false;

        const float life = 3.2f;
        float emitAcc = 0f;
        for (float t = 0f; t < life; t += Time.deltaTime)
        {
            if (glowGo == null || eruptEmbers == null)
            {
                if (col != null) Destroy(col.gameObject);
                yield break;
            }
            if (col != null)
            {
                float hk = t < 0.35f ? 1f - (1f - t / 0.35f) * (1f - t / 0.35f)
                         : t < 1.6f ? 1f + 0.05f * Mathf.Sin(t * 13f)
                         : 1f - Mathf.Pow(Mathf.Clamp01((t - 1.6f) / 1.3f), 2f);
                float wob = 1f + 0.08f * Mathf.Sin(t * 17f) + 0.04f * Mathf.Sin(t * 29f);
                float ww = colW * wob * (t < 1.6f ? 1f : 1f + 0.3f * (1f - hk));
                col.localScale = new Vector3(ww, colH * Mathf.Max(0.01f, hk), ww);
                cmpb.SetFloat("_Heat", t < 1.6f ? 1f : Mathf.Lerp(0.5f, 1f, hk));
                cmpb.SetVector("_Flow", new Vector4(0f, -1.6f, 0f, 0f));
                colMr.SetPropertyBlock(cmpb);
            }
            // 기둥이 솟은 직후 큰 덩어리를 사방으로 던진다 (언덕 너머로 떨어져 사라진다)
            if (!blobsThrown && t > 0.25f)
            {
                blobsThrown = true;
                for (int i = 0; i < EruptFarBlobs; i++)
                {
                    Vector2 d = Random.insideUnitCircle.normalized;
                    float sp = Random.Range(10f, 28f);
                    LaunchLavaBlob(at + Vector3.up * (colH * Random.Range(0.5f, 0.9f)), new Vector3(d.x * sp, Random.Range(35f, 60f), d.y * sp),
                                   Random.Range(3f, 7f), true, at.y - 4f, 2.2f);
                }
            }
            float k = t / life;
            // 처음 0.2초에 확 밝아지고, 지직거리며 사그라든다
            float a = Mathf.Clamp01(k * 5f) * (1f - k) * (0.8f + 0.2f * Mathf.Sin(t * 37f));
            mpb.SetColor("_TintColor", new Color(1f, 0.45f, 0.12f, a));
            gmr.SetPropertyBlock(mpb);
            if (cam != null) glowGo.transform.rotation = cam.transform.rotation;
            glowGo.transform.localScale = Vector3.one * (70f + 30f * k);
            if (k < 0.65f)
            {
                emitAcc += Time.deltaTime * 140f;
                int n = (int)emitAcc; emitAcc -= n;
                if (n > 0)
                {
                    eruptEmbers.transform.position = at;
                    eruptEmbers.Emit(n);
                    eruptSmoke.transform.position = at + Vector3.up * 8f;
                    if (Random.value < 0.5f) eruptSmoke.Emit(1);
                }
            }
            yield return null;
        }
        if (glowGo != null) Destroy(glowGo);
        if (col != null) Destroy(col.gameObject);
    }

    // 용암 분출구 장식: 불씨와 연기가 계속 오르고, 가까운 세 곳은 주황 빛이 일렁인다
    void SetupLavaVents()
    {
        foreach (var (kind, t) in decorSpawned)
        {
            if (kind != 0 || t == null) continue;
            lavaVents.Add(t);
            var r = t.GetComponentInChildren<Renderer>();
            float top = r != null ? r.bounds.max.y - t.position.y : 2f;
            var root = new GameObject("VentFx").transform;
            root.SetParent(planetFxRoot, false);
            root.position = t.position + Vector3.up * (top * 0.85f);
            ventTops.Add(root.position);
            VentPs(root, "VentEmbers", true, 14f, new Vector2(1.6f, 3f), new Vector2(0.05f, 0.12f), new Vector2(1.5f, 4f),
                   new Color(1f, 0.6f, 0.2f, 1f), new Color(1f, 0.85f, 0.45f, 0.9f), AmbEmberTex);
            VentPs(root, "VentSmoke", false, 3f, new Vector2(4f, 7f), new Vector2(1.2f, 2.6f), new Vector2(0.6f, 1.4f),
                   new Color(0.18f, 0.14f, 0.13f, 0.55f), new Color(0.32f, 0.26f, 0.24f, 0.4f), null);
        }
    }

    void VentPs(Transform parent, string name, bool additive, float rate, Vector2 life, Vector2 size, Vector2 speed, Color c0, Color c1, string tex)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.SetParent(parent, false);
        go.transform.rotation = Quaternion.LookRotation(Vector3.up);
        var ps = go.AddComponent<ParticleSystem>();
        var m = ps.main;
        m.loop = true; m.prewarm = true; m.playOnAwake = true; m.duration = life.y;
        m.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
        m.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        m.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        m.startColor = new ParticleSystem.MinMaxGradient(c0, c1);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.maxParticles = Mathf.CeilToInt(rate * life.y * 1.3f);
        var em = ps.emission; em.rateOverTime = rate;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = additive ? 22f : 10f; sh.radius = 0.6f;
        var nz = ps.noise; nz.enabled = true; nz.strength = additive ? 0.8f : 0.4f; nz.frequency = 0.4f; nz.quality = ParticleSystemNoiseQuality.Low;
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.6f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        if (!additive)
        {
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.8f)));
        }
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = AmbientMat(additive, tex);
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        go.SetActive(true);
    }

    // 가장 가까운 분출구 세 곳에만 일렁이는 빛 (점광원은 비싸다)
    void UpdateVentLights(Vector3 pp)
    {
        if (lavaVents.Count == 0) return;
        Transform a = null, b = null, c = null;
        float da = float.MaxValue, db = float.MaxValue, dc = float.MaxValue;
        foreach (var t in lavaVents)
        {
            if (t == null) continue;
            float d = (t.position - pp).sqrMagnitude;
            if (d < da) { dc = db; c = b; db = da; b = a; da = d; a = t; }
            else if (d < db) { dc = db; c = b; db = d; b = t; }
            else if (d < dc) { dc = d; c = t; }
        }
        Transform[] pick = { a, b, c };
        for (int i = 0; i < ventLights.Length; i++)
        {
            if (ventLights[i] == null)
            {
                var go = new GameObject("VentLight");
                go.transform.SetParent(planetFxRoot, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.45f, 0.15f);
                l.range = 12f;
                l.shadows = LightShadows.None;
                ventLights[i] = l;
            }
            var li = ventLights[i];
            li.enabled = pick[i] != null;
            if (pick[i] == null) continue;
            li.transform.position = pick[i].position + Vector3.up * 2.2f;
            li.intensity = 1.8f + 0.6f * Mathf.PerlinNoise(Time.time * 3f, i * 7.3f) + 0.3f * Mathf.Sin(Time.time * 11f + i);
        }
    }

    // 가까운 분출구 하나가 가끔 작은 용암 덩어리 2~4개와 방울을 튀긴다 (LavaFx3D.cs: 포물선으로 떨어져 식는다).
    // 멀면 보이지 않으니 40m 안의 분출구에서만 고른다
    void UpdateVentSpurts(Vector3 pp, float dt)
    {
        ventSpurtTimer -= dt;
        if (ventSpurtTimer > 0f || ventTops.Count == 0) return;
        ventSpurtTimer = Random.Range(VentSpurtInterval.x, VentSpurtInterval.y);
        int pick = -1, seen = 0;
        for (int i = 0; i < ventTops.Count; i++)
        {
            if ((ventTops[i] - pp).sqrMagnitude > 40f * 40f) continue;
            seen++;
            if (Random.Range(0, seen) == 0) pick = i;   // 후보 가운데 고르게 하나
        }
        if (pick < 0) return;
        var at = ventTops[pick];
        int n = Random.Range(2, 5);
        for (int i = 0; i < n; i++)
        {
            Vector2 d = Random.insideUnitCircle;
            LaunchLavaBlob(at + Vector3.up * 0.2f, new Vector3(d.x * 2f, Random.Range(5f, 9f), d.y * 2f), Random.Range(0.18f, 0.38f), false, float.NaN, 1f);
        }
        EmitLavaDrops(at + Vector3.up * 0.2f, 10, new Vector2(4f, 8f), new Vector2(0.5f, 2.5f));
    }
}

// 코드로 만든 재질을 오브젝트와 함께 지운다 (행성을 떠날 때 재질이 쌓이지 않게)
public class DestroyMaterialOnDestroy : MonoBehaviour
{
    public Material mat;
    void OnDestroy() { if (mat != null) Destroy(mat); }
}
