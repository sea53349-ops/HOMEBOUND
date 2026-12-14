using System.Collections.Generic;
using UnityEngine;

// 맵 빈 공간 채우기 (레벨 디자인 제안 1·3·4번)
//  - 지평선 실루엣: 맵 밖 둘레에 큰 바위산을 둘러서 세계가 이어진 느낌을 준다 (걸을 수 없음, 장애물 아님)
//  - 랜드마크 2종: 탐사선 잔해·신호 탑을 행성마다 한 개씩 놓아 탐험 목표가 된다 (장애물)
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

    async System.Threading.Tasks.Task LoadMapFillAssets()
    {
        horizonTemplate = await LoadGlbTemplate(HorizonModel, 22f);
        wreckTemplate = await LoadGlbTemplate(WreckModel, 6f);
        towerTemplate = await LoadGlbTemplate(TowerModel, 9f);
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
                PlaceBottomOnGround(go, x, z, SinkDepth);
            }
        }

        // 랜드마크: 착륙 지점(0°)과 튜토리얼 소품(HeroAngle)을 피해 다른 각도에 놓는다
        float heroA = HeroAngle[p];
        SpawnPoi(wreckTemplate, heroA + 75f, def.half * 0.55f, 0.9f);
        SpawnPoi(towerTemplate, heroA - 95f, def.half * 0.42f, 1f);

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

    void SpawnPoi(GameObject t, float angleDeg, float radius, float scale)
    {
        if (t == null) return;
        float a = angleDeg * Mathf.Deg2Rad;
        Vector3 pos = Vector3.zero;
        for (int k = 0; k < 6; k++)
        {
            float r = radius + k * 3f;
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            pos = new Vector3(x, SurfaceY(x, z), z);
            if (ClearOfObstacles(pos) && r > BaseMaxR(planetIndex) + 10f) break;
        }
        var go = Instantiate(t);
        go.SetActive(true);
        go.transform.SetParent(planetRoot, false);
        go.transform.localScale = t.transform.localScale * scale;
        go.transform.rotation = Quaternion.Euler(0, angleDeg + 180f, 0);
        PlaceBottomOnGround(go, pos.x, pos.z, SinkDepth);
        AddObstacle(go);
    }
}
