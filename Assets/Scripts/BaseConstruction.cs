using System.Collections.Generic;
using UnityEngine;

// 탐사기지 건설·강화 연출: "짓는 모습"이 보이게 한다.
//  1) 옛 기지가 투명해지며 사라진다 (강화일 때만)
//  2) 새 기지 크기에 맞춘 홀로그램 비계(설계도 틀)가 나타난다
//  3) 새 기지가 투명(0)에서 불투명(1)으로 서서히 나타나고, 홀로그램 판·용접 불꽃·꼭대기 모서리의 빔은 아래에서 위로 훑어 올라간다
//  4) 다 나타나면 비계가 사라지고 축포·섬광이 터진다
// 2026-12-15 (사용자 요청): 예전에는 기지 높이(Y)만 0→1로 늘려 땅에서 솟아나 보였다. 이제는 크기는 그대로 두고 투명도만 올린다
// (Resources/Shaders/BaseFade.shader. 연출 동안에만 기지 재질을 페이드 재질로 바꿔 끼운다). 셰이더를 못 찾으면 예전처럼 높이로 자란다.
public partial class GameManager
{
    float baseKY = 1f;                       // 기지 높이 배율 (페이드 셰이더가 없을 때만 건설 연출 중에 1보다 작다)
    GameObject constructRoot;
    readonly List<Transform> constructBars = new List<Transform>();
    readonly List<Transform> constructBeams = new List<Transform>();
    Transform constructScan;
    Material constructMat, constructBeamMat, constructScanMat;
    ParticleSystem weldSparks;
    float constructH = 6f, constructR = 4f, constructGroundY;
    float weldAcc;

    static readonly Color ConstructCyan = new Color(0.35f, 0.9f, 1f, 1f);

    Material ConstructAdditive()
    {
        var sh = Shader.Find("Legacy Shaders/Particles/Additive");
        if (sh == null) return null;
        var m = new Material(sh) { mainTexture = Texture2D.whiteTexture };
        return m;
    }

    // 새 기지 크기를 다 자란 크기에서 잰다 (연출 중의 납작한 크기로 재면 비계가 작아진다)
    void ConstructMeasure()
    {
        float full = BaseTierScale(state.VisualTier(planetIndex));
        var keep = baseRoot.localScale;
        baseRoot.localScale = Vector3.one * full;
        constructGroundY = baseRoot.position.y;
        bool any = false;
        Bounds b = default;
        foreach (var r in baseRoot.GetComponentsInChildren<MeshRenderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || r.name.Contains("Shadow")) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        baseRoot.localScale = keep;
        if (any)
        {
            constructH = Mathf.Max(2f, b.max.y - constructGroundY);
            constructR = Mathf.Max(1.5f, Mathf.Max(b.extents.x, b.extents.z));
        }
        else
        {
            constructR = BaseMaxR(planetIndex) * 0.6f;
            constructH = constructR * 1.4f;
        }
    }

    Transform ConstructBar(Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(constructRoot.transform, false);
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go.transform;
    }

    static void SetBar(Transform tr, Vector3 a, Vector3 b, float w)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        tr.position = (a + b) * 0.5f;
        if (len > 1e-4f) tr.rotation = Quaternion.LookRotation(d / len, Mathf.Abs(d.y) > len * 0.99f ? Vector3.forward : Vector3.up);
        tr.localScale = new Vector3(w, w, len);
    }

    void ConstructBegin()
    {
        if (baseRoot == null) return;
        ConstructMeasure();
        if (constructRoot == null)
        {
            constructRoot = new GameObject("BaseConstruction");
            constructMat = ConstructAdditive();
            constructBeamMat = ConstructAdditive();
            constructScanMat = VfxAdditiveMat(VfxBuffTex, null);   // 육각 홀로그램 판 (없으면 판 없이 진행)
            if (constructMat == null) { Destroy(constructRoot); constructRoot = null; return; }
            for (int i = 0; i < 4 + 4 * 5; i++) constructBars.Add(ConstructBar(constructMat));
            for (int i = 0; i < 4; i++) constructBeams.Add(ConstructBar(constructBeamMat));
            if (constructScanMat != null)
            {
                var sg = new GameObject("ConstructScan");
                sg.transform.SetParent(constructRoot.transform, false);
                sg.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
                var smr = sg.AddComponent<MeshRenderer>();
                smr.sharedMaterial = constructScanMat;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                smr.receiveShadows = false;
                smr.sortingOrder = 1;   // 반투명한 기지보다 늘 나중에 그린다 (아래 '투명도 페이드' 설명)
                constructScan = sg.transform;
            }
            weldSparks = MakeWeldSparks(constructRoot.transform);
            var wr = weldSparks.GetComponent<ParticleSystemRenderer>();
            if (wr != null) wr.sortingOrder = 1;
        }
        constructRoot.SetActive(true);

        // 비계: 네 기둥 + 높이 5칸의 가로 틀
        Vector3 c = new Vector3(BaseOrigin.x, constructGroundY, BaseOrigin.z);
        float hs = constructR * 1.08f, top = constructH * 1.08f;
        float w = Mathf.Clamp(constructR * 0.018f, 0.05f, 0.18f);
        Vector3[] corner = { new Vector3(-hs, 0, -hs), new Vector3(hs, 0, -hs), new Vector3(hs, 0, hs), new Vector3(-hs, 0, hs) };
        int k = 0;
        for (int i = 0; i < 4; i++) SetBar(constructBars[k++], c + corner[i], c + corner[i] + Vector3.up * top, w);
        for (int lv = 0; lv < 5; lv++)
        {
            Vector3 up = Vector3.up * (top * lv / 4f);
            for (int i = 0; i < 4; i++) SetBar(constructBars[k++], c + corner[i] + up, c + corner[(i + 1) % 4] + up, w * 0.8f);
        }
        ConstructUpdate(0f, 0f, 0f);
    }

    ParticleSystem MakeWeldSparks(Transform parent)
    {
        var go = new GameObject("WeldSparks");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
        main.gravityModifier = 1.4f;
        main.maxParticles = 600;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.75f), new Color(1f, 0.6f, 0.2f));
        var em = ps.emission;
        em.enabled = false;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = 0.1f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.5f, 0.15f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = SparkMat();
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    // build: 0~1 차오른 높이 비율, cage: 비계 밝기 0~1, weld: 용접 세기 0~1
    void ConstructUpdate(float build, float cage, float weld)
    {
        if (constructRoot == null) return;
        bool show = baseRoot != null && baseRoot.gameObject.activeInHierarchy && mode == Mode.Planet;
        if (constructRoot.activeSelf != show) constructRoot.SetActive(show);
        if (!show) return;

        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 9f);
        // 카메라 곁을 지나는 막대·빔·홀로그램 판은 걷는다 (막대마다 카메라와의 거리로 정한다).
        // 플레이어는 기지 바로 곁(비계 벽 근처)에 서서 짓기 때문에, 코앞을 지나는 막대가 화면을 가로지르는 굵은 줄로 보였다
        // (2026-12-14, 평가 보고서 4-4 · 스크린샷 03, 오토플레이 011). 멀리 있는 막대는 그대로 보여 '짓는 모습'은 남는다
        Vector3 camPos = cam != null ? cam.transform.position : new Vector3(1e6f, 1e6f, 1e6f);
        var cageCol = new Color(ConstructCyan.r, ConstructCyan.g, ConstructCyan.b, 0.45f * cage * pulse);
        for (int i = 0; i < constructBars.Count; i++) ConstructTint(constructBars[i], cageCol, camPos);

        float y = constructGroundY + constructH * build;
        Vector3 c = new Vector3(BaseOrigin.x, y, BaseOrigin.z);
        if (constructScan != null)
        {
            constructScan.position = c + Vector3.up * 0.05f;
            constructScan.rotation = Quaternion.Euler(90f, Time.time * 25f, 0f);
            float s = constructR * 2.5f;
            constructScan.localScale = new Vector3(s, s, 1f);
            // 판 밑(판이 덮는 땅)에 서 있으면 판이 머리 위 육각 천장처럼 보인다: 판 밖으로 4m 나갈 때까지 옅게
            float outsideP = Mathf.Max(Mathf.Abs(camPos.x - BaseOrigin.x), Mathf.Abs(camPos.z - BaseOrigin.z)) - s * 0.5f;
            float pk = Mathf.Clamp01((outsideP + 1f) / 5f);
            constructScanMat.SetColor("_TintColor", new Color(0.6f, 1f, 0.95f, 0.75f * weld * Mathf.Lerp(0.06f, 1f, pk * pk * (3f - 2f * pk))));
        }

        // 꼭대기 네 모서리에서 차오르는 높이의 둘레로 빔이 돌며 비춘다 (용접 드론 느낌)
        float hs = constructR * 1.08f, top = constructGroundY + constructH * 1.08f;
        float bw = Mathf.Clamp(constructR * 0.012f, 0.03f, 0.1f);
        for (int i = 0; i < constructBeams.Count; i++)
        {
            float ang = Time.time * 1.7f + i * Mathf.PI * 0.5f;
            Vector3 from = new Vector3(BaseOrigin.x + (i == 0 || i == 3 ? -hs : hs), top, BaseOrigin.z + (i < 2 ? -hs : hs));
            Vector3 to = c + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * constructR * 0.75f;
            SetBar(constructBeams[i], from, to, bw);
            ConstructTint(constructBeams[i], new Color(1f, 0.85f, 0.5f, 0.6f * weld), camPos);
            constructBeams[i].gameObject.SetActive(weld > 0.01f);
        }

        // 차오르는 높이의 둘레에서 용접 불꽃
        if (weld > 0.01f && weldSparks != null)
        {
            weldAcc += Time.deltaTime * 90f * weld;
            var ep = new ParticleSystem.EmitParams();
            while (weldAcc >= 1f)
            {
                weldAcc -= 1f;
                float a = Random.value * Mathf.PI * 2f;
                ep.position = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * constructR * Random.Range(0.55f, 0.95f);
                ep.velocity = new Vector3(Mathf.Cos(a) * Random.Range(1f, 3f), Random.Range(1.5f, 4.5f), Mathf.Sin(a) * Random.Range(1f, 3f));
                ep.applyShapeToPosition = false;
                weldSparks.Emit(ep, 1);
            }
        }
    }

    MaterialPropertyBlock constructMpb;
    static readonly int ConstructTintId = Shader.PropertyToID("_TintColor");

    // 막대(빔) 하나의 색: 카메라와 막대(선분) 사이가 2.5m 안이면 거의 지우고 7.5m 밖이면 그대로.
    // 막대는 모두 같은 재질을 쓰므로 막대마다 MaterialPropertyBlock으로 색을 준다
    void ConstructTint(Transform bar, Color c, Vector3 camPos)
    {
        if (constructMpb == null) constructMpb = new MaterialPropertyBlock();
        Vector3 half = bar.forward * (bar.localScale.z * 0.5f);
        Vector3 a = bar.position - half, ab = half * 2f;
        float len2 = ab.sqrMagnitude;
        float t = len2 > 1e-6f ? Mathf.Clamp01(Vector3.Dot(camPos - a, ab) / len2) : 0.5f;
        float k = Mathf.Clamp01((Vector3.Distance(camPos, a + ab * t) - 2.5f) / 5f);
        c.a *= Mathf.Lerp(0.06f, 1f, k * k * (3f - 2f * k));
        constructMpb.SetColor(ConstructTintId, c);
        var r = bar.GetComponent<MeshRenderer>();
        if (r != null) r.SetPropertyBlock(constructMpb);
    }

    void ConstructEnd()
    {
        baseKY = 1f;
        BaseFadeEnd();   // 원래 재질로 돌린다 (그림자·자기 그림자도 원래대로)
        if (constructRoot != null) constructRoot.SetActive(false);
    }

    // ---------- 투명도 페이드 (Resources/Shaders/BaseFade.shader) ----------
    // 연출 동안에만 기지 모델의 재질을 페이드 재질로 바꿔 끼운다. 페이드 재질은 원래 재질마다 한 번만 만들어 다시 쓴다.
    // 그리는 순서: 기지와 같은 투명 큐에서 카메라 거리 순으로 그린다. 비계 막대·빔은 거리 순 그대로 두면
    // 기지 뒤쪽 막대는 기지보다 먼저 그려져 기지 투명도만큼 비쳐 보이고, 앞쪽 막대는 나중에 그려져 기지 위에 보인다.
    // 홀로그램 판과 용접 불꽃은 기지를 가로지르므로 늘 나중에 그린다(sortingOrder 1): 기지는 덜 보일수록 깊이를 뒤로 밀어 쓰므로
    // 처음에는 판·불꽃을 가리지 않고, 다 나타날수록 기지 뒤·안쪽의 판·불꽃만 가린다.
    static Shader baseFadeShader;
    static bool baseFadeShaderTried;
    readonly Dictionary<Material, Material> baseFadeMats = new Dictionary<Material, Material>();
    readonly Dictionary<Material, Color> baseFadeColor = new Dictionary<Material, Color>();   // 페이드 재질 → 원래 기본색 (알파를 여기에 곱한다)
    readonly List<Renderer> baseFadeRs = new List<Renderer>();
    readonly List<Material[]> baseFadeOrig = new List<Material[]>();
    readonly List<Material> baseFadeLive = new List<Material>();
    Renderer baseFadeBlob;          // 접지 그림자 판 (AddBlobShadow): 기지와 함께 옅게 한다
    float baseFadeBlobA = 0.55f;    // 그림자 판 원래 진하기
    float baseFadePushMax = 10f;    // 투명(0)일 때 깊이를 뒤로 미는 거리 (m): 기지 가로 크기에 맞춘다
    float baseFadeA = 1f;           // 지금 불투명도
    bool baseFading;                // 지금 기지가 페이드 재질을 쓰고 있다
    MaterialPropertyBlock baseFadeMpb;
    static readonly int BaseFadeId = Shader.PropertyToID("_Fade");
    static readonly int BaseFadePushId = Shader.PropertyToID("_DepthPush");
    static readonly int SpriteColorId = Shader.PropertyToID("_Color");
    static readonly int BaseColorFactorId = Shader.PropertyToID("baseColorFactor");

    // 지금 기지 모델의 재질을 페이드 재질로 바꾼다 (투명 0에서 시작). 셰이더를 못 쓰면 false (부르는 쪽이 예전처럼 높이로 자라게 한다)
    bool BaseFadeBegin()
    {
        BaseFadeEnd();
        if (baseRoot == null) return false;
        if (!baseFadeShaderTried)
        {
            baseFadeShaderTried = true;
            baseFadeShader = Shader.Find("Homebound/BaseFade");
            if (baseFadeShader != null && !baseFadeShader.isSupported) baseFadeShader = null;
            if (baseFadeShader == null) Debug.LogWarning("기지 페이드 셰이더(Homebound/BaseFade)를 찾지 못해 예전처럼 높이로 자라는 연출을 씁니다");
        }
        if (baseFadeShader == null) return false;

        bool any = false;
        Bounds bb = default;
        foreach (var r in baseRoot.GetComponentsInChildren<Renderer>())   // 켜져 있는 것만 (모델이 있으면 절차적 모듈은 꺼져 있다)
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            if (r.name.Contains("Shadow"))
            {
                baseFadeBlob = r;
                var bm = r.sharedMaterial;
                baseFadeBlobA = bm != null && bm.HasProperty(SpriteColorId) ? bm.GetColor(SpriteColorId).a : 0.55f;
                continue;
            }
            var src = r.sharedMaterials;
            var dst = new Material[src.Length];
            bool swapped = false;
            for (int i = 0; i < src.Length; i++)
            {
                dst[i] = BaseFadeMat(src[i]);
                if (dst[i] == src[i]) continue;
                swapped = true;
                if (!baseFadeLive.Contains(dst[i])) baseFadeLive.Add(dst[i]);
            }
            if (!swapped) continue;
            baseFadeRs.Add(r);
            baseFadeOrig.Add(src);
            r.sharedMaterials = dst;
            if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds);
        }
        baseFading = baseFadeRs.Count > 0;
        if (!baseFading) { baseFadeBlob = null; return false; }
        baseFadePushMax = Mathf.Max(bb.size.x, bb.size.z) * 1.1f + 2f;
        BaseFadeSet(0f);
        return true;
    }

    // a: 불투명도 0~1
    void BaseFadeSet(float a)
    {
        if (!baseFading) return;
        a = Mathf.Clamp01(a);
        baseFadeA = a;
        float k = 1f - a;
        float push = baseFadePushMax * k * k;   // 덜 보일수록 깊이를 뒤로 민다 (다 나타나면 0)
        for (int i = 0; i < baseFadeLive.Count; i++)
        {
            var m = baseFadeLive[i];
            m.SetFloat(BaseFadeId, a);                    // 그림자
            m.SetFloat(BaseFadePushId, push);             // 깊이
            if (baseFadeColor.TryGetValue(m, out var c))  // 색 알파 (glTF 코드는 baseColorFactor.a를 알파로 쓴다)
                m.SetColor(BaseColorFactorId, new Color(c.r, c.g, c.b, c.a * a));
        }
        if (baseFadeBlob != null)
        {
            if (baseFadeMpb == null) baseFadeMpb = new MaterialPropertyBlock();
            baseFadeMpb.SetColor(SpriteColorId, new Color(1f, 1f, 1f, baseFadeBlobA * a));
            baseFadeBlob.SetPropertyBlock(baseFadeMpb);
        }
    }

    // 원래 재질로 돌린다 (모델이 이미 지워졌으면 건너뛴다)
    void BaseFadeEnd()
    {
        for (int i = 0; i < baseFadeRs.Count; i++)
            if (baseFadeRs[i] != null) baseFadeRs[i].sharedMaterials = baseFadeOrig[i];
        baseFadeRs.Clear();
        baseFadeOrig.Clear();
        baseFadeLive.Clear();
        if (baseFadeBlob != null) baseFadeBlob.SetPropertyBlock(null);
        baseFadeBlob = null;
        baseFading = false;
        baseFadeA = 1f;
    }

    // 원래 재질 하나에 맞춘 페이드 재질 (처음 한 번만 만든다)
    Material BaseFadeMat(Material src)
    {
        if (src == null || src.renderQueue >= 2450) return src;   // 이미 투명·잘라내기 재질은 그대로 둔다 (기지 모델에는 없다)
        if (baseFadeMats.TryGetValue(src, out var m) && m != null) return m;
        if (src.HasProperty("baseColorTexture"))
        {
            // glTF 재질 (glTFast): 원래 재질을 그대로 복제하고 셰이더만 바꾼다. 페이드 셰이더의 속성 이름이 glTF 셰이더와 같아서
            // 텍스처·타일링·색·금속·거칠기·법선 세기가 모두 그대로 넘어온다
            m = new Material(src) { name = src.name + " (Fade)" };
            m.shader = baseFadeShader;
            m.renderQueue = -1;   // 원래 재질의 불투명 큐(2000)를 물려받지 않고 페이드 셰이더의 투명 큐를 쓴다
            if (!src.IsKeywordEnabled("_EMISSION")) m.SetColor("emissiveFactor", Color.black);   // 발광 텍스처가 없으면 원래 셰이더도 발광을 쓰지 않는다
            if (!src.HasProperty("_CullMode")) m.SetFloat("_CullMode", 2f);
            baseFadeColor[m] = src.HasProperty("baseColorFactor") ? src.GetColor("baseColorFactor") : Color.white;
        }
        else
        {
            m = new Material(baseFadeShader) { name = src.name + " (Fade)" };
            // Standard 재질 (기지 모델이 없을 때의 상자·모듈)
            BaseFadeCopyTex(src, m, "_MainTex", "baseColorTexture");
            if (src.HasProperty("_Color")) m.SetColor("baseColorFactor", src.GetColor("_Color"));
            m.SetFloat("metallicFactor", src.HasProperty("_Metallic") ? src.GetFloat("_Metallic") : 0f);
            m.SetFloat("roughnessFactor", 1f - (src.HasProperty("_Glossiness") ? src.GetFloat("_Glossiness") : 0.5f));
            if (src.IsKeywordEnabled("_NORMALMAP"))
            {
                BaseFadeCopyTex(src, m, "_BumpMap", "normalTexture");
                if (src.HasProperty("_BumpScale")) m.SetFloat("normalTexture_scale", src.GetFloat("_BumpScale"));
            }
            BaseFadeCopyTex(src, m, "_OcclusionMap", "occlusionTexture");
            if (src.HasProperty("_OcclusionStrength")) m.SetFloat("occlusionTexture_strength", src.GetFloat("_OcclusionStrength"));
            if (src.IsKeywordEnabled("_EMISSION") && src.HasProperty("_EmissionColor"))
            {
                BaseFadeCopyTex(src, m, "_EmissionMap", "emissiveTexture");
                m.SetColor("emissiveFactor", src.GetColor("_EmissionColor"));
            }
            else m.SetColor("emissiveFactor", Color.black);
            m.SetFloat("_CullMode", 2f);
            baseFadeColor[m] = m.GetColor("baseColorFactor");
        }
        baseFadeMats[src] = m;
        return m;
    }

    static void BaseFadeCopyTex(Material src, Material dst, string from, string to)
    {
        if (!src.HasProperty(from)) return;
        var t = src.GetTexture(from);
        if (t == null) return;
        dst.SetTexture(to, t);
        dst.SetTextureScale(to, src.GetTextureScale(from));
        dst.SetTextureOffset(to, src.GetTextureOffset(from));
    }
}
