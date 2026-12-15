using System.Collections.Generic;
using UnityEngine;

// 맵 빈 공간 채우기 (레벨 디자인 제안 1·3·4번)
//  - 지평선 실루엣: 맵 밖 둘레에 큰 바위산을 둘러서 세계가 이어진 느낌을 준다 (걸을 수 없음, 장애물 아님)
//  - 랜드마크 2종: 탐사선 잔해·신호 탑을 행성마다 한 개씩 놓아 탐험 목표가 된다 (장애물)
//  - 행성 고유 랜드마크: landmark_<행성>_1.glb (암석 아치·얼음 아치·쪼개진 정동석·현무암 기둥, VARCO 3D) 하나씩
//  - 지평선 바위산·잔해·신호탑은 한 모델을 모든 행성이 같이 쓰므로, 행성 색을 곱해 물들인다 (재질 복제 없이 MaterialPropertyBlock)
//  - 지형 능선은 GameManager.Bumps에서 처리한다
// 모델 파일이 없으면 그 요소만 건너뛴다.
public partial class GameManager
{
    const string HorizonModel = "Models/horizon_mesa.glb";
    const string WreckModel = "Models/prop_probe_wreck.glb";
    const string TowerModel = "Models/prop_signal_tower.glb";

    GameObject horizonTemplate;
    GameObject wreckTemplate;
    GameObject towerTemplate;
    readonly GameObject[] landmarkTemplates = new GameObject[4];
    static readonly string[] PlanetKey = { "rock", "ice", "crystal", "lava" };
    // 행성 고유 랜드마크 크기(가장 긴 변, m)와 놓을 각도(튜토리얼 소품 HeroAngle 기준)·반경(맵 반경 배율)
    static readonly float[] LandmarkSize = { 16f, 15f, 11f, 17f };
    static readonly float[] LandmarkAngle = { 175f, -160f, 160f, 185f };
    static readonly float[] LandmarkRadius = { 0.68f, 0.62f, 0.6f, 0.66f };

    // 행성별 물들이기 색 (재질 색에 곱한다). 지평선: 행성 지면·하늘 톤 / 인공물(잔해·신호탑): 절반만 섞어 금속 느낌은 남긴다
    //  암석: 푸른 회색 (키아트 톤), 얼음: 옅은 하늘색, 크리스탈: 어두운 보라 (흰 첨탑이 튀던 문제), 용암: 검붉은 현무암
    static readonly Color[] HorizonTint = { new Color(0.56f, 0.6f, 0.68f), new Color(0.78f, 0.9f, 1.05f), new Color(0.46f, 0.36f, 0.62f), new Color(0.36f, 0.24f, 0.21f) };

    async System.Threading.Tasks.Task LoadMapFillAssets()
    {
        horizonTemplate = await LoadGlbTemplate(HorizonModel, 22f);
        wreckTemplate = await LoadGlbTemplate(WreckModel, 6f);
        towerTemplate = await LoadGlbTemplate(TowerModel, 9f);
        // 행성 고유 랜드마크: 없으면 그 행성만 건너뛴다 (로딩 진행률 수에는 넣지 않는다)
        for (int i = 0; i < landmarkTemplates.Length; i++)
            landmarkTemplates[i] = await LoadGlbTemplateRaw("Models/landmark_" + PlanetKey[i] + "_1.glb", LandmarkSize[i]);
        await LoadHarmonyRelicAssets();   // 하모니 호 잔해 (HarmonyLogs.cs)
    }

    // 재질을 복제하지 않고 렌더러마다 색만 곱한다 (Standard: _Color, glTFast: baseColorFactor).
    // 템플릿 재질은 모든 행성이 같이 쓰므로 직접 바꾸면 안 된다
    static MaterialPropertyBlock tintMpb;
    static void TintRenderers(GameObject go, Color tint)
    {
        if (tintMpb == null) tintMpb = new MaterialPropertyBlock();
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null) continue;
                tintMpb.Clear();
                if (m.HasProperty("baseColorFactor")) tintMpb.SetColor("baseColorFactor", m.GetColor("baseColorFactor") * tint);
                if (m.HasProperty("_Color")) tintMpb.SetColor("_Color", m.GetColor("_Color") * tint);
                if (m.HasProperty("_BaseColor")) tintMpb.SetColor("_BaseColor", m.GetColor("_BaseColor") * tint);
                r.SetPropertyBlock(tintMpb, i);
            }
        }
    }

    // 발밑에서 가장 낮은 땅에 맞춰 놓는다: 맵 가장자리 언덕 경사에 놓인 큰 바위산·첨탑이 낮은 쪽에서 떠 보이지 않게
    void PlaceOnLowestGround(GameObject go, float x, float z, float sink)
    {
        go.transform.position = new Vector3(x, SurfaceY(x, z), z);
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        float low = float.MaxValue;
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
                low = Mathf.Min(low, SurfaceY(x + i * b.extents.x * 0.45f, z + j * b.extents.z * 0.45f));
        go.transform.position += new Vector3(x - b.center.x, low + sink - b.min.y, z - b.center.z);
    }

    // 지평선 실루엣과 랜드마크를 놓는다. 전용 난수를 써서 기존 바위·광물 배치는 그대로 둔다.
    void SpawnMapFill(Balance.PlanetDef def, int p)
    {
        var rng = new System.Random(9100 + p * 311);

        // 지평선: 땅 가장자리(반경 half+15 이후 언덕) 바깥에 놓는다
        if (horizonTemplate != null)
        {
            int count = 12;
            for (int i = 0; i < count; i++)
            {
                float a = (i + (float)rng.NextDouble() * 0.6f) * Mathf.PI * 2f / count;
                float r = def.half + 62f + (float)rng.NextDouble() * 18f;
                float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                var go = Instantiate(horizonTemplate);
                go.SetActive(true);
                go.transform.SetParent(planetRoot, false);
                float s = 0.8f + (float)rng.NextDouble() * 0.6f;
                go.transform.localScale = horizonTemplate.transform.localScale * s;
                go.transform.rotation = Quaternion.Euler(0, (float)(rng.NextDouble() * 360.0), 0);
                PlaceOnLowestGround(go, x, z, SinkDepth);
                TintRenderers(go, HorizonTint[Mathf.Clamp(p, 0, 3)]);
            }
        }

        // 랜드마크: 착륙 지점(0°)과 튜토리얼 소품(HeroAngle)을 피해 다른 각도에 놓는다
        float heroA = HeroAngle[p];
        Color manTint = Color.Lerp(Color.white, HorizonTint[Mathf.Clamp(p, 0, 3)], 0.5f);
        if (p != 0)   // 암석 행성은 하모니 호 잔해가 같은 부서진 탐사선이라 장식용은 놓지 않는다 (SpawnHarmonyRelic)
        {
            var wreck = SpawnPoi(wreckTemplate, heroA + 75f, def.half * 0.55f, 0.9f, 2f, false, false, "탐사선 잔해");
            if (wreck != null) TintRenderers(wreck, manTint);
        }
        var tower = SpawnPoi(towerTemplate, heroA - 95f, def.half * 0.42f, 1f, 2f, false, false, "신호 탑");
        if (tower != null) TintRenderers(tower, manTint);
        // 행성 고유 랜드마크: 행성마다 반드시 하나 (모델 자체가 행성 색이라 물들이지 않는다. 암석 아치의 결정은 모델 그림에서 회녹색으로 바꿨다)
        // 가장 낮은 땅에 맞춰 경사에서 뜨지 않게 놓는다
        if (p >= 0 && p < landmarkTemplates.Length)
        {
            if (landmarkTemplates[p] == null) GameLog.Write("[맵] 랜드마크 모델 없음: landmark_" + PlanetKey[p] + "_1.glb");
            else SpawnPoi(landmarkTemplates[p], heroA + LandmarkAngle[p], def.half * LandmarkRadius[p], 1f, LandmarkSize[p] * 0.45f, true, true, "랜드마크");   // 비움 반경 = 모델 크기 45% (예전 40%)
        }
        // 하모니 호 잔해: 행성마다 하나. 스캔하면 신호가 잡히고 가까이 가서 조사하면 기록 조각 (HarmonyLogs.cs)
        SpawnHarmonyRelic(def, p);

        // 기지 주변 잔돌: 기지 밖 빈 바닥에 작은 바위를 드문드문 흩는다 (충돌 없음)
        SpawnBasePebbles(p);
        // 귀환 준비가 끝났다면 기지 위 금색 기둥 (놓치지 않게)
        SpawnEndingBeacon();
    }

    // 기지 주변(바위 군집 밖)에 작은 돌을 흩는다. 장애물이 아니라 바닥이 비어 보이는 것만 막는다.
    void SpawnBasePebbles(int p)
    {
        var t = rockTemplates[p];
        if (t == null) return;
        var rng = new System.Random(9300 + p * 127);
        for (int i = 0; i < 16; i++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float r = BaseMaxR(p) + 9f + (float)rng.NextDouble() * 12f;
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            var go = Instantiate(t);
            go.SetActive(true);
            go.transform.SetParent(planetRoot, false);
            go.transform.localScale = t.transform.localScale * (0.25f + (float)rng.NextDouble() * 0.3f);
            go.transform.rotation = Quaternion.Euler(0, (float)(rng.NextDouble() * 360.0), 0);
            PlaceBottomOnGround(go, x, z, SinkDepth);
        }
    }

    // 기지 위에 금색 빛 기둥 (귀환 준비 완료 표시). 행성을 떠나면 행성 오브젝트와 함께 사라진다.
    void SpawnEndingBeacon()
    {
        if (planetRoot == null || !EndingReady()) return;
        if (planetRoot.Find("EndingBeacon") != null) return;   // 행성 진입과 '귀환 준비 완료' 알림이 겹쳐도 기둥은 하나만
        var basePos = new Vector3(BaseOrigin.x, SurfaceY(BaseOrigin.x, BaseOrigin.z), BaseOrigin.z);
        var go = new GameObject("EndingBeacon");
        go.transform.SetParent(planetRoot, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.SetPosition(0, basePos);
        lr.SetPosition(1, basePos + Vector3.up * 16f);
        lr.startWidth = 0.7f;
        lr.endWidth = 0.25f;
        lr.sharedMaterial = BeamMat;
        lr.startColor = new Color(1f, 0.84f, 0.4f, 0.9f);
        lr.endColor = new Color(1f, 0.84f, 0.4f, 0.2f);
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
    }

    // 기지·탐사선 발밑의 부드러운 그림자 (접지감). 둥근 알파 텍스처를 한 번만 만들어 함께 쓴다.
    static Texture2D blobTex;
    static Material blobMat;
    void AddBlobShadow(Transform parent, float worldRadius)
    {
        if (parent == null || worldRadius <= 0f) return;
        if (blobTex == null)
        {
            blobTex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 31.5f;
                    float a = Mathf.Clamp01(1f - d);
                    blobTex.SetPixel(x, y, new Color(0f, 0f, 0f, a * a));
                }
            blobTex.wrapMode = TextureWrapMode.Clamp;
            blobTex.Apply();
        }
        if (blobMat == null)
        {
            // Sprites/Default: 빌드에 항상 들어가는 투명 셰이더. Standard의 투명 모드는 빌드에서 빠져
            // 그림자 판이 불투명한 검은 사각형으로 보였다
            blobMat = new Material(Shader.Find("Sprites/Default"));
            blobMat.mainTexture = blobTex;
            blobMat.color = new Color(1f, 1f, 1f, 0.55f);
            blobMat.renderQueue = 3000;
        }
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "BlobShadow";
        Destroy(go.GetComponent<Collider>());
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = blobMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        go.transform.SetParent(parent, false);
        // 월드 기준으로 땅 바로 위에 눕힌다: 모델 피벗이 몸통 가운데인 탐사선(강화 단계 모델)은
        // 피벗 높이에 놓으면 판이 몸통을 가로질러 떠 보였다
        var pp = parent.position;
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.position = new Vector3(pp.x, SurfaceY(pp.x, pp.z) + 0.04f, pp.z);
        var ls = parent.lossyScale;
        go.transform.localScale = new Vector3(worldRadius * 2f / Mathf.Max(0.0001f, Mathf.Abs(ls.x)), worldRadius * 2f / Mathf.Max(0.0001f, Mathf.Abs(ls.y)), 1f);
    }

    // 장애물·기지와 겹치지 않는 자리를 찾는다. 처음 자리(바깥으로 3m씩 6번)에서 못 찾으면 로그를 남기고
    // 비움 반경을 줄이고(100% → 80%, 작은 소품만 60%까지) 반경 배율(1 → 0.85 → 0.7)과 각도(±12°, ±25°)를 바꿔 다시 찾는다.
    // must(행성 고유 랜드마크)면 그래도 없을 때 맵 전체 둘레를 15°마다 훑는다: 비움 100% → 80%.
    // 예전엔 60%까지 줄여 16m 모델 둘레 3.8m만 비워 다른 장애물과 겹칠 수 있었다. 60%는 맨 마지막 비상용(로그 남김)이다.
    // must(랜드마크)는 어느 단계든 착륙 방향(0°) ±LandingAvoidDeg 안을 쓰지 않는다: 첫 시야와 착륙 연출 자리를 막지 않게.
    // lowest면 발밑에서 가장 낮은 땅에 맞춰 놓는다 (큰 랜드마크가 경사에서 떠 보이지 않게)
    static readonly float[] PoiClearMul = { 1f, 0.8f, 0.6f };        // 0.6은 작은 소품(잔해·탑, 비움 2m)만. must는 0.8에서 멈추고 둘레 훑기로 간다
    static readonly float[] PoiSweepClearMul = { 1f, 0.8f, 0.6f };   // 둘레 훑기: 0.6은 앞의 둘이 다 실패할 때만
    const float LandingAvoidDeg = 35f;
    static bool NearLandingDir(float aDeg) => Mathf.Abs(Mathf.DeltaAngle(aDeg, 0f)) < LandingAvoidDeg;
    static readonly float[] PoiRadiusMul = { 1f, 0.85f, 0.7f };
    static readonly float[] PoiAngleOff = { 0f, 12f, -12f, 25f, -25f };
    GameObject SpawnPoi(GameObject t, float angleDeg, float radius, float scale, float clearR = 0f, bool lowest = false, bool must = false, string label = "소품")
    {
        if (t == null) return null;
        int pi = Mathf.Clamp(planetIndex, 0, Balance.Planets.Length - 1);
        float minR = BaseMaxR(planetIndex) + 10f;
        float maxR = Balance.Planets[pi].half - 3f;
        float useA = angleDeg, useR = 0f;
        Vector3 pos = Vector3.zero;
        bool found = false;
        int pass = 0;
        foreach (float cm in PoiClearMul)
        {
            if (must && cm < 0.7f) break;
            foreach (float rm in PoiRadiusMul)
            {
                foreach (float ao in PoiAngleOff)
                {
                    float cr = clearR * cm;
                    for (int k = 0; k < 6 && !found; k++)
                    {
                        float r = radius * rm + k * 3f;
                        if (r + cr * 0.5f > maxR) break;
                        float a = (angleDeg + ao) * Mathf.Deg2Rad;
                        float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                        pos = new Vector3(x, SurfaceY(x, z), z);
                        if (must && NearLandingDir(angleDeg + ao)) break;   // 랜드마크만 (잔해·탑은 예전 자리 그대로)
                        if (r - cr > minR && PoiAreaClear(pos, cr)) { found = true; useA = angleDeg + ao; useR = r; }
                    }
                    if (found) break;
                    if (pass++ == 0) GameLog.Write("[맵] " + label + " 자리 못 찾음 (행성 " + pi + ", 각도 " + angleDeg.ToString("F0") + "°, 반경 " + radius.ToString("F0") + "m, 비움 " + clearR.ToString("F1") + "m) → 반경을 줄여 다시 찾는다");
                }
                if (found) break;
            }
            if (found) break;
        }
        if (!found && must)
        {
            // 마지막: 맵 전체 둘레를 훑는다 (비움 반경 100% → 80% → 비상 60%, 착륙 방향 제외)
            foreach (float cm in PoiSweepClearMul)
            {
                if (found) break;
                float cr = clearR * cm;
                if (cm < 0.7f) GameLog.Write("[맵] " + label + " 둘레 훑기 비움 80%로도 자리 없음 → 비상 60% (행성 " + pi + ", 장애물과 가까울 수 있음)");
                for (float r = Mathf.Max(minR + cr + 1f, radius * 0.5f); r <= maxR - cr * 0.5f && !found; r += 4f)
                    for (int s = 0; s < 24 && !found; s++)
                    {
                        float aDeg = angleDeg + s * 15f;
                        if (NearLandingDir(aDeg)) continue;
                        float a = aDeg * Mathf.Deg2Rad;
                        float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                        pos = new Vector3(x, SurfaceY(x, z), z);
                        if (PoiAreaClear(pos, cr)) { found = true; useA = aDeg; useR = r; }
                    }
            }
        }
        if (!found)
        {
            GameLog.Write("[맵] " + label + " 끝내 자리 없음: 놓지 않는다 (행성 " + pi + ")");
            return null;
        }
        if (pass > 0) GameLog.Write("[맵] " + label + " 다시 찾아 놓음 (각도 " + useA.ToString("F0") + "°, 반경 " + useR.ToString("F0") + "m)");
        var go = Instantiate(t);
        go.SetActive(true);
        go.transform.SetParent(planetRoot, false);
        go.transform.localScale = t.transform.localScale * scale;
        go.transform.rotation = Quaternion.Euler(0, useA + 180f, 0);
        if (lowest) PlaceOnLowestGround(go, pos.x, pos.z, SinkDepth);
        else PlaceBottomOnGround(go, pos.x, pos.z, SinkDepth);
        AddObstacle(go);
        return go;
    }

    // 중심과 둘레 8곳(반경 clearR)이 모두 비었는지: 큰 랜드마크가 바위·장식과 겹치지 않게
    bool PoiAreaClear(Vector3 c, float clearR)
    {
        if (!ClearOfObstacles(c)) return false;
        if (clearR <= 0f) return true;
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI * 0.25f;
            if (!ClearOfObstacles(c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * clearR)) return false;
        }
        return true;
    }
}
