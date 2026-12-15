using System.Collections;
using UnityEngine;

// 12종 이펙트(Flow·Nano Banana 3, 검은 바탕 Additive)를 게임 사건에 붙이는 공용 도구.
// 텍스처·재질은 VfxTextures.cs의 VfxAdditiveMat가 경로마다 한 번만 만들고 재사용한다.
// 텍스처 파일이 없으면 아무것도 그리지 않으므로 게임은 예전 모습으로 그대로 동작한다.
public partial class GameManager
{
    public const string VfxThrusterTex = "Art/VFX/fx_thruster_flame.png";
    public const string VfxLandingTex = "Art/VFX/fx_landing_ring.png";
    public const string VfxHazardTex = "Art/VFX/fx_hazard_ring.png";
    public const string VfxBuffTex = "Art/VFX/fx_buff_field.png";
    public const string VfxPlasmaTex = "Art/VFX/fx_plasma_slash.png";
    public const string VfxPerfectTex = "Art/VFX/fx_perfect_burst.png";
    public const string VfxShatterTex = "Art/VFX/fx_ore_shatter_glow.png";
    public const string VfxPillarTex = "Art/VFX/fx_upgrade_pillar.png";
    public const string VfxOrbTex = "Art/VFX/fx_collect_orb.png";
    public const string VfxSteamTex = "Art/VFX/fx_steam_puff.png";
    public const string VfxPingTex = "Art/VFX/fx_ore_ping.png";
    public const string VfxWarpTex = "Art/VFX/fx_warp_glow.png";

    // 한 번 보여 주고 사라지는 이펙트. size는 가로·세로(m), life는 초, rise는 위로 떠오르는 거리(m).
    // flat = true면 땅에 눕히고, false면 카메라를 향한다.
    void VfxPop(string tex, Vector3 pos, Vector2 size, float life, Color tint, bool flat = false, float rise = 0f)
    {
        var mat = VfxAdditiveMat(tex, null);
        if (mat == null) return;
        var go = new GameObject("VfxPop");
        go.transform.position = pos;
        go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        StartCoroutine(VfxPopRun(go, mr, size, life, tint, flat, rise));
    }

    // 기지/탐사선 강화 빛기둥 (제미나이 검수: 멀리서 거의 보이지 않았다 → 너비 2.5배·높이 4배, 1.6초, 흰 심·청록 가장자리)
    void EvolvePillarFx()
    {
        VfxPopEx(VfxPillarTex, BaseOrigin + Vector3.up * 6f, new Vector2(3f, 10f), new Vector2(6f, 19f), 1.6f,
                 new Color(0.6f, 0.95f, 1f, 0.9f), new Color(0.31f, 0.89f, 1f, 0.6f), 0.5f, 2f, 2f);
        VfxPopEx(VfxPillarTex, BaseOrigin + Vector3.up * 5f, new Vector2(1.2f, 8f), new Vector2(2.2f, 16f), 1.1f,
                 new Color(0.9f, 0.95f, 1f, 0.8f), new Color(0.5f, 0.9f, 1f, 0.4f), 0.4f, 2f, 1.5f);   // 흰 심
    }

    // 크기(s0 → s1, 감속)와 색(c0 → c1)이 시간에 따라 바뀌고, hold 비율까지 유지한 뒤 fadePow 지수로 서서히 사라지는 판.
    //   폭발처럼 처음엔 밝고 크게, 끝은 어두운 붉은색으로 식으며 남는 연출에 쓴다. 색의 0.5가 원래 밝기다 (셰이더가 ×2)
    void VfxPopEx(string tex, Vector3 pos, Vector2 s0, Vector2 s1, float life, Color c0, Color c1, float hold = 0f, float fadePow = 1f, float rise = 0f)
    {
        var mat = VfxAdditiveMat(tex, null);
        if (mat == null) return;
        var go = new GameObject("VfxPopEx");
        go.transform.position = pos;
        go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        StartCoroutine(VfxPopExRun(go, mr, s0, s1, life, c0, c1, hold, fadePow, rise));
    }

    IEnumerator VfxPopExRun(GameObject go, MeshRenderer mr, Vector2 s0, Vector2 s1, float life, Color c0, Color c1, float hold, float fadePow, float rise)
    {
        var mpb = new MaterialPropertyBlock();
        Vector3 start = go.transform.position;
        for (float t = 0f; t < life; t += Time.deltaTime)
        {
            if (go == null) yield break;
            float k = t / life;
            float grow = 1f - (1f - k) * (1f - k) * (1f - k);                       // 빨리 커지고 천천히 멈춘다
            float f = k <= hold ? 1f : Mathf.Pow(1f - (k - hold) / Mathf.Max(0.001f, 1f - hold), fadePow);
            Vector2 sz = Vector2.Lerp(s0, s1, grow);
            go.transform.localScale = new Vector3(sz.x, sz.y, 1f);
            go.transform.position = start + Vector3.up * (rise * k);
            if (cam != null) go.transform.rotation = cam.transform.rotation;
            Color c = Color.Lerp(c0, c1, Mathf.SmoothStep(0f, 1f, k));
            mpb.SetColor("_TintColor", new Color(c.r, c.g, c.b, c.a * f));
            mr.SetPropertyBlock(mpb);
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    IEnumerator VfxPopRun(GameObject go, MeshRenderer mr, Vector2 size, float life, Color tint, bool flat, float rise)
    {
        var mpb = new MaterialPropertyBlock();
        Vector3 start = go.transform.position;
        for (float t = 0f; t < life; t += Time.deltaTime)
        {
            if (go == null) yield break;
            float k = t / life;
            float grow = 0.35f + 0.65f * (1f - (1f - k) * (1f - k));   // 처음에 빨리 커지고 천천히 멈춘다
            float a = (1f - k) * (1f - k);                              // 끝으로 갈수록 흐려진다
            go.transform.localScale = new Vector3(size.x * grow, size.y * grow, 1f);
            go.transform.position = start + Vector3.up * (rise * k);
            if (flat) go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            else if (cam != null) go.transform.rotation = cam.transform.rotation;
            mpb.SetColor("_TintColor", new Color(tint.r, tint.g, tint.b, tint.a * a));
            mr.SetPropertyBlock(mpb);
            yield return null;
        }
        if (go != null) Destroy(go);
    }
}
