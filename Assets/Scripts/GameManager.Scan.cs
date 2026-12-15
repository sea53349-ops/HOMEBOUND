using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.Mining.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): 스캔 파동(UpdateScanner), 드러나는 광물 연출, 스캔 고리(Ping) 풀.
public partial class GameManager
{
    // E: 스캔 파동. 주변 스캔 범위 안의 자원만 드러난다. 드러난 자원은 계속 보인다.
    void UpdateScanner(float dt)
    {
        if (scanCooldownLeft > 0) scanCooldownLeft -= dt;

        if (KeyDown(KeyScan, KeyCode.E))
        {
            if (DischargeActive)
            {
                ShowFeedback("방전 폭풍: 스캐너가 먹통입니다");
                Sfx.Play("scan_cooldown");
            }
            else if (scanCooldownLeft > 0)
            {
                ShowFeedback("스캔 준비 중...");
                Sfx.Play("scan_cooldown");
            }
            else
            {
                scanCooldownLeft = state.ScanCooldown;
                // 스캔 파동을 시작한다. 파동이 닿는 자원부터 아래에서 솟아오른다.
                float r = state.ScanRadius;
                scanActive = true;
                scanT = 0f;
                scanOrigin = probe.position;
                scanRadiusMax = r;
                scanFound = 0;
                SpawnPing(probe.position, r);
                Sfx.Play("scan_fire");
                // 새 UI는 화면 가장자리 연출과 끝난 뒤의 '스캔 완료' 카드가 있어 '스캔 중...' 카드를 띄우지 않는다:
                // 띄우면 스캔할 때마다 카드가 두 장씩 쌓여 오른쪽 위가 알림으로 뒤덮인다
                HbUiKit.HomeboundUiBridge.OnScanFired();   // 새 UI: 화면 가장자리가 잠깐 어두워졌다 돌아온다
            }
        }
        // R: 광역 채굴 버프
        if (KeyDown(KeyArea, KeyCode.R)) TryAreaBuff();
        UpdateAreaBuff(dt);

        // 파동이 퍼지는 동안 닿은 자원을 드러낸다
        if (scanActive)
        {
            scanT += dt;
            float rr = scanRadiusMax * Mathf.Clamp01(scanT / PingDuration);
            int foundBefore = scanFound;
            Vector3 foundPos = scanOrigin;
            foreach (var d in deposits)
            {
                if (d.scanned) continue;
                if (Dist(scanOrigin, d.pos) <= rr)
                {
                    foundPos = d.pos;
                    d.scanned = true;
                    d.revealT = 0f;
                    d.shownAt = Time.time;
                    state.MarkScanned(d.index);
                    d.beamAge = 0f;           // 빛 기둥이 하늘로 솟구치는 연출부터 시작
                    d.beamSettled = false;
                    ShowDeposit(d, true);
                    SpawnPing(d.pos, 1.6f);   // 발견 순간의 반짝임
                    VfxPop(VfxPingTex, d.pos + Vector3.up * 1.2f, new Vector2(3f, 3f), 1f, new Color(0.7f, 1f, 0.8f, 1f));   // 스캔 조준 핑
                    SpawnSparks(d);
                    scanFound++;
                }
            }
            HarmonyScanTick(scanOrigin, rr);   // 2회차부터: 파동이 하모니 호 잔해에 닿으면 신호가 잡힌다 (HarmonyLogs.cs)
            if (scanFound > foundBefore)   // 한 프레임에 여러 개를 찾아도 한 번만
            {
                // 새 UI: 같은 발견음을 찾을수록 반음씩 올려 낸다 (원본 소리 대신, 한 프레임에 한 번인 것은 같다)
                HbUiKit.HomeboundUiBridge.OnScanFound(foundPos + Vector3.up * 0.5f, scanFound);
            }
            if (scanT >= PingDuration)
            {
                scanActive = false;
                // 새 UI: 새로 찾은 수와 이미 보이던 수를 나눠 알린다 (광물이 보이는데 "근처에 자원이 없습니다"가 뜨던 문제)
                HbUiKit.HomeboundUiBridge.OnScanSummary(scanFound, HbScanAlreadyVisible());
                HbUiKit.HbAchievements.Report(AchOneScan, scanFound);   // 도전 과제 '눈 감고도' (최고 기록)
                ForkScanEcho();   // 갈림길 '메아리 스캔': 범위 밖 가까운 매장지 몇 곳을 더 드러낸다 (Forks.cs)
            }
        }

        UpdateHarmonyMark(dt);   // 잡은 하모니 신호가 조사할 때까지 반짝인다 (HarmonyLogs.cs)
        AnimateReveals(dt);
        PulseDepositGlow();
        UpdateBeams(dt);
        UpdatePings(dt);
    }

    // 발견된 자원이 바닥에서 위로 자라난다 (바닥 높이는 그대로)
    void AnimateReveals(float dt)
    {
        foreach (var d in deposits)
        {
            if (d.revealT < 0f || d.t == null) continue;
            d.revealT = Mathf.Min(1f, d.revealT + dt / 0.6f);
            float e = 1f - Mathf.Pow(1f - d.revealT, 3f);
            d.t.localScale = d.baseScale * Mathf.Max(0.001f, e);
            d.t.position = d.pos + Vector3.up * (d.baseScale.y * 0.5f * (e - 1f));
            if (d.revealT >= 1f)
            {
                d.revealT = -1f;
                d.t.localScale = d.baseScale;
                d.t.position = d.pos;
            }
        }
    }

    // 파동 이펙트: 땅에 눕힌 평면 원형 판(UpdatePings에서 X 90도 회전). 위에서 보면 정원이다.
    // shrink(채굴 원): 0 → 최대 → 0 으로 커졌다 줄어들어 사라진다. 스캔: 0 → 최대로 퍼지며 흐려진다.
    static Mesh quadMesh;
    static Mesh QuadMesh()
    {
        if (quadMesh != null) return quadMesh;
        quadMesh = new Mesh { name = "PingQuad" };
        quadMesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
        quadMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        quadMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        quadMesh.RecalculateBounds();
        return quadMesh;
    }

    readonly Dictionary<string, Material> pingMats = new Dictionary<string, Material>();
    // 파동 재질: Flow로 만든 고리 이미지를 빛처럼 더해 그린다 (검은 바탕이 섞이지 않아 잘 보인다)
    Material PingMat(string path)
    {
        if (pingMats.TryGetValue(path, out var m) && m != null) return m;
        var shader = Shader.Find("Legacy Shaders/Particles/Additive");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        m = new Material(shader);
        var sp = LoadSpriteCached(path);
        if (sp != null) m.mainTexture = sp.texture;
        pingMats[path] = m;
        return m;
    }

    // 다 쓴 파동 고리는 지우지 않고 꺼서 보관했다가 다시 쓴다 (GameObject·MeshRenderer·MaterialPropertyBlock 생성 비용 방지)
    readonly Stack<Ping> pingPool = new Stack<Ping>();
    const int PingPoolMax = 16;   // 보관해 둘 최대 개수 (동시에 떠 있던 고리 수 이상은 지운다)

    void RetirePing(Ping p)
    {
        if (p.go == null) return;
        if (pingPool.Count >= PingPoolMax) { Destroy(p.go); return; }
        p.go.SetActive(false);
        pingPool.Push(p);
    }

    void SpawnPing(Vector3 center, float radius, bool shrink = false, float dur = PingDuration)
    {
        string ringPath = shrink ? "Art/VFX/fx_mine_ring_v2.png" : "Art/VFX/fx_scan_ring_v2.png";
        if (pingPool.Count > 0)
        {
            var reuse = pingPool.Pop();
            reuse.go.transform.position = center + Vector3.up * 0.05f;
            reuse.rend.sharedMaterial = PingMat(ringPath);
            reuse.center = reuse.go.transform.position;
            reuse.radius = radius;
            reuse.age = 0f;
            reuse.shrink = shrink;
            reuse.dur = dur;
            reuse.go.SetActive(true);   // 색·크기는 UpdatePings가 매 프레임 다시 쓰므로 이전 값을 지울 필요가 없다
            pings.Add(reuse);
            return;
        }
        var go = new GameObject("Ping");
        go.transform.position = center + Vector3.up * 0.05f;
        go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = PingMat(ringPath);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        pings.Add(new Ping { go = go, rend = mr, mpb = new MaterialPropertyBlock(),
                             center = go.transform.position, radius = radius, shrink = shrink, dur = dur });
    }

    void UpdatePings(float dt)
    {
        UpdateHitFlashes(dt);
        for (int i = pings.Count - 1; i >= 0; i--)
        {
            var p = pings[i];
            p.age += dt;
            float t = Mathf.Clamp01(p.age / p.dur);
            // 감속 곡선(ease-out cubic): 처음에 빠르게 퍼지고 끝에서 천천히 멈춘다
            float e = 1f - (1f - t) * (1f - t) * (1f - t);
            float r = p.shrink ? p.radius * Mathf.Sin(t * Mathf.PI) : p.radius * e;
            // 페이드는 smoothstep으로 끝에서 기울기가 0이 되게 해서 툭 끊기지 않게 한다
            float alpha = p.shrink ? 1f - Mathf.SmoothStep(0.35f, 1f, t) : 1f - Mathf.SmoothStep(0f, 1f, t);
            // 선두가 퍼지는 초반에 더 밝게 (1.5 → 1.9) 빛나고 식으면서 어두워진다
            float bright = 1.5f + 0.4f * (1f - t);
            Color tint = new Color(bright, bright, bright, alpha);
            p.go.transform.localScale = new Vector3(2f * r, 2f * r, 1f);
            p.go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // 땅에 눕혀 평면 고리로 보이게
            p.mpb.SetColor("_TintColor", tint);
            p.mpb.SetColor("_Color", tint);
            p.rend.SetPropertyBlock(p.mpb);

            if (t >= 1f)
            {
                RetirePing(p);
                pings.RemoveAt(i);
            }
        }
    }
}
