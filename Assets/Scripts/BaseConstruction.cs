using System.Collections.Generic;
using UnityEngine;

// 탐사기지 건설·강화 연출: "짓는 모습"이 보이게 한다.
//  1) 옛 기지가 땅속으로 접혀 들어간다 (강화일 때만)
//  2) 새 기지 크기에 맞춘 홀로그램 비계(설계도 틀)가 나타난다
//  3) 새 기지가 바닥부터 위로 차오르고, 차오르는 높이에서 용접 불꽃이 튀며 꼭대기 모서리의 빔이 그 자리를 비춘다
//  4) 다 차면 비계가 사라지고 축포·섬광이 터진다
// 기지 높이 방향(Y)만 0→1로 늘려 바닥부터 올라오게 한다 (baseRoot의 기준점이 땅이라 땅에서 자라난다).
public partial class GameManager
{
    float baseKY = 1f;                       // 기지 높이 배율 (건설 연출 중에만 1보다 작다)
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
                constructScan = sg.transform;
            }
            weldSparks = MakeWeldSparks(constructRoot.transform);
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
        constructMat.SetColor("_TintColor", new Color(ConstructCyan.r, ConstructCyan.g, ConstructCyan.b, 0.45f * cage * pulse));
        constructBeamMat.SetColor("_TintColor", new Color(1f, 0.85f, 0.5f, 0.6f * weld));

        float y = constructGroundY + constructH * build;
        Vector3 c = new Vector3(BaseOrigin.x, y, BaseOrigin.z);
        if (constructScan != null)
        {
            constructScan.position = c + Vector3.up * 0.05f;
            constructScan.rotation = Quaternion.Euler(90f, Time.time * 25f, 0f);
            float s = constructR * 2.5f;
            constructScan.localScale = new Vector3(s, s, 1f);
            constructScanMat.SetColor("_TintColor", new Color(0.6f, 1f, 0.95f, 0.75f * weld));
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

    void ConstructEnd()
    {
        baseKY = 1f;
        if (constructRoot != null) constructRoot.SetActive(false);
    }
}
