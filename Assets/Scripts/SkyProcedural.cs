using UnityEngine;

// 절차적 하늘: 파노라마 그림(해상도가 낮아 흐릿했다) 대신 셰이더가 시선 방향으로 하늘을 그린다 (Resources/Shaders/ProceduralSky.shader)
//  - 행성마다 색·성운·하늘에 뜬 큰 행성을 다르게 한다. 하늘의 큰 행성은 '다음 목적지' 느낌으로 다음 행성 색을 쓴다 (용암 행성에선 지구)
//  - 지평선 색은 안개색으로도 쓴다 (ApplyAtmosphere가 skyHorizon을 읽는다)
public partial class GameManager
{
    struct SkyPreset
    {
        public Color zenith, horizon, ground, nebA, nebB, sun, planetA, planetB, planetRim;
        public float horizonHeight, nebula, nebulaScale, band, starDensity, starBright, planetRadius, moonRadius, seed;
        public Vector3 bandAxis, sunDir, planetDir, moonDir;
    }

    static readonly SkyPreset[] SkyPresets =
    {
        // 0 암석 행성: 차가운 회청색 밤, 보라·파랑 성운, 하늘엔 푸른 얼음 행성
        new SkyPreset {
            zenith = new Color(0.008f, 0.011f, 0.03f), horizon = new Color(0.17f, 0.17f, 0.21f), ground = new Color(0.05f, 0.05f, 0.06f), horizonHeight = 0.25f,
            nebA = new Color(0.32f, 0.16f, 0.55f), nebB = new Color(0.08f, 0.3f, 0.6f), nebula = 0.55f, nebulaScale = 2.0f,
            bandAxis = new Vector3(0.35f, 0.85f, 0.25f), band = 0.8f, starDensity = 1.0f, starBright = 1.5f,
            sun = new Color(1f, 0.88f, 0.72f), sunDir = new Vector3(0.5f, 0.18f, 0.85f),
            planetDir = new Vector3(-0.55f, 0.42f, 0.72f), planetRadius = 0.2f,
            planetA = new Color(0.55f, 0.75f, 0.95f), planetB = new Color(0.2f, 0.35f, 0.55f), planetRim = new Color(0.55f, 0.85f, 1f),
            moonDir = new Vector3(-0.2f, 0.62f, 0.76f), moonRadius = 0.035f, seed = 1.3f },
        // 1 얼음 행성: 청록 극지 하늘, 오로라 빛 성운, 하늘엔 보라 크리스탈 행성
        new SkyPreset {
            zenith = new Color(0.006f, 0.02f, 0.05f), horizon = new Color(0.25f, 0.4f, 0.52f), ground = new Color(0.08f, 0.12f, 0.16f), horizonHeight = 0.3f,
            nebA = new Color(0.05f, 0.55f, 0.5f), nebB = new Color(0.15f, 0.3f, 0.75f), nebula = 0.7f, nebulaScale = 1.6f,
            bandAxis = new Vector3(-0.2f, 0.9f, 0.4f), band = 0.7f, starDensity = 1.1f, starBright = 1.6f,
            sun = new Color(0.85f, 0.95f, 1f), sunDir = new Vector3(-0.6f, 0.2f, 0.78f),
            planetDir = new Vector3(0.6f, 0.38f, 0.7f), planetRadius = 0.17f,
            planetA = new Color(0.65f, 0.4f, 0.9f), planetB = new Color(0.3f, 0.15f, 0.5f), planetRim = new Color(0.8f, 0.6f, 1f),
            moonDir = new Vector3(0.35f, 0.6f, 0.72f), moonRadius = 0.03f, seed = 2.7f },
        // 2 크리스탈 행성: 자줏빛 하늘, 분홍·파랑 성운, 하늘엔 붉은 용암 행성
        new SkyPreset {
            zenith = new Color(0.02f, 0.008f, 0.05f), horizon = new Color(0.3f, 0.17f, 0.4f), ground = new Color(0.08f, 0.04f, 0.1f), horizonHeight = 0.28f,
            nebA = new Color(0.7f, 0.2f, 0.6f), nebB = new Color(0.2f, 0.25f, 0.8f), nebula = 0.8f, nebulaScale = 2.4f,
            bandAxis = new Vector3(0.6f, 0.7f, -0.3f), band = 0.9f, starDensity = 1.2f, starBright = 1.5f,
            sun = new Color(1f, 0.8f, 0.95f), sunDir = new Vector3(0.3f, 0.22f, -0.9f),
            planetDir = new Vector3(-0.5f, 0.45f, -0.74f), planetRadius = 0.22f,
            planetA = new Color(0.95f, 0.45f, 0.25f), planetB = new Color(0.35f, 0.08f, 0.06f), planetRim = new Color(1f, 0.55f, 0.35f),
            moonDir = new Vector3(-0.25f, 0.68f, -0.69f), moonRadius = 0.04f, seed = 4.1f },
        // 3 용암 행성: 연기 낀 붉은 하늘, 주황·암적색 성운, 하늘엔 멀리 푸른 지구 (집)
        new SkyPreset {
            zenith = new Color(0.025f, 0.008f, 0.006f), horizon = new Color(0.42f, 0.15f, 0.06f), ground = new Color(0.1f, 0.03f, 0.02f), horizonHeight = 0.32f,
            nebA = new Color(0.75f, 0.28f, 0.08f), nebB = new Color(0.45f, 0.06f, 0.1f), nebula = 0.75f, nebulaScale = 1.8f,
            bandAxis = new Vector3(0.1f, 0.8f, 0.6f), band = 0.5f, starDensity = 0.8f, starBright = 1.3f,
            sun = new Color(1f, 0.6f, 0.35f), sunDir = new Vector3(-0.4f, 0.15f, -0.9f),
            planetDir = new Vector3(0.55f, 0.5f, 0.67f), planetRadius = 0.12f,
            planetA = new Color(0.25f, 0.55f, 0.95f), planetB = new Color(0.15f, 0.45f, 0.25f), planetRim = new Color(0.5f, 0.8f, 1f),
            moonDir = new Vector3(0.68f, 0.55f, 0.48f), moonRadius = 0.025f, seed = 6.6f },
    };

    static Shader proceduralSkyShader;

    // 성공하면 true. 셰이더를 못 찾으면 예전 파노라마 그림으로 돌아간다
    bool ApplyProceduralSky(Balance.PlanetDef def, bool space)
    {
        if (proceduralSkyShader == null)
            proceduralSkyShader = Resources.Load<Shader>("Shaders/ProceduralSky") ?? Shader.Find("Homebound/ProceduralSky");
        if (proceduralSkyShader == null || !proceduralSkyShader.isSupported) return false;

        int p = System.Array.IndexOf(Balance.Planets, def);
        if (p < 0) p = 0;
        var s = SkyPresets[Mathf.Clamp(p, 0, SkyPresets.Length - 1)];

        skyMat = new Material(proceduralSkyShader);
        skyMat.SetColor("_ZenithColor", s.zenith);
        // 우주 공간: 지평선·땅이 없다. 사방이 별과 성운이고, 지평선 연무 대신 아주 옅은 성운빛만
        skyMat.SetColor("_HorizonColor", space ? Color.Lerp(s.zenith, s.nebB, 0.12f) : s.horizon);
        skyMat.SetColor("_GroundColor", space ? Color.Lerp(s.zenith, s.nebB, 0.12f) : s.ground);
        skyMat.SetFloat("_HorizonHeight", space ? 0.6f : s.horizonHeight);
        if (space) skyMat.EnableKeyword("SKY_SPACE");
        skyMat.SetFloat("_StarDensity", s.starDensity);
        skyMat.SetFloat("_StarBrightness", s.starBright);
        skyMat.SetColor("_NebulaColorA", s.nebA);
        skyMat.SetColor("_NebulaColorB", s.nebB);
        skyMat.SetFloat("_NebulaStrength", s.nebula);
        skyMat.SetFloat("_NebulaScale", s.nebulaScale);
        skyMat.SetVector("_BandAxis", s.bandAxis);
        skyMat.SetFloat("_BandStrength", s.band);
        // 해 방향은 장면의 태양광과 맞춘다 (없으면 프리셋)
        Vector3 sunDir = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : s.sunDir;
        if (sunDir.y < 0.05f) sunDir.y = 0.05f;
        skyMat.SetVector("_SunDir", sunDir.normalized);
        skyMat.SetColor("_SunColor", s.sun);
        skyMat.SetFloat("_SunSize", 0.25f);
        skyMat.SetVector("_PlanetDir", s.planetDir);
        skyMat.SetFloat("_PlanetRadius", s.planetRadius);
        skyMat.SetColor("_PlanetColorA", s.planetA);
        skyMat.SetColor("_PlanetColorB", s.planetB);
        skyMat.SetColor("_PlanetRim", s.planetRim);
        skyMat.SetVector("_MoonDir", s.moonDir);
        skyMat.SetFloat("_MoonRadius", s.moonRadius);
        skyMat.SetFloat("_Seed", s.seed);

        RenderSettings.skybox = skyMat;
        cam.clearFlags = CameraClearFlags.Skybox;
        // 안개색 = 지평선 색 (먼 땅이 하늘로 녹아든다)
        if (def.sky != null) skyHorizon[def.sky] = s.horizon;
        return true;
    }
}
