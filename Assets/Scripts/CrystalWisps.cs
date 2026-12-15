using System.Collections.Generic;
using UnityEngine;

// 크리스탈 행성(2)의 떠다니는 빛 덩어리. 밝기를 낮춘 행성이라 이 빛이 분위기를 만든다.
//  - 반딧불이 같은 큰 빛 덩어리가 맵 위를 천천히 떠다닌다: 결정 무리(장식 0번) 둘레에 여럿, 작은 결정(장식 1번) 옆에 하나씩,
//    플레이어 주변에는 늘 일정 수 (멀어지면 플레이어 근처 다른 곳에서 서서히 다시 나타난다)
//  - 빛 덩어리 하나 = 가산 혼합 파티클 두 장 (큰 흐린 번짐 + 작은 밝은 심). 파티클 위치는 코드가 매 프레임 정한다 (SetParticles)
//  - 점광원은 플레이어에게 가까운 빛 덩어리 몇 개(CrystalWispLights, 최대 8)만 따라다니며 땅과 결정을 물들인다.
//    따라갈 빛이 바뀔 때는 서서히 꺼졌다가 새 빛에서 서서히 켜진다
//  - SkyFx 셰이더(안개 없음)라 거리에 따라 직접 흐리게 한다 (안개보다 조금 덜 흐려져 빛이 안개를 뚫고 보인다)
//  - 모든 오브젝트는 planetFxRoot 아래: 행성을 떠나면 같이 지워진다
public partial class GameManager
{
    // ---------- 조정 값 ----------
    public static int CrystalWispsPerCluster = 4;          // 큰 결정 무리 하나당 빛 덩어리 수
    public static int CrystalWispsPerSmall = 1;            // 작은 결정 하나당
    public static int CrystalWispsNearPlayer = 16;         // 플레이어 주변에 늘 떠 있는 수
    public static int CrystalWispLights = 6;               // 빛 덩어리를 따라다니는 점광원 수 (최대 8)
    public static float CrystalWispLightIntensity = 1.7f;  // 점광원 세기
    public static float CrystalWispLightRange = 11f;       // 점광원 범위(m)
    public static float CrystalWispHaloSize = 3.2f;        // 흐린 번짐 지름(m)
    public static float CrystalWispCoreSize = 0.45f;       // 밝은 심 지름(m)
    public static float CrystalWispBrightness = 1f;        // 전체 밝기 배율
    public static float CrystalWispSpeed = 1f;             // 떠다니는 속도 배율

    class Wisp
    {
        public Vector3 home, pos;
        public float groundY, height, radius, seed, size, phase, speed, bright, fadeIn;
        public Color color;
        public bool free;   // 플레이어 주변을 따라다니는 빛
    }

    readonly List<Wisp> wisps = new List<Wisp>();
    readonly List<int> wispPick = new List<int>();
    ParticleSystem wispPs;
    ParticleSystem.Particle[] wispBuf;
    Light[] wispLights;
    int[] wispLightOf, wispLightNext;
    float[] wispLightK;
    float wispLightTimer;

    static readonly Color[] WispColors =
    {
        new Color(0.78f, 0.5f, 1f), new Color(0.5f, 0.85f, 1f), new Color(1f, 0.55f, 0.92f), new Color(0.65f, 0.62f, 1f)
    };

    void ResetCrystalWisps()
    {
        wisps.Clear();
        wispPs = null;
        wispBuf = null;
        wispLights = null;
    }

    // SpawnPlanetFx(2)에서 부른다 (decorSpawned가 아직 차 있을 때)
    void SpawnCrystalWisps()
    {
        ResetCrystalWisps();
        if (planetFxRoot == null) return;
        var mat = SkyFxMat(true) ?? AmbientMat(true);
        if (mat == null) return;

        foreach (var (kind, t) in decorSpawned)
        {
            if (t == null) continue;
            int n = kind == 0 ? CrystalWispsPerCluster : CrystalWispsPerSmall;
            for (int i = 0; i < n; i++)
                wisps.Add(NewWisp(t.position, kind == 0 ? Random.Range(2.5f, 7f) : Random.Range(1.5f, 3.5f), false));
        }
        var pp = probe != null ? probe.position : Vector3.zero;
        int nearN = Mathf.RoundToInt(CrystalWispsNearPlayer * GfxScale(0.5f, 0.75f));   // 품질 낮음·보통은 주변 빛 덩어리도 줄인다
        for (int i = 0; i < nearN; i++)
        {
            Vector2 d = Random.insideUnitCircle.normalized * Random.Range(5f, 26f);
            wisps.Add(NewWisp(pp + new Vector3(d.x, 0f, d.y), 3f, true));
        }
        if (wisps.Count == 0) return;

        var go = new GameObject("CrystalWisps");
        go.transform.SetParent(planetFxRoot, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 5f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = wisps.Count * 2 + 8;
        main.startLifetime = 1000f;
        main.startSpeed = 0f;
        var em = ps.emission; em.enabled = false;
        var sh = ps.shape; sh.enabled = false;
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.sharedMaterial = mat;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        pr.maxParticleSize = 1.2f;   // 가까이 지나갈 때 화면을 너무 크게 덮지 않게 (화면 비율)
        ps.Play();
        wispPs = ps;
        wispBuf = new ParticleSystem.Particle[wisps.Count * 2];

        // 그래픽 품질 낮음 2개, 보통 4개, 높음 그대로 (Settings.cs GfxQuality). 점광원마다 땅 전체를 한 번 더 그린다
        int q = GfxQuality();
        int nl = Mathf.Clamp(q <= 0 ? Mathf.Min(2, CrystalWispLights) : q == 1 ? Mathf.Min(4, CrystalWispLights) : CrystalWispLights, 0, 8);
        wispLights = new Light[nl];
        wispLightOf = new int[nl];
        wispLightNext = new int[nl];
        wispLightK = new float[nl];
        for (int i = 0; i < nl; i++)
        {
            var lg = new GameObject("WispLight");
            lg.transform.SetParent(planetFxRoot, false);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.shadows = LightShadows.None;
            l.intensity = 0f;
            l.range = CrystalWispLightRange;
            l.enabled = false;
            wispLights[i] = l;
            wispLightOf[i] = -1;
            wispLightNext[i] = -1;
        }
        wispLightTimer = 0f;
    }

    Wisp NewWisp(Vector3 home, float radius, bool free)
    {
        var w = new Wisp
        {
            radius = radius, free = free, seed = Random.Range(0f, 1000f),
            size = Random.Range(0.75f, 1.3f), height = Random.Range(1.3f, 4.5f),
            speed = Random.Range(0.6f, 1.2f), phase = Random.Range(0f, Mathf.PI * 2f),
            color = WispColors[Random.Range(0, WispColors.Length)], fadeIn = 1f
        };
        w.groundY = SurfaceY(home.x, home.z);
        w.home = new Vector3(home.x, w.groundY, home.z);
        w.pos = w.home + Vector3.up * w.height;
        return w;
    }

    void UpdateCrystalWisps(Vector3 pp, float dt)
    {
        if (wispPs == null || wispBuf == null) return;
        float t = Time.time * CrystalWispSpeed;
        Vector3 cp = cam != null ? cam.transform.position : pp;
        Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward;
        float dens = RenderSettings.fogDensity * 0.55f;
        int nb = 0;
        for (int i = 0; i < wisps.Count; i++)
        {
            var w = wisps[i];
            if (w.free)
            {
                // 플레이어 주변 빛: 천천히 흘러가고, 멀어지면 플레이어 앞쪽 다른 곳에서 서서히 다시 나타난다
                w.home += new Vector3(Mathf.PerlinNoise(w.seed, t * 0.05f) - 0.5f, 0f, Mathf.PerlinNoise(t * 0.05f, w.seed) - 0.5f) * (1.5f * dt * CrystalWispSpeed);
                Vector3 d = w.home - pp; d.y = 0f;
                if (d.sqrMagnitude > 32f * 32f)
                {
                    float ang = Mathf.Atan2(fwd.x, fwd.z) + Random.Range(-1.3f, 1.3f);
                    float r = Random.Range(12f, 26f);
                    w.home = new Vector3(pp.x + Mathf.Sin(ang) * r, 0f, pp.z + Mathf.Cos(ang) * r);
                    w.fadeIn = 0f;
                }
                w.groundY = SurfaceY(w.home.x, w.home.z);
                w.home.y = w.groundY;
            }
            w.fadeIn = Mathf.MoveTowards(w.fadeIn, 1f, dt * 0.6f);

            // 집 둘레를 느리게 맴돌며 위아래로 출렁인다
            float s = w.seed, ts = t * w.speed;
            float ox = (Mathf.PerlinNoise(s, ts * 0.11f) - 0.5f) * 2.2f * w.radius;
            float oz = (Mathf.PerlinNoise(ts * 0.11f, s + 3.3f) - 0.5f) * 2.2f * w.radius;
            float y = w.groundY + w.height + 0.8f * Mathf.Sin(ts * 0.5f + w.phase) + (Mathf.PerlinNoise(s + 7.7f, ts * 0.2f) - 0.5f) * 1.5f;
            // 번짐 판이 땅에 잘려 곧은 선이 보이지 않게 너무 낮게는 내려가지 않는다
            w.pos = new Vector3(w.home.x + ox, Mathf.Max(y, w.groundY + 0.35f * CrystalWispHaloSize * w.size), w.home.z + oz);

            // 숨 쉬듯 밝아졌다 어두워지고, 가끔 반짝 밝아진다
            float breathe = 0.6f + 0.4f * Mathf.Sin(ts * 0.8f + w.phase);
            float twinkle = Mathf.PerlinNoise(s + 1.3f, ts * 0.7f);
            twinkle = twinkle * twinkle * twinkle * 1.4f;
            w.bright = (breathe + twinkle) * w.fadeIn * CrystalWispBrightness;

            float dist = Vector3.Distance(w.pos, cp);
            float fog = Mathf.Exp(-(dens * dist) * (dens * dist));
            float near = Mathf.Clamp01((dist - 0.8f) / 2f);   // 몸을 뚫고 지나갈 때 화면이 번쩍이지 않게
            float a = w.bright * fog * near;
            if (a < 0.004f || nb + 2 > wispBuf.Length) continue;

            Color halo = w.color; halo.a = Mathf.Clamp01(0.22f * a);
            Color core = Color.Lerp(w.color, Color.white, 0.5f); core.a = Mathf.Clamp01(0.95f * a);
            wispBuf[nb++] = WispParticle(w.pos, CrystalWispHaloSize * w.size * (0.9f + 0.1f * breathe), halo);
            wispBuf[nb++] = WispParticle(w.pos, CrystalWispCoreSize * w.size, core);
        }
        wispPs.SetParticles(wispBuf, nb);
        UpdateWispLights(pp, dt);
    }

    static ParticleSystem.Particle WispParticle(Vector3 pos, float size, Color c)
    {
        var p = new ParticleSystem.Particle
        {
            position = pos,
            velocity = Vector3.zero,
            startSize = size,
            startColor = c,
            rotation = 0f,
            startLifetime = 1000f,
            remainingLifetime = 1000f
        };
        return p;
    }

    // 점광원: 0.4초마다 플레이어에게 가까운 빛 덩어리를 고르고, 이미 따라가던 빛은 그대로 둔다
    void UpdateWispLights(Vector3 pp, float dt)
    {
        if (wispLights == null || wispLights.Length == 0) return;
        wispLightTimer -= dt;
        if (wispLightTimer <= 0f)
        {
            wispLightTimer = 0.4f;
            PickWispLights(pp);
        }
        for (int s = 0; s < wispLights.Length; s++)
        {
            var l = wispLights[s];
            if (l == null) continue;
            int cur = wispLightOf[s], next = wispLightNext[s];
            if (cur != next)
            {
                wispLightK[s] = Mathf.MoveTowards(wispLightK[s], 0f, dt * 2f);
                if (wispLightK[s] <= 0f) { wispLightOf[s] = next; cur = next; }
            }
            else if (cur >= 0) wispLightK[s] = Mathf.MoveTowards(wispLightK[s], 1f, dt * 1.2f);
            bool on = cur >= 0 && cur < wisps.Count && wispLightK[s] > 0.001f;
            if (l.enabled != on) l.enabled = on;
            if (!on) continue;
            var w = wisps[cur];
            l.transform.position = w.pos;
            l.color = w.color;
            l.intensity = CrystalWispLightIntensity * wispLightK[s] * Mathf.Clamp(w.bright, 0f, 1.5f);
            l.range = CrystalWispLightRange * (0.8f + 0.2f * w.size);
        }
    }

    void PickWispLights(Vector3 pp)
    {
        int want = wispLights.Length;
        wispPick.Clear();
        // 가까운 순으로 want개 (30m 안). 수가 적어 단순 선택으로 충분하다
        for (int k = 0; k < want; k++)
        {
            int best = -1;
            float bd = 30f * 30f;
            for (int i = 0; i < wisps.Count; i++)
            {
                if (wisps[i].fadeIn < 0.5f || wispPick.Contains(i)) continue;
                float d = (wisps[i].pos - pp).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            if (best < 0) break;
            wispPick.Add(best);
        }
        // 고른 목록에 남은 빛은 그대로, 빠진 자리만 새 빛으로 바꾼다 (-2: 비었음)
        for (int s = 0; s < want; s++) wispLightNext[s] = wispPick.Contains(wispLightOf[s]) ? wispLightOf[s] : -2;
        foreach (int i in wispPick)
        {
            bool taken = false;
            for (int s = 0; s < want; s++) if (wispLightNext[s] == i) { taken = true; break; }
            if (taken) continue;
            for (int s = 0; s < want; s++) if (wispLightNext[s] == -2) { wispLightNext[s] = i; break; }
        }
        for (int s = 0; s < want; s++) if (wispLightNext[s] == -2) wispLightNext[s] = -1;
    }
}
