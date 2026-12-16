using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): 기지 건설·강화·제출, 탐사선 이동, 강화 연출, 채굴 불꽃
public partial class GameManager
{
    // ---------- 기지 ----------

    void BuildBase()
    {
        baseRoot = new GameObject("Base").transform;
        baseRoot.position = BaseGroundPivot();

        baseFallback = MakePrim(PrimitiveType.Cube, baseRoot, Vector3.zero, new Vector3(2f, 0.6f, 2f), new Color(0.45f, 0.48f, 0.55f), Quaternion.identity);

        // 기지 업그레이드마다 모듈 하나. 레벨 1이 되면 자라난다.
        AddModule(Balance.Up.Refine, PrimitiveType.Cube, new Vector3(1.4f, 0.6f, 0.4f), new Vector3(0.8f, 0.8f, 0.8f), new Color(0.9f, 0.6f, 0.3f));
        AddModule(Balance.Up.Drill, PrimitiveType.Cylinder, new Vector3(-1.5f, 0.9f, 1.3f), new Vector3(0.25f, 0.6f, 0.25f), new Color(0.9f, 0.4f, 0.4f));
        // 탐사선 업그레이드도 기지에 시각적으로 표시
        AddModule(Balance.Up.Engine, PrimitiveType.Cylinder, new Vector3(0, 1.3f, 0), new Vector3(0.15f, 0.7f, 0.15f), new Color(0.4f, 0.9f, 1f));
        AddModule(Balance.Up.Scanner, PrimitiveType.Cylinder, new Vector3(-1.2f, 1.0f, -0.8f), new Vector3(0.9f, 0.1f, 0.9f), new Color(0.6f, 1f, 0.8f));
        AddModule(Balance.Up.DeepScanner, PrimitiveType.Sphere, new Vector3(0f, 1.9f, 0f), new Vector3(0.5f, 0.5f, 0.5f), new Color(0.5f, 0.8f, 1f));
        AddModule(Balance.Up.Signal, PrimitiveType.Cylinder, new Vector3(0.9f, 1.4f, 1.4f), new Vector3(0.12f, 0.5f, 0.12f), new Color(0.9f, 0.5f, 1f));
        AddModule(Balance.Up.Mining, PrimitiveType.Cube, new Vector3(-1.7f, 0.5f, 0.6f), new Vector3(0.9f, 0.9f, 0.9f), new Color(1f, 0.75f, 0.2f), Quaternion.Euler(45, 45, 0));
        AddModule(Balance.Up.Cargo, PrimitiveType.Cube, new Vector3(1.6f, 0.7f, -0.9f), new Vector3(0.6f, 0.35f, 0.6f), new Color(0.4f, 1f, 0.6f));
    }

    void AddModule(Balance.Up up, PrimitiveType type, Vector3 pos, Vector3 scale, Color color, Quaternion? rot = null)
    {
        var go = MakePrim(type, baseRoot, pos, scale, color, rot ?? Quaternion.identity);
        go.transform.localScale = Vector3.zero;
        modules.Add(new Module { t = go.transform, full = scale, up = up });
    }

    void UpdateBase(float dt)
    {
        float targetScale = BaseTierScale(state.VisualTier(planetIndex));
        if (evolveT >= 0f)
        {
            // 기지 강화 연출 (BaseConstruction.cs): 옛 기지가 투명해지며 사라짐 → 비계가 서고 새 기지가 투명에서 불투명으로 나타남 → 완공 축포
            // 페이드 셰이더가 없으면 옛 기지가 땅속으로 접히고 새 기지가 땅에서 솟아난다
            evolveT += dt;
            float t = evolveT / EvolveShowTime;
            if (t < 0.16f)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.16f);
                if (!baseFading) BaseFadeBegin();
                if (baseFading) { BaseFadeSet(1f - k); baseKY = 1f; }
                else baseKY = Mathf.Lerp(1f, 0.02f, k);
            }
            else
            {
                if (evolveSwapPending)
                {
                    evolveSwapPending = false;
                    RefreshEvolveVisuals();
                    targetScale = BaseTierScale(state.VisualTier(planetIndex));
                    baseScaleCur = targetScale;
                    baseRoot.localScale = Vector3.one * targetScale;   // 새 모델을 다 자란 크기로 두고 재질을 바꾼다 (투명 0에서 시작)
                    BaseFadeBegin();
                    ConstructBegin();
                    Sfx.Play("build");
                    SpawnPing(BaseOrigin, BaseMaxR(planetIndex) * 1.4f);
                    baseScaleCur = targetScale;   // 새 모델 크기로 재서 밀어낸다 (이 구간은 어차피 매 프레임 targetScale로 맞춘다)
                    PushProbeClearOfBase();       // 새 모델이 탐사선 코앞까지 커졌으면 벽에서 떨어진 자리로 물러난다
                    HbEvolveSwapped();   // 새 UI: 모델이 바뀌는 순간의 고리·축포·약한 흔들림, 새 항로 알림 (HbStaging.cs)
                    evolveDonePop = false;
                }
                float b = Mathf.Clamp01((t - 0.22f) / 0.62f);
                float sb = b * b * (3f - 2f * b);
                if (baseFading) { BaseFadeSet(sb); baseKY = 1f; }   // 크기는 그대로, 투명도만 0 → 1
                else baseKY = Mathf.Lerp(0.02f, 1f, sb);
                float cage = Mathf.Clamp01((t - 0.16f) / 0.06f) * (1f - Mathf.Clamp01((t - 0.86f) / 0.12f));
                float weld = (t > 0.22f && t < 0.86f) ? 1f : 0f;
                ConstructUpdate(Mathf.Lerp(0.02f, 1f, sb), cage, weld);   // 홀로그램 판·용접 높이는 아래에서 위로
                if (!evolveDonePop && t >= 0.86f)
                {
                    // 완공: 큰 축포 + 섬광 + 퍼지는 고리
                    evolveDonePop = true;
                    BaseFadeEnd();   // 다 나타났다: 섬광과 함께 원래 재질로 돌린다 (반투명 재질은 그림자를 받지 못해, 바꾸는 순간 자기 그림자가 돌아오는 것을 섬광으로 가린다)
                    EvolveBurst(170);
                    EvolveFlash();
                    SpawnPing(BaseOrigin, BaseMaxR(planetIndex) * 2.6f);
                    VfxPop(VfxPillarTex, BaseOrigin, new Vector2(4f, 9f), 1.4f, Color.white, false, 2f);
                }
            }
            if (t >= 1f) { evolveT = -1f; ConstructEnd(); }
            baseScaleCur = targetScale;
        }
        else if (buildGrowT >= 0f)
        {
            // 기지를 처음 세울 때도 같은 건설 연출: 비계 안에서 투명(0)에서 불투명(1)으로 나타난다 (페이드 셰이더가 없으면 바닥부터 차오른다)
            buildGrowT += dt;
            float t = Mathf.Clamp01(buildGrowT / BuildGrowTime);
            float b = Mathf.Clamp01((t - 0.08f) / 0.8f);
            float sb = b * b * (3f - 2f * b);
            if (!baseFading) BaseFadeBegin();   // TryBuildBase에서 시작한 페이드를 강화 연출이 끝내 버렸으면 다시 (셰이더가 없으면 바로 false)
            if (baseFading) { BaseFadeSet(sb); baseKY = 1f; }
            else baseKY = Mathf.Lerp(0.02f, 1f, sb);
            ConstructUpdate(Mathf.Lerp(0.02f, 1f, sb), Mathf.Clamp01(t / 0.08f) * (1f - Mathf.Clamp01((t - 0.88f) / 0.12f)), t > 0.08f && t < 0.88f ? 1f : 0f);
            baseScaleCur = targetScale;
            if (t >= 1f) { buildGrowT = -1f; ConstructEnd(); EvolveBurst(90); EvolveFlash(); }
        }
        else
        {
            baseScaleCur = Mathf.Lerp(baseScaleCur, targetScale, dt * 3f);
            baseKY = 1f;
        }
        baseRoot.localScale = new Vector3(baseScaleCur, baseScaleCur * baseKY, baseScaleCur);
        UpdateEvolveFlash(dt);

        // 기지가 커지면서 탐사선을 삼키지 않게: 충돌 반경 안에 있으면 바깥으로 밀어낸다
        if (probe != null && mode == Mode.Planet && state.IsBaseBuilt(planetIndex))
        {
            // 강화로 모델이 바뀌어 발자국 안에 서게 돼도 밀어낸다 (BaseFootprint.cs). 평소 걸음은 Blocked()가 막아 여기 걸리지 않는다
            Vector2 flat = new Vector2(probe.position.x - BaseOrigin.x, probe.position.z - BaseOrigin.z);
            float d = flat.magnitude;
            float minR = Mathf.Max(d, BaseCollideR + 0.6f);
            Vector2 dir = flat.sqrMagnitude > 0.01f ? flat.normalized : Vector2.right;
            if (BaseFootBlocks(probe.position.x, probe.position.z)) minR = Mathf.Max(minR, BaseExitDist(dir, d) + 0.3f);
            if (minR > d + 0.001f)
            {
                Vector2 outP = dir * minR;
                probe.position = new Vector3(outP.x, Mathf.Max(probe.position.y, SurfaceY(outP.x, outP.y) + 0.5f), outP.y);
            }
        }

        foreach (var m in modules)
        {
            // 단계별 기지 모델이 있으면 절차적 모듈은 숨긴다
            m.t.gameObject.SetActive(baseInstance == null);
            bool on = state.Level(m.up) >= 1;
            Vector3 target = on ? m.full : Vector3.zero;
            m.t.localScale = Vector3.MoveTowards(m.t.localScale, target, dt * 3f);
        }
    }

    bool AtBase() => state.IsBaseBuilt(planetIndex) && Dist(probe.position, BaseOrigin) <= BaseReach;

    void TryBuildBase()
    {
        if (state.IsBaseBuilt(planetIndex))
        {
            ShowFeedback("이 행성에는 이미 탐사기지가 있습니다");
            return;
        }
        if (Dist(probe.position, BaseOrigin) > BaseReach)
        {
            ShowFeedback("중앙(착륙 지점) 근처에서 기지를 세울 수 있습니다");
            return;
        }
        int ore = Balance.Planets[planetIndex].ore;
        if (!state.TryBuildBase(planetIndex))
        {
            ShowFeedback("기지 건설에는 화물에 " + Balance.OreName[ore] + " " + Balance.BaseBuildCost + "개가 필요합니다");
            Sfx.Play("fail");
            return;
        }
        Sfx.Play("build");
        if (state.BaseCount >= Balance.Planets.Length) HbUiKit.HbAchievements.Unlock(AchBases);
        RefreshBase();
        // 비계 안에서 투명(0)에서 불투명(1)으로 나타난다 (BaseConstruction.cs).
        // 페이드 셰이더를 못 쓰면 바닥부터 차오른다
        baseScaleCur = BaseTierScale(state.VisualTier(planetIndex));
        baseKY = 1f;
        baseRoot.localScale = Vector3.one * baseScaleCur;
        if (!BaseFadeBegin())
        {
            baseKY = 0.02f;
            baseRoot.localScale = new Vector3(baseScaleCur, baseScaleCur * baseKY, baseScaleCur);
        }
        ConstructBegin();
        buildGrowT = 0f;
        SpawnPing(BaseOrigin, BaseMaxR(planetIndex) * 1.6f);
        PushProbeClearOfBase();   // 기지가 세워질 자리나 바로 옆에 서 있었다면 벽에서 떨어진 자리(제출 거리 안)로 물러난다
        HbBaseBuilt();   // 새 UI: 카메라가 기지 쪽을 잠깐 돌아본다 (등 뒤에서 지어져 보이지 않던 문제, HbStaging.cs)
        state.Save();
        ShowFeedback("기지 건설 완료!  기지에서 " + KeyWith(KeyInteract, "F", "로", "로") + " 제출·강화 · 강화는 ↑↓로 고르고 Enter");
    }

    // 기지를 세우거나 강화로 모델이 바뀐 순간에 부른다. 탐사선이 기지 발자국 안이거나 너무 가까우면 바깥으로 밀어낸다:
    // 발자국 바깥 + 2m, 다가가는 거리(BaseApproachR: 발자국 가장 바깥 + 여유), 가장 큰 기지 반경 + 2.5m 가운데 먼 쪽.
    // 곧바로 제출·강화할 수 있게 제출 거리(BaseReach) 안에 둔다.
    // 발자국 안에 있을 때만 밀면, 큰 기지(3단계부터)를 9m쯤에서 지을 때 벽에서 1m 남짓 떨어진 채로 남아
    // 완공 순간 화면이 기둥·통로로 꽉 찬다. 그래서 정문에서 몇 m 떨어진 자리에 세운다.
    // 큰 기지는 그래도 화면을 많이 채운다: 다 보이려면 15m 넘게 떨어져야 하는데, 그러면 제출 거리 밖이라 F를 누르기 전에 다시 걸어와야 한다
    void PushProbeClearOfBase()
    {
        if (probe == null || !state.IsBaseBuilt(planetIndex)) return;
        Vector2 flat = new Vector2(probe.position.x - BaseOrigin.x, probe.position.z - BaseOrigin.z);
        Vector2 dir = flat.sqrMagnitude > 0.01f ? flat.normalized : Vector2.right;
        float r = flat.magnitude;
        float exit = BaseExitDist(dir, r);
        float want = Mathf.Max(BaseApproachR, BaseMaxR(planetIndex) + 2.5f);
        if (r >= want - 0.01f && exit <= r + 0.01f) return;   // 이미 충분히 떨어져 있다
        float d = Mathf.Min(Mathf.Max(exit + 2f, want), BaseReach - 0.3f);
        d = BaseExitDist(dir, d);   // 그 자리에 기지 날개가 또 있으면 더 바깥으로
        Vector2 outP = new Vector2(BaseOrigin.x, BaseOrigin.z) + dir * d;
        probe.position = new Vector3(outP.x, SurfaceY(outP.x, outP.y) + 0.5f, outP.y);
    }

    void SubmitCargo()
    {
        if (state.CargoTotal <= 0)
        {
            ShowFeedback("제출할 화물이 없습니다");
            Sfx.Play("fail");
            return;
        }
        Sfx.Play("submit");
        EvolveBurst(10);   // 제출하면 기지 위에서 짧게 반짝인다
        SpawnPing(BaseOrigin, BaseMaxR(planetIndex) * 0.8f);
        VfxPop(VfxOrbTex, BaseOrigin + Vector3.up * 1.2f, new Vector2(2.2f, 2.2f), 0.9f, Color.white, false, 2.5f);   // 제출: 에너지 구체가 떠오른다
        HbSubmitBegin();   // 새 UI: 광물별 제출량을 알 수 있게 창고 값을 적어 둔다 (Submit은 합계만 돌려준다)
        double got = state.Submit();
        state.Save();
        HbSubmitEnd(true);   // 새 UI: 창고에 들어간 광물이 보유량 숫자로 날아간다 (수치를 올린 뒤, HbStaging.cs)
        ShowFeedback("기지 제출 +" + Balance.Format(got) + " (창고에 보관)");
    }

    void TeleportTo(int p)
    {
        if (mode == Mode.Planet && planetIndex == p) return;
        if (!state.IsPlanetUnlocked(p))
        {
            ShowFeedback("다음 행성은 '다음 기지/탐사선 강화' Lv " + p + " 이상이면 열립니다 (기지에서 강화)");
            Sfx.Play("fail");
            return;
        }
        if (!traveling) StartCoroutine(TravelTo(p));   // 우주선 비행 연출 뒤 착륙
    }

    // 기지 상태에 맞춰 이 행성의 탐사기지 모델을 보인다 (세우지 않았으면 숨김)
    void RefreshBase()
    {
        bool built = state.IsBaseBuilt(planetIndex);
        baseRoot.gameObject.SetActive(built);
        baseRoot.position = BaseGroundPivot();
        Sfx.AttachBaseHum(baseRoot);   // 기지 기계음 (처음 한 번만 단다. 기지가 꺼져 있으면 소리도 꺼진다)

        if (baseInstance != null)
        {
            // Destroy는 프레임 끝에 지운다. 지금 꺼 두어야 같은 프레임의 투명도 페이드(BaseFadeBegin)가 옛 모델의 렌더러·그림자 판을 줍지 않는다
            baseInstance.SetActive(false);
            Destroy(baseInstance);
        }
        baseInstance = null;
        baseFootCur = null;
        var t = TierTemplate(baseTemplates, state.VisualTier(planetIndex));
        if (built && t != null)
        {
            baseInstance = Instantiate(t);
            SharpenModelTextures(baseInstance);   // 흐릿함 해결 (BaseSharpness.cs)
            baseInstance.SetActive(true);
            baseInstance.transform.SetParent(baseRoot, false);
            // 바닥 높이는 스케일 1 기준으로 잰다 (지금 스케일이 0.05나 0.12여도 묻히지 않게). 끝나면 원래 스케일로 되돌린다.
            var keepScale = baseRoot.localScale;
            baseRoot.localScale = Vector3.one;
            PlaceBottomOnGround(baseInstance, 0f, 0f, BaseLift);
            // 모델 맨 아래의 가는 다리·지지대 끝만 땅에 닿고 몸체가 떠 보이던 문제: 몸체 바닥(정점 하위 3% 높이)까지 땅에 묻는다
            int bt = ClampTier(state.VisualTier(planetIndex));
            var rs = baseInstance.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                Bounds bb = rs[0].bounds;
                foreach (var r in rs) bb.Encapsulate(r.bounds);
                baseInstance.transform.position += Vector3.down * (bb.size.y * BaseSinkFrac[Mathf.Min(bt, BaseSinkFrac.Length - 1)]);
            }
            BaseFootUse(bt, baseInstance);   // 충돌용 발자국: 단계마다 처음 한 번만 잰다 (BaseFootprint.cs)
            // 접지 그림자는 다 자란 크기(목표 배율)에서 잰다: 강화 연출 중(0.12배)에 재면 기지가 다시 커질 때 그림자가 약 8배로 부풀었다
            baseRoot.localScale = Vector3.one * BaseTierScale(state.VisualTier(planetIndex));
            AddBlobShadow(baseInstance.transform, BaseMaxR(planetIndex) * 1.1f);   // (MapFill.cs)
            baseRoot.localScale = keepScale;
        }
        if (baseFallback != null) baseFallback.SetActive(baseInstance == null);
        // 건설 연출 중(투명도 페이드)에 모델을 새로 만들었으면 새 모델도 지금 투명도로 이어 간다 (불투명하게 튀지 않게)
        if (baseFading)
        {
            float a = baseFadeA;
            if (BaseFadeBegin()) BaseFadeSet(a);
        }
    }

    GameObject parkedProbe;      // 착륙 지점에 세워 둔 탐사선
    int parkedObstacle = -1;     // 그 탐사선의 장애물 번호 (강화로 모습이 바뀔 때 지우고 다시 넣는다)

    // 다음 기지/탐사선 강화: 이 행성의 기지와 세워 둔 탐사선을 새 단계 모습으로 바꾼다
    void RefreshEvolveVisuals()
    {
        RefreshBase();
        if (parkedProbe != null)
        {
            if (parkedObstacle >= 0 && parkedObstacle < obstacles.Count) obstacles.RemoveAt(parkedObstacle);
            Destroy(parkedProbe);
        }
        SpawnParkedProbe(planetIndex);
    }

    void BuildProbe()
    {
        probe = new GameObject("Probe").transform;
        probe.position = new Vector3(6f, 0.5f, 0f);
        probe.rotation = Quaternion.Euler(0, yaw, 0);
    }

    Vector3 Forward => Quaternion.Euler(0, yaw, 0) * Vector3.forward;
    Vector3 Right => Quaternion.Euler(0, yaw, 0) * Vector3.right;

    // 점프: 스페이스바. 땅 위에서만 뛰고, 중력으로 내려온다 (probeJumpY는 땅에서 띄운 높이)
    float probeJumpY, probeJumpVel;
    const float ProbeJumpSpeed = 6f, ProbeGravity = 13f;
    float probeAirT;                       // 땅에서 뜬 뒤 흐른 시간 (0이면 땅 위)
    const float JumpLandMinAir = 0.15f;    // 이보다 짧게 떠 있었으면 착지 소리를 내지 않는다

    int moveSlideSide;   // 장애물을 정면으로 밀 때 비켜 가는 쪽 (+1/-1). 같은 쪽을 계속 써서 좌우로 떨지 않게

    // 막힌 걸음을 벽을 따라 미끄러지게 바꾼다. 예전에는 x 또는 z 축으로만 미끄러져, 상자를 거의 정면으로 밀면 그 자리에 섰다
    // (기지 쪽으로 똑바로 걸으면 매장지의 22~49%에서 멈췄다. 7차 3번, ReturnPathCheck.cs로 측정).
    // 축 미끄러짐이 걸음의 40%도 못 가면 진행 방향을 30·60·90도 틀어 장애물 옆을 따라 간다 (90도 = 벽과 나란히. 뒤로 가는 방향은 쓰지 않는다).
    // 기지 쪽으로 똑바로 걸을 때 멈추는 매장지: 암석 156 → 59, 얼음 97 → 58, 용암 244 → 130 (배치 덤프로 모의, 7차 3번).
    // 남는 것은 상자 두 개가 겹친 'ㄱ'자 안쪽 구석이라 뒤로 돌아 나와야 한다: 귀환 화살표가 그 길을 가리킨다 (ReturnFlow.cs)
    Vector3 SlideMove(Vector3 cur, Vector3 p, ref int side)
    {
        if (!Blocked(p.x, p.z) || Blocked(cur.x, cur.z)) return p;
        Vector3 d = new Vector3(p.x - cur.x, 0f, p.z - cur.z);
        float len = d.magnitude;
        Vector3 best = cur;
        float gain = 0f;
        if (!Blocked(p.x, cur.z)) { best = new Vector3(p.x, cur.y, cur.z); gain = Mathf.Abs(d.x); }
        if (!Blocked(cur.x, p.z) && Mathf.Abs(d.z) > gain) { best = new Vector3(cur.x, cur.y, p.z); gain = Mathf.Abs(d.z); }
        if (gain >= len * 0.4f || len < 1e-5f) return best;
        if (side == 0) side = 1;
        for (int a = 30; a <= 90; a += 30)
            for (int k = 0; k < 2; k++)
            {
                int sgn = k == 0 ? side : -side;
                Vector3 rd = Quaternion.Euler(0f, sgn * a, 0f) * d;
                Vector3 c = new Vector3(cur.x + rd.x, cur.y, cur.z + rd.z);
                if (Blocked(c.x, c.z)) continue;
                side = sgn;
                return c;
            }
        return best;
    }

    void MoveProbe(float dt, float half)
    {
        Vector2 input = MoveKeys();   // 예전 UI: WASD. 새 UI: 설정에서 바꾼 이동 키 (HbInput.cs)
        if (HbLookBusy) input = Vector2.zero;   // 새 UI: 카메라가 기지를 돌아보는 동안(약 1초)은 이동 입력도 쉰다 (시점이 도는 중에 방향이 틀어지지 않게)
        if (input.sqrMagnitude > 1f) input.Normalize();

        Vector3 targetVel = (Right * input.x + Forward * input.y) * (state.MoveSpeed * HazardSpeedMul);   // 눈보라 속에서는 느려진다
        probeVel = Vector3.Lerp(probeVel, targetVel, dt * 6f);

        Vector3 cur = probe.position;
        Vector3 p = cur + probeVel * dt;
        // 원형 땅의 가장자리 안에서만 움직인다
        Vector2 flat = new Vector2(p.x, p.z);
        if (flat.magnitude > half) flat = flat.normalized * half;
        p.x = flat.x;
        p.z = flat.y;

        // 바위·소품·기지 안으로 들어갈 수 없다. 막히면 벽을 따라 미끄러진다 (SlideMove).
        // 이미 막힌 곳에 서 있으면(텔레포트 직후 기지 안 등) 빠져나올 수 있게 막지 않는다
        p = SlideMove(cur, p, ref moveSlideSide);
        if (KeyDown(KeyJump, KeyCode.Space) && probeJumpY <= 0f && !upPanelOpen) { probeJumpVel = ProbeJumpSpeed; Sfx.Play("jump"); }
        probeJumpVel -= ProbeGravity * dt;
        probeJumpY += probeJumpVel * dt;
        if (probeJumpY <= 0f)
        {
            // 착지: 잠깐 떴다 내려온 경우(0.15초 미만)는 조용히. 착지하면 다음 발소리는 한 걸음 뒤부터
            if (probeAirT >= JumpLandMinAir) { Sfx.Play("jump_land"); stepDist = 0f; }
            probeAirT = 0f;
            probeJumpY = 0f; probeJumpVel = 0f;
        }
        else probeAirT += dt;
        p.y = SurfaceY(p.x, p.z) + 0.5f + probeJumpY;
        // 발걸음 소리: 1.6m마다 한 번. 공중에 떠 있는 동안은 내지 않는다
        if (probeJumpY <= 0f) stepDist += new Vector2(p.x - cur.x, p.z - cur.z).magnitude;
        if (stepDist >= 1.6f)
        {
            stepDist = 0f;
            Sfx.Step(planetIndex);
        }
        probe.position = p;
        probe.rotation = Quaternion.Euler(0, yaw, 0);
    }

    // 기지 강화 축포: 기지 지붕에서 여러 색 불꽃이 하늘로 터져 오르고 천천히 떨어진다 (파티클 하나를 재사용)
    ParticleSystem evolveBurst;
    Light evolveLight;

    void EvolveBurst(int count)
    {
        if (evolveBurst == null)
        {
            var go = new GameObject("EvolveBurst");
            evolveBurst = go.AddComponent<ParticleSystem>();
            evolveBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = evolveBurst.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 17f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            main.gravityModifier = 0.6f;
            main.maxParticles = 800;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.85f, 0.3f), 0f), new GradientColorKey(new Color(0.4f, 0.9f, 1f), 0.33f),
                              new GradientColorKey(new Color(1f, 0.45f, 0.75f), 0.66f), new GradientColorKey(new Color(0.75f, 0.5f, 1f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            var sc = new ParticleSystem.MinMaxGradient(g);
            sc.mode = ParticleSystemGradientMode.RandomColor;
            main.startColor = sc;
            var emission = evolveBurst.emission;
            emission.enabled = false;
            var shape = evolveBurst.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 1.5f;
            var col = evolveBurst.colorOverLifetime;
            col.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = fade;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = SparkMat();
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        float roof = BaseTierDiameter[ClampTier(state.VisualTier(planetIndex))] * 0.55f;
        evolveBurst.transform.position = BaseOrigin + Vector3.up * roof;
        evolveBurst.transform.rotation = Quaternion.LookRotation(Vector3.up);   // 원뿔이 하늘을 향한다
        evolveBurst.Emit(count);
    }

    // 새 모습이 나타나는 순간의 섬광: 기지 위에 밝은 빛이 번쩍이고 금방 사그라든다
    void EvolveFlash()
    {
        if (evolveLight == null)
        {
            var go = new GameObject("EvolveFlash");
            evolveLight = go.AddComponent<Light>();
            evolveLight.type = LightType.Point;
            evolveLight.color = new Color(1f, 0.88f, 0.55f);
            evolveLight.range = 35f;
            evolveLight.shadows = LightShadows.None;
        }
        evolveLight.transform.position = BaseOrigin + Vector3.up * 6f;
        evolveLight.intensity = 7f;
        evolveLight.enabled = true;
    }

    void UpdateEvolveFlash(float dt)
    {
        if (evolveLight == null || !evolveLight.enabled) return;
        evolveLight.intensity = Mathf.MoveTowards(evolveLight.intensity, 0f, dt * 7f);
        if (evolveLight.intensity <= 0f) evolveLight.enabled = false;
    }

    // 곡갱이 타격 불꽃: 파티클 하나를 재사용해 맞은 자리에서 터뜨린다
    void SpawnSparks(Deposit d)
    {
        if (sparks == null)
        {
            var go = new GameObject("Sparks");
            sparks = go.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            main.gravityModifier = 1.2f;
            main.maxParticles = 200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = sparks.emission;
            emission.enabled = false;
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.15f;
            var col = sparks.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            // 색은 광물 색(시작 색)을 그대로 두고 흐려지기만 한다. 흰색으로 바꾸면 어느 광물이든 하얗게 번쩍인다
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0.45f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = SparkMat();
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Vector3 toCam = (cam.transform.position - d.pos);
        toCam.y = 0f;
        sparks.transform.position = d.pos + Vector3.up * 0.6f + toCam.normalized * HbSparkTowardCam;
        sparks.transform.rotation = Quaternion.LookRotation(Vector3.up);
        var mainM = sparks.main;
        Color oc = OreGlow[Mathf.Clamp(d.ore, 0, OreGlow.Length - 1)];
        // 캐는 광물 색의 반투명 불꽃 (흰색이 섞이면 너무 밝았다)
        mainM.startColor = new ParticleSystem.MinMaxGradient(new Color(oc.r, oc.g, oc.b, 0.85f), Color.Lerp(oc, Color.white, 0.15f) * new Color(1f, 1f, 1f, 0.7f));
        // 새 UI: 가까이서 캘 때 불꽃이 카메라를 덮지 않게 카메라 반대쪽 위로 튀게 하고 수를 줄인다 (HbStaging.cs)
        sparks.Emit(HbDebrisAim(sparks, d.pos, 18));
    }

    // 신호 수신기: 신호 범위 안의 가장 가까운 미발견 자원의 방향과 거리
    string SignalText()
    {
        return AreaBuffText();
    }
}
