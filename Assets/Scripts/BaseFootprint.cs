using System.Collections.Generic;
using UnityEngine;

// 기지 발자국: 단계 모델에서 '탐사선 눈높이 띠'(땅 위 0.25~2.8m)에 걸친 부분을 위에서 본 격자로 재 둔다 (단계마다 한 번).
// Blocked()가 이 격자로 기지를 막고, 기지를 세우거나 강화로 바뀔 때 탐사선을 밀어내는 데도 쓴다.
// 예전에는 기지를 원(반경 = 지름의 0.45배)으로만 막았다. 3단계부터의 기지는 네모나서 모서리가 그 원보다 2~2.5m 바깥까지 나와 있어
// 대각선으로 다가가면 탐사선이 모델 속으로 들어가 카메라가 기지 안에 묻혔다 (2026-12-14 오토플레이 스크린샷 040, 기지 모델 10종 분석).
// 격자는 기지 배율 1 기준(baseRoot 로컬 좌표)으로 잰다. 쓸 때는 지금 배율(baseScaleCur)로 나눠 로컬 좌표로 바꾼다.
public partial class GameManager
{
    const int FootN = 28;                                  // 격자 한 변의 칸 수
    const float FootBandLo = 0.25f, FootBandHi = 2.8f;     // 눈높이 띠: 다 자란 기지 기준 땅 위 높이 (m)

    sealed class BaseFoot
    {
        public bool[] hull;    // 막힌 칸: 모델이 닿는 칸을 한 칸 넓힌 것 + 그 안에 갇힌 빈 칸(안뜰)
        public float half;     // 격자 반 너비 (로컬)
        public float cell;     // 칸 크기 (로컬)
    }

    readonly BaseFoot[] baseFoots = new BaseFoot[Balance.BaseTiers.Length];
    BaseFoot baseFootCur;      // 지금 보이는 기지 모델의 발자국 (모델이 없으면 null: 예전처럼 원으로만 막는다)
    readonly List<Vector3> footVerts = new List<Vector3>();
    readonly List<int> footTris = new List<int>();

    // RefreshBase가 모델을 땅에 놓은 직후, baseRoot 배율이 1일 때 부른다
    void BaseFootUse(int tier, GameObject inst)
    {
        tier = ClampTier(tier);
        if (tier >= baseFoots.Length) { baseFootCur = null; return; }
        if (baseFoots[tier] == null) baseFoots[tier] = MeasureBaseFoot(inst, BaseTierScale(tier));
        baseFootCur = baseFoots[tier];
    }

    BaseFoot MeasureBaseFoot(GameObject inst, float fullScale)
    {
        var rs = inst.GetComponentsInChildren<MeshRenderer>();
        if (rs.Length == 0) return null;
        Vector3 pivot = baseRoot.position;
        float half = 0f;
        foreach (var r in rs)
        {
            var b = r.bounds;
            half = Mathf.Max(half, Mathf.Abs(b.min.x - pivot.x), Mathf.Abs(b.max.x - pivot.x), Mathf.Abs(b.min.z - pivot.z), Mathf.Abs(b.max.z - pivot.z));
        }
        if (half <= 0.01f) return null;
        var f = new BaseFoot();
        f.cell = half * 2f / (FootN - 2);   // 바깥 테두리 한 칸씩은 늘 비어 있게 (안뜰 찾기의 출발점)
        f.half = f.cell * FootN * 0.5f;
        var hit = new bool[FootN * FootN];
        float lo = FootBandLo / fullScale, hi = FootBandHi / fullScale;
        Matrix4x4 toRoot = baseRoot.worldToLocalMatrix;
        bool any = false;

        foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = mf.sharedMesh;
            if (mesh == null || !mesh.isReadable) continue;
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null || !mr.enabled || mf.name.Contains("Shadow")) continue;
            Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
            mesh.GetVertices(footVerts);
            for (int i = 0; i < footVerts.Count; i++) footVerts[i] = m.MultiplyPoint3x4(footVerts[i]);
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                mesh.GetTriangles(footTris, sub);
                for (int t = 0; t + 2 < footTris.Count; t += 3)
                {
                    Vector3 a = footVerts[footTris[t]], b = footVerts[footTris[t + 1]], c = footVerts[footTris[t + 2]];
                    if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < lo || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > hi) continue;
                    // 삼각형 안을 칸 크기의 절반 간격으로 고르게 찍는다 (큰 벽 삼각형도 빈틈없이)
                    float ext = Mathf.Max(Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.x - c.x)), Mathf.Max(Mathf.Abs(b.x - c.x), Mathf.Max(Mathf.Abs(a.z - b.z), Mathf.Max(Mathf.Abs(a.z - c.z), Mathf.Abs(b.z - c.z)))));
                    int steps = Mathf.Clamp(Mathf.CeilToInt(ext / (f.cell * 0.5f)), 1, 96);
                    float inv = 1f / steps;
                    for (int u = 0; u <= steps; u++)
                        for (int v = 0; v <= steps - u; v++)
                        {
                            int w = steps - u - v;
                            float py = (a.y * u + b.y * v + c.y * w) * inv;
                            if (py < lo || py > hi) continue;
                            int ci = FootCell(f, (a.x * u + b.x * v + c.x * w) * inv), cj = FootCell(f, (a.z * u + b.z * v + c.z * w) * inv);
                            if (ci < 0 || cj < 0) continue;
                            hit[cj * FootN + ci] = true;
                            any = true;
                        }
                }
            }
        }
        footVerts.Clear();
        footTris.Clear();
        if (!any) return null;

        // 한 칸 넓힌다: 탐사선 반경(0.4m)과 칸 경계 오차만큼 여유를 둔다
        var hull = new bool[FootN * FootN];
        for (int j = 0; j < FootN; j++)
            for (int i = 0; i < FootN; i++)
            {
                if (!hit[j * FootN + i]) continue;
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                    {
                        int x = i + di, z = j + dj;
                        if (x >= 0 && z >= 0 && x < FootN && z < FootN) hull[z * FootN + x] = true;
                    }
            }
        // 바깥에서 빈 칸을 따라 닿지 않는 칸(안뜰)도 막는다: 그 안에 서 있게 되면 밀어낼 수 있게
        var reach = new bool[FootN * FootN];
        var queue = new Queue<int>();
        for (int k = 0; k < FootN; k++)
        {
            FootSeed(hull, reach, queue, k, 0); FootSeed(hull, reach, queue, k, FootN - 1);
            FootSeed(hull, reach, queue, 0, k); FootSeed(hull, reach, queue, FootN - 1, k);
        }
        while (queue.Count > 0)
        {
            int id = queue.Dequeue(), i = id % FootN, j = id / FootN;
            if (i > 0) FootSeed(hull, reach, queue, i - 1, j);
            if (i < FootN - 1) FootSeed(hull, reach, queue, i + 1, j);
            if (j > 0) FootSeed(hull, reach, queue, i, j - 1);
            if (j < FootN - 1) FootSeed(hull, reach, queue, i, j + 1);
        }
        for (int k = 0; k < hull.Length; k++) if (!reach[k]) hull[k] = true;
        f.hull = hull;
        return f;
    }

    static void FootSeed(bool[] hull, bool[] reach, Queue<int> q, int i, int j)
    {
        int id = j * FootN + i;
        if (hull[id] || reach[id]) return;
        reach[id] = true;
        q.Enqueue(id);
    }

    static int FootCell(BaseFoot f, float local)
    {
        int c = Mathf.FloorToInt((local + f.half) / f.cell);
        return c >= 0 && c < FootN ? c : -1;
    }

    // 월드 (x, z)가 기지 발자국 안인지. 기지가 없거나 모델이 없으면 false
    bool BaseFootBlocks(float x, float z)
    {
        var f = baseFootCur;
        if (f == null || baseInstance == null || baseScaleCur < 0.01f) return false;
        float inv = 1f / baseScaleCur;
        int i = FootCell(f, (x - BaseOrigin.x) * inv), j = FootCell(f, (z - BaseOrigin.z) * inv);
        return i >= 0 && j >= 0 && f.hull[j * FootN + i];
    }

    // 기지 몸체가 (x, z)를 막는지: 예전의 원 + 모델 발자국
    bool BaseBodyBlocks(float x, float z, float probeRadius)
    {
        if (!state.IsBaseBuilt(planetIndex)) return false;
        float dx = x - BaseOrigin.x, dz = z - BaseOrigin.z;
        return Mathf.Sqrt(dx * dx + dz * dz) < BaseCollideR + probeRadius || BaseFootBlocks(x, z);
    }

    // 기지에 막힌 자리에서, 기지 중심 반대쪽으로 처음 빠져나오는 거리 (중심에서 잰 m). 막혀 있지 않으면 지금 거리
    float BaseExitDist(Vector2 dir, float from)
    {
        float step = baseFootCur != null ? Mathf.Max(0.1f, baseFootCur.cell * baseScaleCur * 0.5f) : 0.25f;
        float far = BaseMaxR(planetIndex) * 1.5f + 2f;
        float t = Mathf.Max(0f, from);
        while (t < far && BaseBodyBlocks(BaseOrigin.x + dir.x * t, BaseOrigin.z + dir.y * t, 0.4f)) t += step;
        return t;
    }

    // 벽에 붙지 않고 제출할 수 있는 거리: 발자국 가장 바깥 + 여유 (봇·안내가 쓴다). 제출 가능 거리(BaseReach) 안으로 묶는다
    float BaseApproachR
    {
        get
        {
            float r = BaseCollideR + 1.5f;
            var f = baseFootCur;
            if (f != null && baseInstance != null)
            {
                for (int j = 0; j < FootN; j++)
                    for (int i = 0; i < FootN; i++)
                    {
                        if (!f.hull[j * FootN + i]) continue;
                        float x = ((i + 0.5f) * f.cell - f.half) * baseScaleCur, z = ((j + 0.5f) * f.cell - f.half) * baseScaleCur;
                        r = Mathf.Max(r, Mathf.Sqrt(x * x + z * z) + f.cell * baseScaleCur + 1f);
                    }
            }
            return Mathf.Min(r, BaseReach - 0.8f);
        }
    }
}
