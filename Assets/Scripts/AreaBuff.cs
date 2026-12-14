using System.Collections.Generic;
using UnityEngine;

// 광역 채굴 버프 (R): 예전 신호 수신기(스캔 전에 광물 방향 표시) 강화 자리를 대신한다 (스캔은 E 그대로).
// 켜면 AreaDuration초 동안 채굴할 때 탐사선 주변 AreaRadius 안의 광물이 한꺼번에 캐진다.
// 재사용 대기시간은 AreaCooldown초 (지속 시간 포함). 강화: '광역 채굴' 레벨마다 범위·지속 증가.
public partial class GameManager
{
    float areaBuffLeft;                     // 남은 지속 시간
    float areaCooldownLeft;                 // 남은 재사용 대기시간
    readonly List<Deposit> areaTargets = new List<Deposit>();

    // 연출
    GameObject areaAura;                    // 탐사선 발밑에서 도는 범위 고리
    MeshRenderer areaAuraRend;
    MaterialPropertyBlock areaAuraMpb;
    Light areaLight;                        // 탐사선을 감싸는 청록 빛
    readonly List<LineRenderer> areaBeams = new List<LineRenderer>();
    float areaPulseT;

    static readonly Color AreaColor = new Color(0.35f, 1f, 0.9f);

    bool AreaBuffActive => areaBuffLeft > 0f;

    void TryAreaBuff()
    {
        if (probe == null) return;
        if (!state.HasAreaBuff)
        {
            ShowFeedback(!state.IsOpenInRun((int)Balance.Up.Signal)
                ? Balance.Upgrades[(int)Balance.Up.Signal].minExpedition + "회차부터 쓸 수 있는 광역 채굴입니다"
                : "광역 채굴은 기지에서 '광역 채굴' 강화(Lv1)를 해야 쓸 수 있습니다");
            return;
        }
        if (AreaBuffActive) { ShowFeedback("광역 채굴 중!"); return; }
        if (areaCooldownLeft > 0f)
        {
            ShowFeedback("광역 채굴 충전 중... " + Mathf.CeilToInt(areaCooldownLeft) + "초");
            Sfx.Play("scan_cooldown");
            return;
        }
        areaBuffLeft = state.AreaDuration;
        areaCooldownLeft = state.AreaCooldown;
        areaPulseT = 0f;
        // 시작 연출: 큰 충격파 두 겹 + 스캔 발사음
        SpawnPing(probe.position, state.AreaRadius * 2.2f);
        SpawnPing(probe.position, state.AreaRadius);
        Sfx.Play("scan_fire");
        // 화면 흔들림은 UpdateCamera의 흔들림을 쓴다. 예전 코루틴은 시작 순간의 카메라 위치를 0.25초 동안 덮어써서
        // 움직이는 중이면 시점이 그 자리에 멈췄다가 튀었다
        shakeT = Mathf.Max(shakeT, 0.16f);
        ShowFeedback("광역 채굴 발동! " + Mathf.RoundToInt(state.AreaDuration) + "초 동안 범위 " + Mathf.RoundToInt(state.AreaRadius) + "m 안의 광물을 한꺼번에 캡니다");
        GameLog.Write("광역 채굴 발동: 범위 " + state.AreaRadius + "m, " + state.AreaDuration + "초");
    }

    void UpdateAreaBuff(float dt)
    {
        if (areaCooldownLeft > 0f) areaCooldownLeft -= dt;
        bool wasActive = AreaBuffActive;
        if (areaBuffLeft > 0f)
        {
            areaBuffLeft -= dt;
            if (areaBuffLeft <= 0f)
            {
                areaBuffLeft = 0f;
                ShowFeedback("광역 채굴 종료");
            }
        }
        UpdateAreaVfx(dt, wasActive);
    }

    void UpdateAreaVfx(float dt, bool wasActive)
    {
        bool on = AreaBuffActive && probe != null;
        if (on && areaAura == null) BuildAreaVfx();
        if (areaAura != null) areaAura.SetActive(on);
        if (areaLight != null) areaLight.enabled = on;
        if (!on)
        {
            foreach (var b in areaBeams) if (b != null) b.enabled = false;
            return;
        }

        float r = state.AreaRadius;
        float left01 = Mathf.Clamp01(areaBuffLeft / Mathf.Max(0.01f, state.AreaDuration));
        // 범위 고리: 탐사선을 따라다니며 천천히 돈다. 숨 쉬듯 밝기가 바뀌고, 끝나 갈수록 빠르게 깜빡인다
        areaAura.transform.position = probe.position + Vector3.down * 0.4f;
        areaAura.transform.rotation = Quaternion.Euler(90f, Time.time * 40f, 0f);
        areaAura.transform.localScale = new Vector3(2f * r, 2f * r, 1f);
        float blink = left01 < 0.25f ? 0.5f + 0.5f * Mathf.Abs(Mathf.Sin(Time.time * 14f)) : 1f;
        float bright = (1.3f + 0.35f * Mathf.Sin(Time.time * 4f)) * blink;
        var tint = new Color(AreaColor.r * bright, AreaColor.g * bright, AreaColor.b * bright, 0.85f * blink);
        areaAuraMpb.SetColor("_TintColor", tint);
        areaAuraMpb.SetColor("_Color", tint);
        areaAuraRend.SetPropertyBlock(areaAuraMpb);
        areaLight.transform.position = probe.position + Vector3.up * 1.5f;
        areaLight.intensity = 2.5f * blink;
        areaLight.range = r * 1.4f;

        // 1초마다 범위 끝까지 퍼지는 잔물결
        areaPulseT += dt;
        if (areaPulseT >= 1f) { areaPulseT = 0f; SpawnPing(probe.position, r); }

        // 채굴 중이면 범위 안 광물마다 탐사선에서 빛줄기를 잇는다
        int n = 0;
        if (MineHeld)
        {
            foreach (var d in deposits)
            {
                if (d == null || d.t == null || !d.scanned || Dist(probe.position, d.pos) > r) continue;   // 보이지 않는 광물로는 빛줄기를 잇지 않는다
                var lr = AreaBeam(n++);
                Color oc = OreGlow[Mathf.Clamp(d.ore, 0, OreGlow.Length - 1)];
                lr.enabled = true;
                lr.SetPosition(0, probe.position + Vector3.up * 0.6f);
                lr.SetPosition(1, d.pos + Vector3.up * (0.4f + 0.2f * Mathf.Sin(Time.time * 10f + d.index)));
                float w = 0.06f + 0.04f * Mathf.Abs(Mathf.Sin(Time.time * 18f + d.index));
                lr.startWidth = w; lr.endWidth = w * 1.8f;
                lr.startColor = new Color(AreaColor.r, AreaColor.g, AreaColor.b, 0.8f);
                lr.endColor = new Color(oc.r, oc.g, oc.b, 0.9f);
                if (n >= 24) break;
            }
        }
        for (int i = n; i < areaBeams.Count; i++) if (areaBeams[i] != null) areaBeams[i].enabled = false;
    }

    LineRenderer AreaBeam(int i)
    {
        while (areaBeams.Count <= i)
        {
            var go = new GameObject("AreaBeam");
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.sharedMaterial = BeamMat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            areaBeams.Add(lr);
        }
        return areaBeams[i];
    }

    void BuildAreaVfx()
    {
        areaAura = new GameObject("AreaAura");
        areaAura.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
        areaAuraRend = areaAura.AddComponent<MeshRenderer>();
        areaAuraRend.sharedMaterial = VfxAdditiveMat(VfxBuffTex, PingMat("Art/VFX/fx_scan_ring_v2.png"));   // 버프 에너지 필드 (없으면 예전 고리)
        areaAuraRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        areaAuraRend.receiveShadows = false;
        areaAuraMpb = new MaterialPropertyBlock();
        var lg = new GameObject("AreaLight");
        areaLight = lg.AddComponent<Light>();
        areaLight.type = LightType.Point;
        areaLight.color = AreaColor;
        areaLight.shadows = LightShadows.None;
    }

    // 행성을 떠나거나 새 행성에 내리면 버프를 끈다 (재사용 대기시간은 유지)
    void ResetAreaBuff()
    {
        areaBuffLeft = 0f;
        if (areaAura != null) areaAura.SetActive(false);
        if (areaLight != null) areaLight.enabled = false;
        foreach (var b in areaBeams) if (b != null) b.enabled = false;
    }

    // HUD 아래쪽 한 줄: 버프 상태
    string AreaBuffText()
    {
        if (!state.HasAreaBuff) return "";
        if (AreaBuffActive)
            return "<color=#5fffe6>광역 채굴 " + areaBuffLeft.ToString("0.0") + "초 · 범위 " + Mathf.RoundToInt(state.AreaRadius) + "m</color>";
        if (areaCooldownLeft > 0f)
            return "<color=#9fb4c8>광역 채굴 충전 " + Mathf.CeilToInt(areaCooldownLeft) + "초</color>";
        return "<color=#ffd76a>" + KeyLabel(KeyArea, "R") + " 광역 채굴 준비됨</color>";
    }
}
