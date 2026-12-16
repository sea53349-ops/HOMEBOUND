using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager에서 떼어 낸 행성 진입 묶음 (함수는 옮기기만 했다): 행성 진입·정리, 땅 바꾸기, 대기·조명, 땅 높이(SurfaceY).
// 지형 메시·지표 텍스처는 GameManager.Terrain.cs, 하늘은 GameManager.Sky.cs, 소품 배치는 GameManager.Props.cs, 매장지·바위·장애물은 GameManager.Deposits.cs.
public partial class GameManager
{
    // ---------- 모드 전환 ----------

    // deferEnv: 잔돌·대기 입자·행성 효과(SpawnEnvDetail, 75~100ms)를 만들지 않는다. 행성 이동이 검은 화면 뒤에서 다음 프레임들에 나눠 만든다 (Travel.cs)
    void EnterPlanet(int p, bool deferEnv = false)
    {
        var def = Balance.Planets[p];
        GameLog.Write("행성 진입: " + def.name + " (세이브 칸 " + GameState.Slot + ")");
        mode = Mode.Planet;
        planetIndex = p;
        HbLookCancel();   // 새 UI: 기지 돌아보기 도중 행성이 바뀌면 그만둔다 (이동·불러오기·새 게임)
        ClearPlanet();
        if (endingFlight) Sfx.StopAmbience(); else Sfx.PlayAmbience(p);   // 귀환 비행 중에는 행성 소리를 깔지 않는다

        // 땅을 먼저 만든다: 바위·지형 소품·매장지 높이가 이 땅을 기준으로 정해진다
        ApplyPlanetGround(p);

        planetRoot = new GameObject("Planet_" + p).transform;
        // 행성 맵은 시드로 고정: 매번 같은 자리에 바위와 매장지가 있다
        var rng = new System.Random(7000 + p * 7919);
        var rockPos = new List<Vector3>();
        obstacles.Clear();
        SpawnPlanetRocks(def, p, rng, rockPos);
        SpawnLandmarks(def, p, rng, rockPos);
        SpawnDecor(def, p, rng, rockPos);
        SpawnHeroProp(def, p, rockPos);
        SpawnMapFill(def, p);   // 지평선 실루엣 + 탐험 랜드마크 (MapFill.cs)
        // 이 행성의 탐사선(단계별)을 착륙 지점 앞에 세운다 (광물보다 먼저: 광물이 탐사선 자리를 피한다)
        SpawnParkedProbe(p);
        SpawnPlanetDeposits(def, p, rng, rockPos);
        // 이 행성의 탐사기지: 세운 적이 있으면 단계별 모델로 보인다
        RefreshBase();
        bgTint = def.tint;

        probe.position = new Vector3(LandingX, SurfaceY(LandingX, 0f) + 0.5f, 0f);   // 다 큰 기지 바깥에 착륙
        probeVel = Vector3.zero;
        scanCooldownLeft = 0f;
        scanActive = false;   // 이전 행성의 스캔 파동이 새 행성에 이어지지 않게
        ResetAreaBuff();
        ShowFeedback("착륙: " + def.name + " - " + def.desc);
        if (!deferEnv) SpawnEnvDetail(def, p);   // 잔돌 + 대기 파티클 (EnvDetail.cs): 광물·기지·탐사선 자리와 착륙 위치가 정해진 뒤
        // 조준용 메시 충돌체(기지·세워 둔 탐사선, 2~3만 면)를 여기서 굽는다: 착륙 뒤 첫 프레임(조준 판정)에서 구우면 30ms 넘게 멈춘다.
        // 이동 비행·새 게임은 이 함수가 검은 화면 뒤에서 불린다
        EnsureAimColliders(baseRoot);
        if (parkedProbe != null) EnsureAimColliders(parkedProbe.transform);
        RequestUnloadUnused();
    }

    // 행성을 바꾼 뒤 이전 행성에서만 쓰던 텍스처·메시·재질을 내린다.
    // EnterPlanet은 로딩 화면·이동 비행의 검은 화면·오프닝 정리 구간 뒤에서 불린다. Destroy는 프레임 끝에 처리되므로 한 프레임 기다린 뒤 한 번만 부른다
    bool unloadPending;

    void RequestUnloadUnused()
    {
        if (unloadPending || !isActiveAndEnabled) return;
        unloadPending = true;
        StartCoroutine(UnloadUnusedNextFrame());
    }

    System.Collections.IEnumerator UnloadUnusedNextFrame()
    {
        yield return null;
        unloadPending = false;
        Resources.UnloadUnusedAssets();
    }

    void ClearPlanet()
    {
        foreach (var p in pings) RetirePing(p);   // 고리는 지우지 않고 풀에 되돌린다
        pings.Clear();
        ResetHazard();   // 진행 중이던 재해를 끝낸다 (새 행성의 안개를 깔기 전에 되돌려야 한다)

        if (planetRoot != null) Destroy(planetRoot.gameObject);
        planetRoot = null;
        deposits.Clear();
        HbOreMarksClear();   // 새 UI: 이전 행성의 광물 표식을 지운다 (HbOreMarks.cs)
        FreeScatterMeshes();   // 합친 잔돌 메시는 오브젝트와 함께 지워지지 않으므로 따로 해제한다 (EnvDetail.cs)
        ambientRoot = null;
        ambientFx.Clear();
    }

    // 행성 땅: 걸을 수 있는 원형 지형 메시 + 행성별 파노라마 스카이박스.
    // 높이는 SurfaceY(곡면 + 완만한 기복)로 정해서 캐릭터 높이와 항상 맞는다.
    void ApplyPlanetGround(int p)
    {
        var def = Balance.Planets[p];
        groundR = def.half * 3.5f;               // 곡률 반지름: 가장자리가 완만하게 휜다
        noiseOff = new Vector2(p * 37.1f + 11f, p * 19.3f + 5f);

        // 이전 행성의 지형 메시·재질을 함께 해제한다 (GameObject만 지우면 메모리가 계속 샌다)
        if (terrain != null)
        {
            var oldMf = terrain.GetComponent<MeshFilter>();
            var oldMr = terrain.GetComponent<MeshRenderer>();
            if (oldMf != null && oldMf.sharedMesh != null) Destroy(oldMf.sharedMesh);
            if (oldMr != null && oldMr.sharedMaterial != null) Destroy(oldMr.sharedMaterial);
            Destroy(terrain);
        }
        terrain = BuildTerrain(def);
        ReleaseGroundTextures(def.mapFile);   // 떠난 행성의 지표 텍스처 캐시를 지운다 (GameManager.Terrain.cs). 행성 4곳 모두 들고 있으면 약 260MB
        ApplySky(def);
        ApplyAtmosphere(def);
    }

    // 대기감: 먼 땅이 행성색 안개에 옅게 묻혀 깊이감이 생긴다
    void ApplyAtmosphere(Balance.PlanetDef def)
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        // 안개색을 하늘의 지평선 색에 맞춘다: 먼 땅이 하늘 색으로 녹아들어 땅과 하늘의 경계가 자연스러워진다
        RenderSettings.fogColor = def.sky != null && skyHorizon.TryGetValue(def.sky, out var horizon)
            ? horizon
            : Color.Lerp(def.tint, new Color(0.45f, 0.55f, 0.75f), 0.35f);
        int p = System.Array.IndexOf(Balance.Planets, def);
        if (p < 0) p = planetIndex;
        p = Mathf.Clamp(p, 0, SunColor.Length - 1);
        // 땅 가장자리를 안개가 덮어 스카이박스와의 경계가 덜 보이게 (행성별 값: FogDensity, GameManager.cs)
        RenderSettings.fogDensity = FogDensity[p];
        if (sun == null) sun = FindAnyObjectByType<Light>();
        if (sun != null)
        {
            sun.color = SunColor[p];
            sun.intensity = SunIntensity[p];
            sun.transform.rotation = Quaternion.Euler(SunEuler[p]);
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = AmbSky[p];
        RenderSettings.ambientEquatorColor = AmbEquator[p];
        RenderSettings.ambientGroundColor = AmbGround[p];
    }


    // 주어진 (x,z) 위치의 땅 높이: 평평한 바닥 + 가끔 솟는 기복. 곡면(구형)은 쓰지 않는다.
    float SurfaceY(float x, float z)
    {
        return Bumps(x, z);
    }

    float Bumps(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float flat = Mathf.Clamp01((r - 10f) / 25f);
        // 대부분 평평하고, 노이즈가 높은 곳에만 작은 언덕이 솟는다 (최대 약 1.5)
        float n = Mathf.PerlinNoise(x * 0.03f + noiseOff.x, z * 0.03f + noiseOff.y);
        float hill = Mathf.Max(0f, n - 0.62f) / 0.38f;
        // 넓은 능선: 완만한 긴 언덕이 맵 바깥쪽에 흐른다 (기지 주변은 flat 때문에 평평하게 유지)
        float ridge = Mathf.Max(0f, Mathf.PerlinNoise(x * 0.011f + noiseOff.y, z * 0.011f + noiseOff.x) - 0.45f) * 2.2f;
        return hill * hill * 1.5f * flat + ridge * ridge * 4f * flat;
    }
}
