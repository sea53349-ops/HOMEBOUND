using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.World.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): 매장지·바위 배치, 장애물 판정, 무리 지점.
public partial class GameManager
{
    // ---------- 행성 생성 ----------

    // 매장지: 바위 근처에 놓는다. 이미 채굴한 매장지는 만들지 않는다 (위치 순서는 그대로 유지).
    // 첫 행성은 착륙 지점 가까이에 튜토리얼 광물 6개를 고정 배치한다 (첫 스캔이 헛방이 되지 않게)
    // 착륙 지점(x = LandingX)에서 첫 스캔 반경(8m) 안에 닿도록 기지 가까이(9~11m)에 둔다. extra는 막힐 때 바깥으로 미는 거리.
    Vector3 TutorialPoint(int i, float extra = 0f)
    {
        // 착륙 지점 둘레(약 3.5~5.5m)에 부채꼴로 놓는다: 첫 스캔 반경 안에 확실히 들고, 기지(반경 ~6.5m)와도 겹치지 않는다
        float lx = BaseMaxR(0) + 2.5f;   // 첫 행성의 착륙 지점 x (LandingX와 같은 값)
        float[] degs = { -60f, -20f, 20f, 60f, -100f, 100f };
        float a = degs[i % degs.Length] * Mathf.Deg2Rad;
        float r = 3.5f + (i / degs.Length) * 2f + extra;
        float x = lx + Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
        return new Vector3(x, SurfaceY(x, z), z);
    }

    void SpawnPlanetDeposits(Balance.PlanetDef def, int p, System.Random rng, List<Vector3> rockPos)
    {
        int offset = Balance.DepositOffset(p);
        depositHome.Clear();
        for (int i = 0; i < def.deposits; i++)
        {
            // 행성 0은 튜토리얼 6개, 행성 1~3은 착륙 지점 근처 4개를 고정 배치한다 (기지 건설용 광석을 첫 탐색 없이 얻게)
            int tutorialCount = p == 0 ? 6 : 4;
            Vector3 pos = i < tutorialCount ? TutorialPoint(i) : NearRockPoint(rng, def, rockPos);
            // 튜토리얼 광물은 막히면 링 안에서 바깥으로 밀어 둔다 (무작위로 멀리 보내지 않는다)
            if (i < tutorialCount)
                for (int k = 1; k <= 6 && !ClearOfObstacles(pos); k++) pos = TutorialPoint(i, k * 0.8f);
            // 바위·소품 안에 묻히지 않도록 다른 위치를 다시 뽑는다
            for (int retry = 0; retry < 30 && !ClearOfObstacles(pos); retry++)
                pos = NearRockPoint(rng, def, rockPos);
            float rot = (float)(rng.NextDouble() * 360.0);
            int index = offset + i;
            // 막힌 자리는 버리지 않고 가까운 빈자리로 옮긴다 (버리면 행성 0에서 220개 중 47개가 사라져 자원이 모자랐다)
            if (!ClearOfObstacles(pos)) pos = FindFreeDepositSpot(pos, def.half - 5f);
            if (!ClearOfObstacles(pos)) continue;   // 그래도 없으면 이 매장지만 놓지 않는다 (오브젝트 안에 생기지 않게)
            depositHome[index] = (pos, rot);        // 캔 뒤 다시 자랄 자리 (Prestige.cs)
            if (state.IsHarvested(index)) continue;
            SpawnDepositObject(def, index, pos, rot);
        }
        // 진단용: 이 행성에 실제로 놓인 매장지 수 (정의 수보다 적으면 장애물 때문에 빠진 것이다)
        int placed = 0;
        foreach (var dep in deposits) if (dep.ore == def.ore) placed++;
        GameLog.Write("매장지 배치: " + def.name + " 정의 " + def.deposits + "개 → 실제 " + placed + "개");
    }

    // 매장지 하나를 만든다 (행성 생성 때와, 캔 매장지가 다시 자랄 때 쓴다)
    void SpawnDepositObject(Balance.PlanetDef def, int index, Vector3 pos, float rot)
    {
        {
            GameObject go;
            int run = Mathf.Clamp(state.Data.expedition, 1, 4);
            var runTpl = def.ore >= 0 && def.ore < 4 ? oreRunTemplates[def.ore, run - 1] : null;
            if (runTpl != null)
            {
                go = Instantiate(runTpl);
                go.SetActive(true);
                go.transform.position = pos;
                go.transform.rotation = Quaternion.Euler(0, rot, 0);
            }
            else if (oreTemplates.TryGetValue(def.ore, out var template) && template != null)
            {
                go = Instantiate(template);
                go.SetActive(true);
                go.transform.position = pos;
                go.transform.rotation = Quaternion.Euler(0, rot, 0);
                go.transform.localScale *= Balance.OreSize(def.ore, run) / 1.8f;   // 회차별 모델이 없으면 크기만 맞춘다
            }
            else
            {
                Color c = def.ore == 0 ? new Color(0.3f, 0.7f, 1f) : def.ore == 1 ? new Color(1f, 0.8f, 0.3f) : new Color(0.8f, 0.4f, 1f);
                go = MakePrim(PrimitiveType.Cube, null, pos, Vector3.one * 0.9f, c, Quaternion.Euler(rot * 0.5f, rot, 0));
            }
            go.transform.SetParent(planetRoot, true);
            // 자원의 가장 낮은 점을 땅에 맞춘 뒤, 모델 높이에 비례해 살짝만 묻는다
            //   (높이와 상관없이 깊게 묻으면 낮고 작은 1회차 광물은 절반 넘게 땅에 박힌다)
            PlaceBottomOnGround(go, pos.x, pos.z, 0f);
            {
                int set = runTpl != null ? (run <= 1 ? 0 : run == 2 ? 1 : 2) : 1;
                float frac = OreSinkFrac[Mathf.Clamp(def.ore, 0, 3), set] + 0.08f;
                var rsOre = go.GetComponentsInChildren<Renderer>();
                if (rsOre.Length > 0)
                {
                    Bounds ob = rsOre[0].bounds;
                    foreach (var r in rsOre) ob.Encapsulate(r.bounds);
                    go.transform.position += Vector3.down * (ob.size.y * frac);
                }
            }

            var d = new Deposit { ore = def.ore, pos = go.transform.position, index = index, t = go.transform, baseScale = go.transform.localScale, renderers = go.GetComponentsInChildren<Renderer>() };
            // 이미 스캔해서 드러난 자원은 계속 보인다. 아니면 스캔 전까지 숨김.
            d.scanned = state.IsScanned(index);
            ShowDeposit(d, d.scanned);
            deposits.Add(d);
        }
    }

    // 바위·소품이 차지하는 영역 (지면 기준 XZ 판정에 쓴다)
    readonly List<Bounds> obstacles = new List<Bounds>();

    void AddObstacle(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        obstacles.Add(b);
    }

    const float BlockProbeR = 0.4f;    // 탐사선 반경 여유
    const float BlockShrink = 0.7f;    // 바위 모양은 상자보다 작으니 상자 범위를 70%로 줄여 판정한다
    // 눈높이보다 큰 바위·기둥은 80%: 70%면 모델 겉면에 0.3m까지 붙어 화면이 바위 겉면으로 가득 찼다
    //   (용암 바위의 붉은 균열이 화면 전체를 덮어 '용암 소용돌이'처럼 보였다, 7차 아트 점검). Blocked·칸 지도·시야 검사가 모두 이 값을 쓴다
    const float BlockShrinkTall = 0.8f, TallObstacleH = 2.5f;
    static float ShrinkOf(Bounds b) => b.size.y > TallObstacleH ? BlockShrinkTall : BlockShrink;

    // 탐사선이 들어갈 수 없는 곳인지 (탐사선 반경 1.2m 여유). 세운 기지 중심도 막는다.
    bool Blocked(float x, float z)
    {
        if (BlockedByBaseOrParked(x, z)) return true;
        foreach (var b in obstacles)
            if (ObstacleBlocks(b, x, z)) return true;
        return false;
    }

    // 장애물 목록 밖의 두 가지: 기지 몸체와 세워 둔 탐사선
    bool BlockedByBaseOrParked(float x, float z)
    {
        if (BaseBodyBlocks(x, z, BlockProbeR)) return true;   // 기지 몸체: 원(업그레이드로 커지면 같이 커진다) + 모델 발자국 (BaseFootprint.cs)
        // 세워 둔 탐사선은 상자를 줄이지 않는다: 70%로 줄이면 날개·안테나 안으로 걸어 들어가 카메라가 모델 속에 묻혔다
        return parkedProbe != null && Mathf.Abs(x - parkedBounds.center.x) < parkedBounds.extents.x * 0.9f + BlockProbeR
            && Mathf.Abs(z - parkedBounds.center.z) < parkedBounds.extents.z * 0.9f + BlockProbeR;
    }

    // 바위·소품 하나(상자)가 이 자리를 막는지
    static bool ObstacleBlocks(Bounds b, float x, float z) =>
        Mathf.Abs(x - b.center.x) < b.extents.x * ShrinkOf(b) + BlockProbeR && Mathf.Abs(z - b.center.z) < b.extents.z * ShrinkOf(b) + BlockProbeR;

    // 매장지가 어떤 바위·소품과도 겹치지 않는지 (여유 1.5m)
    bool ClearOfObstacles(Vector3 p)
    {
        foreach (var b in obstacles)
        {
            if (Mathf.Abs(p.x - b.center.x) < b.extents.x + 1.5f && Mathf.Abs(p.z - b.center.z) < b.extents.z + 1.5f)
                return false;
        }
        return true;
    }

    // 막힌 매장지 자리에서 바깥으로 나선형으로 찾아 장애물이 없는 땅 지점을 고른다 (기지 안과 행성 가장자리는 제외)
    Vector3 FindFreeDepositSpot(Vector3 from, float maxR)
    {
        for (float r = 1.5f; r <= 30f; r += 1.5f)
        {
            for (int a = 0; a < 16; a++)
            {
                float ang = a * Mathf.PI / 8f + r;   // 반지름마다 조금씩 다른 각도에서 시작
                float x = from.x + Mathf.Cos(ang) * r, z = from.z + Mathf.Sin(ang) * r;
                if (Mathf.Sqrt(x * x + z * z) < DepositMinR || Mathf.Sqrt(x * x + z * z) > maxR) continue;
                var c = new Vector3(x, SurfaceY(x, z), z);
                if (ClearOfObstacles(c)) return c;
            }
        }
        return from;   // 못 찾으면 원래 자리 (호출한 쪽이 다시 검사한다)
    }

    // 다 큰 기지 안에 광물이 생기지 않게. 큰 기지는 네모나서 대각선 쪽 모서리가 반경의 약 1.3배(9.5m)까지 나온다 (BaseFootprint.cs)
    float DepositMinR => BaseMaxR(planetIndex) * 1.32f + 0.6f;

    // 바위 주변 2.5~8.5 거리의 땅 지점. 기지 근처는 피한다.
    Vector3 NearRockPoint(System.Random rng, Balance.PlanetDef def, List<Vector3> rockPos)
    {
        float maxR = def.half - 3f;
        if (rockPos.Count == 0) return SeededGroundPoint(rng, maxR, DepositMinR);

        for (int attempt = 0; attempt < 40; attempt++)
        {
            Vector3 anchor = rockPos[rng.Next(rockPos.Count)];
            // 바깥쪽일수록 많이 뽑는다: 중심 근처 앵커는 35%만 채택, 가장자리 앵커는 항상 채택
            float anchorR = Mathf.Sqrt(anchor.x * anchor.x + anchor.z * anchor.z) / maxR;
            if (rng.NextDouble() > 0.35 + 0.65 * Mathf.Clamp01(anchorR)) continue;
            float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float dist = (float)(2.5 + rng.NextDouble() * 6.0);
            float x = anchor.x + Mathf.Cos(ang) * dist;
            float z = anchor.z + Mathf.Sin(ang) * dist;
            float r = Mathf.Sqrt(x * x + z * z);
            if (r > maxR)
            {
                x *= maxR / r;
                z *= maxR / r;
            }
            if (Mathf.Sqrt(x * x + z * z) < DepositMinR) continue;
            return new Vector3(x, SurfaceY(x, z), z);
        }
        return SeededGroundPoint(rng, maxR, DepositMinR);
    }

    // 바위: 고정 시드로 배치한다. 위치를 rockPos에 모아 매장지가 근처에 놓이게 한다.
    // 작은 바위: 행성별로 만든 작은 바위 3D 모델을 흩뿌린다. 모델이 없으면 아무것도 놓지 않는다.
    void SpawnPlanetRocks(Balance.PlanetDef def, int p, System.Random rng, List<Vector3> rockPos)
    {
        MakeClusterCenters(def, rng);   // 바위 템플릿이 없어도 장식이 쓸 군집 중심은 항상 새로 만든다
        var t = rockTemplates[p];
        if (t == null) return;
        int count = def.rocks;   // 개수는 줄이고 군집(3~6곳)으로 모아 뭉친 덩어리 사이에 빈 땅을 남긴다
        for (int i = 0; i < count; i++)
        {
            Vector3 pos = ClusterPoint(rng, 16f, def.half - 1f, 12f);   // 착륙 지점(기지·탐사선) 주변은 비운다
            float rot = (float)(rng.NextDouble() * 360.0);
            float s = (float)(0.6 + rng.NextDouble() * 0.8);   // 기본 크기의 60~140%
            var go = Instantiate(t);
            go.SetActive(true);
            go.transform.SetParent(planetRoot, false);
            go.transform.localScale = t.transform.localScale * s;
            go.transform.rotation = Quaternion.Euler(0, rot, 0);
            PlaceBottomOnGround(go, pos.x, pos.z, SinkDepth);
            AddObstacle(go);
            rockPos.Add(pos);
        }
    }

    // 군집 중심: 기지에서 32m 밖에 3~6곳. 중심끼리 28m 이상 띄워 군집 사이에 빈 땅이 남게 한다.
    readonly List<Vector2> clusterCenters = new List<Vector2>();

    void MakeClusterCenters(Balance.PlanetDef def, System.Random rng)
    {
        clusterCenters.Clear();
        int want = 3 + rng.Next(4);
        for (int i = 0; i < want; i++)
        {
            Vector2 best = Vector2.zero;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                Vector3 c = SeededGroundPoint(rng, def.half - 25f, 32f);
                best = new Vector2(c.x, c.z);
                bool far = true;
                foreach (var o in clusterCenters)
                    if (Vector2.Distance(o, best) < 28f) { far = false; break; }
                if (far) break;
            }
            clusterCenters.Add(best);
        }
    }

    // 군집 중심 주변의 땅 지점 (원 안 균등). 맵 반경·최소 반경 밖이면 다시 뽑는다.
    Vector3 ClusterPoint(System.Random rng, float spread, float maxR, float minR)
    {
        if (clusterCenters.Count == 0) return SeededGroundPoint(rng, maxR, minR);
        Vector2 c = clusterCenters[rng.Next(clusterCenters.Count)];
        for (int attempt = 0; attempt < 30; attempt++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float d = spread * Mathf.Sqrt((float)rng.NextDouble());
            float x = c.x + Mathf.Cos(a) * d, z = c.y + Mathf.Sin(a) * d;
            float r = Mathf.Sqrt(x * x + z * z);
            if (r > maxR || r < minR) continue;
            return new Vector3(x, SurfaceY(x, z), z);
        }
        return SeededGroundPoint(rng, maxR, minR);
    }

    // 땅 위의 지점 (원형 땅 안, minR 바깥). 높이는 표면에 맞춘다. rng로 뽑아 고정 시드를 쓴다.
    Vector3 SeededGroundPoint(System.Random rng, float maxR, float minR)
    {
        float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
        float r = Mathf.Sqrt(Mathf.Lerp(minR * minR, maxR * maxR, (float)rng.NextDouble()));
        float x = Mathf.Cos(angle) * r;
        float z = Mathf.Sin(angle) * r;
        return new Vector3(x, SurfaceY(x, z), z);
    }
}
