using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.World.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): 지형 소품·장식·고유 소품·세워 둔 탐사선 배치, 땅에 붙이기.
public partial class GameManager
{
    // 지형 소품(랜드마크): 바위 근처에 흩어 놓는다. 매장지는 이 근처에 생긴다.
    // 기지 시야 목표: 기지 너머 약 50m에 고정 2개 (기지에서 보이는 "저기로 가 보자" 목표). 나머지 12개는 무작위.
    static readonly Vector2[] LandmarkFixedSpots = { new Vector2(-50f, 0f), new Vector2(-45f, 26f) };

    void SpawnLandmarks(Balance.PlanetDef def, int p, System.Random rng, List<Vector3> rockPos)
    {
        var t = propTemplates[p];
        if (t == null) return;
        int landmarkCount = Mathf.RoundToInt(14 * def.ObjCount);   // 행성별 개수 배율 (얼음 행성은 적게)
        for (int i = 0; i < landmarkCount; i++)
        {
            Vector3 pos = i < LandmarkFixedSpots.Length ? FixedLandmarkPoint(LandmarkFixedSpots[i]) : SeededGroundPoint(rng, def.half - 10f, 22f);
            // 무작위 랜드마크는 다른 장애물과 겹치면 자리를 다시 고른다 (관통 방지)
            if (i >= LandmarkFixedSpots.Length)
                for (int tr = 0; tr < 12 && !ClearOfObstacles(pos); tr++) pos = SeededGroundPoint(rng, def.half - 10f, 22f);
            float rot = (float)(rng.NextDouble() * 360.0);
            var go = Instantiate(t);
            go.SetActive(true);
            go.transform.SetParent(planetRoot, false);
            go.transform.rotation = Quaternion.Euler(0, rot, 0);
            if (def.objSizeMax > 0f) go.transform.localScale = t.transform.localScale * ObjRandomSize(def, rng);   // 행성별 크기 편차 (얼음 행성)
            PlaceBottomOnGround(go, pos.x, pos.z, SinkDepth);
            AddObstacle(go);
            rockPos.Add(pos);
        }
    }

    // 랜드마크·장식 하나의 무작위 크기 배율. 범위의 로그 공간에서 고르게 뽑아 작은 것과 큰 것이 비슷한 비율로 나온다.
    static float ObjRandomSize(Balance.PlanetDef def, System.Random rng)
    {
        float lo = Mathf.Max(0.05f, def.objSizeMin), hi = Mathf.Max(lo, def.objSizeMax);
        return Mathf.Exp(Mathf.Lerp(Mathf.Log(lo), Mathf.Log(hi), (float)rng.NextDouble()));
    }

    // 고정 랜드마크 자리: 바위에 막히면 바깥으로 4%씩 밀어 빈 자리를 찾는다 (최대 8번)
    Vector3 FixedLandmarkPoint(Vector2 s)
    {
        Vector3 pos = Vector3.zero;
        for (int k = 0; k < 8; k++)
        {
            float f = 1f + 0.04f * k;
            float x = s.x * f, z = s.y * f;
            pos = new Vector3(x, SurfaceY(x, z), z);
            if (ClearOfObstacles(pos)) break;
        }
        return pos;
    }

    // 콘셉트 장식 2종 (예: 암석 = 버려진 굴착기·바위 무더기, 얼음 = 얼음 첨탑·얼음 간헐천).
    // 착륙 지점 주변(16m)은 비우고 바깥쪽을 빽빽하게 채운다. 통과할 수 없고, 광물은 그 옆에 생긴다.
    void SpawnDecor(Balance.PlanetDef def, int p, System.Random rng, List<Vector3> rockPos)
    {
        var ts = decorTemplates[p];
        if (ts == null) return;
        int[] counts = { 14, 22 };   // 큰 장식은 조금, 작은 장식은 많이. 바위와 같은 군집에 뭉친다
        for (int k = 0; k < ts.Length; k++)
        {
            var t = ts[k];
            if (t == null) continue;
            int n = Mathf.RoundToInt(counts[k] * def.ObjCount);   // 행성별 개수 배율
            for (int i = 0; i < n; i++)
            {
                Vector3 pos = ClusterPoint(rng, 14f, def.half - 4f, 24f);   // 기지 주변 시야는 비워 둔다
                if (!ClearOfObstacles(pos)) continue;   // 다른 장식과 겹치지 않게
                float rot = (float)(rng.NextDouble() * 360.0);
                float s = def.objSizeMax > 0f ? ObjRandomSize(def, rng) : (float)(0.7 + rng.NextDouble() * 0.7);   // 행성별 크기 편차가 있으면 그 범위로
                var go = Instantiate(t);
                go.SetActive(true);
                go.transform.SetParent(planetRoot, false);
                go.transform.localScale = t.transform.localScale * s;
                go.transform.rotation = Quaternion.Euler(0, rot, 0);
                PlaceBottomOnGround(go, pos.x, pos.z, -0.3f);
                AddObstacle(go);
                rockPos.Add(pos);
                decorSpawned.Add((k, go.transform));   // 행성 특수효과가 쓴다: 결정 발광, 용암 분출구 (PlanetFx.cs)
            }
        }
    }

    // 행성 고유 대형 소품 1개: 기지(최대 반경)와 착륙 지점, 튜토리얼 광물 링에서 떨어진 바깥쪽에 놓는다.
    // 막히면 바깥으로 밀어 빈 자리를 찾는다. 광물은 이 소품 주변을 피해 생긴다.
    void SpawnHeroProp(Balance.PlanetDef def, int p, List<Vector3> rockPos)
    {
        var t = heroTemplates[p];
        if (t == null) return;
        float a = HeroAngle[p] * Mathf.Deg2Rad;
        Vector3 pos = Vector3.zero;
        for (int k = 0; k < 8; k++)
        {
            float r = def.half * 0.3f + k * 3f;   // 맵 중심에서 약 0.3 반경 바깥쪽부터 시작
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            pos = new Vector3(x, SurfaceY(x, z), z);
            if (ClearOfObstacles(pos) && Mathf.Sqrt(x * x + z * z) > BaseMaxR(p) + 12f) break;
        }
        var go = Instantiate(t);
        go.SetActive(true);
        go.transform.SetParent(planetRoot, false);
        PlaceBottomOnGround(go, pos.x, pos.z, SinkDepth);
        AddObstacle(go);
        rockPos.Add(pos);
    }

    // 착륙 지점 앞에 세워 둔 탐사선: 행성마다 단계에 맞는 모습이다
    void SpawnParkedProbe(int p)
    {
        parkedProbe = null;
        parkedObstacle = -1;
        var t = TierTemplate(probeTemplates, state.ProbeTier);
        if (t == null) return;
        var go = Instantiate(t);
        go.SetActive(true);
        go.transform.SetParent(planetRoot, false);
        int pt = Mathf.Min(state.ProbeTier, ProbeYawFix.Length - 1);
        // 4단계 이후 모델은 기수 방향이 제각각이라, 용암 행성(3단계 모델) 기준 방향에 맞춰 단계별 보정을 더한다
        float yawAdj = pt > 3 ? ProbeYawFix[pt] - ProbeYawFix[3] : 0f;
        go.transform.rotation = Quaternion.Euler(0, ParkedProbeYaw + yawAdj, 0);
        // 자리는 실제 모델 크기로 잡는다: 모델은 강화 단계(ProbeTier)에 따라 커진다. 행성 번호의 크기(ProbeSize[p])로 잡으면
        // 강화한 탐사선이 기지 쪽으로 파고들고 카메라가 모델 안에 들어가 화면 아래가 회색으로 막힌다
        PlaceBottomOnGround(go, 0f, 0f, ProbeLift);
        float halfZ = ParkedHalfDepth(go);
        PlaceBottomOnGround(go, 0f, -(BaseMaxR(p) + halfZ + 2f), ProbeLift);   // 다 큰 기지와 2m 띄운다
        parkedProbe = go;
        parkedBounds = RendererBounds(go);
        int before = obstacles.Count;
        AddObstacle(go);   // 세워 둔 탐사선도 통과할 수 없고, 광물이 그 자리에 생기지 않는다
        parkedObstacle = obstacles.Count > before ? before : -1;
        // 접지 그림자: 실제 모델 크기로 (강화한 큰 탐사선 밑에도 맞는 크기로) (MapFill.cs)
        AddBlobShadow(go.transform, Mathf.Max(parkedBounds.extents.x, parkedBounds.extents.z) * 1.2f);
    }

    Bounds parkedBounds;   // 세워 둔 탐사선의 실제 크기 (Blocked에서 줄이지 않고 그대로 막는다)

    static Bounds RendererBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static float ParkedHalfDepth(GameObject go) => RendererBounds(go).extents.z;

    // 모델의 가장 낮은 점을 땅 높이에 맞춘다. 피벗(중심)이 가운데에 있어도 땅에 박히지 않는다.
    // lift: 땅 위로 띄울 높이 (음수면 땅에 묻는다). 기지·탐사선·광물은 기본값, 바위·소품은 SinkDepth.
    void PlaceBottomOnGround(GameObject go, float x, float z, float lift = GroundLift)
    {
        float y = SurfaceY(x, z);
        go.transform.position = new Vector3(x, y, z);
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        // 발밑 주변에서 가장 높은 땅에 맞춰 올린다. 언덕이 솟은 쪽에 묻히지 않도록 여러 지점을 본다.
        // 경사면에서 가장 높은 점에 맞추면 아래쪽이 공중에 뜬다. 발밑 격자의 평균 높이에 맞추고 살짝 묻어 준다.
        float sum = 0f;
        int cnt = 0;
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
            {
                sum += SurfaceY(x + i * b.extents.x * 0.5f, z + j * b.extents.z * 0.5f);
                cnt++;
            }
        float ground = sum / cnt;
        go.transform.position += new Vector3(x - b.center.x, ground + lift - b.min.y, z - b.center.z);
    }

    // 광물 모델별 '몸체 바닥' 높이 (모델 높이 대비, 정점 하위 3%). [광물, 모델 묶음] 묶음: 0 = 새 1단계(1회차), 1 = 원래 광물(2회차), 2 = 새 2단계(3·4회차)
    static readonly float[,] OreSinkFrac = {
        { 0.001f, 0.033f, 0.030f },   // 파랑
        { 0.037f, 0.049f, 0.001f },   // 노랑
        { 0.001f, 0.049f, 0.017f },   // 보라
        { 0.018f, 0.004f, 0.019f },   // 빨강
    };
    const float SinkDepth = -0.8f;   // 바위·소품은 땅 아래로 0.8 내려 놓는다

    const float GroundLift = -0.55f;  // 기지·광물: 땅에서 띄우는 높이 (이전 0.15에서 0.7 내림)
    const float ProbeLift = -0.2f;    // 탐사선: 땅 속으로 들어가서 올림 (-0.55 → -0.2)
    // 단계별 기지 모델의 '몸체 바닥' 높이 (모델 높이 대비, 정점 하위 3%). 모델 GLB 정점을 직접 재서 정했다
    static readonly float[] BaseSinkFrac = { 0.004f, 0.036f, 0.011f, 0.005f, 0.031f, 0.012f, 0.022f, 0.017f, 0.03f, 0.05f };
    const float BaseLift = 0f;   // 0.05 → 0 (떠 보이지 않게)

    // 기지 스케일의 기준점(피벗)을 기지 자리의 땅 높이에 둔다. 원점(y=0)에 두면 행성마다 땅 높이가 달라 커질 때 묻힌다.
    Vector3 BaseGroundPivot() => new Vector3(BaseOrigin.x, SurfaceY(BaseOrigin.x, BaseOrigin.z), BaseOrigin.z);

    void BuildMap()
    {
        // 땅은 EnterBase / EnterPlanet에서 SetGround로 만든다.
    }
}
