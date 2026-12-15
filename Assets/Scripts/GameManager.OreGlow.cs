using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.Mining.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): 스캔된 광물의 빛·빛 기둥, 광물 빛 개수 제한, 광물 발광.
public partial class GameManager
{
    // 스캔된 광물의 빛: 광물 색으로 은은하게 빛난다. 스캔 때 켜고, 채굴하면 광물과 함께 사라진다.
    void EnsureDepositGlow(Deposit d, bool on)
    {
        if (!on)
        {
            d.glowWanted = false;
            if (d.glow != null) d.glow.enabled = false;
            return;
        }
        if (d.glow == null && d.t != null)
        {
            var go = new GameObject("DepositGlow");
            go.transform.SetParent(d.t, false);
            // 자식은 광물의 크기 배율을 받으므로 높이를 역으로 보정해 광물 위쪽 약 0.6m에 둔다
            go.transform.localPosition = Vector3.up * (0.6f / Mathf.Max(0.01f, d.baseScale.y));
            d.glow = go.AddComponent<Light>();
            d.glow.type = LightType.Point;
            d.glow.color = OreGlow[Mathf.Clamp(d.ore, 0, OreGlow.Length - 1)];
            d.glow.range = 5.5f;
            d.glow.intensity = 1.7f * OreGlowScale[Mathf.Clamp(d.ore, 0, OreGlowScale.Length - 1)];
            d.glow.shadows = LightShadows.None;
        }
        d.glowWanted = true;
        if (d.glow != null) d.glow.enabled = true;   // LimitOreLights가 가까운 3개만 남긴다
    }

    // 실시간 조명은 비싸다: 플레이어에게 가장 가까운 광물 3개만 켜고 나머지는 발광 재질로만 빛난다
    // 가까운 순으로 정렬한 뒤 그 앞의 3개를 켠다 (생성 순서대로 켜면 멀리 있는 광물이 켜진다).
    // 매 프레임 리스트·람다를 새로 만들지 않고 가장 가까운 3개만 골라 켠다.
    readonly Deposit[] oreLightPick = new Deposit[3];

    void LimitOreLights()
    {
        if (probe == null) return;
        Vector3 pp = probe.position;
        float d0 = float.MaxValue, d1 = float.MaxValue, d2 = float.MaxValue;
        oreLightPick[0] = oreLightPick[1] = oreLightPick[2] = null;
        foreach (var d in deposits)
        {
            if (d.glow == null || !d.glowWanted) continue;
            float s = (d.pos - pp).sqrMagnitude;
            if (s < d0) { d2 = d1; oreLightPick[2] = oreLightPick[1]; d1 = d0; oreLightPick[1] = oreLightPick[0]; d0 = s; oreLightPick[0] = d; }
            else if (s < d1) { d2 = d1; oreLightPick[2] = oreLightPick[1]; d1 = s; oreLightPick[1] = d; }
            else if (s < d2) { d2 = s; oreLightPick[2] = d; }
        }
        foreach (var d in deposits)
        {
            if (d.glow == null) continue;
            bool on = d == oreLightPick[0] || d == oreLightPick[1] || d == oreLightPick[2];
            if (d.glow.enabled != on) d.glow.enabled = on;
        }
    }

    // 광석별 발광 세기 (파랑, 금빛, 보라, 용암). 밝은 색(금빛·용암)은 같은 세기에서 훨씬 눈부셔 보여 낮춘다
    static readonly float[] OreGlowScale = { 1f, 0.55f, 0.85f, 0.6f };

    // 빛이 천천히 숨 쉬듯 밝기가 바뀐다 (광물마다 박자가 조금씩 다르다)
    void PulseDepositGlow()
    {
        bool hasCam = cam != null;
        Vector3 cp = hasCam ? cam.transform.position : Vector3.zero;
        foreach (var d in deposits)
        {
            if (d.glow == null || !d.glow.enabled) continue;
            float s = OreGlowScale[Mathf.Clamp(d.ore, 0, OreGlowScale.Length - 1)];
            // 바로 곁(채굴 거리)에서는 빛을 절반 가까이로 줄인다: 광물이 화면을 채울 때 0.6m 위의 빛이 광물을 하얗게 태웠다
            // (크리스탈 행성은 빛을 1.6배로 키워서 더 심하다)
            float near = hasCam ? Mathf.Lerp(0.45f, 1f, NearFade(d.pos, cp, 1.5f, 6f)) : 1f;
            d.glow.intensity = (1.7f + 0.35f * Mathf.Sin(Time.time * 2.5f + d.index)) * s * (planetIndex == 2 ? CrystalOreGlowBoost : 1f) * near;
        }
    }

    void ShowDeposit(Deposit d, bool on)
    {
        EnsureDepositGlow(d, on);
        if (d.renderers == null) return;
        foreach (var r in d.renderers)
        {
            if (r != null) r.enabled = on;
        }
        // 스캔으로 찾은 광물 위에 빛 기둥: 멀리서도, 같은 색 땅 위에서도 위치가 보인다
        if (on && d.t != null && d.beam == null)
        {
            d.beam = MakeBeamLine(d.t, "Beam");
            d.core = MakeBeamLine(d.t, "BeamCore");
            UpdateBeam(d);
        }
    }

    LineRenderer MakeBeamLine(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.sharedMaterial = BeamMat;   // Flow 빛 기둥 텍스처를 빛처럼 더해 그린다 (없으면 LineMat 단색)
        lr.textureMode = LineTextureMode.Stretch;   // 텍스처 아래→위가 기둥 밑동→꼭대기
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    // 빛 기둥 연출: 발견 순간 0.35초 동안 하늘로 높이 솟구쳤다가(굵고 밝게), 1.5초에 걸쳐 은은한 기둥으로 가라앉는다
    const float BeamRise = 0.35f, BeamSettle = 1.5f;
    // 카메라와 이 거리(m, 수평) 안이면 빛 기둥과 광물 빛이 줄어든다: BeamFadeNear 안쪽은 기둥이 다 걷힌다 (채굴 거리 2.4m)
    const float BeamFadeNear = 3f, BeamFadeFar = 8f;

    // 0 (카메라 바로 곁) ~ 1 (BeamFadeFar 밖)
    static float NearFade(Vector3 a, Vector3 b, float near, float far)
    {
        float dx = a.x - b.x, dz = a.z - b.z, s = dx * dx + dz * dz;
        if (s >= far * far) return 1f;
        float k = Mathf.Clamp01((Mathf.Sqrt(s) - near) / (far - near));
        return k * k * (3f - 2f * k);
    }

    float BeamNearFade(Deposit d, Vector3 camPos) => NearFade(d.pos, camPos, BeamFadeNear, BeamFadeFar);
    void UpdateBeam(Deposit d, float pulseOverride = -1f)
    {
        if (d.beam == null) return;
        float a = d.beamAge;
        float h, w, alpha;
        if (a < BeamRise)
        {
            float k = a / BeamRise;
            h = Mathf.Lerp(0.5f, 14f, 1f - (1f - k) * (1f - k));
            w = 0.6f;
            alpha = 1f;
        }
        else
        {
            float k = Mathf.Clamp01((a - BeamRise) / BeamSettle);
            float e = k * k * (3f - 2f * k);
            float pulse = pulseOverride >= 0f ? pulseOverride : 1f + 0.08f * Mathf.Sin(Time.time * 2.2f + d.index);
            h = Mathf.Lerp(14f, 7f, e);   // 얇은 실선으로 보이지 않게 높이를 줄인다
            w = Mathf.Lerp(0.6f, 0.35f, e) * pulse;   // 폭은 조금 키운다
            alpha = Mathf.Lerp(1f, 0.7f, e);
        }
        alpha *= d.beamFade;   // 바로 옆에서는 기둥이 걷힌다 (UpdateBeams)
        Color c = OreGlow[Mathf.Clamp(d.ore, 0, OreGlow.Length - 1)];
        Vector3 b0 = d.pos + Vector3.up * 0.2f, b1 = d.pos + Vector3.up * h;
        // Flow 기둥 텍스처는 빛이 가운데 1/3에 모이고 양옆이 번짐이므로, 단색일 때와 같은 굵기로 보이게 2.2배 넓힌다
        if (d.beam.sharedMaterial != LineMat) w *= 2.2f;
        d.beam.SetPosition(0, b0);
        d.beam.SetPosition(1, b1);
        d.beam.startWidth = w;
        d.beam.endWidth = w * 0.3f;
        d.beam.startColor = new Color(c.r, c.g, c.b, alpha * 0.75f);
        d.beam.endColor = new Color(c.r, c.g, c.b, 0f);
        if (d.core != null)
        {
            Color white = Color.Lerp(c, Color.white, 0.75f);
            d.core.SetPosition(0, b0);
            d.core.SetPosition(1, d.pos + Vector3.up * (h * 0.8f));
            d.core.startWidth = w * 0.35f;
            d.core.endWidth = w * 0.08f;
            d.core.startColor = new Color(white.r, white.g, white.b, alpha);
            d.core.endColor = new Color(white.r, white.g, white.b, 0f);
        }
    }

    // 스캔한 광물이 수백 개가 되면 매 프레임 빛기둥마다 위치·폭·색 12번씩 다시 쓰던 것이 컸다.
    // 다 솟은 기둥(1.85초 뒤)은 모양이 그대로이고 폭만 숨 쉬듯 바뀌므로, 한 번 그린 뒤로는 폭 배율만 바꾼다 (보이는 모습은 같다)
    void UpdateBeams(float dt)
    {
        float now = Time.time;
        bool hasCam = cam != null;
        Vector3 cp = hasCam ? cam.transform.position : Vector3.zero;
        foreach (var d in deposits)
        {
            if (d.beam == null) continue;
            // 카메라 곁의 기둥은 걷는다: 캐는 동안 굵은 빛 띠가 화면 가운데를 가리고 하얗게 날리지 않게.
            // 모양을 다시 쓰는 것은 걷히는 정도가 바뀐 기둥뿐이다 (멀리 있는 기둥은 그대로 1)
            float fade = hasCam ? BeamNearFade(d, cp) : 1f;
            bool fadeChanged = Mathf.Abs(fade - d.beamFade) > 0.02f || (fade != d.beamFade && (fade <= 0f || fade >= 1f));
            if (fadeChanged) d.beamFade = fade;
            if (!d.beamSettled)
            {
                d.beamAge += dt;
                if (d.beamAge < BeamRise + BeamSettle)
                {
                    d.beam.widthMultiplier = 1f;
                    if (d.core != null) d.core.widthMultiplier = 1f;
                    UpdateBeam(d);
                    continue;
                }
                d.beamSettled = true;
                UpdateBeam(d, 1f);
            }
            else if (fadeChanged) UpdateBeam(d, 1f);
            float pulse = 1f + 0.08f * Mathf.Sin(now * 2.2f + d.index);
            d.beam.widthMultiplier = pulse;
            if (d.core != null) d.core.widthMultiplier = pulse;
        }
    }

    // 광물 재질에 자체 발광을 켠다 (템플릿 재질을 모든 매장지가 같이 쓰므로 한 번만)
    // 발광 색 속성 번호: 매 프레임 문자열로 찾지 않게 한 번만 구한다
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    static readonly int EmissiveFactorId = Shader.PropertyToID("emissiveFactor");

    // 광물 발광 재질 하나와, 그 재질이 가진 발광 속성 (SetupOreGlow에서 한 번만 확인한다)
    struct OreGlowMat
    {
        public Material mat;
        public bool emission, emissive;
    }

    void SetupOreGlow(int ore, GameObject template)
    {
        // 광물마다 기본 모델과 회차별 모델의 재질을 모두 모은다 (겹치는 재질은 한 번만).
        // 예전에는 마지막으로 부른 모델(4회차)의 목록으로 덮어써서 1~2회차 광물은 숨 쉬듯 빛나지 않았다
        if (!oreMats.TryGetValue(ore, out var list)) { list = new List<OreGlowMat>(); oreMats[ore] = list; }
        foreach (var r in template.GetComponentsInChildren<Renderer>(true))
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                // Standard는 _EmissionColor, glTFast 셰이더는 emissiveFactor를 쓴다
                bool em = m.HasProperty(EmissionColorId), ef = m.HasProperty(EmissiveFactorId);
                if (!(em || ef)) continue;
                bool dup = false;
                foreach (var g in list) if (g.mat == m) { dup = true; break; }
                if (dup) continue;
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                list.Add(new OreGlowMat { mat = m, emission = em, emissive = ef });
            }
        }
    }

    // 광물이 천천히 숨 쉬듯 빛난다
    void UpdateOreGlow()
    {
        // 0.9±0.35였을 때 금빛·용암 광석은 원래 밝은 색이라 모델 전체가 하얗게 타 보였다: 전체를 낮추고 광석별로 더 맞춘다
        float k = 0.62f + 0.2f * Mathf.Sin(Time.time * 2.2f);
        foreach (var kv in oreMats)
        {
            int o = Mathf.Clamp(kv.Key, 0, OreGlow.Length - 1);
            Color c = OreGlow[o] * (k * OreGlowScale[o] * (planetIndex == 2 ? CrystalOreGlowBoost : 1f));
            var list = kv.Value;
            for (int i = 0; i < list.Count; i++)
            {
                var g = list[i];
                if (g.mat == null) continue;
                if (g.emission) g.mat.SetColor(EmissionColorId, c);
                if (g.emissive) g.mat.SetColor(EmissiveFactorId, c);
            }
        }
    }
}
