using System.Collections.Generic;
using UnityEngine;

// 기지까지의 길 지도 (7차 3번). 1m 격자로 '기지까지 걸어서 남은 거리'를 한 번 구해 두고,
// 귀환 화살표(ReturnMarker.cs)가 기지를 일직선으로 가리키는 대신 바위·소품을 돌아가는 길을 가리키게 한다.
// 배치 진단(ReturnPathCheck.cs): 모든 매장지에서 기지까지 길은 있고 직선의 1.12배 안이었다. 그런데 기지 쪽으로 똑바로 걸으면
// 상자 두 개가 겹친 'ㄱ'자 안쪽 구석에 끼여, 뒤로 돌아 나와야 하는 곳이 매장지의 10~20%였다 (얼음 행성에서 봇이 10분 넘게 갇힌 곳).
// 지도는 처음 쓸 때 만들고, 행성·장애물 수·기지 단계·세워 둔 탐사선이 바뀌면 다시 만든다 (2만~6만 칸, 약 5~15ms)
public partial class GameManager
{
    const float FlowCell = 1f;
    float[] flowDist;
    int flowN;
    float flowMin;
    (int planet, int obs, int tier, EntityId parked, bool built) flowStamp = (-1, -1, -1, default, false);

    void EnsureReturnFlow()
    {
        var stamp = (planetIndex, obstacles.Count, state.VisualTier(planetIndex), parkedProbe != null ? parkedProbe.GetEntityId() : default, state.IsBaseBuilt(planetIndex));
        if (flowDist != null && stamp.Equals(flowStamp)) return;
        flowStamp = stamp;
        var def = Balance.Planets[planetIndex];
        float half = def.half - 1f;
        flowN = Mathf.CeilToInt(2f * half / FlowCell) + 1;
        flowMin = -half;
        int n = flowN;
        var grid = BuildObstacleGrid(def.half);
        var walk = new bool[n * n];
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x = flowMin + ix * FlowCell, z = flowMin + iz * FlowCell;
                walk[iz * n + ix] = x * x + z * z <= half * half && !ScatterBlocked(grid, x, z);
            }
        flowDist = new float[n * n];
        for (int i = 0; i < flowDist.Length; i++) flowDist[i] = float.MaxValue;
        var heap = new List<(float d, int i)>();
        float r0 = Mathf.Max(BaseReach - 0.5f, 3f);
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                int i = iz * n + ix;
                if (!walk[i]) continue;
                float x = flowMin + ix * FlowCell - BaseOrigin.x, z = flowMin + iz * FlowCell - BaseOrigin.z;
                if (x * x + z * z <= r0 * r0) { flowDist[i] = 0f; HeapPush(heap, (0f, i)); }
            }
        int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 }, dz = { 0, 0, 1, -1, 1, -1, 1, -1 };
        while (heap.Count > 0)
        {
            var (d, i) = HeapPop(heap);
            if (d > flowDist[i]) continue;
            int ix = i % n, iz = i / n;
            for (int k = 0; k < 8; k++)
            {
                int jx = ix + dx[k], jz = iz + dz[k];
                if (jx < 0 || jz < 0 || jx >= n || jz >= n) continue;
                int j = jz * n + jx;
                if (!walk[j]) continue;
                if (k >= 4 && (!walk[iz * n + jx] || !walk[jz * n + ix])) continue;   // 모서리를 비스듬히 뚫지 않는다
                float nd = d + (k < 4 ? FlowCell : FlowCell * 1.4142f);
                if (nd < flowDist[j]) { flowDist[j] = nd; HeapPush(heap, (nd, j)); }
            }
        }
    }

    // 이 자리에서 기지 쪽으로 가는 길의 다음 목표점: 길 지도를 따라 내려가며 일직선으로 보이는 가장 먼 점 (최대 12m).
    // 지도 밖이거나 길이 없으면 기지 중심
    Vector3 flowCacheFrom, flowCacheTarget;
    float flowCacheTime = -1f;

    Vector3 ReturnFlowTarget(Vector3 from)
    {
        if (mode != Mode.Planet) return BaseOrigin;
        // 화살표가 매 프레임 묻는다: 0.2초 안에 0.5m 넘게 움직이지 않았으면 지난 답을 쓴다
        if (flowDist != null && Time.time - flowCacheTime < 0.2f && (from - flowCacheFrom).sqrMagnitude < 0.25f) return flowCacheTarget;
        flowCacheTarget = ReturnFlowTargetNow(from);
        flowCacheFrom = from; flowCacheTime = Time.time;
        return flowCacheTarget;
    }

    Vector3 ReturnFlowTargetNow(Vector3 from)
    {
        EnsureReturnFlow();
        int n = flowN;
        int cur = FlowCellNear(from);
        if (cur < 0) return BaseOrigin;
        Vector3 target = BaseOrigin;
        Vector3 lastSeen = FlowCellPos(cur);
        bool any = false;
        for (int step = 0; step < 12 && flowDist[cur] > 0f; step++)
        {
            int ix = cur % n, iz = cur / n, best = -1;
            float bd = flowDist[cur];
            for (int oz = -1; oz <= 1; oz++)
                for (int ox = -1; ox <= 1; ox++)
                {
                    int jx = ix + ox, jz = iz + oz;
                    if ((ox == 0 && oz == 0) || jx < 0 || jz < 0 || jx >= n || jz >= n) continue;
                    float d = flowDist[jz * n + jx];
                    if (d < bd) { bd = d; best = jz * n + jx; }
                }
            if (best < 0) break;
            cur = best;
            Vector3 c = FlowCellPos(cur);
            if (!any) { lastSeen = c; any = true; continue; }   // 첫 칸은 바로 옆이라 늘 따라간다
            if (!FlowLineClear(from, c)) break;
            lastSeen = c;
        }
        if (flowDist[cur] <= 0f && FlowLineClear(from, BaseOrigin)) return BaseOrigin;
        return any ? lastSeen : target;
    }

    // 지금 자리(막힌 칸이면 둘레 2m 안의 가장 가까운 길 칸)
    int FlowCellNear(Vector3 p)
    {
        int n = flowN;
        int cx = Mathf.RoundToInt((p.x - flowMin) / FlowCell), cz = Mathf.RoundToInt((p.z - flowMin) / FlowCell);
        int best = -1;
        float bd = float.MaxValue;
        for (int oz = -2; oz <= 2; oz++)
            for (int ox = -2; ox <= 2; ox++)
            {
                int jx = cx + ox, jz = cz + oz;
                if (jx < 0 || jz < 0 || jx >= n || jz >= n) continue;
                float d = flowDist[jz * n + jx];
                if (d == float.MaxValue) continue;
                float w = d + (ox * ox + oz * oz) * 0.5f;
                if (w < bd) { bd = w; best = jz * n + jx; }
            }
        return best;
    }

    Vector3 FlowCellPos(int i) => new Vector3(flowMin + (i % flowN) * FlowCell, 0f, flowMin + (i / flowN) * FlowCell);

    // 두 점 사이를 0.5m마다 Blocked()로 확인한다
    bool FlowLineClear(Vector3 a, Vector3 b)
    {
        float len = new Vector2(b.x - a.x, b.z - a.z).magnitude;
        int steps = Mathf.CeilToInt(len / 0.5f);
        for (int s = 1; s <= steps; s++)
        {
            float t = (float)s / steps;
            if (Blocked(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.z, b.z, t))) return false;
        }
        return true;
    }
}
