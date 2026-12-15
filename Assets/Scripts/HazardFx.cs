using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 환경 재해 이펙트 (Hazard.cs의 규칙 위에 얹는 연출).
//  유성우: 실제 바위 모델(행성의 작은 바위)에 불덩이·꼬리·불티·빛을 입혀 하늘에서 떨어뜨린다.
//          떨어진 운석은 반쯤 박혀 달아오른 채 식다가, 증기를 뿜으며 땅속으로 가라앉아 사라진다.
//          하늘에는 피해 없는 먼 유성이 계속 긋고 지나간다.
//  눈보라: 바람에 날리는 눈발 파티클 + 카메라 앞을 스치는 눈바람 판.
//  방전 폭풍: 하늘에서 땅으로 떨어지는 번개(번쩍임 + 빛).
//  분출: 균열에서 솟는 용암 분수 + 튀는 용암 방울.
// 2D 그림은 Gemini(Nano Banana 3)로 만든 검은 바탕 Additive 텍스처. 파일이 없으면 예전 그림으로 대신한다.
public partial class GameManager
{
    public const string FxMeteorFireballTex = "Art/VFX/fx_meteor_fireball.png";
    public const string FxMeteorTrailTex = "Art/VFX/fx_meteor_trail.png";
    public const string FxImpactBlastTex = "Art/VFX/fx_impact_blast.png";
    public const string FxScorchTex = "Art/VFX/fx_scorch_crater.png";
    public const string FxLightningTex = "Art/VFX/fx_lightning_bolt.png";
    public const string FxLavaFountainTex = "Art/VFX/fx_lava_fountain.png";
    public const string FxBlizzardGustTex = "Art/VFX/fx_blizzard_gust.png";

    const float MeteorFallTime = 1.1f;     // 하늘에서 땅까지 (경고 원이 끝나는 순간 닿는다)
    const float MeteorRestTime = 3.2f;     // 박힌 채 달아올랐다 식는 시간
    const float MeteorSinkTime = 1.0f;     // 증기와 함께 가라앉아 사라지는 시간

    class Meteor
    {
        public GameObject go;              // 묶음 (위치)
        public Transform rock;             // 실제 바위 모델
        public Transform fireball;         // 불덩이 (카메라를 향하는 판)
        public MeshRenderer fireballMr;
        public Transform scorch;           // 땅에 남는 그을린 자국
        public MeshRenderer scorchMr;
        public TrailRenderer trail;
        public Light light;
        public MaterialPropertyBlock mpb;
        public Vector3 from, to;
        public float age, fall;
        public int phase;                  // 0 낙하, 1 박힘, 2 가라앉음
        public Vector3 spin;
        public float rockScale;
        public bool steamed;
        public int planet;
    }
    readonly List<Meteor> meteors = new List<Meteor>();
    readonly Stack<Meteor> meteorPool = new Stack<Meteor>();
    ParticleSystem hazardEmbers, hazardDebris, blizzardSnow;
    readonly List<Transform> gustQuads = new List<Transform>();
    MaterialPropertyBlock gustMpb;
    float skyMeteorT;
    readonly bool[] hazardIntroShown = new bool[4];
    // 첫 재해 카드 조정 값 (UpdateHazardIntroCard)
    public static float HazardIntroCardSecs = 5f;        // 카드가 떠 있는 최대 시간 (재해 매장지 설명 줄이 더해져 3.5 → 5초)
    public static float HazardIntroCardY = 322f;         // 화면 가운데에서 위로 (경고 띠와 같은 자리: 접히면 띠가 이어받는다)
    public static float HazardIntroDismissDelay = 1.2f;  // 이만큼은 어떤 입력으로도 닫히지 않는다 (채굴하며 누르던 키로 읽기 전에 사라지지 않게). 마우스 클릭은 아예 닫는 입력이 아니다
    public static float HazardIntroDismissMove = 3f;     // 탐사선이 이만큼(m) 움직이면 닫는다
    public static float HazardIntroMoveDelay = 1.2f;     // 이동으로 닫는 것은 이만큼 보여 준 뒤부터 (달리던 중이면 읽기도 전에 사라지지 않게)
    BigNotice hazardIntroCard;
    float hazardIntroCardShownAt = -1f;
    Vector3 hazardIntroCardFrom;

    // 눈보라 안개 속 경고 원 재질: 안개를 받지 않는 SkyFx 셰이더(더하기)에 경고 원 그림을 입힌다. 큐를 눈발·안개 띠보다 뒤로 미뤄 그 위에 그린다.
    // 기본 재질(HbVfxSprite/Legacy 더하기)은 안개 농도 0.05에서 11m만 떨어져도 절반 가까이 묻혀 겹친 유성 원이 잘 안 보였다
    Material hazardRingFogFree;
    const float HazardFogFreeBoost = 1.6f;   // SkyFx는 색을 2배 하지 않아 원 색을 이만큼 더 밝게 준다 (Hazard.cs UpdateStrikes)

    Material HazardRingFogFreeMat(Material baseMat)
    {
        if (hazardRingFogFree != null) return hazardRingFogFree;
        if (!EnsureSkyFxShaders()) return null;
        Texture tex = LoadVfxTexture(VfxHazardTex);
        if (tex == null && baseMat != null) tex = baseMat.mainTexture;
        if (tex == null) return null;
        hazardRingFogFree = new Material(skyFxShader) { name = "HazardRingFogFree", mainTexture = tex };
        hazardRingFogFree.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        hazardRingFogFree.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        hazardRingFogFree.renderQueue = 3100;   // 눈발 입자(3000)·안개 띠(SkyFx 3020) 뒤에 그려 위에 얹힌다
        return hazardRingFogFree;
    }

    Material FxMat(string tex, string fallbackTex) => VfxAdditiveMat(tex, fallbackTex != null ? VfxAdditiveMat(fallbackTex, null) : null);

    Transform FxQuad(Transform parent, Material m, out MeshRenderer mr)
    {
        var go = new GameObject("FxQuad");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
        mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go.transform;
    }

    // 세로로 선 판을 카메라 쪽으로 돌린다 (위아래는 세운 채)
    void FaceCamUpright(Transform t)
    {
        if (cam == null) return;
        Vector3 d = cam.transform.position - t.position;
        d.y = 0f;
        if (d.sqrMagnitude > 1e-4f) t.rotation = Quaternion.LookRotation(-d.normalized, Vector3.up);
    }

    ParticleSystem MakeHazardParticles(string name, float gravity, Vector2 life, Vector2 size, Color a, Color b, bool stretch)
    {
        if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
        var go = new GameObject(name);
        go.transform.SetParent(hazardRoot, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.gravityModifier = gravity;
        main.maxParticles = 1500;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        var em = ps.emission;
        em.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = VfxAdditiveMat("Art/VFX/fx_spark.png", SparkMat());
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        if (stretch) { pr.renderMode = ParticleSystemRenderMode.Stretch; pr.velocityScale = 0.06f; pr.lengthScale = 1.5f; }
        return ps;
    }

    void EmitBurst(ParticleSystem ps, Vector3 at, int n, float spread, Vector2 up, Vector2 outSpeed)
    {
        if (ps == null) return;
        var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        for (int i = 0; i < n; i++)
        {
            Vector2 c = Random.insideUnitCircle;
            ep.position = at + new Vector3(c.x, 0f, c.y) * spread;
            Vector2 dir = c.sqrMagnitude > 1e-4f ? c.normalized : Random.insideUnitCircle.normalized;
            float o = Random.Range(outSpeed.x, outSpeed.y);
            ep.velocity = new Vector3(dir.x * o, Random.Range(up.x, up.y), dir.y * o);
            ps.Emit(ep, 1);
        }
    }

    void EnsureHazardParticles()
    {
        if (hazardEmbers == null)
            hazardEmbers = MakeHazardParticles("HazardEmbers", 0.25f, new Vector2(0.4f, 1.0f), new Vector2(0.12f, 0.35f),
                                               new Color(1f, 0.85f, 0.4f), new Color(1f, 0.4f, 0.1f), false);
        if (hazardDebris == null)
            hazardDebris = MakeHazardParticles("HazardDebris", 2.2f, new Vector2(0.6f, 1.3f), new Vector2(0.15f, 0.45f),
                                               new Color(1f, 0.75f, 0.3f), new Color(1f, 0.35f, 0.08f), true);
    }

    // ---------- 운석 ----------

    void SpawnMeteor(Vector3 target, float fallTime)
    {
        if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
        EnsureHazardParticles();
        Meteor m = meteorPool.Count > 0 ? meteorPool.Pop() : null;
        if (m != null && m.planet != planetIndex) { DestroyMeteor(m); m = null; }   // 다른 행성의 바위 모양이면 새로 만든다
        if (m == null) m = BuildMeteor();
        m.to = target;
        m.from = target + new Vector3(14f, 38f, 9f) + new Vector3(Random.Range(-4f, 4f), Random.Range(-3f, 3f), Random.Range(-4f, 4f));
        m.age = 0f;
        m.fall = Mathf.Max(0.3f, fallTime);
        m.phase = 0;
        m.steamed = false;
        m.spin = Random.onUnitSphere * Random.Range(180f, 420f);
        m.go.transform.position = m.from;
        m.go.SetActive(true);
        if (m.rock != null) { m.rock.localPosition = Vector3.zero; m.rock.localScale = Vector3.one * m.rockScale; m.rock.gameObject.SetActive(true); }
        if (m.trail != null) { m.trail.Clear(); m.trail.emitting = true; }
        if (m.scorch != null) m.scorch.gameObject.SetActive(false);
        if (m.fireball != null) m.fireball.gameObject.SetActive(true);
        meteors.Add(m);
        // 떨어지는 소리(meteor_whistle)는 경고 원이 생길 때 그 자리에서 3D로 낸다 (Hazard.SpawnStrike → HazardSfx3D)
    }

    Meteor BuildMeteor()
    {
        var m = new Meteor { go = new GameObject("Meteor"), mpb = new MaterialPropertyBlock(), planet = planetIndex };
        m.go.transform.SetParent(hazardRoot, false);

        // 실제 바위 모델 (행성의 작은 바위). 없으면 공 모양으로 대신한다
        // 회전·가라앉음은 바위 한가운데를 축으로 하도록 축 오브젝트 아래에 모델을 둔다
        var pivot = new GameObject("MeteorRock").transform;
        pivot.SetParent(m.go.transform, false);
        m.rockScale = 1f;
        var tpl = rockTemplates[Mathf.Clamp(planetIndex, 0, rockTemplates.Length - 1)];
        GameObject rockGo;
        const float shrink = 0.55f;   // 템플릿 2.5m → 약 1.4m
        if (tpl != null)
        {
            rockGo = Instantiate(tpl);
            rockGo.SetActive(true);
            rockGo.transform.SetParent(pivot, false);
            rockGo.transform.localScale = tpl.transform.localScale * shrink;
            // 템플릿은 모델 가운데가 원점에 오도록 뿌리 위치를 옮겨 둔 상태: 같은 비율로 옮겨 가운데를 축에 맞춘다
            rockGo.transform.localPosition = tpl.transform.position * shrink;
            rockGo.transform.localRotation = Quaternion.identity;
        }
        else
        {
            rockGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var c = rockGo.GetComponent<Collider>();
            if (c != null) Destroy(c);
            // .material을 건드리면 운석마다 재질 사본이 생긴다: 색만 MaterialPropertyBlock으로
            var rockMpb = new MaterialPropertyBlock();
            rockMpb.SetColor("_Color", new Color(0.25f, 0.22f, 0.2f));
            rockGo.GetComponent<MeshRenderer>().SetPropertyBlock(rockMpb);
            rockGo.transform.SetParent(pivot, false);
            rockGo.transform.localScale = Vector3.one * 1.2f;
        }
        foreach (var r in rockGo.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        m.rock = pivot;

        var fbMat = FxMat(FxMeteorFireballTex, "Art/VFX/fx_hit_flash.png");
        if (fbMat != null) m.fireball = FxQuad(m.go.transform, fbMat, out m.fireballMr);

        var scMat = FxMat(FxScorchTex, VfxLandingTex);
        if (scMat != null)
        {
            var holder = new GameObject("ScorchHolder").transform;   // 땅에 눕힌 판은 운석 회전과 따로 둔다
            holder.SetParent(m.go.transform, false);
            m.scorch = FxQuad(holder, scMat, out m.scorchMr);
            m.scorch.gameObject.SetActive(false);
        }

        var tg = new GameObject("Trail");
        tg.transform.SetParent(m.go.transform, false);
        m.trail = tg.AddComponent<TrailRenderer>();
        m.trail.sharedMaterial = FxMat(FxMeteorTrailTex, "Art/VFX/fx_star_streak.png") ?? LineMat;
        m.trail.time = 0.45f;
        m.trail.minVertexDistance = 0.4f;
        m.trail.widthCurve = new AnimationCurve(new Keyframe(0f, 2.4f), new Keyframe(1f, 0.1f));
        var tgr = new Gradient();
        tgr.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f), new GradientColorKey(new Color(1f, 0.5f, 0.15f), 0.4f), new GradientColorKey(new Color(0.6f, 0.15f, 0.05f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
        m.trail.colorGradient = tgr;
        m.trail.textureMode = LineTextureMode.Stretch;
        m.trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        m.trail.receiveShadows = false;

        var lg = new GameObject("MeteorLight");
        lg.transform.SetParent(m.go.transform, false);
        m.light = lg.AddComponent<Light>();
        m.light.type = LightType.Point;
        m.light.color = new Color(1f, 0.55f, 0.2f);
        m.light.range = 14f;
        m.light.shadows = LightShadows.None;
        return m;
    }

    void DestroyMeteor(Meteor m)
    {
        if (m != null && m.go != null) Destroy(m.go);
    }

    void RetireMeteor(int i)
    {
        var m = meteors[i];
        meteors.RemoveAt(i);
        if (m.go == null) return;
        if (m.trail != null) { m.trail.emitting = false; m.trail.Clear(); }
        m.go.SetActive(false);
        meteorPool.Push(m);
    }

    // ResetHazard(행성을 떠날 때·새 판)에서 부른다: 운석과 함께 용암 분출·눈보라 잔여물도 치운다
    void ClearMeteors()
    {
        for (int i = meteors.Count - 1; i >= 0; i--) RetireMeteor(i);
        ClearLavaFx3D();          // 용암 기둥·덩어리·방울·연기 (LavaFx3D.cs)
        ClearBlizzardLeftovers(); // 눈 입자·서리 화면 (아래)
    }

    void UpdateMeteors(float dt)
    {
        UpdateLavaFx3D(dt);   // 분출 기둥·튄 용암 덩어리·분출구 덩어리가 식고 가라앉는다 (LavaFx3D.cs). 재해가 없을 때도 돈다
        int lit = 0;   // 이번 프레임에 켠 운석 점광원 수 (새 운석부터 MeteorLightMax개까지)
        for (int i = meteors.Count - 1; i >= 0; i--)
        {
            var m = meteors[i];
            if (m.go == null) { meteors.RemoveAt(i); continue; }
            m.age += dt;
            float flick = 0.85f + 0.15f * Mathf.Sin(Time.time * 37f + i) + 0.08f * Mathf.Sin(Time.time * 71f);

            if (m.phase == 0)
            {
                // 낙하: 끝으로 갈수록 빨라진다
                float f = Mathf.Clamp01(m.age / m.fall);
                float e = f * f * 0.35f + f * 0.65f;
                m.go.transform.position = Vector3.Lerp(m.from, m.to, e);
                if (m.rock != null) m.rock.Rotate(m.spin * dt, Space.Self);
                if (m.fireball != null)
                {
                    m.fireball.position = m.go.transform.position + (m.from - m.to).normalized * 0.5f;
                    if (cam != null) m.fireball.rotation = cam.transform.rotation;
                    float s = (3.4f + 1.2f * f) * flick;
                    m.fireball.localScale = new Vector3(s, s, 1f);
                    m.mpb.SetColor("_TintColor", new Color(1f, 0.7f, 0.35f, 0.9f));
                    m.fireballMr.SetPropertyBlock(m.mpb);
                }
                SetMeteorLight(m, (3f + 4f * f) * flick, ref lit);
                // 꼬리에서 불티가 흩날린다
                if (hazardEmbers != null && Random.value < 0.8f)
                    EmitBurst(hazardEmbers, m.go.transform.position, 2, 0.4f, new Vector2(-1f, 2f), new Vector2(0.5f, 2.5f));
                if (f >= 1f) MeteorLand(m);
                continue;
            }

            if (m.phase == 1)
            {
                // 박힌 채 달아올랐다가 식는다
                float k = Mathf.Clamp01(m.age / MeteorRestTime);
                float heat = 1f - k;
                if (m.fireball != null)
                {
                    m.fireball.position = m.to + Vector3.up * 0.6f;
                    if (cam != null) m.fireball.rotation = cam.transform.rotation;
                    float s = Mathf.Lerp(2.4f, 0.6f, Mathf.Sqrt(k)) * flick;
                    m.fireball.localScale = new Vector3(s, s, 1f);
                    m.mpb.SetColor("_TintColor", new Color(1f, 0.45f, 0.15f, 0.8f * heat));
                    m.fireballMr.SetPropertyBlock(m.mpb);
                }
                if (m.scorchMr != null)
                {
                    m.mpb.SetColor("_TintColor", new Color(1f, 0.5f, 0.2f, 0.9f * (0.35f + 0.65f * heat)));
                    m.scorchMr.SetPropertyBlock(m.mpb);
                }
                SetMeteorLight(m, 3.5f * heat * flick, ref lit);   // 식으면(0.4 아래) 끈다
                if (hazardEmbers != null && Random.value < 0.35f * heat)
                    EmitBurst(hazardEmbers, m.to + Vector3.up * 0.3f, 1, 0.6f, new Vector2(1f, 3f), new Vector2(0f, 0.5f));
                if (k >= 1f) { m.phase = 2; m.age = 0f; }
                continue;
            }

            // 증기를 뿜으며 땅속으로 가라앉아 사라진다
            float u = Mathf.Clamp01(m.age / MeteorSinkTime);
            if (!m.steamed)
            {
                m.steamed = true;
                VfxPop(VfxSteamTex, m.to + Vector3.up * 0.4f, new Vector2(3.5f, 3.5f), 1.4f, new Color(1f, 1f, 1f, 0.55f), false, 2.2f);
                if (m.fireball != null) m.fireball.gameObject.SetActive(false);
            }
            if (m.rock != null)
            {
                m.rock.localPosition = Vector3.down * (0.35f + 1.3f * u * u);
                m.rock.localScale = Vector3.one * m.rockScale * Mathf.Lerp(1f, 0.25f, u);
            }
            if (m.scorchMr != null)
            {
                m.mpb.SetColor("_TintColor", new Color(1f, 0.5f, 0.2f, 0.32f * (1f - u)));
                m.scorchMr.SetPropertyBlock(m.mpb);
            }
            SetMeteorLight(m, 0f, ref lit);
            if (u >= 1f) RetireMeteor(i);
        }
    }

    // 운석 점광원 상한: 동시에 MeteorLightMax개까지 (새 운석 우선). 식은 운석과 상한을 넘은 운석은 빛을 끈다
    const int MeteorLightMax = 3;
    static void SetMeteorLight(Meteor m, float intensity, ref int lit)
    {
        if (m.light == null) return;
        bool on = intensity > 0.4f && lit < MeteorLightMax;
        if (on) lit++;
        if (m.light.enabled != on) m.light.enabled = on;
        if (on) m.light.intensity = intensity;
    }

    void MeteorLand(Meteor m)
    {
        m.phase = 1;
        m.age = 0f;
        m.go.transform.position = m.to;
        if (m.trail != null) m.trail.emitting = false;
        if (m.rock != null) m.rock.localPosition = Vector3.down * 0.35f;   // 반쯤 박힌다
        if (m.scorch != null)
        {
            m.scorch.gameObject.SetActive(true);
            m.scorch.parent.rotation = Quaternion.identity;
            m.scorch.position = m.to + Vector3.up * 0.06f;
            m.scorch.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
            m.scorch.localScale = new Vector3(5f, 5f, 1f);
        }
        // 충돌 폭발: 섬광 판 + 튀는 파편 + 불티
        // (제미나이 검수: 가산 혼합이 겹쳐 가운데가 하얗게 날아가고 0.3초 만에 뚝 끊겼다 → 밝기를 낮추고 붉게 식으며 0.9초 남긴다)
        string blast = VfxAdditiveMat(FxImpactBlastTex, null) != null ? FxImpactBlastTex : VfxShatterTex;
        Vector3 bp = m.to + Vector3.up * 1.4f;
        VfxPopEx(blast, bp, new Vector2(4.5f, 4.5f), new Vector2(12f, 12f), 0.9f,
                 new Color(1f, 0.95f, 0.77f, 0.62f), new Color(0.54f, 0.11f, 0f, 0.5f), 0.15f, 2.5f, 0.6f);
        VfxPopEx(blast, bp, new Vector2(2.5f, 2.5f), new Vector2(5.5f, 5.5f), 0.35f,
                 new Color(1f, 0.85f, 0.55f, 0.55f), new Color(1f, 0.42f, 0.1f, 0.4f), 0f, 1.5f);   // 짧은 섬광 심
        EmitBurst(hazardDebris, m.to + Vector3.up * 0.3f, 45, 0.8f, new Vector2(4f, 11f), new Vector2(3f, 9f));
        EmitBurst(hazardEmbers, m.to + Vector3.up * 0.3f, 30, 1.2f, new Vector2(1f, 5f), new Vector2(1f, 4f));
    }

    // 하늘을 긋고 지나가는 먼 유성 (피해 없음, 분위기)
    void UpdateSkyMeteors(float dt)
    {
        skyMeteorT -= dt;
        if (skyMeteorT > 0f || probe == null) return;
        skyMeteorT = Random.Range(0.25f, 0.6f);
        float ang = Random.value * Mathf.PI * 2f;
        float dist = Random.Range(45f, 90f);
        Vector3 to = probe.position + new Vector3(Mathf.Cos(ang) * dist, Random.Range(-6f, 4f), Mathf.Sin(ang) * dist);
        to.y = Mathf.Max(to.y, SurfaceY(to.x, to.z));
        StartCoroutine(SkyMeteorRun(to + new Vector3(18f, 55f, 11f), to, Random.Range(0.7f, 1.1f)));
    }

    IEnumerator SkyMeteorRun(Vector3 from, Vector3 to, float life)
    {
        if (hazardRoot == null) yield break;
        var go = new GameObject("SkyMeteor");
        go.transform.SetParent(hazardRoot, false);
        go.transform.position = from;
        var tr = go.AddComponent<TrailRenderer>();
        tr.sharedMaterial = FxMat(FxMeteorTrailTex, "Art/VFX/fx_star_streak.png") ?? LineMat;
        tr.time = 0.35f;
        tr.widthCurve = new AnimationCurve(new Keyframe(0f, 1.6f), new Keyframe(1f, 0.05f));
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.9f, 0.7f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.15f), 1f) },
                  new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
        tr.colorGradient = g;
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tr.receiveShadows = false;
        for (float t = 0f; t < life; t += Time.deltaTime)
        {
            if (go == null) yield break;
            go.transform.position = Vector3.Lerp(from, to, t / life);
            yield return null;
        }
        if (go == null) yield break;
        tr.emitting = false;
        yield return new WaitForSeconds(tr.time);
        if (go != null) Destroy(go);
    }

    // ---------- 번개 (방전 폭풍) ----------
    const int BoltLightMax = 2;
    readonly List<Light> boltLights = new List<Light>();   // 지금 켜져 있는 번개 점광원 (지워진 것은 셀 때 뺀다)
    static readonly System.Predicate<Light> LightGone = x => x == null;

    void SpawnLightning(Vector3 ground)
    {
        var m = FxMat(FxLightningTex, VfxBeamTex);
        if (m == null) return;
        if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
        StartCoroutine(LightningRun(ground, m));
    }

    IEnumerator LightningRun(Vector3 ground, Material m)
    {
        var t = FxQuad(hazardRoot, m, out var mr);
        float h = Random.Range(22f, 34f), w = h * Random.Range(0.8f, 1f);   // 그림이 정사각형이고 번개는 가운데 가는 줄이라 판도 거의 정사각형으로
        t.position = ground + Vector3.up * (h * 0.5f);
        t.localScale = new Vector3(Random.value < 0.5f ? w : -w, h, 1f);   // 좌우를 뒤집어 같은 모양이 반복돼 보이지 않게
        // 번개 점광원은 동시에 BoltLightMax개까지만 (피해 번개와 먼 번개가 겹쳐도 넘지 않는다). 넘으면 빛 없이 그림만
        GameObject lgo = null;
        Light l = null;
        boltLights.RemoveAll(LightGone);
        if (boltLights.Count < BoltLightMax)
        {
            lgo = new GameObject("BoltLight");
            lgo.transform.SetParent(hazardRoot, false);
            lgo.transform.position = ground + Vector3.up * 4f;
            l = lgo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.6f, 0.75f, 1f);
            l.range = 26f;
            l.shadows = LightShadows.None;
            boltLights.Add(l);
        }
        var mpb = new MaterialPropertyBlock();
        EnsureHazardParticles();
        EmitBurst(hazardEmbers, ground + Vector3.up * 0.2f, 14, 0.5f, new Vector2(2f, 6f), new Vector2(2f, 5f));
        const float life = 0.32f;
        for (float a = 0f; a < life; a += Time.deltaTime)
        {
            if (t == null) { if (lgo != null) Destroy(lgo); yield break; }
            FaceCamUpright(t);
            // 두세 번 깜빡이며 사그라든다. 흔들림·번쩍임을 끈 설정(HbShakeMul 0)이면 깜빡이지 않고 한 번 서서히 사라진다
            float k = a / life;
            bool noFlicker = HbShakeOff || HbShakeMul <= 0.001f;
            float on = noFlicker ? 1f : (k < 0.18f || (k > 0.3f && k < 0.45f) || (k > 0.6f && k < 0.7f)) ? 1f : 0.55f;
            float fade = 1f - k;
            mpb.SetColor("_TintColor", new Color(0.75f, 0.85f, 1f, on * fade));
            mr.SetPropertyBlock(mpb);
            if (l != null) l.intensity = 5f * on * fade;
            yield return null;
        }
        if (t != null) Destroy(t.gameObject);
        if (lgo != null) Destroy(lgo);
    }

    // ---------- 용암 분출 (분출) ----------

    // 분출 순간 (Hazard.cs). 3D 용암 기둥 + 튀는 덩어리 + 방울 + 연기 + 식는 균열 (LavaFx3D.cs).
    // 3D 재질을 만들 수 없을 때만 예전 판 그림(용암 분수)으로 대신한다
    void SpawnLavaFountain(Vector3 at, float radius)
    {
        EnsureHazardParticles();
        if (LavaBurstErupt(at, radius))
        {
            // 빛나는 방울·연기·불티는 LavaFx3D가 낸다 (예전 fx_spark 불티는 둥근 고리 무늬가 보여 빼었다)
            if (lavaSpray == null) EmitBurst(hazardEmbers, at + Vector3.up * 0.4f, 30, radius * 0.35f, new Vector2(5f, 12f), new Vector2(1f, 4f));
            return;
        }
        EmitBurst(hazardDebris, at + Vector3.up * 0.3f, 55, radius * 0.4f, new Vector2(8f, 16f), new Vector2(1f, 5f));
        var m = FxMat(FxLavaFountainTex, null);
        if (m == null) return;
        StartCoroutine(LavaFountainRun(at, radius, m));
    }

    IEnumerator LavaFountainRun(Vector3 at, float radius, Material m)
    {
        var t = FxQuad(hazardRoot, m, out var mr);
        var mpb = new MaterialPropertyBlock();
        const float life = 1.1f;
        float h = radius * 3.6f, w = h;   // 정사각형 그림 (분수는 가운데에 아래부터 솟아 있다)
        for (float a = 0f; a < life; a += Time.deltaTime)
        {
            if (t == null) yield break;
            float k = a / life;
            float rise = Mathf.Sin(Mathf.Min(1f, k * 2.2f) * Mathf.PI * 0.5f);   // 빠르게 솟고
            float fade = k < 0.55f ? 1f : 1f - (k - 0.55f) / 0.45f;             // 천천히 꺼진다
            t.position = at + Vector3.up * (h * rise * 0.5f);
            t.localScale = new Vector3(w * (0.8f + 0.2f * rise), h * rise, 1f);
            FaceCamUpright(t);
            mpb.SetColor("_TintColor", new Color(1f, 0.75f, 0.5f, fade));
            mr.SetPropertyBlock(mpb);
            yield return null;
        }
        if (t != null) Destroy(t.gameObject);
    }

    // 분출 직전: 땅 균열이 달아오르고 (LavaFx3D.cs) 열기 불티가 올라온다
    void EruptWarnEmbers(Vector3 at, float k, float radius)
    {
        EnsureHazardParticles();
        LavaBurstWarn(at, k, radius);   // 균열이 달아오르고 불티가 오른다 (LavaFx3D)
        if (lavaSparks == null && Random.value < 0.3f + 0.6f * k) EmitBurst(hazardEmbers, at + Vector3.up * 0.15f, 1, 1.4f, new Vector2(1.5f, 4f), new Vector2(0f, 0.6f));
    }

    // ---------- 눈보라 ----------
    // 규칙(속도 배율·안개 기준값·시간)은 Hazard.cs와 Balance가 정한다. 여기서는 보이는 것만:
    //  가는 눈 + 굵은 눈 두 겹(바람 방향으로 비스듬히), 화면 가장자리 서리, 바람에 밀리는 지면 눈안개 띠,
    //  안개 농도·색의 오르내림, 아주 약한 카메라 흔들림(화면 흔들림 설정을 따른다). k가 2.5초에 걸쳐 오르내리므로 끝날 때 서서히 걷힌다
    public static float BlizzardFineRate = 900f;     // 가는 눈 (초당, 최대 세기에서)
    public static float BlizzardCoarseRate = 150f;   // 굵은 눈 (초당)
    public static float BlizzardWindSpeed = 15f;     // 바람 세기 (m/s)
    public static float BlizzardFrostAlpha = 0.8f;   // 화면 가장자리 서리 최대 진하기
    public static float BlizzardMistAlpha = 0.38f;   // 지면 눈안개 띠 진하기
    public static float BlizzardFogPulse = 0.22f;    // 안개 농도가 오르내리는 폭 (기준값의 비율)
    public static float BlizzardSway = 0.35f;        // 카메라 흔들림 (도)
    const int BlizzardMistBands = 9;

    ParticleSystem blizzardSnowBig;
    readonly List<Transform> blizzardMist = new List<Transform>();
    readonly List<MeshRenderer> blizzardMistMr = new List<MeshRenderer>();
    float[] blizzardMistAge, blizzardMistH;
    Material blizzardMistMat;
    GameObject blizzardFrostGo;
    FadeOverlayIfStale blizzardFrostFade;
    float blizzardSwayK, blizzardGust = 1f;
    int blizzardSwayFrame = -10;
    static Texture2D frostTex, mistTex;

    // 바람: 천천히 방향을 틀고, 몇 초마다 세게 몰아친다. gust = 세기 배율(약 0.7~1.4)
    Vector3 BlizzardWind(float t, out float gust)
    {
        gust = 0.7f + 0.45f * Mathf.PerlinNoise(t * 0.35f, 3.1f) + 0.25f * Mathf.Max(0f, Mathf.Sin(t * 0.9f));
        float yaw = -110f + 25f * (Mathf.PerlinNoise(t * 0.05f, 9.7f) - 0.5f);
        var dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        return dir * (BlizzardWindSpeed * gust) + Vector3.down * 0.9f;   // 거의 옆으로 날린다 (땅에 닿기 전에 사라지게)
    }

    static int StochasticRound(float x) => Mathf.FloorToInt(x + Random.value);

    void EnsureBlizzardParticles()
    {
        if (blizzardSnow == null)
        {
            // 가는 눈: 빠르고 많고, 바람 방향으로 길게 늘어난다
            blizzardSnow = MakeHazardParticles("BlizzardSnow", 0f, new Vector2(1.2f, 2f), new Vector2(0.04f, 0.1f),
                                               new Color(1f, 1f, 1f, 0.85f), new Color(0.85f, 0.92f, 1f, 0.65f), true);
            var main = blizzardSnow.main;
            main.maxParticles = 3200;
            var pr = blizzardSnow.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = VfxAdditiveMat("Art/VFX/fx_amb_snow.png", pr.sharedMaterial);
            pr.velocityScale = 0.045f;
        }
        if (blizzardSnowBig == null)
        {
            // 굵은 눈: 느리고 크며, 펄럭이며 날린다 (알파 섞기라 흰 땅 위에서도 송이가 보인다)
            blizzardSnowBig = MakeHazardParticles("BlizzardSnowBig", 0f, new Vector2(1.8f, 2.8f), new Vector2(0.12f, 0.26f),
                                                  new Color(1f, 1f, 1f, 0.95f), new Color(0.88f, 0.93f, 1f, 0.8f), true);
            var main = blizzardSnowBig.main;
            main.maxParticles = 900;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var nz = blizzardSnowBig.noise;
            nz.enabled = true; nz.strength = 1.2f; nz.frequency = 0.5f; nz.scrollSpeed = 0.4f; nz.quality = ParticleSystemNoiseQuality.Low;
            var pr = blizzardSnowBig.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = AmbientMat(false, AmbSnowTex);
            pr.velocityScale = 0.015f;
            pr.lengthScale = 1.2f;
        }
    }

    void UpdateBlizzardFx(float k)
    {
        if (cam == null) return;
        float kv = k * k * (3f - 2f * k);   // 부드럽게 짙어지고 걷힌다
        float t = Time.time, dt = Time.deltaTime;
        Vector3 wind = BlizzardWind(t, out blizzardGust);
        EnsureBlizzardParticles();

        // 카메라 주변 공중 상자 (바람이 불어오는 쪽으로 밀어 둔다) 안에 눈발을 뿌린다.
        // 시선이 아래를 봐도 상자가 땅속으로 들어가지 않게 수평 앞쪽으로 두고, 송이는 땅 위 2.5m 아래에서 생기지 않는다
        // (바람이 거의 옆으로 불고 수명 끝에 투명해지므로 땅에 닿기 전에 사라진다: 땅에 박힌 눈송이·눈 판이 보이지 않게)
        Vector3 cf = cam.transform.forward; cf.y = 0f;
        cf = cf.sqrMagnitude > 1e-4f ? cf.normalized : Vector3.forward;
        Vector3 c = cam.transform.position + cf * 7f;
        Vector3 flat = new Vector3(wind.x, 0f, wind.z);
        Vector3 upwind = flat.sqrMagnitude > 1e-4f ? -flat.normalized : Vector3.zero;
        var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        int n = StochasticRound(BlizzardFineRate * kv * blizzardGust * dt);
        for (int i = 0; i < n; i++)
        {
            ep.position = SnowInAir(c + new Vector3(Random.Range(-16f, 16f), Random.Range(-1f, 8f), Random.Range(-16f, 16f)) + upwind * 6f);
            ep.velocity = wind * Random.Range(0.85f, 1.2f) + Random.insideUnitSphere * 1.5f;
            blizzardSnow.Emit(ep, 1);
        }
        n = StochasticRound(BlizzardCoarseRate * kv * Mathf.Lerp(1f, blizzardGust, 0.5f) * dt);
        for (int i = 0; i < n; i++)
        {
            ep.position = SnowInAir(c + new Vector3(Random.Range(-12f, 12f), Random.Range(-0.5f, 6f), Random.Range(-12f, 12f)) + upwind * 5f);
            ep.velocity = wind * Random.Range(0.5f, 0.75f) + Random.insideUnitSphere * 2.5f;
            blizzardSnowBig.Emit(ep, 1);
        }

        // 안개가 바람결에 짙어졌다 옅어진다. Hazard.cs가 매 프레임 기준값을 다시 넣은 뒤라 쌓이지 않는다
        float fp = (Mathf.PerlinNoise(t * 0.45f, 1.7f) - 0.5f) * 2f;
        float mul = 1f + BlizzardFogPulse * kv * (fp + 0.6f * (blizzardGust - 1f));
        RenderSettings.fogDensity *= Mathf.Max(0.5f, mul);
        RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, new Color(0.76f, 0.83f, 0.92f), 0.25f * kv * Mathf.Clamp01(fp * 0.5f + 0.5f));

        // 소용돌이 바람 판(UpdateBlizzardGusts, fx_blizzard_gust.png)은 끈다: 말린 물결 그림이 카메라 앞을 가로지르며 '빙글빙글 도는' 것처럼 보였다.
        // 대신 바람 방향으로 옆으로 흘러가는 눈 돌풍 안개 덩어리(회전 없음)와 천천히 짙어지는 서리 비네트
        if (BlizzardSwirlGusts) UpdateBlizzardGusts(kv);
        UpdateBlizzardDrifts(kv, flat, dt);
        // 지면 눈안개 띠(UpdateBlizzardMist)는 쓰지 않는다: 땅에 붙은 판이 비탈에 박혀 보였다. 맵 전체 안개(Hazard.UpdateBlizzard)가 대신한다
        UpdateBlizzardSkyVeil(kv);
        UpdateBlizzardFogShells(kv);
        UpdateBlizzardFrost(kv);

        // 카메라 흔들림은 UpdateCamera 뒤에 얹는다 (ApplyBlizzardCamSway, PlanetFx.UpdatePlanetFx에서 부른다)
        blizzardSwayK = kv * blizzardGust;
        blizzardSwayFrame = Time.frameCount;
    }

    // 카메라 앞을 스치는 큰 눈바람 판 (그림 파일이 있을 때)
    void UpdateBlizzardGusts(float k)
    {
        var gm = FxMat(FxBlizzardGustTex, null);
        if (gm == null) return;
        if (gustQuads.Count == 0)
        {
            if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
            gustMpb = new MaterialPropertyBlock();
            for (int i = 0; i < 5; i++) gustQuads.Add(FxQuad(hazardRoot, gm, out _));
        }
        for (int i = 0; i < gustQuads.Count; i++)
        {
            var q = gustQuads[i];
            if (q == null) continue;
            q.gameObject.SetActive(k > 0.01f);
            if (k <= 0.01f) continue;
            float ph = Mathf.Repeat(Time.time * (0.22f + 0.05f * i) * Mathf.Lerp(1f, blizzardGust, 0.6f) + i * 0.37f, 1f);
            // 수평 앞쪽 공중에 둔다 (아래를 봐도 판이 땅을 뚫지 않게, 판 아래 끝이 땅 위 0.3m보다 내려가지 않게)
            Vector3 fwd = cam.transform.forward; fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            float s = 6f + i * 1.5f;
            Vector3 gp = cam.transform.position + fwd * (4f + i * 1.6f) + right * Mathf.Lerp(9f, -9f, ph) + Vector3.up * ((i % 3) - 1) * 1.6f;
            gp.y = Mathf.Max(gp.y, SurfaceY(gp.x, gp.z) + 0.3f + s * 0.5f);
            q.position = gp;
            q.rotation = Quaternion.LookRotation(gp - cam.transform.position, Vector3.up) * Quaternion.Euler(0f, 0f, -12f + i * 5f);
            q.localScale = new Vector3(s * 1.8f, s, 1f);
            var mr = q.GetComponent<MeshRenderer>();
            gustMpb.SetColor("_TintColor", new Color(0.9f, 0.95f, 1f, 0.22f * k * blizzardGust * Mathf.Sin(ph * Mathf.PI)));
            mr.SetPropertyBlock(gustMpb);
        }
    }

    // 지면 눈안개 띠: 땅에 붙은 긴 흰 띠들이 바람에 밀려 흘러간다. 멀어지면 바람이 불어오는 쪽에서 다시 생긴다
    void UpdateBlizzardMist(float kv, Vector3 flatWind, float dt)
    {
        if (probe == null) return;
        if (blizzardMistMat == null)
        {
            var tex = MistBandTex();
            if (EnsureSkyFxShaders())
            {
                blizzardMistMat = new Material(skyFxShader) { name = "BlizzardMist", mainTexture = tex };
                blizzardMistMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                blizzardMistMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }
            else
            {
                var sh = Shader.Find("Sprites/Default");
                if (sh != null) blizzardMistMat = new Material(sh) { name = "BlizzardMist", mainTexture = tex };
            }
            if (blizzardMistMat == null) return;
        }
        if (blizzardMist.Count == 0)
        {
            if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
            blizzardMistAge = new float[BlizzardMistBands];
            blizzardMistH = new float[BlizzardMistBands];
            for (int i = 0; i < BlizzardMistBands; i++)
            {
                var q = FxQuad(hazardRoot, blizzardMistMat, out var mr);
                q.name = "BlizzardMist";
                blizzardMist.Add(q);
                blizzardMistMr.Add(mr);
                PlaceMistBand(i, flatWind, true);
            }
        }
        if (gustMpb == null) gustMpb = new MaterialPropertyBlock();
        Vector3 pp = probe.position;
        Vector3 cp = cam.transform.position;
        float dens = RenderSettings.fogDensity * 0.7f;
        bool on = kv > 0.01f;
        for (int i = 0; i < blizzardMist.Count; i++)
        {
            var q = blizzardMist[i];
            if (q == null) continue;
            if (q.gameObject.activeSelf != on) q.gameObject.SetActive(on);
            if (!on) continue;
            blizzardMistAge[i] += dt;
            Vector3 p = q.position + flatWind * ((0.45f + 0.08f * (i % 3)) * dt);
            Vector3 d = p - pp; d.y = 0f;
            if (d.sqrMagnitude > 30f * 30f) { PlaceMistBand(i, flatWind, false); p = q.position; }
            p.y = SurfaceY(p.x, p.z) + blizzardMistH[i];
            q.position = p;
            FaceCamUpright(q);
            float dist = Vector3.Distance(p, cp);
            float fog = Mathf.Exp(-(dens * dist) * (dens * dist));
            float near = Mathf.Clamp01((dist - 2f) / 5f);   // 바로 앞에서는 흐리게 (화면을 가리지 않게)
            float born = Mathf.Clamp01(blizzardMistAge[i] / 1.5f);
            float a = BlizzardMistAlpha * kv * fog * near * born * (0.75f + 0.25f * Mathf.Sin(Time.time * 0.6f + i * 1.7f));
            gustMpb.Clear();
            gustMpb.SetColor("_TintColor", new Color(0.93f, 0.96f, 1f, a));
            gustMpb.SetColor("_Color", new Color(0.93f, 0.96f, 1f, a));
            blizzardMistMr[i].SetPropertyBlock(gustMpb);
        }
        gustMpb.Clear();
    }

    // first: 처음에는 플레이어 둘레에 고루, 이후에는 바람이 불어오는 쪽 가장자리에 놓는다
    void PlaceMistBand(int i, Vector3 flatWind, bool first)
    {
        var q = blizzardMist[i];
        if (q == null || probe == null) return;
        Vector3 up = flatWind.sqrMagnitude > 1e-4f ? -flatWind.normalized : Vector3.forward;
        Vector3 side = new Vector3(up.z, 0f, -up.x);
        Vector3 p = first
            ? probe.position + new Vector3(Random.Range(-24f, 24f), 0f, Random.Range(-24f, 24f))
            : probe.position + up * Random.Range(20f, 27f) + side * Random.Range(-22f, 22f);
        blizzardMistH[i] = Random.Range(0.5f, 1.1f);
        p.y = SurfaceY(p.x, p.z) + blizzardMistH[i];
        q.position = p;
        q.localScale = new Vector3(Random.Range(12f, 20f), Random.Range(1.8f, 2.8f), 1f);
        blizzardMistAge[i] = 0f;
    }

    // 화면 가장자리 서리: 화면 전체를 덮는 캔버스 (HUD 아래). 세질수록 가장자리에서 안쪽으로 번진다
    void UpdateBlizzardFrost(float kv)
    {
        if (blizzardFrostGo == null)
        {
            blizzardFrostGo = new GameObject("BlizzardFrost");
            var canvas = blizzardFrostGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // 게임 HUD보다 먼저(아래에) 그린다. 새 UI의 HUD 캔버스는 -10(HbTheme.HudSortingOrder)이라,
            // -5에 두면 서리가 HUD 위에 덮여 목표·숫자가 흐려진다
            canvas.sortingOrder = HbUiKit.HbTheme.HudSortingOrder - 5;
            var imgGo = new GameObject("Frost", typeof(RectTransform), typeof(RawImage));
            imgGo.transform.SetParent(blizzardFrostGo.transform, false);
            var rt = (RectTransform)imgGo.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var img = imgGo.GetComponent<RawImage>();
            img.texture = FrostVignetteTex();
            img.raycastTarget = false;
            img.color = new Color(1f, 1f, 1f, 0f);
            img.enabled = false;
            blizzardFrostFade = blizzardFrostGo.AddComponent<FadeOverlayIfStale>();
            blizzardFrostFade.img = img;
        }
        // 서리는 안개보다 천천히 (약 8초에 걸쳐) 가장자리에서 짙어진다. 걷힐 때는 안개를 따라 빨리
        blizzardFrostSlow = kv < blizzardFrostSlow ? kv : Mathf.MoveTowards(blizzardFrostSlow, kv, Time.deltaTime / 8f);
        if (blizzardFrostFade != null)
            blizzardFrostFade.Feed(BlizzardFrostAlpha * blizzardFrostSlow * (0.92f + 0.08f * Mathf.Clamp01(blizzardGust - 0.6f)), blizzardFrostSlow);
    }

    // PlanetFx.UpdatePlanetFx에서 부른다 (UpdateCamera가 시선을 정한 뒤). 이번 프레임에 눈보라가 돌았을 때만
    void ApplyBlizzardCamSway()
    {
        if (cam == null || blizzardSwayFrame != Time.frameCount || blizzardSwayK <= 0.001f) return;
        if (HbShakeOff) return;
        float amp = BlizzardSway * blizzardSwayK * HbShakeMul;
        if (amp <= 0.0001f) return;
        float t = Time.time;
        float px = (Mathf.PerlinNoise(t * 1.7f, 0.3f) - 0.5f) * 2f;
        float py = (Mathf.PerlinNoise(0.8f, t * 1.3f) - 0.5f) * 2f;
        float pr = (Mathf.PerlinNoise(t * 1.1f, 5.5f) - 0.5f) * 2f;
        cam.transform.rotation = cam.transform.rotation * Quaternion.Euler(px * amp * 0.6f, py * amp, pr * amp * 1.2f);
    }

    // 눈 송이 자리: 땅 위 2.5m 아래로 내려가지 않게 (땅에 박힌 눈송이가 보이지 않게)
    Vector3 SnowInAir(Vector3 p)
    {
        float floor = SurfaceY(p.x, p.z) + 2.5f;
        if (p.y < floor) p.y = floor + Random.value * 1.5f;
        return p;
    }

    // ---------- 눈 돌풍 안개 덩어리 ----------
    // 바람이 불어오는 쪽 6~13m에서 부드러운 흰 덩어리가 생겨 바람 방향으로 옆으로 흘러 지나간다 (2~4초마다, 회전 없음, 세운 판을 카메라 쪽으로만 돌림).
    // 땅에 박혀 보이지 않게 판 아래 끝을 땅 위 0.4m에 둔다. 안개 껍질(2990) 뒤(SkyFx 3020)에 그려 짙은 안개 속에서도 흐름이 보인다
    public static bool BlizzardSwirlGusts = false;   // 예전 소용돌이 바람 판 (켜면 되돌아온다)
    public static float BlizzardDriftAlpha = 0.32f;
    const int BlizzardDriftMax = 4;
    sealed class Drift { public Transform t; public MeshRenderer mr; public float age, life, w, h; public Vector3 vel; }
    readonly List<Drift> blizzardDrifts = new List<Drift>();
    float blizzardDriftT, blizzardFrostSlow;
    MaterialPropertyBlock driftMpb;

    void UpdateBlizzardDrifts(float kv, Vector3 flatWind, float dt)
    {
        if (probe == null) return;
        var mat = SkyFxMat(false);
        if (mat == null) return;
        if (driftMpb == null) driftMpb = new MaterialPropertyBlock();
        Vector3 wdir = flatWind.sqrMagnitude > 1e-4f ? flatWind.normalized : Vector3.right;
        blizzardDriftT -= dt;
        if (kv > 0.3f && blizzardDriftT <= 0f)
        {
            blizzardDriftT = Random.Range(2f, 4f) / Mathf.Max(0.6f, blizzardGust);
            Drift d = null;
            foreach (var x in blizzardDrifts) if (x.t != null && !x.t.gameObject.activeSelf) { d = x; break; }
            if (d == null && blizzardDrifts.Count < BlizzardDriftMax)
            {
                if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
                d = new Drift();
                d.t = FxQuad(hazardRoot, mat, out d.mr);
                d.t.name = "BlizzardDrift";
                blizzardDrifts.Add(d);
            }
            if (d != null)
            {
                Vector3 side = new Vector3(-wdir.z, 0f, wdir.x);
                Vector3 p = probe.position - wdir * Random.Range(6f, 13f) + side * Random.Range(-7f, 7f);
                d.w = Random.Range(7f, 12f); d.h = d.w * Random.Range(0.4f, 0.55f);
                p.y = SurfaceY(p.x, p.z) + 0.4f + d.h * 0.5f;
                d.t.position = p;
                d.t.localScale = new Vector3(d.w, d.h, 1f);
                d.vel = wdir * (BlizzardWindSpeed * Random.Range(0.45f, 0.7f));
                d.age = 0f; d.life = Random.Range(2.2f, 3.4f);
                d.t.gameObject.SetActive(true);
            }
        }
        foreach (var d in blizzardDrifts)
        {
            if (d.t == null || !d.t.gameObject.activeSelf) continue;
            d.age += dt;
            if (d.age >= d.life || kv <= 0.01f) { d.t.gameObject.SetActive(false); continue; }
            Vector3 p = d.t.position + d.vel * dt;
            p.y = Mathf.Max(p.y, SurfaceY(p.x, p.z) + 0.4f + d.h * 0.5f);
            d.t.position = p;
            FaceCamUpright(d.t);
            float u = d.age / d.life;
            float a = BlizzardDriftAlpha * kv * Mathf.Sin(u * Mathf.PI);   // 서서히 나타났다 사라진다
            if (cam != null) a *= Mathf.Clamp01((Vector3.Distance(cam.transform.position, p) - 1.5f) / 3f);   // 코앞에서는 화면을 덮지 않게
            Color c = RenderSettings.fogColor;
            driftMpb.SetColor("_TintColor", new Color(Mathf.Min(1f, c.r * 1.08f), Mathf.Min(1f, c.g * 1.06f), Mathf.Min(1f, c.b * 1.04f), a));
            d.mr.SetPropertyBlock(driftMpb);
        }
    }

    void HideBlizzardDrifts()
    {
        foreach (var d in blizzardDrifts) if (d.t != null && d.t.gameObject.activeSelf) d.t.gameObject.SetActive(false);
        blizzardFrostSlow = 0f;
    }

    // ---------- 눈보라 하늘 가림 ----------
    // 내장 파이프라인의 하늘(ProceduralSky)과 오로라(Aurora)는 안개를 받지 않는다. 눈보라 동안 하늘 재질 값을 안개색 쪽으로 옮겨
    // 하늘·별·성운·큰 행성·오로라도 안개에 묻히게 하고, 끝나면 원래 값으로 되돌린다 (SkyProcedural.cs는 건드리지 않는다)
    static readonly string[] VeilColorProps = { "_ZenithColor", "_HorizonColor", "_GroundColor", "_SunColor", "_PlanetColorA", "_PlanetColorB", "_PlanetRim", "_NebulaColorA", "_NebulaColorB" };
    static readonly string[] VeilFadeProps = { "_StarBrightness", "_NebulaStrength", "_BandStrength" };
    Material veilMat;
    Color[] veilColors;
    float[] veilFloats;
    readonly List<Renderer> veilAurora = new List<Renderer>();
    float[] veilAuroraBase;
    Transform veilAuroraRoot;
    MaterialPropertyBlock veilMpb;
    bool veilOn;

    void UpdateBlizzardSkyVeil(float kv)
    {
        if (skyMat != null && !ReferenceEquals(veilMat, skyMat))
        {
            RestoreBlizzardSky();
            veilMat = skyMat;
            veilColors = new Color[VeilColorProps.Length];
            veilFloats = new float[VeilFadeProps.Length];
            for (int i = 0; i < VeilColorProps.Length; i++) veilColors[i] = veilMat.HasProperty(VeilColorProps[i]) ? veilMat.GetColor(VeilColorProps[i]) : Color.clear;
            for (int i = 0; i < VeilFadeProps.Length; i++) veilFloats[i] = veilMat.HasProperty(VeilFadeProps[i]) ? veilMat.GetFloat(VeilFadeProps[i]) : -1f;
        }
        if (planetFxRoot != veilAuroraRoot)
        {
            veilAuroraRoot = planetFxRoot;
            veilAurora.Clear();
            if (planetFxRoot != null)
                foreach (var r in planetFxRoot.GetComponentsInChildren<Renderer>(true))
                    if (r.name == "Aurora" && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Intensity")) veilAurora.Add(r);
            veilAuroraBase = new float[veilAurora.Count];
            for (int i = 0; i < veilAurora.Count; i++) veilAuroraBase[i] = veilAurora[i].sharedMaterial.GetFloat("_Intensity");
        }
        veilOn = true;
        Color fog = RenderSettings.fogColor;
        float k = Mathf.Clamp01(kv);
        if (veilMat != null)
        {
            // 하늘은 안개색으로 거의 다 덮되 위아래 아주 옅은 차이는 남긴다. 해·행성·성운도 같은 색으로 녹는다
            for (int i = 0; i < VeilColorProps.Length; i++)
            {
                if (veilColors[i].a <= 0f && veilColors[i] == Color.clear) continue;
                float w = i == 0 ? 0.9f : i == 3 ? 0.97f : 0.96f;
                veilMat.SetColor(VeilColorProps[i], Color.Lerp(veilColors[i], i == 0 ? fog * 0.93f : fog, k * w));
            }
            for (int i = 0; i < VeilFadeProps.Length; i++)
                if (veilFloats[i] >= 0f) veilMat.SetFloat(VeilFadeProps[i], veilFloats[i] * (1f - k));
        }
        if (veilAurora.Count > 0)
        {
            if (veilMpb == null) veilMpb = new MaterialPropertyBlock();
            for (int i = 0; i < veilAurora.Count; i++)
            {
                var r = veilAurora[i];
                if (r == null) continue;
                veilMpb.Clear();
                veilMpb.SetFloat("_Intensity", veilAuroraBase[i] * (1f - k));
                r.SetPropertyBlock(veilMpb);
            }
        }
    }

    void RestoreBlizzardSky()
    {
        if (!veilOn) return;
        veilOn = false;
        if (veilMat != null && veilColors != null)
        {
            for (int i = 0; i < VeilColorProps.Length; i++)
                if (!(veilColors[i].a <= 0f && veilColors[i] == Color.clear)) veilMat.SetColor(VeilColorProps[i], veilColors[i]);
            for (int i = 0; i < VeilFadeProps.Length; i++)
                if (veilFloats[i] >= 0f) veilMat.SetFloat(VeilFadeProps[i], veilFloats[i]);
        }
        foreach (var r in veilAurora) if (r != null) r.SetPropertyBlock(null);
        veilMat = null;   // 다음 눈보라에서 그때의 하늘 값을 다시 읽는다
    }

    // ---------- 눈보라 안개 껍질 ----------
    // 렌더 안개만으로는 시야가 줄지 않았다 (after5 캡처): 장면 안개가 꺼진 채 빌드되어 안개 변형이 자동으로 빠질 수 있고(GraphicsSettings 자동 제거),
    // Ground 같은 커스텀 셰이더와 하늘·큰 행성은 안개를 받지 않는다. 그래서 카메라를 둘러싼 안개색 구 껍질 여러 겹을 겹쳐
    // 셰이더와 상관없이 거리만큼 덮는다. 껍질은 깊이 검사(ZWrite 끔)라 껍질보다 가까운 것은 그대로 보이고, 먼 땅·기지·하늘·큰 행성은 묻힌다.
    // 겹 투명도는 지수제곱 안개(BlizzardFogDensityFull, 25m에서 약 5%)를 따른다. 같은 색이라 겹치는 순서와 상관없이 결과가 같다.
    // 큐 2990: 불투명·하늘 뒤, 눈발(3000)·서리 빛 기둥(3020)·겹친 원(3100) 앞이라 그것들은 안개 위에 그대로 보인다
    // 껍질 반지름 = 가시거리(Balance.BlizzardVisibility) × 비율. 마지막 60m는 하늘·큰 행성을 덮는다
    static readonly float[] FogShellFrac = { 0.16f, 0.26f, 0.36f, 0.46f, 0.56f, 0.66f, 0.76f, 0.88f, 1f, 1.17f, 1.4f, 1.75f };
    static float[] fogShellRadius;
    static float[] FogShellRadius
    {
        get
        {
            if (fogShellRadius != null) return fogShellRadius;
            fogShellRadius = new float[FogShellFrac.Length + 1];
            for (int i = 0; i < FogShellFrac.Length; i++) fogShellRadius[i] = FogShellFrac[i] * Balance.BlizzardVisibility;
            fogShellRadius[FogShellFrac.Length] = 60f;
            return fogShellRadius;
        }
    }
    public const int FogShellQueue = 2990;
    readonly List<MeshRenderer> fogShells = new List<MeshRenderer>();
    float[] fogShellAlpha;
    Material fogShellMat;
    MaterialPropertyBlock fogShellMpb;
    static Mesh fogShellMesh;

    // 반지름 r까지 남는 빛 (지수제곱 안개)
    public static float FogShellTransmit(float r) => Mathf.Exp(-(r * Balance.BlizzardFogDensityFull) * (r * Balance.BlizzardFogDensityFull));
    // i번째 껍질의 투명도: 앞 껍질까지 남은 빛에서 이 껍질 자리까지 남는 빛의 비율만큼 덮는다. 마지막 껍질은 거의 다 덮는다 (하늘·큰 행성)
    public static float FogShellAlpha(int i)
    {
        if (i >= FogShellRadius.Length - 1) return 0.985f;
        float prev = i == 0 ? 1f : FogShellTransmit(FogShellRadius[i - 1]);
        return Mathf.Clamp01(1f - FogShellTransmit(FogShellRadius[i]) / Mathf.Max(1e-4f, prev));
    }

    void UpdateBlizzardFogShells(float kv)
    {
        if (cam == null) return;
        bool on = kv > 0.005f;
        if (!on) { HideFogShells(); return; }
        if (fogShellMat == null)
        {
            if (!EnsureSkyFxShaders()) return;
            fogShellMat = new Material(skyFxShader) { name = "BlizzardFogShell" };   // 안개를 받지 않는 셰이더 (흰 그림 기본값)
            fogShellMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            fogShellMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            fogShellMat.renderQueue = FogShellQueue;
            fogShellMpb = new MaterialPropertyBlock();
        }
        if (fogShells.Count == 0)
        {
            if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
            if (fogShellMesh == null) fogShellMesh = BuildFogShellMesh();
            fogShellAlpha = new float[FogShellRadius.Length];
            for (int i = 0; i < FogShellRadius.Length; i++)
            {
                var go = new GameObject("BlizzardFogShell");
                go.transform.SetParent(hazardRoot, false);
                go.transform.localScale = Vector3.one * FogShellRadius[i];
                go.AddComponent<MeshFilter>().sharedMesh = fogShellMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = fogShellMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                fogShells.Add(mr);
                fogShellAlpha[i] = FogShellAlpha(i);
            }
        }
        Vector3 cp = cam.transform.position;
        Color fog = RenderSettings.fogColor;
        for (int i = 0; i < fogShells.Count; i++)
        {
            var mr = fogShells[i];
            if (mr == null) continue;
            if (!mr.gameObject.activeSelf) mr.gameObject.SetActive(true);
            mr.transform.position = cp;
            fogShellMpb.SetColor("_TintColor", new Color(fog.r, fog.g, fog.b, fogShellAlpha[i] * kv));
            mr.SetPropertyBlock(fogShellMpb);
        }
    }

    void HideFogShells()
    {
        for (int i = 0; i < fogShells.Count; i++)
            if (fogShells[i] != null && fogShells[i].gameObject.activeSelf) fogShells[i].gameObject.SetActive(false);
    }

    // 반지름 1 구 (경도 32 × 위도 16). 안쪽에서 보므로 법선은 쓰지 않는다 (SkyFx는 Cull Off). UV는 0이라 흰 기본 그림 한 점만 읽는다
    static Mesh BuildFogShellMesh()
    {
        const int lon = 32, lat = 16;
        var v = new Vector3[(lon + 1) * (lat + 1)];
        for (int y = 0; y <= lat; y++)
        {
            float th = Mathf.PI * y / lat;
            for (int x = 0; x <= lon; x++)
            {
                float ph = 2f * Mathf.PI * x / lon;
                v[y * (lon + 1) + x] = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
            }
        }
        var tri = new int[lon * lat * 6];
        int t = 0;
        for (int y = 0; y < lat; y++)
            for (int x = 0; x < lon; x++)
            {
                int a = y * (lon + 1) + x, b = a + lon + 1;
                tri[t++] = a; tri[t++] = b; tri[t++] = a + 1;
                tri[t++] = a + 1; tri[t++] = b; tri[t++] = b + 1;
            }
        var col = new Color32[v.Length];
        for (int i = 0; i < col.Length; i++) col[i] = new Color32(255, 255, 255, 255);   // SkyFx는 꼭짓점 색을 곱한다
        var m = new Mesh { name = "BlizzardFogShell", vertices = v, triangles = tri, colors32 = col };
        m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        return m;
    }

    // 재해가 끝날 때마다 (EndHazardEffects). 이미 k가 0까지 내려온 뒤라 남은 것만 숨긴다
    void HideBlizzardFx()
    {
        RestoreBlizzardSky();
        HideFogShells();
        HideBlizzardDrifts();
        foreach (var q in gustQuads) if (q != null) q.gameObject.SetActive(false);
        foreach (var q in blizzardMist) if (q != null) q.gameObject.SetActive(false);
        blizzardSwayK = 0f;
        // 서리 화면은 신호가 끊기면 스스로 걷힌다 (FadeOverlayIfStale)
    }

    // 행성을 떠날 때 (ClearMeteors): 날리던 눈과 서리를 바로 치운다
    void ClearBlizzardLeftovers()
    {
        HideBlizzardFx();
        if (blizzardSnow != null) blizzardSnow.Clear();
        if (blizzardSnowBig != null) blizzardSnowBig.Clear();
        if (blizzardFrostFade != null) blizzardFrostFade.HideNow();
    }

    // 서리 비네트 그림 (256): 둥근 네모 가장자리에 얼음 결정 무늬. 가운데는 투명
    static Texture2D FrostVignetteTex()
    {
        if (frostTex != null) return frostTex;
        const int n = 256;
        frostTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "FrostVignette", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v) * 0.7071f;
                float sq = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
                float d = Mathf.Lerp(r, sq, 0.55f);                  // 둥근 네모 거리 (가운데 0, 가장자리 1)
                float e = Mathf.Clamp01((d - 0.58f) / 0.42f);
                float baseA = e * e * (3f - 2f * e);
                // 결정 무늬: 굵은 얼룩 + 가는 깃털 무늬
                float n1 = Mathf.PerlinNoise(u * 3.1f + 11f, v * 3.1f + 7f);
                float n2 = Mathf.PerlinNoise(u * 14f + 3f, v * 14f + 5f);
                float feather = Mathf.Abs(n2 - 0.5f) * 2f;
                feather = 1f - Mathf.Clamp01(feather * 2.2f);        // 무늬 경계선이 가는 결정 줄기처럼
                float a = Mathf.Clamp01(baseA * (0.65f + 0.7f * (n1 - 0.5f)) + baseA * 0.45f * feather);
                a = Mathf.Clamp01(a * 1.15f);
                float w = 0.86f + 0.14f * feather;
                px[y * n + x] = new Color32((byte)(255f * w * 0.9f), (byte)(255f * w * 0.95f), 255, (byte)(255f * a));
            }
        frostTex.SetPixels32(px);
        frostTex.Apply(false, true);
        return frostTex;
    }

    // 눈안개 띠 그림 (128x32): 가로로 긴 흐린 띠, 아래가 진하고 위로 갈수록 옅다. 가로 결 무늬
    static Texture2D MistBandTex()
    {
        if (mistTex != null) return mistTex;
        const int w = 128, h = 32;
        mistTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "BlizzardMistBand", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                float ends = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.3f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / 0.3f));
                float vert = Mathf.Exp(-Mathf.Pow((v - 0.35f) / 0.3f, 2f));
                float streak = 0.55f + 0.45f * Mathf.PerlinNoise(u * 6f + 2f, v * 22f + 9f);
                float a = Mathf.Clamp01(ends * vert * streak);
                px[y * w + x] = new Color32(255, 255, 255, (byte)(255f * a));
            }
        mistTex.SetPixels32(px);
        mistTex.Apply(false, true);
        return mistTex;
    }

    // 재해를 처음 만나면 무엇이 일어나고 어떻게 피하는지 크게 한 번 알려 준다 (이번에 게임을 켠 뒤 종류마다 한 번)
    void HazardIntro(int kind)
    {
        if (kind < 0 || kind >= hazardIntroShown.Length || hazardIntroShown[kind]) return;
        hazardIntroShown[kind] = true;
        // 카드가 떠 있는 동안만 위쪽 경고 띠를 숨긴다 (같은 자리에 카드가 뜨고, 접히면 띠가 이어받는다. Hazard.cs ShowHazardBanner)
        if (!BigNoticeBlocked) hazardIntroUntil = Time.time + HazardIntroCardSecs + 0.6f;
        // 카드는 '무슨 일이 일어나는지'만. 어떻게 피하는지는 노바 대사와 뒤이은 경고 띠가 말한다 (같은 말을 두 번 하지 않는다).
        // 급한 카드: 줄 맨 앞에 선다. 경고가 끝나기 전에 못 띄웠으면 버린다 (원이 생긴 뒤에는 뜨지 않는다)
        ShowBigNoticeKit(Balance.HazardNames[kind] + " 접근", Balance.HazardEffectLine(kind, state.ForkIs(Balance.ForkHazard, 1)),
            Balance.HazardBonusIntro(kind), 2, HazardIntroCardSecs,   // 아래 줄: 재해 매장지가 무엇·언제까지·얼마나
            urgent: true, validFor: Mathf.Max(1f, Balance.HazardWarnSeconds - HazardIntroCardSecs));
        hazardIntroCard = bigNotices.Count > 0 ? bigNotices[0] : null;
        hazardIntroCardShownAt = -1f;
    }

    // 첫 재해 카드: 위쪽(경고 띠 자리)에 짧게 띄우고, 키를 누르거나 움직이거나 재해가 시작되면 바로 접는다.
    // 화면 가운데(조준점·경고 원·낙하 지점)를 가리지 않는다. Tutorial.cs의 카드 대기열은 그대로 쓰고 자리·시간만 바꾼다
    void UpdateHazardIntroCard()
    {
        if (hazardIntroCard == null) return;
        if (bigCur != hazardIntroCard)
        {
            // 대기열에서 버려졌거나 이미 내려갔다
            if (hazardIntroCardShownAt >= 0f || !bigNotices.Contains(hazardIntroCard)) hazardIntroCard = null;
            return;
        }
        if (hazardIntroCardShownAt < 0f) { hazardIntroCardShownAt = Time.time; hazardIntroCardFrom = probe != null ? probe.position : Vector3.zero; }
        if (hbNotice != null)
        {
            var p = hbNotice.rt.anchoredPosition;
            if (!Mathf.Approximately(p.y, HazardIntroCardY)) hbNotice.rt.anchoredPosition = new Vector2(p.x, HazardIntroCardY);
        }
        if (hazardPhase != HazardPhase.Warning) { DismissHazardIntroCard(); return; }   // 원이 생기면 바로 접는다
        if (bigHidden) return;
        float shown = Time.time - hazardIntroCardShownAt;
        bool moved = probe != null && (probe.position - hazardIntroCardFrom).sqrMagnitude > HazardIntroDismissMove * HazardIntroDismissMove;
        // 키보드 키만 닫는다: anyKeyDown은 마우스 버튼도 포함하므로 같은 프레임의 클릭은 빼고 본다 (채굴 클릭으로 닫히지 않게)
        bool click = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);
        bool key = shown > HazardIntroDismissDelay && Input.anyKeyDown && !click;
        if (key || (shown > Mathf.Max(HazardIntroMoveDelay, HazardIntroDismissDelay) && moved)) DismissHazardIntroCard();
    }

    void DismissHazardIntroCard()
    {
        if (hazardIntroCard != null && bigCur == hazardIntroCard)
        {
            if (bigHidden) { bigCur = null; bigHidden = false; bigGap = 0.5f; }   // 창 때문에 내려 둔 카드: 다시 띄우지 않고 버린다
            else hopT = 0f;   // 다음 프레임 대기열이 서서히 내린다 (Tutorial.cs UpdateBigNotice)
        }
        else if (hazardIntroCard != null) bigNotices.Remove(hazardIntroCard);
        hazardIntroCard = null;
        hazardIntroUntil = -1f;   // 위쪽 경고 띠가 바로 이어받는다
    }
}

// 화면 덮개(서리 등)를 매 프레임 받은 값으로 보여 주고, 값이 끊기면(재해 끝, 일시정지, 이동, 타이틀) 스스로 걷힌다.
// 덮개가 화면에 남아 버리는 일이 없도록 게임 코드와 따로 돈다
public class FadeOverlayIfStale : MonoBehaviour
{
    public RawImage img;
    public float fadeSpeed = 1.2f;      // 초당 알파 변화
    public float scaleAtZero = 1.15f;   // 약할 때는 덮개를 키워 가장자리 밖으로 밀어낸다 (세질수록 안쪽으로 번진다)
    float target, cur, strength, curStrength;
    int fedFrame = -10;

    public void Feed(float alpha, float k)
    {
        target = Mathf.Clamp01(alpha);
        strength = Mathf.Clamp01(k);
        fedFrame = Time.frameCount;
    }

    public void HideNow()
    {
        target = cur = strength = curStrength = 0f;
        fedFrame = -10;
        if (img != null) { img.color = new Color(1f, 1f, 1f, 0f); img.enabled = false; }
    }

    void Update()
    {
        if (img == null) return;
        if (Time.frameCount - fedFrame > 2) { target = 0f; strength = 0f; }
        float dt = Time.unscaledDeltaTime;
        cur = Mathf.MoveTowards(cur, target, dt * fadeSpeed);
        curStrength = Mathf.MoveTowards(curStrength, strength, dt * fadeSpeed);
        bool on = cur > 0.002f;
        if (img.enabled != on) img.enabled = on;
        if (!on) return;
        img.color = new Color(1f, 1f, 1f, cur);
        img.rectTransform.localScale = Vector3.one * Mathf.Lerp(scaleAtZero, 1f, curStrength);
    }
}
