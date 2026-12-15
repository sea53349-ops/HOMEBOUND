using UnityEngine;

// 우주선 추진 화염 (입체).
// 불꽃 그림 한 장(2D 판)은 옆에서 보면 납작하고 힘이 없어 보인다.
// 그래서 겹친 원뿔 세 겹(흰 심지 · 하늘색 불꽃 · 푸른 바깥 불꽃)을 Additive로 그리고,
// 매 프레임 카메라 방향에 맞춰 가장자리를 부드럽게 흐리게 한다(어느 각도에서 봐도 덩어리감이 있다).
// 여기에 충격파 마디(밝은 고리 무늬), 뒤로 쏟아지는 불티 파티클, 노즐 섬광, 선체를 비추는 빛을 더한다.
// 이 오브젝트의 +Z가 우주선 앞쪽이다. 불꽃은 -Z 방향으로 뻗는다.
public class EnginePlume : MonoBehaviour
{
    public float power = 1f;          // 0~1 추력
    public float width = 0.7f;        // 노즐 지름 (m)
    public float length = 4f;         // 추력 1일 때 바깥 불꽃 길이 (m)
    public Camera viewCam;

    const int Seg = 28, Rings = 14;

    class Layer
    {
        public Transform tr;
        public Mesh mesh;
        public Vector3[] v;          // 메시 정점 (매 프레임 새로 받지 않게 들고 있는다)
        public Vector3[] nrm;       // 메시 기준 바깥 방향
        public float[] along;        // 0(노즐) ~ 1(끝)
        public Color[] col;
        public Color tint;
        public float w, l, a;
        public bool core;
    }

    Layer[] layers;
    Material plumeMat;
    ParticleSystem embers;
    Light glowLight;
    Transform flare;
    MaterialPropertyBlock flareMpb;
    float seed;

    public static EnginePlume Create(Transform parent, Camera cam, float width, float length, Material emberMat, Material flareMat)
    {
        var go = new GameObject("EnginePlume");
        go.transform.SetParent(parent, false);
        var p = go.AddComponent<EnginePlume>();
        p.viewCam = cam;
        p.width = width;
        p.length = length;
        p.Build(emberMat, flareMat);
        return p;
    }

    // 바깥 원뿔 겹(Outer·Mid)을 끈다. 흰 심지와 불티만 남는다.
    // 우주 비행 장면에서는 길게 뻗은 반투명 푸른 원뿔이 우주에 떠 있는 원뿔처럼 보였다 (12-15 사용자: "우주에 원뿔같이 보이는 것 지워 줘")
    public void HideOuterCones()
    {
        if (layers == null) return;
        foreach (var L in layers)
            if (L != null && !L.core && L.tr != null) L.tr.gameObject.SetActive(false);
    }

    void Build(Material emberMat, Material flareMat)
    {
        seed = Random.value * 10f;
        var sh = Shader.Find("Legacy Shaders/Particles/Additive");
        plumeMat = new Material(sh != null ? sh : Shader.Find("Sprites/Default")) { mainTexture = Texture2D.whiteTexture };
        if (plumeMat.HasProperty("_TintColor")) plumeMat.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));

        layers = new[]
        {
            MakeLayer("Outer", new Color(0.25f, 0.45f, 1f), 1.25f, 1.00f, 0.35f, false),
            MakeLayer("Mid",   new Color(0.30f, 0.85f, 1f), 0.85f, 0.70f, 0.65f, false),
            MakeLayer("Core",  new Color(1f, 0.97f, 0.92f), 0.42f, 0.38f, 1.00f, true),
        };

        // 뒤로 쏟아지는 불티
        var eg = new GameObject("Embers");
        eg.transform.SetParent(transform, false);
        eg.transform.localRotation = Quaternion.LookRotation(Vector3.back);
        embers = eg.AddComponent<ParticleSystem>();
        embers.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = embers.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(10f, 22f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        main.maxParticles = 500;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f), new Color(0.45f, 0.9f, 1f));
        var shape = embers.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 7f;
        shape.radius = width * 0.25f;
        var col = embers.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.3f, 0.7f, 1f), 0.5f), new GradientColorKey(new Color(0.2f, 0.3f, 1f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = embers.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        var pr = eg.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.lengthScale = 2.5f;
        pr.velocityScale = 0.04f;
        pr.sharedMaterial = emberMat != null ? emberMat : plumeMat;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        embers.Play();

        // 노즐 섬광 (카메라를 향하는 빛 번짐)
        if (flareMat != null)
        {
            var fg = new GameObject("NozzleFlare");
            fg.transform.SetParent(transform, false);
            var mf = fg.AddComponent<MeshFilter>();
            mf.sharedMesh = QuadMesh();
            var mr = fg.AddComponent<MeshRenderer>();
            mr.sharedMaterial = flareMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            flare = fg.transform;
            flareMpb = new MaterialPropertyBlock();
        }

        // 선체 뒷부분을 비추는 빛
        var lg = new GameObject("PlumeLight");
        lg.transform.SetParent(transform, false);
        lg.transform.localPosition = new Vector3(0f, 0f, -0.6f);
        glowLight = lg.AddComponent<Light>();
        glowLight.type = LightType.Point;
        glowLight.color = new Color(0.45f, 0.85f, 1f);
        glowLight.range = 7f;
        glowLight.shadows = LightShadows.None;
    }

    static Mesh quad;
    static Mesh QuadMesh()
    {
        if (quad != null) return quad;
        quad = new Mesh { name = "PlumeQuad" };
        quad.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) };
        quad.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
        quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        return quad;
    }

    Layer MakeLayer(string name, Color tint, float w, float l, float a, bool core)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var L = new Layer { tr = go.transform, tint = tint, w = w, l = l, a = a, core = core };
        int n = Seg * Rings;
        var v = new Vector3[n];
        L.nrm = new Vector3[n];
        L.along = new float[n];
        L.col = new Color[n];
        for (int j = 0; j < Rings; j++)
        {
            float t = j / (float)(Rings - 1);
            // 노즐에서 살짝 부풀었다가 끝으로 가늘어지는 모양
            float r = Mathf.Pow(1f - t, 0.75f) * (1f + 0.55f * t);
            float dr = -0.75f * Mathf.Pow(Mathf.Max(1e-3f, 1f - t), -0.25f) * (1f + 0.55f * t) + Mathf.Pow(1f - t, 0.75f) * 0.55f;
            for (int i = 0; i < Seg; i++)
            {
                float ang = i / (float)Seg * Mathf.PI * 2f;
                Vector3 radial = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f);
                int k = j * Seg + i;
                v[k] = radial * (0.5f * r) + new Vector3(0f, 0f, -t);
                // 옆면 법선: 반지름 방향에서 길이 방향 기울기만큼 기운다 (길이 방향 z는 -t)
                L.nrm[k] = (radial + new Vector3(0f, 0f, 0.5f * dr)).normalized;
                L.along[k] = t;
            }
        }
        var tris = new int[(Rings - 1) * Seg * 6];
        int q = 0;
        for (int j = 0; j < Rings - 1; j++)
            for (int i = 0; i < Seg; i++)
            {
                int a0 = j * Seg + i, a1 = j * Seg + (i + 1) % Seg, b0 = a0 + Seg, b1 = a1 + Seg;
                tris[q++] = a0; tris[q++] = b0; tris[q++] = a1;
                tris[q++] = a1; tris[q++] = b0; tris[q++] = b1;
            }
        L.mesh = new Mesh { name = "Plume" + name };
        L.v = v;
        L.mesh.vertices = v;
        L.mesh.triangles = tris;
        L.mesh.colors = L.col;
        L.mesh.bounds = new Bounds(new Vector3(0f, 0f, -0.5f), new Vector3(2f, 2f, 1.2f));
        L.mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = L.mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = plumeMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return L;
    }

    void LateUpdate()
    {
        if (layers == null) return;
        var c = viewCam != null ? viewCam : Camera.main;
        float time = Time.time + seed;
        float pw = Mathf.Clamp01(power);
        // 큰 흔들림(숨 쉬듯) + 잔떨림
        float breathe = 1f + 0.08f * Mathf.Sin(time * 7.3f) + 0.05f * Mathf.Sin(time * 13.1f);
        float jitter = 1f + 0.06f * (Mathf.PerlinNoise(time * 18f, 0.3f) - 0.5f) * 2f;
        Vector3 camPos = c != null ? c.transform.position : transform.position - transform.forward * 10f;

        foreach (var L in layers)
        {
            float len = length * L.l * (0.35f + 0.65f * pw) * breathe * (L.core ? jitter : 1f);
            float wid = width * L.w * (0.8f + 0.25f * pw);
            L.tr.localScale = new Vector3(wid, wid, len);
            var m = L.tr.localToWorldMatrix;
            var verts = L.v;
            for (int k = 0; k < verts.Length; k++)
            {
                Vector3 wp = m.MultiplyPoint3x4(verts[k]);
                Vector3 wn = m.MultiplyVector(L.nrm[k]).normalized;
                Vector3 toCam = (camPos - wp).normalized;
                float facing = Mathf.Abs(Vector3.Dot(wn, toCam));
                float t = L.along[k];
                float a = Mathf.Pow(facing, 1.6f)                        // 가장자리는 흐리게 (덩어리감)
                        * Mathf.Pow(1f - t, L.core ? 2.2f : 1.4f)        // 끝으로 갈수록 흐려진다
                        * Mathf.Clamp01(t * 12f + 0.35f);                // 노즐 테두리의 날카로운 선을 누그러뜨린다
                // 일렁이는 결: 길이 방향으로 흘러가는 밝기 물결
                a *= 0.8f + 0.2f * Mathf.Sin(t * 22f - time * 45f + k % Seg * 0.7f);
                Color col = L.tint;
                if (L.core)
                {
                    // 충격파 마디: 심지에 밝은 마디가 줄지어 보인다
                    float d = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(t * Mathf.PI * 7f)), 8f) * (1f - t) * pw;
                    a *= 1f + 1.2f * d;
                }
                else
                {
                    // 노즐 쪽은 흰빛, 끝은 제 색
                    col = Color.Lerp(Color.Lerp(L.tint, Color.white, 0.55f), L.tint, Mathf.Clamp01(t * 2.2f));
                }
                col.a = Mathf.Clamp01(a * L.a * (0.3f + 0.7f * pw));
                L.col[k] = col;
            }
            L.mesh.colors = L.col;
        }

        if (embers != null)
        {
            var em = embers.emission;
            em.rateOverTime = 40f + 260f * pw;
            var main = embers.main;
            main.startSpeedMultiplier = 1f + 0.6f * pw;
        }
        if (glowLight != null) glowLight.intensity = (1.5f + 4.5f * pw) * breathe;
        if (flare != null && c != null)
        {
            float s = width * (2.2f + 2.4f * pw) * jitter;
            flare.localPosition = new Vector3(0f, 0f, -0.15f);
            flare.rotation = c.transform.rotation;
            flare.localScale = new Vector3(s, s, 1f);
            flareMpb.SetColor("_TintColor", new Color(0.55f, 0.85f, 1f, 0.55f + 0.35f * pw));
            flare.GetComponent<MeshRenderer>().SetPropertyBlock(flareMpb);
        }
    }

    void OnDestroy()
    {
        if (layers != null) foreach (var L in layers) if (L.mesh != null) Destroy(L.mesh);
        if (plumeMat != null) Destroy(plumeMat);
    }
}
