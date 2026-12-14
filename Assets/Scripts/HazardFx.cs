using System.Collections;
using System.Collections.Generic;
using UnityEngine;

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
            rockGo.GetComponent<MeshRenderer>().material.color = new Color(0.25f, 0.22f, 0.2f);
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

    void ClearMeteors()
    {
        for (int i = meteors.Count - 1; i >= 0; i--) RetireMeteor(i);
    }

    void UpdateMeteors(float dt)
    {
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
                if (m.light != null) m.light.intensity = (3f + 4f * f) * flick;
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
                if (m.light != null) m.light.intensity = 3.5f * heat * flick;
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
            if (m.light != null) m.light.intensity = 0f;
            if (u >= 1f) RetireMeteor(i);
        }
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
        VfxPop(VfxAdditiveMat(FxImpactBlastTex, null) != null ? FxImpactBlastTex : VfxShatterTex,
               m.to + Vector3.up * 1.4f, new Vector2(7.5f, 7.5f), 0.75f, new Color(1f, 0.8f, 0.6f, 1f));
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
        var lgo = new GameObject("BoltLight");
        lgo.transform.SetParent(hazardRoot, false);
        lgo.transform.position = ground + Vector3.up * 4f;
        var l = lgo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(0.6f, 0.75f, 1f);
        l.range = 26f;
        l.shadows = LightShadows.None;
        var mpb = new MaterialPropertyBlock();
        EnsureHazardParticles();
        EmitBurst(hazardEmbers, ground + Vector3.up * 0.2f, 14, 0.5f, new Vector2(2f, 6f), new Vector2(2f, 5f));
        const float life = 0.32f;
        for (float a = 0f; a < life; a += Time.deltaTime)
        {
            if (t == null) yield break;
            FaceCamUpright(t);
            // 두세 번 깜빡이며 사그라든다
            float k = a / life;
            float on = (k < 0.18f || (k > 0.3f && k < 0.45f) || (k > 0.6f && k < 0.7f)) ? 1f : 0.25f;
            float fade = 1f - k;
            mpb.SetColor("_TintColor", new Color(0.75f, 0.85f, 1f, on * fade));
            mr.SetPropertyBlock(mpb);
            l.intensity = 9f * on * fade;
            yield return null;
        }
        if (t != null) Destroy(t.gameObject);
        if (lgo != null) Destroy(lgo);
    }

    // ---------- 용암 분수 (분출) ----------

    void SpawnLavaFountain(Vector3 at, float radius)
    {
        EnsureHazardParticles();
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

    // 분출 직전: 균열에서 열기 불티가 올라온다
    void EruptWarnEmbers(Vector3 at, float k)
    {
        EnsureHazardParticles();
        if (Random.value < 0.3f + 0.6f * k) EmitBurst(hazardEmbers, at + Vector3.up * 0.15f, 1, 1.4f, new Vector2(1.5f, 4f), new Vector2(0f, 0.6f));
    }

    // ---------- 눈보라 ----------

    void UpdateBlizzardFx(float k)
    {
        if (cam == null) return;
        if (blizzardSnow == null)
        {
            blizzardSnow = MakeHazardParticles("BlizzardSnow", 0f, new Vector2(1.2f, 2f), new Vector2(0.05f, 0.14f),
                                               new Color(1f, 1f, 1f, 0.9f), new Color(0.85f, 0.92f, 1f, 0.7f), true);
            var pr = blizzardSnow.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = VfxAdditiveMat("Art/VFX/fx_amb_snow.png", pr.sharedMaterial);
            pr.velocityScale = 0.04f;
        }
        // 카메라 주변 상자 안에 바람 방향으로 날리는 눈발을 뿌린다
        int n = Mathf.RoundToInt(700f * k * Time.deltaTime);
        var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        Vector3 c = cam.transform.position + cam.transform.forward * 8f;
        Vector3 wind = new Vector3(-14f, -3.5f, -5f);
        for (int i = 0; i < n; i++)
        {
            ep.position = c + new Vector3(Random.Range(-16f, 16f), Random.Range(-4f, 9f), Random.Range(-16f, 16f)) - wind * 0.35f;
            ep.velocity = wind * Random.Range(0.75f, 1.25f) + Random.insideUnitSphere * 1.5f;
            blizzardSnow.Emit(ep, 1);
        }

        // 카메라 앞을 스치는 큰 눈바람 판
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
            q.gameObject.SetActive(k > 0.01f);
            if (k <= 0.01f) continue;
            float ph = Mathf.Repeat(Time.time * (0.22f + 0.05f * i) + i * 0.37f, 1f);
            Vector3 right = cam.transform.right, up = cam.transform.up, fwd = cam.transform.forward;
            q.position = cam.transform.position + fwd * (4f + i * 1.6f) + right * Mathf.Lerp(9f, -9f, ph) + up * ((i % 3) - 1) * 1.6f;
            q.rotation = cam.transform.rotation * Quaternion.Euler(0f, 0f, -12f + i * 5f);
            float s = 6f + i * 1.5f;
            q.localScale = new Vector3(s * 1.8f, s, 1f);
            var mr = q.GetComponent<MeshRenderer>();
            gustMpb.SetColor("_TintColor", new Color(0.9f, 0.95f, 1f, 0.22f * k * Mathf.Sin(ph * Mathf.PI)));
            mr.SetPropertyBlock(gustMpb);
        }
    }

    void HideBlizzardFx()
    {
        foreach (var q in gustQuads) if (q != null) q.gameObject.SetActive(false);
    }

    // 재해를 처음 만나면 무엇이 일어나고 어떻게 피하는지 크게 한 번 알려 준다 (이번에 게임을 켠 뒤 종류마다 한 번)
    void HazardIntro(int kind)
    {
        if (kind < 0 || kind >= hazardIntroShown.Length || hazardIntroShown[kind]) return;
        hazardIntroShown[kind] = true;
        hazardIntroUntil = Time.time + 7f;   // 큰 안내가 떠 있는 동안 위쪽 경고 띠는 숨긴다 (Hazard.cs)
        ShowBigNotice("<size=40><b><color=#ff8a70>" + Balance.HazardNames[kind] + " 접근</color></b></size>\n"
            + "<size=28>" + Balance.HazardEffects[kind] + "</size>\n"
            + "<size=26><color=#ffd76a>" + Balance.HazardAvoid[kind] + "</color></size>", 7f);
    }
}
