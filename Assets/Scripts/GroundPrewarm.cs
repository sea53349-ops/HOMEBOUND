using System.Collections;
using System.Threading.Tasks;
using UnityEngine;

// 행성 이동 멈춤 줄이기 (7차): 목적지 행성의 지표 텍스처(바탕·디테일·요철 지도, 2048²)를 비행하는 동안 미리 만든다.
// 예전에는 착륙하는 프레임(EnterPlanet → BuildTerrain)에 세 장을 한꺼번에 계산해 0.45~0.8초 멈췄다
// (떠난 행성의 텍스처는 메모리 때문에 지우므로 다시 가는 행성도 매번 새로 만든다: ReleaseGroundTextures).
// 픽셀 계산은 작업 스레드에서 하고, 텍스처 올리기(SetPixels32 + Apply)만 메인 스레드에서 프레임마다 한 장씩 한다.
// 착륙 전에 끝나지 못하면(건너뛰기) BuildTerrain이 예전처럼 그 자리에서 만들고, 늦게 끝난 결과는 버린다.
public partial class GameManager
{
    Coroutine groundPrewarm;

    void PrewarmGround(int p)
    {
        if (p < 0 || p >= Balance.Planets.Length) return;
        string path = Balance.Planets[p].mapFile;
        if (string.IsNullOrEmpty(path)) return;
        if (groundTex.ContainsKey(path) && groundNormal.TryGetValue(path, out var n) && n != null) return;   // 이미 있다
        if (groundPrewarm != null) StopCoroutine(groundPrewarm);
        groundPrewarm = StartCoroutine(PrewarmGroundRun(p, path));
    }

    IEnumerator PrewarmGroundRun(int p, string path)
    {
        var sprite = LoadSpriteCached(path);   // 원본 그림은 한 번 읽으면 계속 들고 있다 (처음 가는 행성만 여기서 읽는다)
        if (sprite == null) { groundPrewarm = null; yield break; }
        var src = sprite.texture;
        int w = src.width, h = src.height;
        Color32[] px;
        try { px = src.GetPixels32(); }
        catch { groundPrewarm = null; yield break; }   // 읽을 수 없는 그림: 착륙 때 BuildTerrain에 맡긴다
        yield return null;

        bool needTex = !groundTex.ContainsKey(path);
        bool needNormal = !(groundNormal.TryGetValue(path, out var oldN) && oldN != null);
        float k = GroundHeightK[Mathf.Clamp(p, 0, GroundHeightK.Length - 1)];
        bool half = GfxQuality() <= 0;
        Color32[] mpx = null, dpx = null, npx = null;
        int nw = w, nh = h;
        var job = Task.Run(() =>
        {
            if (needNormal) npx = GroundNormalPixels(px, ref nw, ref nh, k, half);   // 요철 지도는 원본 색으로 (GroundPixels가 px를 바꾸기 전에)
            if (needTex) (mpx, dpx) = GroundPixels(path, px);
        });
        while (!job.IsCompleted) yield return null;
        if (job.IsFaulted) { Debug.LogWarning("[GroundPrewarm] " + job.Exception); groundPrewarm = null; yield break; }

        // 한 프레임에 한 장씩 올린다. 그사이 착륙(BuildTerrain)이 먼저 만들었으면 늦은 것을 버린다
        if (npx != null && !(groundNormal.TryGetValue(path, out var n1) && n1 != null))
        {
            groundNormal[path] = MakeGroundNormalTex(path, npx, nw, nh);
            yield return null;
        }
        if (mpx != null && !groundTex.ContainsKey(path))
        {
            var main = MakeGroundTex(w, h, mpx);
            yield return null;
            var detail = MakeGroundTex(w, h, dpx);
            if (groundTex.ContainsKey(path)) { Destroy(main); Destroy(detail); }
            else groundTex[path] = (main, detail);
        }
        groundPrewarm = null;
    }

    // 조준용 메시 충돌체(기지·탐사선 모델, 2~3만 면)를 착륙 프레임마다 새로 굽느라 60~100ms가 걸렸다 (EnsureAimColliders).
    // 모든 단계의 기지·탐사선 메시를 작업 스레드에서 한 번 미리 구워 둔다 (Physics.BakeMesh: 구운 결과가 메시에 남아 MeshCollider가 다시 굽지 않는다)
    static readonly System.Collections.Generic.HashSet<EntityId> aimBaked = new System.Collections.Generic.HashSet<EntityId>();
    Task aimBakeJob;

    void PrebakeAimMeshes()
    {
        if (aimBakeJob != null && !aimBakeJob.IsCompleted) return;
        var ids = new System.Collections.Generic.List<EntityId>();
        var mfs = new System.Collections.Generic.List<MeshFilter>();
        foreach (var arr in new[] { baseTemplates, probeTemplates })
            foreach (var t in arr)
            {
                if (t == null) continue;
                t.GetComponentsInChildren(true, mfs);
                foreach (var mf in mfs)
                {
                    var m = mf.sharedMesh;
                    if (m == null || !m.isReadable) continue;
                    var id = m.GetEntityId();
                    if (aimBaked.Add(id)) ids.Add(id);
                }
            }
        if (ids.Count == 0) return;
        var opts = AimCookingOptions;
        aimBakeJob = Task.Run(() => { foreach (var id in ids) Physics.BakeMesh(id, false, opts); });
    }

    // MeshCollider 기본 굽기 옵션과 같아야 미리 구운 결과를 다시 쓴다
    const MeshColliderCookingOptions AimCookingOptions = MeshColliderCookingOptions.CookForFasterSimulation | MeshColliderCookingOptions.EnableMeshCleaning
        | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase;
}
