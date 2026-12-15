using System.Collections.Generic;
using UnityEngine;

// 광물을 다 캐면 매장지가 부서지는 연출:
//  1) 광물 모델과 같은 재질을 입힌 돌 조각이 사방으로 튀고, 땅에 한두 번 튕긴 뒤 작아지며 사라진다
//  2) 광물 색으로 빛나는 작은 파편이 흩어진다
// 파티클 시스템은 광물 종류마다 한 번만 만들고 재사용한다 (채굴할 때마다 오브젝트를 새로 만들지 않는다).
public partial class GameManager
{
    readonly Dictionary<int, ParticleSystem> shatterChunks = new Dictionary<int, ParticleSystem>();
    readonly Dictionary<int, ParticleSystem> shatterGlints = new Dictionary<int, ParticleSystem>();
    Transform shatterFloor;   // 조각이 튕길 땅 높이 (채굴 위치로 옮겨 쓴다)
    static Mesh chunkMesh;

    const int ShatterChunkCount = 11;   // 조각이 커져서(8~20cm) 수는 조금 줄였다 (전 14)
    const int ShatterGlintCount = 26;

    // ---------- 조정 값 ----------
    public static float ShardMinM = 0.08f, ShardMaxM = 0.20f;   // 파편 한 조각의 가장 긴 변 (m). 예전 1~4cm는 3인칭 거리에서 보이지 않았다
    public static float ShatterFlashPeak = 3.2f;                // 마지막 타격 3D 섬광: 광물 색 점광원의 최대 세기
    public static float ShatterFlashRange = 6f;                 // 빛이 닿는 거리 (m)
    public static float ShatterFlashTime = 0.22f;               // 켜졌다 꺼지는 시간 (초): 짧게, 화면 전체가 번쩍이지 않게 주변만 밝힌다
    public static float ShatterSfxVol = 0.85f;                  // 깨짐 강화음(shatter_big) 크기 (Sfx.Harvest 위에 겹친다)

    Light shatterFlash;          // 섬광 빛은 하나만 만들어 재사용한다
    float shatterFlashT = -1f;   // 섬광 시작 뒤 흐른 시간 (<0 이면 꺼짐)

    // VARCO 3D로 만든 광물별 파편 모델 (StreamingAssets/Models/shard_*.glb). 없으면 상자 조각을 쓴다.
    static readonly string[] ShardModels = { "Models/shard_blue.glb", "Models/shard_gold.glb", "Models/shard_violet.glb", "Models/shard_lava.glb" };
    readonly Dictionary<int, Mesh> shardMesh = new Dictionary<int, Mesh>();
    readonly Dictionary<int, Material> shardMat = new Dictionary<int, Material>();
    readonly Dictionary<int, float> shardMeshSize = new Dictionary<int, float>();
    readonly HashSet<int> shardApplied = new HashSet<int>();
    bool shardsRequested;

    // 게임 시작 때 한 번 불러 둔다 (채굴 때 기다리지 않게)
    async void PreloadShardModels()
    {
        if (shardsRequested) return;
        shardsRequested = true;
        for (int ore = 0; ore < ShardModels.Length; ore++)
        {
            var tpl = await LoadGlbTemplateRaw(ShardModels[ore], 1f);
            if (tpl == null) continue;
            var mf = tpl.GetComponentInChildren<MeshFilter>(true);
            var mr = tpl.GetComponentInChildren<MeshRenderer>(true);
            if (mf != null && mf.sharedMesh != null && mr != null && mr.sharedMaterial != null)
            {
                // 파편이 제자리에서 돌도록 메시 중심을 원점으로 옮긴 사본을 만든다
                var src = mf.sharedMesh;
                var m = Instantiate(src);
                var c = src.bounds.center;
                var v = m.vertices;
                for (int i = 0; i < v.Length; i++) v[i] -= c;
                m.vertices = v;
                m.RecalculateBounds();
                var sz = m.bounds.size;
                shardMeshSize[ore] = Mathf.Max(0.0001f, Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z)));
                shardMesh[ore] = m;
                shardMat[ore] = mr.sharedMaterial;
            }
            else Debug.LogWarning("[Shard] 파편 모델에서 메시를 찾지 못했습니다: " + ShardModels[ore]);
        }
    }

    // 파편 모델이 준비됐으면 이 광물의 조각 파티클을 모델로 바꾼다 (한 번만)
    bool ApplyShardModel(ParticleSystem ps, int ore)
    {
        if (!shardMesh.TryGetValue(ore, out var mesh) || mesh == null) return false;
        if (shardApplied.Add(ore))
        {
            var pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.mesh = mesh;
            pr.sharedMaterial = shardMat[ore];
            var main = ps.main;
            main.startSize3D = false;
            main.startSize = new ParticleSystem.MinMaxCurve(ShardMinM, ShardMaxM);   // 가장 긴 변 기준 8~20cm (모델 크기를 1로 맞춘 뒤 곱한다)
        }
        return true;
    }

    void SpawnOreShatter(Deposit d)
    {
        if (d == null) return;
        int ore = Mathf.Clamp(d.ore, 0, OreGlow.Length - 1);
        // 광물이 부서지는 빛: 광물 색, 반투명 (흰색이면 화면이 번쩍인다)
        Color pop = OreGlow[ore];
        VfxPop(VfxShatterTex, d.pos + Vector3.up * 0.8f, new Vector2(1.8f, 1.8f), 0.55f, new Color(pop.r, pop.g, pop.b, 0.45f));
        Material rockMat = null;
        if (d.renderers != null)
            foreach (var r in d.renderers) if (r != null && r.sharedMaterial != null) { rockMat = r.sharedMaterial; break; }

        // 광물 크기에 맞춰 조각 크기를 조금 바꾼다 (작은 광물 ×0.85 ~ 큰 광물 ×1.15. 기준 크기는 ShardMinM~ShardMaxM)
        float size = 1f;
        float sizeK = 1f;
        if (d.t != null)
        {
            var s = d.t.lossyScale;
            size = Mathf.Clamp((s.x + s.y + s.z) / 3f, 0.4f, 0.8f);
            sizeK = Mathf.Lerp(0.85f, 1.15f, (size - 0.4f) / 0.4f);
        }
        ShatterFlashAt(d.pos + Vector3.up * 0.6f, pop);
        Sfx.Play("shatter_big", ShatterSfxVol);

        if (shatterFloor == null) shatterFloor = new GameObject("ShatterFloor").transform;
        shatterFloor.position = new Vector3(d.pos.x, SurfaceY(d.pos.x, d.pos.z) + 0.02f, d.pos.z);
        shatterFloor.rotation = Quaternion.identity;   // 평면의 법선 = 위쪽

        Vector3 at = d.pos + Vector3.up * 0.35f * size;

        var chunks = GetShatterChunks(ore, rockMat);
        if (chunks != null)
        {
            chunks.transform.position = at;
            var main = chunks.main;
            // 조각 크기(ShardMinM~ShardMaxM)는 터질 때마다 다시 넣는다: 실행 중에 값을 바꿔도 다음 파편부터 바로 반영된다
            if (ApplyShardModel(chunks, ore))
            {
                // VARCO 파편 모델: 모양을 살리려고 가로·세로·깊이를 같은 비율로 키운다 (모델 크기를 1로 맞춘 뒤 곱한다)
                main.startSize = new ParticleSystem.MinMaxCurve(ShardMinM, ShardMaxM);
                main.startSizeMultiplier = sizeK / shardMeshSize[ore];
            }
            else
            {
                main.startSizeX = new ParticleSystem.MinMaxCurve(ShardMinM, ShardMaxM);
                main.startSizeY = new ParticleSystem.MinMaxCurve(ShardMinM * 0.6f, ShardMaxM * 0.6f);
                main.startSizeZ = new ParticleSystem.MinMaxCurve(ShardMinM * 0.9f, ShardMaxM * 0.85f);
                main.startSizeXMultiplier = sizeK;
                main.startSizeYMultiplier = sizeK;
                main.startSizeZMultiplier = sizeK;
            }
            // 새 UI: 가까이서 캘 때 조각이 카메라를 덮지 않게 카메라 반대쪽 위로 튀게 하고 수를 줄인다 (HbStaging.cs)
            chunks.Emit(HbDebrisAim(chunks, at, ShatterChunkCount));
        }

        var glints = GetShatterGlints(ore);
        if (glints != null)
        {
            glints.transform.position = at;
            glints.Emit(HbDebrisAim(glints, at, ShatterGlintCount));
        }
    }

    ParticleSystem GetShatterChunks(int ore, Material rockMat)
    {
        if (shatterChunks.TryGetValue(ore, out var ps) && ps != null) return ps;
        if (chunkMesh == null) chunkMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        var go = new GameObject("OreShatterChunks" + ore);
        ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = ShatterChunkCount * 4;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5.5f);
        main.gravityModifier = 1.4f;
        main.startSize3D = true;   // 가로·세로·깊이를 따로 줘서 납작하고 길쭉한 돌 조각처럼 보이게 한다
        main.startSizeX = new ParticleSystem.MinMaxCurve(ShardMinM, ShardMaxM);              // 8~20cm
        main.startSizeY = new ParticleSystem.MinMaxCurve(ShardMinM * 0.6f, ShardMaxM * 0.6f); // 납작하게
        main.startSizeZ = new ParticleSystem.MinMaxCurve(ShardMinM * 0.9f, ShardMaxM * 0.85f);
        main.startRotation3D = true;
        main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = Color.white;

        var emission = ps.emission;
        emission.enabled = false;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;   // 위쪽 반구로 튄다
        shape.radius = 0.35f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.separateAxes = true;
        rot.x = new ParticleSystem.MinMaxCurve(-8f, 8f);
        rot.y = new ParticleSystem.MinMaxCurve(-8f, 8f);
        rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);

        // 끝 무렵에 작아지며 사라진다
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.65f, 1f), new Keyframe(1f, 0f)));

        // 땅에 튕긴다 (지면 높이의 평면)
        if (shatterFloor == null) shatterFloor = new GameObject("ShatterFloor").transform;
        var col = ps.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.Planes;
        col.SetPlane(0, shatterFloor);
        col.bounce = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
        col.dampen = new ParticleSystem.MinMaxCurve(0.35f, 0.55f);
        col.radiusScale = 0.5f;   // 조각이 커져서 땅에 반쯤 묻히지 않게

        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Mesh;
        pr.mesh = chunkMesh;
        pr.alignment = ParticleSystemRenderSpace.World;
        // 광물 모델의 재질을 그대로 쓴다 (없으면 광물 색의 기본 재질)
        if (rockMat != null) pr.sharedMaterial = rockMat;
        else
        {
            // 대체 재질은 광물 종류마다 하나씩 만들어 이 파티클 오브젝트가 지워질 때 함께 해제한다 (ShatterMatOwner)
            var sh = Shader.Find("Standard");
            var m = new Material(sh != null ? sh : Shader.Find("Legacy Shaders/Diffuse")) { name = "ShatterFallback" + ore };
            m.color = OreGlow[ore] * 0.6f;
            pr.sharedMaterial = m;
            go.AddComponent<ShatterMatOwner>().mat = m;
        }
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = true;

        shatterChunks[ore] = ps;
        return ps;
    }

    ParticleSystem GetShatterGlints(int ore)
    {
        if (shatterGlints.TryGetValue(ore, out var ps) && ps != null) return ps;

        var go = new GameObject("OreShatterGlints" + ore);
        ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = ShatterGlintCount * 4;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.85f);   // 제미나이 검수: 빛 조각이 작고 짧았다
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 7.5f);
        main.gravityModifier = 0.9f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
        Color c = OreGlow[ore];
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(c.r, c.g, c.b, 0.75f), Color.Lerp(c, Color.white, 0.2f) * new Color(1f, 1f, 1f, 0.6f));

        var emission = ps.emission;
        emission.enabled = false;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.3f;

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;

        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Stretch;   // 빠르게 날아가는 빛 조각처럼 늘려 그린다
        pr.velocityScale = 0.06f;
        pr.lengthScale = 1.2f;
        pr.sharedMaterial = SparkMat();
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        shatterGlints[ore] = ps;
        return ps;
    }

    // 마지막 타격 3D 섬광: 광물 색 점광원이 짧게 켜졌다 꺼진다 (화면 전체가 아니라 주변 땅과 바위만 밝힌다)
    void ShatterFlashAt(Vector3 pos, Color c)
    {
        if (shatterFlash == null)
        {
            var go = new GameObject("ShatterFlash");
            shatterFlash = go.AddComponent<Light>();
            shatterFlash.type = LightType.Point;
            shatterFlash.shadows = LightShadows.None;
            shatterFlash.renderMode = LightRenderMode.ForcePixel;
            shatterFlash.enabled = false;
        }
        shatterFlash.transform.position = pos;
        shatterFlash.color = Color.Lerp(c, Color.white, 0.35f);
        shatterFlash.range = ShatterFlashRange;
        shatterFlash.intensity = ShatterFlashPeak;
        shatterFlash.enabled = true;
        bool wasOff = shatterFlashT < 0f;
        shatterFlashT = 0f;
        if (wasOff) StartCoroutine(ShatterFlashCo());
    }

    System.Collections.IEnumerator ShatterFlashCo()
    {
        while (shatterFlashT >= 0f && shatterFlash != null)
        {
            shatterFlashT += Time.deltaTime;
            float k = shatterFlashT / Mathf.Max(0.01f, ShatterFlashTime);
            if (k >= 1f) break;
            shatterFlash.intensity = ShatterFlashPeak * (1f - k) * (1f - k);   // 바로 밝고 빠르게 잦아든다
            yield return null;
        }
        if (shatterFlash != null) shatterFlash.enabled = false;
        shatterFlashT = -1f;
    }

    // 컴포넌트가 꺼지면 코루틴이 끊긴다. shatterFlashT가 0 이상으로 남으면 다음 섬광이 코루틴을 다시 시작하지 않아
    // 빛이 켜진 채 남는다: 끌 때 섬광 상태를 비운다 (GameManager에 OnDisable은 여기 하나)
    void OnDisable()
    {
        shatterFlashT = -1f;
        if (shatterFlash != null) shatterFlash.enabled = false;
    }
}

// 파편 파티클이 만든 대체 재질을 오브젝트와 함께 해제한다
sealed class ShatterMatOwner : MonoBehaviour
{
    public Material mat;
    void OnDestroy() { if (mat != null) Destroy(mat); }
}
