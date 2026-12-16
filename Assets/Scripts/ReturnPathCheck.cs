using System.Collections.Generic;
using System.Text;
using UnityEngine;

// 기지 귀환길 진단 (개발용, 7차 3번): 매장지마다 기지까지 실제로 걸을 수 있는 가장 짧은 길(0.5m 격자, Blocked()와 같은 판정)을 구해
// 직선 거리와 비교한다. 길이 없거나(갇힘) 직선의 1.5배 넘게 돌아가야 하는 매장지를 센다. TravelBench.cs가 행성마다 부른다.
public partial class GameManager
{
    const float PathCell = 0.5f;

    string ReturnPathReport(int p)
    {
        var def = Balance.Planets[p];
        float half = def.half - 1f;   // MoveProbe가 막는 원형 땅 가장자리
        int n = Mathf.CeilToInt(2f * half / PathCell) + 1;
        float min = -half;
        var walk = new bool[n * n];
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x = min + ix * PathCell, z = min + iz * PathCell;
                walk[iz * n + ix] = x * x + z * z <= half * half && !Blocked(x, z);
            }

        // 기지 둘레(기지 최대 반경 + 3m 안의 걸을 수 있는 칸)에서 출발하는 다익스트라
        var dist = new float[n * n];
        for (int i = 0; i < dist.Length; i++) dist[i] = float.MaxValue;
        var heap = new List<(float d, int i)>();
        float r0 = BaseMaxR(p) + 3f;
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                int i = iz * n + ix;
                if (!walk[i]) continue;
                float x = min + ix * PathCell - BaseOrigin.x, z = min + iz * PathCell - BaseOrigin.z;
                if (x * x + z * z <= r0 * r0) { dist[i] = 0f; HeapPush(heap, (0f, i)); }
            }
        int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 }, dz = { 0, 0, 1, -1, 1, -1, 1, -1 };
        while (heap.Count > 0)
        {
            var (d, i) = HeapPop(heap);
            if (d > dist[i]) continue;
            int ix = i % n, iz = i / n;
            for (int k = 0; k < 8; k++)
            {
                int jx = ix + dx[k], jz = iz + dz[k];
                if (jx < 0 || jz < 0 || jx >= n || jz >= n) continue;
                int j = jz * n + jx;
                if (!walk[j]) continue;
                if (k >= 4 && (!walk[iz * n + jx] || !walk[jz * n + ix])) continue;   // 모서리를 비스듬히 뚫지 않는다 (MoveProbe도 축으로 미끄러진다)
                float nd = d + (k < 4 ? PathCell : PathCell * 1.4142f);
                if (nd < dist[j]) { dist[j] = nd; HeapPush(heap, (nd, j)); }
            }
        }

        int total = 0, stuck = 0, over15 = 0, over2 = 0;
        float worst = 0f;
        var worstList = new List<(float ratio, Vector3 pos)>();
        foreach (var kv in depositHome)
        {
            var pos = kv.Value.Item1;
            total++;
            float best = float.MaxValue;
            int cx = Mathf.RoundToInt((pos.x - min) / PathCell), cz = Mathf.RoundToInt((pos.z - min) / PathCell);
            for (int oz = -4; oz <= 4; oz++)   // 매장지 둘레 2m 안의 가장 가까운 걸을 수 있는 칸 (매장지에 붙어 캔다)
                for (int ox = -4; ox <= 4; ox++)
                {
                    int jx = cx + ox, jz = cz + oz;
                    if (jx < 0 || jz < 0 || jx >= n || jz >= n) continue;
                    float dd = dist[jz * n + jx];
                    if (dd < best) best = dd;
                }
            float straight = Mathf.Max(1f, new Vector2(pos.x - BaseOrigin.x, pos.z - BaseOrigin.z).magnitude - r0);
            if (best == float.MaxValue) { stuck++; worstList.Add((999f, pos)); continue; }
            float ratio = (best + 1f) / (straight + 1f);
            if (ratio > 1.5f) over15++;
            if (ratio > 2f) over2++;
            worst = Mathf.Max(worst, ratio);
            worstList.Add((ratio, pos));
        }
        worstList.Sort((a, b) => b.ratio.CompareTo(a.ratio));

        // 기지 쪽으로 똑바로 걷기 (MoveProbe와 같은 규칙 SlideMove로 미끄러진다). 사람이 기지를 보고 앞으로만 걸을 때, 봇이 처음 걸을 때와 같다
        int greedyStuck = 0;
        var trapList = new List<Vector3>();
        foreach (var kv in depositHome)
        {
            var pos = kv.Value.Item1;
            Vector3 cur = ReturnStartPoint(pos);
            if (Blocked(cur.x, cur.z)) continue;
            int still = 0, side = 0;
            Vector3 last = cur;
            for (int step = 0; step < 2000; step++)
            {
                Vector3 to = new Vector3(BaseOrigin.x - cur.x, 0f, BaseOrigin.z - cur.z);
                if (to.magnitude <= r0) break;
                cur = SlideMove(cur, cur + to.normalized * 0.25f, ref side);
                if ((step & 15) == 15)
                {
                    if ((cur - last).magnitude < 0.5f) { still++; if (still >= 2) { greedyStuck++; trapList.Add(cur); break; } }
                    else still = 0;
                    last = cur;
                }
            }
        }
        lastTraps.Clear(); lastTraps.AddRange(trapList);

        // 귀환 화살표(길 지도)를 따라 걷기: ReturnFlowTarget을 향해 같은 규칙으로 걷는다
        var swFlow = System.Diagnostics.Stopwatch.StartNew();
        flowDist = null;
        EnsureReturnFlow();
        long flowMs = swFlow.ElapsedMilliseconds;
        int flowStuck = 0;
        var flowTraps = new List<Vector3>();
        foreach (var kv in depositHome)
        {
            Vector3 cur = ReturnStartPoint(kv.Value.Item1);
            if (Blocked(cur.x, cur.z)) continue;
            int still = 0, side = 0;
            Vector3 last = cur;
            for (int step = 0; step < 3000; step++)
            {
                if (new Vector2(cur.x - BaseOrigin.x, cur.z - BaseOrigin.z).magnitude <= BaseReach + 4f) break;
                Vector3 to = ReturnFlowTargetNow(cur) - cur; to.y = 0f;
                if (to.sqrMagnitude < 1e-4f) to = BaseOrigin - cur;
                cur = SlideMove(cur, cur + to.normalized * 0.25f, ref side);
                if ((step & 15) == 15)
                {
                    if ((cur - last).magnitude < 0.5f) { still++; if (still >= 2) { flowStuck++; flowTraps.Add(cur); break; } }
                    else still = 0;
                    last = cur;
                }
            }
        }

        var sb = new StringBuilder();
        sb.Append(def.name).Append(": 매장지 ").Append(total).Append("개, 길 없음 ").Append(stuck)
          .Append(", 1.5배 넘게 돌아감 ").Append(over15).Append(", 2배 넘게 ").Append(over2)
          .Append(", 최악 ").Append(worst.ToString("0.00")).Append("배, 똑바로 걷다 끼임 ").Append(greedyStuck).Append("개, 화살표 따라 끼임 ").Append(flowStuck).Append("개(길 지도 ").Append(flowMs).Append("ms), 장애물 ").Append(obstacles.Count).Append("개. 나쁜 곳:");
        for (int i = 0; i < Mathf.Min(5, worstList.Count); i++)
            sb.Append(" (").Append(worstList[i].pos.x.ToString("0")).Append(',').Append(worstList[i].pos.z.ToString("0"))
              .Append(' ').Append(worstList[i].ratio.ToString("0.0")).Append(')');
        sb.Append(" 화살표 끼인 자리:");
        for (int i = 0; i < Mathf.Min(8, flowTraps.Count); i++) sb.Append(" (").Append(flowTraps[i].x.ToString("0")).Append(',').Append(flowTraps[i].z.ToString("0")).Append(')');
        var trapSeen = new HashSet<long>();
        sb.Append(" 끼인 자리:");
        foreach (var t in trapList)
        {
            long key = ((long)Mathf.RoundToInt(t.x / 4f) << 20) ^ Mathf.RoundToInt(t.z / 4f);
            if (!trapSeen.Add(key) || trapSeen.Count > 12) continue;
            sb.Append(" (").Append(t.x.ToString("0")).Append(',').Append(t.z.ToString("0")).Append(')');
        }
        return sb.ToString();
    }

    readonly List<Vector3> lastTraps = new List<Vector3>();

    // 분석용 덤프 (-pathdump <폴더>): 장애물 상자·기지/탐사선 막힘 격자(0.25m)·매장지 자리를 JSON으로 적는다
    void ReturnPathDump(int p, string dir)
    {
        var def = Balance.Planets[p];
        float half = def.half - 1f;
        var sb = new StringBuilder();
        sb.Append("{\"planet\":").Append(p).Append(",\"half\":").Append(half.ToString(System.Globalization.CultureInfo.InvariantCulture))
          .Append(",\"baseR\":").Append(BaseMaxR(p).ToString(System.Globalization.CultureInfo.InvariantCulture))
          .Append(",\"shrink\":").Append(BlockShrink.ToString(System.Globalization.CultureInfo.InvariantCulture))
          .Append(",\"probeR\":").Append(BlockProbeR.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(",\"obs\":[");
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        for (int i = 0; i < obstacles.Count; i++)
        {
            var b = obstacles[i];
            if (i > 0) sb.Append(',');
            sb.Append('[').Append(b.center.x.ToString(ci)).Append(',').Append(b.center.z.ToString(ci)).Append(",1,0,")
              .Append(b.extents.x.ToString(ci)).Append(',').Append(b.extents.z.ToString(ci))
              .Append(',').Append(b.center.x.ToString(ci)).Append(',').Append(b.center.z.ToString(ci)).Append(',').Append(b.extents.x.ToString(ci)).Append(',').Append(b.extents.z.ToString(ci)).Append(']');
        }
        sb.Append("],\"dep\":[");
        bool first = true;
        foreach (var kv in depositHome)
        {
            if (!first) sb.Append(','); first = false;
            sb.Append('[').Append(kv.Value.Item1.x.ToString(ci)).Append(',').Append(kv.Value.Item1.z.ToString(ci)).Append(']');
        }
        sb.Append("],\"baseMask\":\"");
        int n = Mathf.CeilToInt(2f * 40f / 0.25f) + 1;   // 기지·탐사선 막힘은 기지 둘레 40m 안만
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
                sb.Append(BlockedByBaseOrParked(-40f + ix * 0.25f, -40f + iz * 0.25f) ? '1' : '0');
        sb.Append("\",\"maskN\":").Append(n).Append('}');
        System.IO.Directory.CreateDirectory(dir);
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "planet" + p + ".json"), sb.ToString());
    }

    // 매장지 옆의 걸을 수 있는 자리 (기지 쪽으로 1.5m부터)
    Vector3 ReturnStartPoint(Vector3 pos)
    {
        Vector3 dir = new Vector3(BaseOrigin.x - pos.x, 0f, BaseOrigin.z - pos.z).normalized;
        for (float d = 1.5f; d < 6f; d += 0.5f)
        {
            Vector3 c = pos + dir * d;
            if (!Blocked(c.x, c.z)) return c;
        }
        return pos + dir * 1.5f;
    }

    static void HeapPush(List<(float d, int i)> h, (float d, int i) v)
    {
        h.Add(v);
        int c = h.Count - 1;
        while (c > 0) { int pa = (c - 1) / 2; if (h[pa].d <= h[c].d) break; (h[pa], h[c]) = (h[c], h[pa]); c = pa; }
    }

    static (float d, int i) HeapPop(List<(float d, int i)> h)
    {
        var top = h[0];
        int last = h.Count - 1;
        h[0] = h[last];
        h.RemoveAt(last);
        int c = 0;
        while (true)
        {
            int l = 2 * c + 1, r = l + 1, m = c;
            if (l < h.Count && h[l].d < h[m].d) m = l;
            if (r < h.Count && h[r].d < h[m].d) m = r;
            if (m == c) break;
            (h[m], h[c]) = (h[c], h[m]);
            c = m;
        }
        return top;
    }
}
