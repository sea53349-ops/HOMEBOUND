using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager에서 떼어 낸 행성 생성 묶음 (함수는 옮기기만 했다): 행성 진입·정리, 땅·하늘·대기,
// 지형 소품·장식·세워 둔 탐사선 배치, 매장지·바위·장애물 배치.
public partial class GameManager
{
    // ---------- 모드 전환 ----------

    void EnterPlanet(int p)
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
        SpawnEnvDetail(def, p);   // 잔돌 + 대기 파티클 (EnvDetail.cs): 광물·기지·탐사선 자리와 착륙 위치가 정해진 뒤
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
        // 땅 가장자리를 안개가 덮어 스카이박스와의 경계가 덜 보이게. 얼음 행성(광석 1)은 흰 땅이 뿌옇게 묻혀서 안개를 약하게 한다
        RenderSettings.fogDensity = def.ore == 1 ? 0.006f : 0.009f;

        int p = System.Array.IndexOf(Balance.Planets, def);
        if (p < 0) p = planetIndex;
        p = Mathf.Clamp(p, 0, SunColor.Length - 1);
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

    GameObject BuildTerrain(Balance.PlanetDef def)
    {
        // 땅을 맵 밖 120m까지 넓히고 가장자리를 언덕처럼 들어 올려, 지평선에서 땅이 뚝 끊기지 않게 한다
        float maxR = def.half + 120f;
        float rimStart = def.half + 15f;
        const int rings = 64;
        const int segs = 128;
        int n = 1 + rings * segs;
        var verts = new Vector3[n];
        var uvs = new Vector2[n];
        verts[0] = new Vector3(0f, SurfaceY(0f, 0f), 0f);
        uvs[0] = Vector2.zero;   // 중심 (0,0)의 UV도 x/24, z/24 규칙을 따른다 (0.5였을 때 기지 주변에 소용돌이 무늬가 생겼다)
        for (int i = 1; i <= rings; i++)
        {
            float r = maxR * i / rings;
            for (int j = 0; j < segs; j++)
            {
                float a = j * Mathf.PI * 2f / segs;
                float x = Mathf.Cos(a) * r;
                float z = Mathf.Sin(a) * r;
                int idx = 1 + (i - 1) * segs + j;
                float rim = r > rimStart ? Mathf.SmoothStep(0f, 1f, (r - rimStart) / (maxR - rimStart)) : 0f;
                float bump = 0.6f + 0.4f * Mathf.Sin(a * 5f + r * 0.03f) * Mathf.Sin(a * 3f + 1.7f);
                verts[idx] = new Vector3(x, SurfaceY(x, z) + rim * 34f * bump, z);
                // 지표 텍스처를 24m마다 반복해 붙인다. 가까운 곳의 잔무늬는 디테일 텍스처가 채운다.
                uvs[idx] = new Vector2(x / 24f, z / 24f);
            }
        }

        // 위를 향하는 면만 넣는다 (Unity는 시계 방향 면이 앞면). 뒤집힌 면을 함께 넣으면 음영이 깨진다.
        var tris = new List<int>();
        for (int j = 0; j < segs; j++)
        {
            int a = 1 + j, b = 1 + (j + 1) % segs;
            tris.Add(0); tris.Add(b); tris.Add(a);
        }
        for (int i = 1; i < rings; i++)
        {
            for (int j = 0; j < segs; j++)
            {
                int a = 1 + (i - 1) * segs + j;
                int b = 1 + (i - 1) * segs + (j + 1) % segs;
                int c = 1 + i * segs + j;
                int d = 1 + i * segs + (j + 1) % segs;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }
        }

        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris.ToArray();
        // 넓은 얼룩 (EnvDetail.cs): 정점 색으로 수십 m 크기의 밝고 어두운 땅을 섞는다 (지면 셰이더가 곱한다)
        int pIdx = System.Array.IndexOf(Balance.Planets, def);
        if (pIdx < 0) pIdx = planetIndex;
        var cols = new Color[n];
        for (int i = 0; i < n; i++) cols[i] = MacroTint(pIdx, verts[i].x, verts[i].z);
        mesh.colors = cols;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();   // 요철(노멀) 지도용 (GroundSurface.cs)

        var go = new GameObject("Terrain_" + def.name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        var sprite = LoadSpriteCached(def.mapFile);
        var mat = MakeGroundMaterial(pIdx);   // 지면 셰이더: 잔자갈 무늬 + 넓은 얼룩 (EnvDetail.cs). 셰이더가 없으면 Standard
        mat.SetFloat("_Glossiness", 0.08f);
        if (sprite != null)
        {
            var (main, detail) = GroundTextures(def.mapFile, sprite.texture);
            mat.mainTexture = main;
            mat.color = Color.white;
            // 발밑이 뭉개져 보이지 않도록 같은 무늬의 회색 디테일을 5배 촘촘히 겹친다
            mat.SetTexture("_DetailAlbedoMap", detail);
            // 용암 행성(광석 3)은 균열 무늬가 강해서 디테일을 크게 펴 번잡함을 줄인다
            float detailTile = def.ore == 3 ? 2f : 5f;
            mat.SetTextureScale("_DetailAlbedoMap", new Vector2(detailTile, detailTile));
            mat.EnableKeyword("_DETAIL_MULX2");
        }
        else mat.color = def.tint;
        // 요철·반복 깨기·행성별 매끈함 (GroundSurface.cs). 지면 셰이더가 없으면 아무것도 하지 않는다
        ApplyGroundSurface(mat, pIdx, def.mapFile, sprite != null ? sprite.texture : null);
        mr.sharedMaterial = mat;
        return go;
    }

    readonly Dictionary<string, (Texture2D, Texture2D)> groundTex = new Dictionary<string, (Texture2D, Texture2D)>();

    // 지면 텍스처: 밉맵 + 비등방 필터로 멀리서 반짝이지 않고 비스듬히 봐도 선명하게.
    // 디테일 텍스처는 밝기만 남겨 평균을 회색(0.5)으로 맞춘다 (MULX2라서 평균 밝기가 그대로 유지된다).
    (Texture2D, Texture2D) GroundTextures(string path, Texture2D src)
    {
        if (groundTex.TryGetValue(path, out var cached)) return cached;
        var px = src.GetPixels32();
        // 크리스탈 행성: 땅이 광물과 같은 보라라서 광물이 묻혔다. 땅 채도를 35% 낮추고 조금 어둡게 해 광물이 튀어 보이게 한다.
        if (path.Contains("crystal"))
        {
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                float l = (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f);
                px[i] = new Color32((byte)(Mathf.Lerp(c.r, l, 0.7f) * 0.6f), (byte)(Mathf.Lerp(c.g, l, 0.7f) * 0.6f), (byte)(Mathf.Lerp(c.b, l, 0.7f) * 0.6f), c.a);
            }
        }

        var main = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true);
        main.SetPixels32(px);
        main.Apply(true, true);   // 읽기 전용으로 올려 CPU 사본을 버린다 (메모리 절약)
        main.wrapMode = TextureWrapMode.Repeat;
        main.filterMode = FilterMode.Trilinear;
        main.anisoLevel = 16;

        double sum = 0;
        var lum = new float[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            lum[i] = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f;
            sum += lum[i];
        }
        float mean = Mathf.Max(0.05f, (float)(sum / px.Length));
        var dpx = new Color32[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            // 대비를 조금 줄여(0.6) 반복 무늬가 튀지 않게
            byte v = (byte)Mathf.Clamp(Mathf.RoundToInt((0.5f + (lum[i] / mean - 1f) * 0.5f * 0.6f) * 255f), 0, 255);
            dpx[i] = new Color32(v, v, v, 255);
        }
        var detail = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true);
        detail.SetPixels32(dpx);
        detail.Apply(true, true);
        detail.wrapMode = TextureWrapMode.Repeat;
        detail.filterMode = FilterMode.Trilinear;
        detail.anisoLevel = 16;

        groundTex[path] = (main, detail);
        return (main, detail);
    }

    void ApplySky(Balance.PlanetDef def, bool space = false)
    {
        if (skyMat != null) Destroy(skyMat);
        skyMat = null;
        if (ApplyProceduralSky(def, space)) return;   // 절차적 하늘 (SkyProcedural.cs). 실패할 때만 아래 파노라마 그림

        var sprite = LoadSpriteCached(def.sky);
        var shader = Shader.Find("Skybox/Panoramic");
        if (sprite == null || shader == null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            return;
        }
        skyMat = new Material(shader);
        skyMat.SetTexture("_MainTex", SeamlessSky(def.sky, sprite.texture));
        RenderSettings.skybox = skyMat;
        cam.clearFlags = CameraClearFlags.Skybox;
    }

    readonly Dictionary<string, Texture2D> seamlessSky = new Dictionary<string, Texture2D>();
    readonly Dictionary<string, Color> skyHorizon = new Dictionary<string, Color>();

    // 파노라마 하늘은 한 바퀴 돌면 오른쪽 끝과 왼쪽 끝이 맞닿는데, 그림이 이어지지 않아 세로 경계선이 보였다.
    // 오른쪽 끝 1/8을 왼쪽 시작 부분에 서서히 겹쳐 섞어 이음매를 없앤다. 지평선 줄의 평균색도 함께 구해 안개색으로 쓴다.
    Texture2D SeamlessSky(string path, Texture2D src)
    {
        if (seamlessSky.TryGetValue(path, out var cached)) return cached;

        int w = src.width, h = src.height;
        int blend = w / 8;
        int nw = w - blend;
        var s = src.GetPixels32();
        var d = new Color32[nw * h];
        for (int y = 0; y < h; y++)
        {
            int row = y * w, nrow = y * nw;
            for (int x = 0; x < nw; x++)
            {
                if (x < blend) d[nrow + x] = Color32.Lerp(s[row + nw + x], s[row + x], (float)x / blend);
                else d[nrow + x] = s[row + x];
            }
        }

        var tex = SharpenSky(d, nw, h, path);
        tex.wrapModeU = TextureWrapMode.Repeat;   // 좌우가 이어지게
        tex.wrapModeV = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        seamlessSky[path] = tex;

        // 지평선(그림 세로 가운데) 띠의 평균색
        long r = 0, g = 0, b = 0, n = 0;
        int y0 = (int)(h * 0.47f), y1 = (int)(h * 0.53f);
        for (int y = y0; y <= y1; y++)
            for (int x = 0; x < nw; x += 4)
            {
                var c = d[y * nw + x];
                r += c.r; g += c.g; b += c.b; n++;
            }
        if (n > 0) skyHorizon[path] = new Color(r / (255f * n), g / (255f * n), b / (255f * n));
        return tex;
    }

    // 하늘 원본(약 1.5K)은 화면에서 4배 이상 늘어나 별이 뿌연 덩어리로 보인다.
    // 4K로 부드럽게 키운 뒤, 지평선 위쪽에 1~2픽셀짜리 선명한 별을 새로 찍어 넣는다.
    static Texture2D SharpenSky(Color32[] src, int w, int h, string seedKey)
    {
        int nw = 4096;
        int nh = Mathf.RoundToInt(h * (float)nw / w);
        var dst = new Color32[nw * nh];
        float sx = (float)w / nw, sy = (float)h / nh;
        for (int y = 0; y < nh; y++)
        {
            float fy = Mathf.Clamp((y + 0.5f) * sy - 0.5f, 0, h - 1);
            int y0 = (int)fy, y1 = Mathf.Min(y0 + 1, h - 1);
            float ty = fy - y0;
            for (int x = 0; x < nw; x++)
            {
                float fx = (x + 0.5f) * sx - 0.5f;
                if (fx < 0) fx += w;
                int x0 = (int)fx % w, x1 = (x0 + 1) % w;
                float tx = fx - (int)fx;
                var a = Color32.Lerp(src[y0 * w + x0], src[y0 * w + x1], tx);
                var b = Color32.Lerp(src[y1 * w + x0], src[y1 * w + x1], tx);
                var c = Color32.Lerp(a, b, ty);
                // 원본의 뿌연 별 덩어리를 살짝 눌러 새 별이 돋보이게
                dst[y * nw + x] = new Color32((byte)(c.r * 0.9f), (byte)(c.g * 0.9f), (byte)(c.b * 0.9f), 255);
            }
        }

        var rng = new System.Random(seedKey.GetHashCode());
        int stars = 3500;
        for (int i = 0; i < stars; i++)
        {
            int x = rng.Next(nw);
            // 위쪽(텍스처 v가 큰 쪽)일수록 많이: 지평선 근처는 대기에 가려 적다
            float v = 0.52f + 0.48f * Mathf.Sqrt((float)rng.NextDouble());
            int y = Mathf.Clamp((int)(v * nh), 0, nh - 1);
            float bright = 0.45f + 0.55f * (float)rng.NextDouble() * (float)rng.NextDouble();
            float tint = (float)rng.NextDouble();
            Color sc = tint < 0.2f ? new Color(0.75f, 0.85f, 1f) : tint < 0.3f ? new Color(1f, 0.9f, 0.75f) : Color.white;
            sc *= bright;
            AddStar(dst, nw, nh, x, y, sc, 1f);
            if (bright > 0.8f)   // 밝은 별은 십자로 살짝 번진다
            {
                AddStar(dst, nw, nh, x + 1, y, sc, 0.4f);
                AddStar(dst, nw, nh, x - 1, y, sc, 0.4f);
                AddStar(dst, nw, nh, x, y + 1, sc, 0.4f);
                AddStar(dst, nw, nh, x, y - 1, sc, 0.4f);
            }
        }

        var tex = new Texture2D(nw, nh, TextureFormat.RGBA32, false);
        tex.SetPixels32(dst);
        tex.Apply();
        return tex;
    }

    static void AddStar(Color32[] px, int w, int h, int x, int y, Color c, float k)
    {
        x = (x % w + w) % w;
        if (y < 0 || y >= h) return;
        int i = y * w + x;
        var o = px[i];
        px[i] = new Color32(
            (byte)Mathf.Min(255, o.r + c.r * k * 255f),
            (byte)Mathf.Min(255, o.g + c.g * k * 255f),
            (byte)Mathf.Min(255, o.b + c.b * k * 255f), 255);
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

    // 지형 소품(랜드마크): 바위 근처에 흩어 놓는다. 매장지는 이 근처에 생긴다.
    // 기지 시야 목표: 기지 너머 약 50m에 고정 2개 (기지에서 보이는 "저기로 가 보자" 목표). 나머지 12개는 무작위.
    static readonly Vector2[] LandmarkFixedSpots = { new Vector2(-50f, 0f), new Vector2(-45f, 26f) };

    void SpawnLandmarks(Balance.PlanetDef def, int p, System.Random rng, List<Vector3> rockPos)
    {
        var t = propTemplates[p];
        if (t == null) return;
        int landmarkCount = Mathf.RoundToInt(14 * def.ObjCount);   // 행성별 개수 배율 (얼음 행성은 적게)
        for (int i = 0; i < landmarkCount; i++)
        {
            Vector3 pos = i < LandmarkFixedSpots.Length ? FixedLandmarkPoint(LandmarkFixedSpots[i]) : SeededGroundPoint(rng, def.half - 10f, 22f);
            // 무작위 랜드마크는 다른 장애물과 겹치면 자리를 다시 고른다 (관통 방지)
            if (i >= LandmarkFixedSpots.Length)
                for (int tr = 0; tr < 12 && !ClearOfObstacles(pos); tr++) pos = SeededGroundPoint(rng, def.half - 10f, 22f);
            float rot = (float)(rng.NextDouble() * 360.0);
            var go = Instantiate(t);
            go.SetActive(true);
            go.transform.SetParent(planetRoot, false);
            go.transform.rotation = Quaternion.Euler(0, rot, 0);
            if (def.objSizeMax > 0f) go.transform.localScale = t.transform.localScale * ObjRandomSize(def, rng);   // 행성별 크기 편차 (얼음 행성)
            PlaceBottomOnGround(go, pos.x, pos.z, SinkDepth);
            AddObstacle(go);
            rockPos.Add(pos);
        }
    }

    // 랜드마크·장식 하나의 무작위 크기 배율. 범위의 로그 공간에서 고르게 뽑아 작은 것과 큰 것이 비슷한 비율로 나온다.
    static float ObjRandomSize(Balance.PlanetDef def, System.Random rng)
    {
        float lo = Mathf.Max(0.05f, def.objSizeMin), hi = Mathf.Max(lo, def.objSizeMax);
        return Mathf.Exp(Mathf.Lerp(Mathf.Log(lo), Mathf.Log(hi), (float)rng.NextDouble()));
    }

    // 고정 랜드마크 자리: 바위에 막히면 바깥으로 4%씩 밀어 빈 자리를 찾는다 (최대 8번)
    Vector3 FixedLandmarkPoint(Vector2 s)
    {
        Vector3 pos = Vector3.zero;
        for (int k = 0; k < 8; k++)
        {
            float f = 1f + 0.04f * k;
            float x = s.x * f, z = s.y * f;
            pos = new Vector3(x, SurfaceY(x, z), z);
            if (ClearOfObstacles(pos)) break;
        }
        return pos;
    }

    // 콘셉트 장식 2종 (예: 암석 = 버려진 굴착기·바위 무더기, 얼음 = 얼음 첨탑·얼음 간헐천).
    // 착륙 지점 주변(16m)은 비우고 바깥쪽을 빽빽하게 채운다. 통과할 수 없고, 광물은 그 옆에 생긴다.
    void SpawnDecor(Balance.PlanetDef def, int p, System.Random rng, List<Vector3> rockPos)
    {
        var ts = decorTemplates[p];
        if (ts == null) return;
        int[] counts = { 14, 22 };   // 큰 장식은 조금, 작은 장식은 많이. 바위와 같은 군집에 뭉친다
        for (int k = 0; k < ts.Length; k++)
        {
            var t = ts[k];
            if (t == null) continue;
            int n = Mathf.RoundToInt(counts[k] * def.ObjCount);   // 행성별 개수 배율
            for (int i = 0; i < n; i++)
            {
                Vector3 pos = ClusterPoint(rng, 14f, def.half - 4f, 24f);   // 기지 주변 시야는 비워 둔다
                if (!ClearOfObstacles(pos)) continue;   // 다른 장식과 겹치지 않게
                float rot = (float)(rng.NextDouble() * 360.0);
                float s = def.objSizeMax > 0f ? ObjRandomSize(def, rng) : (float)(0.7 + rng.NextDouble() * 0.7);   // 행성별 크기 편차가 있으면 그 범위로
                var go = Instantiate(t);
                go.SetActive(true);
                go.transform.SetParent(planetRoot, false);
                go.transform.localScale = t.transform.localScale * s;
                go.transform.rotation = Quaternion.Euler(0, rot, 0);
                PlaceBottomOnGround(go, pos.x, pos.z, -0.3f);
                AddObstacle(go);
                rockPos.Add(pos);
                decorSpawned.Add((k, go.transform));   // 행성 특수효과가 쓴다: 결정 발광, 용암 분출구 (PlanetFx.cs)
            }
        }
    }

    // 행성 고유 대형 소품 1개: 기지(최대 반경)와 착륙 지점, 튜토리얼 광물 링에서 떨어진 바깥쪽에 놓는다.
    // 막히면 바깥으로 밀어 빈 자리를 찾는다. 광물은 이 소품 주변을 피해 생긴다.
    void SpawnHeroProp(Balance.PlanetDef def, int p, List<Vector3> rockPos)
    {
        var t = heroTemplates[p];
        if (t == null) return;
        float a = HeroAngle[p] * Mathf.Deg2Rad;
        Vector3 pos = Vector3.zero;
        for (int k = 0; k < 8; k++)
        {
            float r = def.half * 0.3f + k * 3f;   // 맵 중심에서 약 0.3 반경 바깥쪽부터 시작
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            pos = new Vector3(x, SurfaceY(x, z), z);
            if (ClearOfObstacles(pos) && Mathf.Sqrt(x * x + z * z) > BaseMaxR(p) + 12f) break;
        }
        var go = Instantiate(t);
        go.SetActive(true);
        go.transform.SetParent(planetRoot, false);
        PlaceBottomOnGround(go, pos.x, pos.z, SinkDepth);
        AddObstacle(go);
        rockPos.Add(pos);
    }

    // 착륙 지점 앞에 세워 둔 탐사선: 행성마다 단계에 맞는 모습이다
    void SpawnParkedProbe(int p)
    {
        parkedProbe = null;
        parkedObstacle = -1;
        var t = TierTemplate(probeTemplates, state.ProbeTier);
        if (t == null) return;
        var go = Instantiate(t);
        go.SetActive(true);
        go.transform.SetParent(planetRoot, false);
        int pt = Mathf.Min(state.ProbeTier, ProbeYawFix.Length - 1);
        // 4단계 이후 모델은 기수 방향이 제각각이라, 용암 행성(3단계 모델) 기준 방향에 맞춰 단계별 보정을 더한다
        float yawAdj = pt > 3 ? ProbeYawFix[pt] - ProbeYawFix[3] : 0f;
        go.transform.rotation = Quaternion.Euler(0, ParkedProbeYaw + yawAdj, 0);
        // 자리는 실제 모델 크기로 잡는다: 모델은 강화 단계(ProbeTier)에 따라 커진다. 행성 번호의 크기(ProbeSize[p])로 잡으면
        // 강화한 탐사선이 기지 쪽으로 파고들고 카메라가 모델 안에 들어가 화면 아래가 회색으로 막힌다
        PlaceBottomOnGround(go, 0f, 0f, ProbeLift);
        float halfZ = ParkedHalfDepth(go);
        PlaceBottomOnGround(go, 0f, -(BaseMaxR(p) + halfZ + 2f), ProbeLift);   // 다 큰 기지와 2m 띄운다
        parkedProbe = go;
        parkedBounds = RendererBounds(go);
        int before = obstacles.Count;
        AddObstacle(go);   // 세워 둔 탐사선도 통과할 수 없고, 광물이 그 자리에 생기지 않는다
        parkedObstacle = obstacles.Count > before ? before : -1;
        // 접지 그림자: 실제 모델 크기로 (강화한 큰 탐사선 밑에도 맞는 크기로) (MapFill.cs)
        AddBlobShadow(go.transform, Mathf.Max(parkedBounds.extents.x, parkedBounds.extents.z) * 1.2f);
    }

    Bounds parkedBounds;   // 세워 둔 탐사선의 실제 크기 (Blocked에서 줄이지 않고 그대로 막는다)

    static Bounds RendererBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static float ParkedHalfDepth(GameObject go) => RendererBounds(go).extents.z;

    // 모델의 가장 낮은 점을 땅 높이에 맞춘다. 피벗(중심)이 가운데에 있어도 땅에 박히지 않는다.
    // lift: 땅 위로 띄울 높이 (음수면 땅에 묻는다). 기지·탐사선·광물은 기본값, 바위·소품은 SinkDepth.
    void PlaceBottomOnGround(GameObject go, float x, float z, float lift = GroundLift)
    {
        float y = SurfaceY(x, z);
        go.transform.position = new Vector3(x, y, z);
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        // 발밑 주변에서 가장 높은 땅에 맞춰 올린다. 언덕이 솟은 쪽에 묻히지 않도록 여러 지점을 본다.
        // 경사면에서 가장 높은 점에 맞추면 아래쪽이 공중에 뜬다. 발밑 격자의 평균 높이에 맞추고 살짝 묻어 준다.
        float sum = 0f;
        int cnt = 0;
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
            {
                sum += SurfaceY(x + i * b.extents.x * 0.5f, z + j * b.extents.z * 0.5f);
                cnt++;
            }
        float ground = sum / cnt;
        go.transform.position += new Vector3(x - b.center.x, ground + lift - b.min.y, z - b.center.z);
    }

    // 광물 모델별 '몸체 바닥' 높이 (모델 높이 대비, 정점 하위 3%). [광물, 모델 묶음] 묶음: 0 = 새 1단계(1회차), 1 = 원래 광물(2회차), 2 = 새 2단계(3·4회차)
    static readonly float[,] OreSinkFrac = {
        { 0.001f, 0.033f, 0.030f },   // 파랑
        { 0.037f, 0.049f, 0.001f },   // 노랑
        { 0.001f, 0.049f, 0.017f },   // 보라
        { 0.018f, 0.004f, 0.019f },   // 빨강
    };
    const float SinkDepth = -0.8f;   // 바위·소품은 땅 아래로 0.8 내려 놓는다

    const float GroundLift = -0.55f;  // 기지·광물: 땅에서 띄우는 높이 (이전 0.15에서 0.7 내림)
    const float ProbeLift = -0.2f;    // 탐사선: 땅 속으로 들어가서 올림 (-0.55 → -0.2)
    // 단계별 기지 모델의 '몸체 바닥' 높이 (모델 높이 대비, 정점 하위 3%). 모델 GLB 정점을 직접 재서 정했다
    static readonly float[] BaseSinkFrac = { 0.004f, 0.036f, 0.011f, 0.005f, 0.031f, 0.012f, 0.022f, 0.017f, 0.03f, 0.05f };
    const float BaseLift = 0f;   // 0.05 → 0 (떠 보이지 않게)

    // 기지 스케일의 기준점(피벗)을 기지 자리의 땅 높이에 둔다. 원점(y=0)에 두면 행성마다 땅 높이가 달라 커질 때 묻힌다.
    Vector3 BaseGroundPivot() => new Vector3(BaseOrigin.x, SurfaceY(BaseOrigin.x, BaseOrigin.z), BaseOrigin.z);

    void BuildMap()
    {
        // 땅은 EnterBase / EnterPlanet에서 SetGround로 만든다.
    }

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
        Mathf.Abs(x - b.center.x) < b.extents.x * BlockShrink + BlockProbeR && Mathf.Abs(z - b.center.z) < b.extents.z * BlockShrink + BlockProbeR;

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
