using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager에서 떼어 낸 스캔·채굴 묶음 (함수는 옮기기만 했다): 스캔 파동, 채굴 타격·도구,
// 캐기(Harvest), 광물 빛·빛 기둥·발광.
public partial class GameManager
{
    // ---------- 스캔 / 채굴 (행성 모드) ----------

    bool MineHeld => !upPanelOpen && (HbMineKeyHeld() || uiShotForceMine);   // 채굴은 좌클릭 (스페이스바는 점프). 새 UI에서는 설정에서 바꾼 키 (HbInput.cs)

    bool IsMining()
    {
        return MineHeld && TargetDeposit() != null;
    }

    // 탐사선 가까이의 채굴 가능한 매장지 (스캔되고, 고갈되지 않은 것)
    Deposit TargetDeposit()
    {
        Deposit best = null;
        float bestD = MineReach * Mathf.Max(1f, Balance.OreSize(3, state.Data.expedition) / 1.8f);
        foreach (var d in deposits)
        {
            if (!d.scanned) continue;
            float dd = Dist(probe.position, d.pos);
            if (dd < bestD)
            {
                bestD = dd;
                best = d;
            }
        }
        return best;
    }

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
                if (UseNewUi) HbUiKit.HomeboundUiBridge.OnScanFired();   // 새 UI: 화면 가장자리가 잠깐 어두워졌다 돌아온다
                else ShowFeedback("스캔 중...");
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
            if (scanFound > foundBefore)   // 한 프레임에 여러 개를 찾아도 한 번만
            {
                // 새 UI: 같은 발견음을 찾을수록 반음씩 올려 낸다 (원본 소리 대신, 한 프레임에 한 번인 것은 같다)
                if (UseNewUi) HbUiKit.HomeboundUiBridge.OnScanFound(foundPos + Vector3.up * 0.5f, scanFound);
                else Sfx.Play("scan_find", 1f);
            }
            if (scanT >= PingDuration)
            {
                scanActive = false;
                // 새 UI: 새로 찾은 수와 이미 보이던 수를 나눠 알린다 (광물이 보이는데 "근처에 자원이 없습니다"가 뜨던 문제)
                if (UseNewUi) HbUiKit.HomeboundUiBridge.OnScanSummary(scanFound, HbScanAlreadyVisible());
                else ShowFeedback(scanFound > 0 ? "스캔 완료: 자원 " + scanFound + "개 발견" : "스캔 완료: 근처에 자원이 없습니다");
                HbUiKit.HbAchievements.Report(AchOneScan, scanFound);   // 도전 과제 '눈 감고도' (최고 기록)
                TryFindHarmonyLog(scanFound);   // 2·3회차: 행성마다 하모니 호 기록 조각 하나 (HarmonyLogs.cs)
            }
        }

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

    // 곡갱이가 광물을 칠 때 짧게 번쩍이는 빛 (0.15초 뒤 사라진다)
    class HitFlash { public GameObject go; public Light light; public float age; public Transform flash; public MeshRenderer flashRend; public MaterialPropertyBlock flashMpb; }
    readonly List<HitFlash> hitFlashes = new List<HitFlash>();
    const float HitFlashTime = 0.15f;

    // 채굴 빛은 매번 만들지 않고 쓰고 난 것을 되돌려 쓴다 (오브젝트·Light 생성 비용 방지)
    readonly Stack<HitFlash> hitPool = new Stack<HitFlash>();

    void SpawnHitLight(Vector3 pos)
    {
        if (hitPool.Count > 0)
        {
            var pooled = hitPool.Pop();
            pooled.go.transform.position = pos;
            pooled.go.SetActive(true);
            pooled.light.intensity = 3f;
            pooled.age = 0f;
            UpdateHitFlashQuad(pooled, 0f);
            hitFlashes.Add(pooled);
            return;
        }
        var go = new GameObject("HitLight");
        go.transform.position = pos;
        var lt = go.AddComponent<Light>();
        lt.type = LightType.Point;
        lt.color = new Color(1f, 0.85f, 0.5f);
        lt.range = 4f;
        lt.intensity = 3f;
        lt.shadows = UnityEngine.LightShadows.None;
        var hf = new HitFlash { go = go, light = lt };
        // 타격 섬광: Flow로 만든 별빛 섬광 이미지를 카메라를 향한 사각형에 붙여 0.15초 동안 번쩍인다 (텍스처가 없으면 빛만)
        var fm = HitFlashMat;
        if (fm != null)
        {
            var fg = new GameObject("HitFlashQuad");
            fg.transform.SetParent(go.transform, false);
            fg.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            hf.flashRend = fg.AddComponent<MeshRenderer>();
            hf.flashRend.sharedMaterial = fm;
            hf.flashRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hf.flashRend.receiveShadows = false;
            hf.flashMpb = new MaterialPropertyBlock();
            hf.flash = fg.transform;
        }
        hitFlashes.Add(hf);
    }

    // 섬광 사각형: 처음 0.05초에 커지며 가장 밝고, 이후 줄어들며 사라진다. 광물 안에 묻히지 않게 카메라 쪽으로 0.45m 당긴다.
    void UpdateHitFlashQuad(HitFlash f, float t)
    {
        if (f.flash == null || cam == null) return;
        var ct = cam.transform;
        f.flash.position = f.go.transform.position + (ct.position - f.go.transform.position).normalized * 0.45f;
        f.flash.rotation = ct.rotation;
        float grow = t < 0.33f ? Mathf.Lerp(0.5f, 1.3f, t / 0.33f) : Mathf.Lerp(1.3f, 0.9f, (t - 0.33f) / 0.67f);
        f.flash.localScale = new Vector3(grow, grow, 1f);
        float a = 1f - t * t;
        f.flashMpb.SetColor("_TintColor", new Color(0.6f, 0.5f, 0.36f, 0.5f * a));
        f.flashRend.SetPropertyBlock(f.flashMpb);
    }

    void UpdateHitFlashes(float dt)
    {
        for (int i = hitFlashes.Count - 1; i >= 0; i--)
        {
            var f = hitFlashes[i];
            f.age += dt;
            float t = f.age / HitFlashTime;
            if (t >= 1f || f.light == null)
            {
                if (f.go != null && f.light != null) { f.go.SetActive(false); hitPool.Push(f); }   // 다시 쓰도록 되돌린다
                else if (f.go != null) Destroy(f.go);
                hitFlashes.RemoveAt(i);
                continue;
            }
            f.light.intensity = 3f * (1f - t);
            UpdateHitFlashQuad(f, t);
        }
    }
    // 곡갱이 휘두르기: 채굴 중에는 곡갱이가 보이고 0.5초마다 내리친다. 내리칠 때 불꽃이 튄다.
    // 채굴 팔 레벨에 맞는 도구로 바꾼다 (모델이 없으면 그 아래 단계 도구를 쓴다). announce: 강화로 바뀐 순간 알린다
    void RefreshMiningTool(bool announce)
    {
        if (toolTemplates == null || cam == null) return;
        int want = Balance.MiningToolAt(state.Level(Balance.Up.Mining));
        int t = want;
        while (t > 0 && toolTemplates[t] == null) t--;
        if (t == toolShown || toolTemplates[t] == null) return;
        bool wasActive = pickaxeInstance != null && pickaxeInstance.activeSelf;
        if (pickaxeInstance != null) Destroy(pickaxeInstance);
        pickaxeInstance = Instantiate(toolTemplates[t], cam.transform);
        pickaxeInstance.transform.localPosition = pickaxeBasePos;
        pickaxeInstance.transform.localRotation = Quaternion.Euler(pickaxeBaseRot);
        pickaxeInstance.SetActive(wasActive);
        if (Balance.MiningTools[t].drill)
        {
            pickaxeInstance.transform.localPosition = drillBasePos;
            pickaxeInstance.transform.localRotation = Quaternion.Euler(Balance.MiningTools[t].fixRot);
            pickaxeInstance.transform.localScale *= 0.8f;   // 드릴은 몸통이 커서 오른쪽 아래 조작 안내를 가렸다
        }
        bool upgraded = toolShown >= 0 && t > toolShown;
        toolShown = t;
        if (announce && upgraded)
        {
            string nm = Balance.MiningTools[t].name;
            ShowBigNotice("<size=30><color=#9fb4c8>새 채굴 도구</color></size>\n<size=46><color=#ffd76a><b>" + nm + "</b></color></size>", 3.5f);
            NovaEnqueue(t == Balance.MiningTools.Length - 1
                ? "채굴 드릴이에요. 녹슨 곡괭이로 시작했는데 여기까지 왔네요. 채굴 팔은 이걸로 끝까지 올렸어요."
                : nm + "로 바꿨어요. 채굴이 한결 빨라질 거예요.");
            Sfx.Play("fanfare");
        }
    }

    // 휘두르기 곡선 (p: 0~1, 0.5초 한 주기). 코사인처럼 부드럽게 오가면 타격이 밋밋하다.
    //  뒤로 살짝 젖혀 힘을 모으고 → 빠르게 가속해 내리찍고 → 맞은 자리에 잠깐 박혀 튕기고 → 다시 든다
    static float SwingCurve(float p)
    {
        if (p < 0.5f) return -0.12f * Mathf.SmoothStep(0f, 1f, p / 0.5f);           // 힘 모으기
        if (p < 0.66f) { float u = (p - 0.5f) / 0.16f; return -0.12f + 1.12f * u * u; } // 내리찍기 (가속)
        if (p < 0.78f) { float u = (p - 0.66f) / 0.12f; return 1f - 0.06f * Mathf.Sin(u * Mathf.PI); }   // 박힘 + 튕김
        return 1f - Mathf.SmoothStep(0f, 1f, (p - 0.78f) / 0.22f);                  // 다시 들기
    }

    // 좋은 도구일수록 타격이 세다 (0 = 낡은 곡괭이 … 4 = 드릴)
    float ToolPower => 1f + 0.22f * Mathf.Max(0, toolShown);
    float camPunch;   // 타격 순간 카메라가 아래로 튀었다 돌아오는 양 (0~1)

    void UpdatePickaxe(float dt)
    {
        RefreshMiningTool(toolBought);
        toolBought = false;
        if (pickaxeInstance == null) return;

        bool mining = IsMining() && state.CargoTotal < state.CargoCap;
        pickaxeInstance.SetActive(mining);
        if (!mining)
        {
            swingT = 0f;
            swingHit = false;
            return;
        }

        swingT += dt;
        float k = SwingCurve(Mathf.Repeat(swingT, 0.5f) / 0.5f);   // 0 = 들어 올림, 1 = 내리침 (0.5초에 한 번)

        var tr = pickaxeInstance.transform;
        var toolDef = Balance.MiningTools[Mathf.Max(0, toolShown)];
        Vector3 fix = toolDef.fixRot;
        if (toolDef.drill)
        {
            // 드릴: 휘두르지 않는다. 0.5초마다 앞으로 밀어 넣고(타격), 늘 잘게 떤다
            float jit = 0.006f;
            tr.localRotation = Quaternion.Euler(fix) * Quaternion.Euler(Random.Range(-1f, 1f) * 0.8f, 0f, Random.Range(-1f, 1f) * 0.8f);
            tr.localPosition = drillBasePos + new Vector3(Random.Range(-jit, jit), Random.Range(-jit, jit), 0.1f * k);
        }
        else
        {
        // 곡갱이의 얇은 면(Z)을 축으로 돌려, 날 끝이 아래로 호를 그리며 내려찍게 한다
        tr.localRotation = Quaternion.Euler(pickaxeBaseRot) * Quaternion.Euler(0f, 0f, Mathf.Lerp(-70f, 75f, k)) * Quaternion.Euler(fix);   // 145도 호, 날 끝이 아래로 오도록 방향을 뒤집음
        tr.localPosition = pickaxeBasePos + new Vector3(0f, 0f, 0.12f * k);
        }

        if (k > 0.95f && !swingHit)
        {
            swingHit = true;
            var target = TargetDeposit();
            if (target != null)
            {
                SpawnPing(target.pos + Vector3.up * 0.5f, 0.6f, true, 0.25f);   // 제미나이 검수: 노란 고리가 넓게 퍼져 시선을 흩뜨렸다 (1.2m·0.9초 → 0.6m·0.25초)
                SpawnHitLight(target.pos + Vector3.up * 0.5f);
                SpawnSparks(target);
                if (ToolPower > 1.4f) SpawnSparks(target);   // 좋은 도구는 불꽃도 한 번 더
                // 플라즈마·항성핵 곡괭이는 타격 순간 빛의 칼날을 긋는다 (드릴은 파고드는 손맛이라 제외)
                if (toolShown >= 2 && !toolDef.drill) VfxPop(VfxPlasmaTex, target.pos + Vector3.up * 0.5f, new Vector2(2.4f, 1.2f), 0.22f, new Color(0.8f, 0.9f, 1f, 1f));
                // 손맛: 카메라가 아래로 툭 튀고, 묵직한 바위 소리를 타격음 아래에 깐다 (드릴은 파고드는 소리)
                if (!HbShakeOff) camPunch = Mathf.Min(1f, 0.55f + 0.12f * Mathf.Max(0, toolShown));
                if (toolDef.drill) Sfx.Play("drill_hit", 1f, 0.06f);
                else Sfx.Play(Random.value < 0.5f ? "rock_impact" : "rock_impact_b", Mathf.Min(1f, 0.75f + 0.08f * toolShown), 0.07f);
                if (UseNewUi) HbMineHit(target);   // 새 UI: 광물 찌그러짐 + 약한 흔들림 + 칠수록 올라가는 타격음 (HbStaging.cs). 아래 두 줄을 대신한다
                else
                {
                    shakeT = 0.16f;
                    // 묵직하게 부서지는 소리와 짧게 깨지는 소리를 번갈아 써서 같은 소리 반복을 줄인다 (피치 흔들림도 크게)
                    Sfx.Play(Random.value < 0.5f ? "pick_hit" : "pick_hit_b", 1f, 0.08f);
                }
            }
            else Sfx.Play("pick_miss", 0.7f);
        }
        else if (k < 0.5f)
        {
            swingHit = false;
        }
    }

    // 가만히 서서 길게 누르면 채굴된다. 화물칸이 차면 멈춘다.
    void UpdateMining(float dt)
    {
        // 걸어 다니면서도 채굴된다. 자원 옆을 벗어나면 진행도가 천천히 줄어든다.
        var target = TargetDeposit();
        if (target == null || !MineHeld)
        {
            if (target != null) target.progress = Mathf.Max(0, target.progress - dt * 0.5f);
            return;
        }

        if (state.CargoTotal >= state.CargoCap)
        {
            if (!cargoFullWarned) { Sfx.Play("cargo_full"); HbUiKit.HbAchievements.Add(AchFullCargo); }   // 가득 찬 순간 한 번만
            cargoFullWarned = true;
            HbCargoBlocked();   // 새 UI: 화물 패널이 튕긴다 (HbStaging.cs)
            ShowFeedback(HbCargoFullMsg(state.IsBaseBuilt(planetIndex)));   // "화물칸이 가득 찼습니다. 기지로 돌아가 F로 제출하세요" (키 이름은 HbInput.cs)
            return;
        }
        cargoFullWarned = false;

        // 단계가 뒤로 갈수록 광석이 단단해서 같은 채굴 속도라도 오래 걸린다
        hbDirectTarget = target;   // 새 UI: 직접 캐던 광물이 깨지는 순간만 '마지막 타격'으로 친다 (광역 채굴로 함께 캐진 것은 조용히)
        MineStep(target, dt);
        hbDirectTarget = null;
        // 광역 채굴 버프: 범위 안의 다른 광물도 함께 캐진다
        if (AreaBuffActive)
        {
            areaTargets.Clear();
            foreach (var d in deposits)
                if (d != target && d.scanned && d.t != null && Dist(probe.position, d.pos) <= state.AreaRadius) areaTargets.Add(d);   // 스캔하지 않은(보이지 않는) 광물은 캐지 않는다
            foreach (var d in areaTargets)
            {
                if (state.CargoTotal >= state.CargoCap) break;
                MineStep(d, dt);
            }
        }
    }

    void MineStep(Deposit target, float dt)
    {
        target.progress += dt / (state.MineTime * OreHardness[Mathf.Clamp(target.ore, 0, OreHardness.Length - 1)]
                                 * Balance.RunHardnessAt(state.Data.expedition));
        // 캘수록 광물이 조금씩 줄어든다 (진행이 눈에 보이게)
        if (target.revealT < 0f && target.t != null && !HbSquashing(target))   // 새 UI: 타격으로 찌그러지는 0.12초 동안은 건드리지 않는다
            target.t.localScale = target.baseScale * (1f - 0.35f * Mathf.Clamp01(target.progress));
        if (target.progress >= 1f) Harvest(target);
    }

    void Harvest(Deposit d)
    {
        // 채굴량: 회차 기본 양 × (1 + 채굴 팔) × 채집 증폭 %. 화물칸이 차서 남겨 둔 광물이면 남은 양만
        double amount = d.remain > 0 ? d.remain : state.DepositAmount;
        // 화물칸에 다 들어가지 않으면 들어가는 만큼만 싣고 나머지는 광물에 남긴다.
        // 화물칸 용량이 실제 상한이라 HUD에 용량을 넘긴 숫자가 보이지 않는다.
        // (화물·용량·채굴량은 모두 정수라 빈자리가 있으면 1 이상이다)
        double room = System.Math.Floor(state.CargoCap - state.CargoTotal);
        if (room >= 1 && room < amount) { HarvestPart(d, room, amount); return; }
        state.AddCargo(d.ore, amount);
        state.AddMined(d.ore, amount);

        // 채굴한 매장지는 사라졌다가 Balance.DepositRegrowSeconds초 뒤 같은 자리에 다시 자란다 (인크리멘탈)
        state.MarkHarvested(d.index);
        ScheduleRegrow(d.index);
        deposits.Remove(d);
        // 광물이 채굴자 쪽으로 빨려 드는 빛줄기 (0.35초)
        if (probe != null)
        {
            var sg = new GameObject("Suck");
            var slr = sg.AddComponent<LineRenderer>();
            slr.useWorldSpace = true;
            slr.positionCount = 2;
            slr.sharedMaterial = BeamMat;   // Flow 빛줄기 텍스처 (없으면 LineMat)
            slr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            slr.SetPosition(0, d.pos + Vector3.up * 0.5f);
            slr.SetPosition(1, probe.position + Vector3.up * 0.6f);
            slr.startWidth = 0.14f;
            slr.endWidth = 0.02f;
            Color sc = OreGlow[Mathf.Clamp(d.ore, 0, OreGlow.Length - 1)];
            slr.startColor = new Color(sc.r, sc.g, sc.b, 0.9f);
            slr.endColor = new Color(sc.r, sc.g, sc.b, 0f);
            Destroy(sg, 0.35f);
        }
        SpawnOreShatter(d);   // 매장지가 부서지는 연출 (모델을 지우기 전에 재질과 크기를 읽는다)
        if (d.t != null) Destroy(d.t.gameObject);
        SaveSoon();
        Sfx.Harvest(d.ore);
        // 새 UI: 광물 위의 "+N"과 화물칸으로 날아가는 아이콘이 알림 카드를 대신한다 (수치를 올린 뒤에 부른다, HbStaging.cs)
        if (!HbHarvested(d, amount)) ShowFeedback("+" + Balance.Format(amount) + " " + Balance.OreName[d.ore] + " (화물)");
    }

    // 화물칸에 들어가는 만큼만 캔다 (Harvest). 광물은 남은 양만큼 작아져 그 자리에 남고, 다음에 캐면 남은 양만 나온다.
    // 채굴 기록(사라졌다 다시 자람)에는 남기지 않는다: 다 캐야 사라진다
    void HarvestPart(Deposit d, double take, double whole)
    {
        state.AddCargo(d.ore, take);
        state.AddMined(d.ore, take);
        d.remain = whole - take;
        d.progress = 0f;
        // MineStep이 baseScale을 기준으로 크기를 줄이므로 기준 크기를 줄여 둔다 (남은 양이 적을수록 작게)
        float left = Mathf.Clamp01((float)(d.remain / System.Math.Max(1.0, whole)));
        d.baseScale *= Mathf.Lerp(0.6f, 1f, left);
        if (d.t != null && d.revealT < 0f) d.t.localScale = d.baseScale;
        SaveSoon();
        Sfx.Harvest(d.ore);
        string note = "화물칸이 가득 차 " + Balance.OreName[d.ore] + " " + Balance.Format(d.remain) + "개는 광물에 남겨 두었습니다";
        if (!HbHarvested(d, take)) note = "+" + Balance.Format(take) + " " + Balance.OreName[d.ore] + " (화물)  ·  " + note;
        ShowFeedback(note);
        GameLog.Write("화물칸 가득: " + Balance.OreName[d.ore] + " " + take + " 싣고 " + d.remain + " 남김");
    }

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
