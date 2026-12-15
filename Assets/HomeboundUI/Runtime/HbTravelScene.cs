using System;
using UnityEngine;

namespace HbUiKit
{
    /// <summary>
    /// 행성 이동의 3D 장면. 게임 월드와 멀리 떨어진 곳에 탐사선, 떠나온 행성, 도착할 행성, 별을 세우고
    /// 전용 카메라로 찍습니다. 진행도(0~1) 하나로 전부 움직입니다.
    ///
    ///   0.00 ~ 0.45  카메라가 탐사선 앞에서 뒤로 돌아 들어갑니다. 떠나온 행성이 멀어집니다.
    ///   0.45 ~ 0.85  순항. 별이 선으로 늘어나고 도착할 행성이 커집니다.
    ///   0.85 ~ 1.00  접근. 별 선이 짧아지고 행성이 화면을 채웁니다.
    ///
    /// 이 앞에 이륙 장면을 붙일 수 있습니다(Play 의 takeoff, 또는 SetTakeoff). 떠나는 행성의 지면에서
    /// 탐사선이 먼지를 일으키며 떠오르고, 기수를 들어 솟구치고, 하늘이 우주로 어두워진 뒤 번쩍이며 위의 이동으로 넘어갑니다.
    ///
    /// 가장 쉬운 사용법은 다리의 PlayTravel(...) 입니다. 직접 쓴다면:
    ///   HbTravelScene.Begin(떠나는행성, 도착행성, 탐사선단계, () => { /* 준비 끝 */ });
    ///   HbTravelScene.SetProgress(0~1);   // 이동하는 동안 매 프레임
    ///   HbTravelScene.End();
    ///
    /// 모델은 ModelLoader 로 읽습니다(HbGltfLoader 가 게임의 Models 폴더에서 glb 를 읽어 줍니다).
    /// 읽지 못하면 표면 그림을 입힌 구와 단순한 도형 탐사선으로 대신합니다.
    /// </summary>
    public static class HbTravelScene
    {
        /// <summary>modelName(확장자 없음)을 parent 아래에 만들어 넣고, 끝나면 done(성공 여부)을 부릅니다. 읽을 수 없으면 false 를 돌려줍니다.</summary>
        public delegate bool ModelLoaderFn(string modelName, Transform parent, Action<bool> done);
        public static ModelLoaderFn ModelLoader;
        /// <summary>장면을 닫을 때 불립니다. 읽어 둔 모델 자원을 풀어 주는 자리입니다.</summary>
        public static Action ReleaseModels;

        /// <summary>장면을 세우는 위치. 게임 월드와 겹치지 않게 멀리 둡니다.</summary>
        public static Vector3 StageOrigin = new Vector3(0f, 4000f, 0f);
        /// <summary>전용 카메라의 depth. 게임 카메라보다 커야 위에 그려집니다.</summary>
        public static float CameraDepth = 50f;
        /// <summary>모델을 기다리는 최대 시간(초). 넘으면 대신할 도형으로 시작합니다.</summary>
        public static float LoadTimeout = 5f;

        /// <summary>행성 번호별 모델 이름과 대신 쓸 표면 그림, 빛 색. 0 암석, 1 얼음, 2 크리스탈, 3 용암, 4 지구.</summary>
        public static string[] PlanetModels = { "planet_rock", "planet_ice", "planet_crystal", "planet_lava", "planet_earth" };
        public static string[] PlanetTextures = { "Art/planet_rock_surface.png", "Art/planet_ice_surface.png", "Art/planet_crystal_surface.png", "Art/surface_lava_v5.png", null };
        public static Color[] PlanetTints =
        {
            new Color(0.78f, 0.80f, 0.86f), new Color(0.55f, 0.90f, 1.00f), new Color(0.74f, 0.52f, 1.00f),
            new Color(1.00f, 0.52f, 0.22f), new Color(0.40f, 0.68f, 1.00f)
        };
        /// <summary>탐사선 모델 이름. {0} 에 단계 번호가 들어갑니다. 없으면 ShipModelFallback.</summary>
        public static string ShipModelFormat = "probe_stage{0}";
        public static string ShipModelFallback = "probe_ship";
        /// <summary>탐사선 모델의 앞이 +Z 가 아니면 여기서 돌립니다(도 단위).</summary>
        public static Vector3 ShipEuler = Vector3.zero;
        /// <summary>단계별 방향 보정(도 단위). [단계] 칸이 0,0,0 이면 ShipEuler 를 씁니다. 모델마다 앞 방향이 다를 때 씁니다.</summary>
        public static Vector3[] ShipEulerByStage =
        {
            Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero,
            new Vector3(0f, 180f, 0f),   // 4단계
            new Vector3(0f, -90f, 0f),   // 5단계
            new Vector3(0f, 180f, 0f),   // 6단계
            new Vector3(0f, 180f, 0f),   // 7단계
            Vector3.zero,
            new Vector3(0f, 180f, 0f),   // 9단계
            Vector3.zero
        };
        /// <summary>이 단계보다 낮으면 단계 모델 대신 ShipModelFallback 을 씁니다(1단계 모델은 바퀴 달린 탐사차라 우주 장면에 맞지 않습니다).</summary>
        public static int MinShipStage = 3;
        /// <summary>탐사선의 길이(장면 단위). 모델 크기와 상관없이 이 길이에 맞춥니다.</summary>
        public static float ShipLength = 2.6f;
        /// <summary>엔진 불빛 색.</summary>
        public static Color EngineColor = new Color(0.25f, 0.95f, 1f);
        /// <summary>이륙 장면의 길이(초). Play 에 takeoff 를 켰을 때 씁니다.</summary>
        public static float TakeoffSeconds = 3.2f;
        /// <summary>이륙 장면에서 발밑에 놓는 행성의 반지름(장면 단위). 클수록 지평선이 평평해집니다.</summary>
        public static float TakeoffPlanetRadius = 34f;
        /// <summary>이륙 장면에서 지면이 탐사선 바닥보다 얼마나 아래인가. 탐사선이 떠 보이거나 묻혀 보이면 고칩니다.</summary>
        public static float TakeoffGroundOffset = 0f;
        /// <summary>지금 이륙 장면을 보여 주는 중인가.</summary>
        public static bool IsTakingOff { get { return root != null && launch < 1f; } }
        /// <summary>이륙 진행도(0~1). 이륙 장면이 없으면 1.</summary>
        public static float TakeoffProgress { get { return launch; } }

        public static bool IsActive { get { return root != null; } }
        /// <summary>모델을 다 읽어(또는 대신할 도형으로) 장면이 보일 준비가 됐는가.</summary>
        public static bool IsReady { get { return root != null && ready; } }
        public static Camera Camera { get { return cam; } }
        public static float Progress { get { return shown; } }
        /// <summary>지금 장면에 쓰인 탐사선 모델 이름. 도형으로 대신했으면 null.</summary>
        public static string ShipModelName { get; private set; }

        const int StreakCount = 120, StarCount = 460;
        const float FromRadius = 9f, ToRadius = 10f;
        const int DustCount = 14;

        static Transform root, shipHolder, fromHolder, toHolder, fromGlow, toGlow, engineGlow, engineTrail;
        static Camera cam;
        static Light keyLight, fillLight;
        static Material additive;
        static Mesh streakMesh, starMesh, quadMesh;
        static Vector3[] streakPos, streakVerts;
        static Color[] streakCols;
        static float[] streakSeed;
        static Vector3 shipEuler;
        static int serial, pending, fromIndex, toIndex, playSerial;
        static bool ready, registered, playing, playBlack;
        static float waited, target, shown, playTime, playDuration, clock;
        static Action onReady, onArrived;
        static Action<float> onProgress;
        static GameObject streakGo;
        static Transform[] dust;
        static Material[] dustMat;
        static float[] dustSeed;
        static readonly System.Collections.Generic.List<Material> glowMats = new System.Collections.Generic.List<Material>();   // 이 장면이 만든 재질 (빛 번짐 + 대신할 도형). Teardown이 지운다
        static float launch = 1f, launchTime, shipHalfHeight, launchPlanetY;
        static bool launching, launchLook;
        static readonly System.Random rng = new System.Random(11);

        // ── 공개 함수 ────────────────────────────────────────

        /// <summary>
        /// 장면을 세웁니다. fromPlanet/toPlanet 은 행성 번호(0 암석, 1 얼음, 2 크리스탈, 3 용암, 4 지구), probeStage 는 탐사선 단계.
        /// 모델을 읽는 데 시간이 걸리므로, 준비가 끝나면 ready 가 불립니다. 그 전에는 화면을 암전으로 가려 두세요.
        /// </summary>
        public static void Begin(int fromPlanet, int toPlanet, int probeStage = 1, Action ready = null)
        {
            End();
            Build(fromPlanet, toPlanet, probeStage, ready);
        }

        static void Build(int fromPlanet, int toPlanet, int probeStage, Action ready)
        {
            Teardown();
            serial++;
            fromIndex = Mathf.Clamp(fromPlanet, 0, PlanetModels.Length - 1);
            toIndex = Mathf.Clamp(toPlanet, 0, PlanetModels.Length - 1);
            onReady = ready;
            HbTravelScene.ready = false;
            waited = 0f; target = 0f; shown = 0f; clock = 0f;
            launch = 1f; launching = false; launchLook = false; launchTime = 0f; shipHalfHeight = 0.4f;

            var go = new GameObject("HbTravelScene");
            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(go);
            root = go.transform;
            root.position = StageOrigin;

            additive = new Material(FindShader("Legacy Shaders/Particles/Additive", "Sprites/Default"));
            additive.mainTexture = HbSprites.Soft.texture;
            quadMesh = BuildQuad();

            // 카메라: 게임 카메라 위에 검은 우주를 덮어 그립니다.
            var camGo = new GameObject("camera");
            camGo.transform.SetParent(root, false);
            cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.008f, 0.014f, 0.035f, 1f);
            cam.depth = CameraDepth;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 900f;
            cam.fieldOfView = 58f;
            cam.enabled = false; // 준비가 끝나면 켭니다

            // 빛: 도착할 행성 쪽을 비추는 주광과, 떠나온 행성 쪽의 약한 보조광
            keyLight = AddLight("keyLight", new Vector3(-0.62f, -0.34f, 0.71f), 1.15f);
            fillLight = AddLight("fillLight", new Vector3(0.45f, 0.25f, -0.86f), 0.55f);
            fillLight.color = Color.Lerp(Color.white, PlanetTints[fromIndex], 0.6f);

            BuildStars();
            BuildStreaks();

            shipHolder = Holder("ship");
            fromHolder = Holder("fromPlanet");
            toHolder = Holder("toPlanet");
            fromGlow = Glow("fromGlow", PlanetTints[fromIndex], 0.55f);
            toGlow = Glow("toGlow", PlanetTints[toIndex], 0.6f);
            engineGlow = Glow("engineGlow", EngineColor, 0.6f);
            engineTrail = Glow("engineTrail", EngineColor, 0.55f);
            dust = new Transform[DustCount];
            dustMat = new Material[DustCount];
            dustSeed = new float[DustCount];
            Color dustColor = Color.Lerp(PlanetTints[fromIndex], new Color(1f, 0.95f, 0.88f), 0.45f);
            for (int i = 0; i < DustCount; i++)
            {
                dust[i] = Glow("dust" + i, dustColor, 0f);
                dustMat[i] = dust[i].GetComponent<MeshRenderer>().sharedMaterial;
                dustSeed[i] = Rand(0f, 1f);
                dust[i].gameObject.SetActive(false);
            }

            pending = 3;
            LoadPlanet(fromHolder, fromIndex, FromRadius);
            LoadPlanet(toHolder, toIndex, ToRadius);
            LoadShip(probeStage, probeStage >= MinShipStage ? probeStage : 0);

            if (!registered) { registered = true; HbRuntime.AddTicker(Tick); }
            Apply(0f);
        }

        /// <summary>이동 진행도(0~1). 화면에는 조금 부드럽게 따라갑니다.</summary>
        public static void SetProgress(float value01)
        {
            target = Mathf.Clamp01(value01);
        }

        /// <summary>
        /// 이륙 진행도(0~1)를 직접 줍니다. 1 보다 작으면 이륙 장면이, 1 이면 이동 장면이 보입니다.
        /// Begin 다음에 SetTakeoff(0) 으로 시작해 올려 가다가 1 을 주고 SetProgress 로 이으면 됩니다.
        /// </summary>
        public static void SetTakeoff(float value01)
        {
            if (root == null) return;
            launching = false;
            launch = Mathf.Clamp01(value01);
        }

        /// <summary>장면을 닫고 만든 것을 모두 지웁니다.</summary>
        public static void End()
        {
            playSerial++;
            playing = false;
            onArrived = null; onProgress = null;
            if (playBlack)
            {
                // Play 가 화면을 어둡게 해 둔 채로 끝나면 다시 밝힙니다.
                playBlack = false;
                HbScreenFx.Fade(0f, 0.25f);
            }
            Teardown();
        }

        static void Teardown()
        {
            onReady = null;
            if (root == null) return;
            serial++;
            HbUI.Kill(root.gameObject);
            root = null; cam = null; keyLight = null; fillLight = null;
            shipHolder = null; fromHolder = null; toHolder = null;
            fromGlow = null; toGlow = null; engineGlow = null; engineTrail = null;
            streakGo = null; dust = null; dustMat = null;
            for (int i = 0; i < glowMats.Count; i++) HbUI.Kill(glowMats[i]);
            glowMats.Clear();
            launch = 1f; launching = false; launchLook = false;
            HbUI.Kill(additive); additive = null;
            HbUI.Kill(streakMesh); HbUI.Kill(starMesh); HbUI.Kill(quadMesh);
            streakMesh = null; starMesh = null; quadMesh = null;
            ready = false;
            if (ReleaseModels != null) ReleaseModels();
        }

        /// <summary>
        /// 암전 → 장면 준비 → 밝아지며 duration 초 동안 이동 → arrived 를 부릅니다. 장면은 스스로 닫히지 않으니 arrived 안에서 End 를 부르세요.
        /// progress 는 매 프레임 진행도를 알려 줍니다(진행 막대에 연결).
        /// takeoff 를 켜면 이동 앞에 이륙 장면(TakeoffSeconds 초)이 붙습니다. 그동안 progress 는 0 입니다.
        /// </summary>
        public static void Play(int fromPlanet, int toPlanet, int probeStage, float duration, Action<float> progress, Action arrived, bool takeoff = false)
        {
            End();
            int token = playSerial;
            playBlack = true;
            HbScreenFx.Fade(1f, 0.3f, () =>
            {
                if (token != playSerial) return; // 그 사이에 End 가 불렸음
                Build(fromPlanet, toPlanet, probeStage, () =>
                {
                    if (token != playSerial) return;
                    if (takeoff && TakeoffSeconds > 0.05f) { launch = 0f; launchTime = 0f; launching = true; Apply(0f); }
                    playBlack = false;
                    HbScreenFx.Fade(0f, 0.45f);
                    playing = true;
                    playTime = 0f;
                    playDuration = Mathf.Max(0.5f, duration);
                    onProgress = progress;
                    onArrived = arrived;
                });
            });
        }

        // ── 만들기 ───────────────────────────────────────────

        static Shader FindShader(params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                Shader s = Shader.Find(names[i]);
                if (s != null) return s;
            }
            return Shader.Find("Sprites/Default");
        }

        static Light AddLight(string name, Vector3 direction, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.rotation = Quaternion.LookRotation(direction.normalized);
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            return l;
        }

        static Transform Holder(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var fit = new GameObject("fit");
            fit.transform.SetParent(go.transform, false);
            return go.transform;
        }

        static Mesh BuildQuad()
        {
            var m = new Mesh { name = "HbQuad" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            return m;
        }

        /// <summary>카메라를 향해 서는 빛 번짐 한 장.</summary>
        static Transform Glow(string name, Color color, float alpha)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mat = new Material(additive);
            mat.SetColor("_TintColor", new Color(color.r * 0.5f, color.g * 0.5f, color.b * 0.5f, alpha * 0.5f));
            mat.color = new Color(color.r, color.g, color.b, alpha);
            glowMats.Add(mat);
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        static float Rand(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

        static void BuildStars()
        {
            var verts = new Vector3[StarCount * 4];
            var uvs = new Vector2[StarCount * 4];
            var cols = new Color[StarCount * 4];
            var tris = new int[StarCount * 6];
            for (int i = 0; i < StarCount; i++)
            {
                // 구 껍질 위에 고르게 뿌리고, 가운데를 바라보게 세웁니다.
                float z = Rand(-1f, 1f), a = Rand(0f, Mathf.PI * 2f), r = Mathf.Sqrt(1f - z * z);
                Vector3 dir = new Vector3(r * Mathf.Cos(a), r * Mathf.Sin(a), z);
                Vector3 p = dir * Rand(420f, 520f);
                Vector3 right = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                Vector3 up = Vector3.Cross(right, dir);
                float s = Rand(0.8f, 2.3f) * (rng.NextDouble() < 0.06 ? 2.2f : 1f);
                float b = Rand(0.35f, 1f);
                Color c = Color.Lerp(new Color(0.75f, 0.88f, 1f), new Color(1f, 0.93f, 0.82f), Rand(0f, 1f)) * b;
                c.a = b;
                int v = i * 4;
                verts[v] = p - right * s - up * s; verts[v + 1] = p - right * s + up * s;
                verts[v + 2] = p + right * s + up * s; verts[v + 3] = p + right * s - up * s;
                uvs[v] = new Vector2(0f, 0f); uvs[v + 1] = new Vector2(0f, 1f); uvs[v + 2] = new Vector2(1f, 1f); uvs[v + 3] = new Vector2(1f, 0f);
                cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = c;
                int t = i * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2; tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
            starMesh = new Mesh { name = "HbStars" };
            starMesh.vertices = verts; starMesh.uv = uvs; starMesh.colors = cols; starMesh.triangles = tris;
            starMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
            AddMesh("stars", starMesh);
        }

        static void BuildStreaks()
        {
            streakPos = new Vector3[StreakCount];
            streakSeed = new float[StreakCount];
            streakVerts = new Vector3[StreakCount * 4];
            streakCols = new Color[StreakCount * 4];
            var uvs = new Vector2[StreakCount * 4];
            var tris = new int[StreakCount * 6];
            for (int i = 0; i < StreakCount; i++)
            {
                // 탐사선이 지나가는 길 둘레의 원통 안에 뿌립니다(가운데는 비워 탐사선을 가리지 않게).
                float a = Rand(0f, Mathf.PI * 2f), r = Rand(3.2f, 20f);
                streakPos[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, Rand(-50f, 70f));
                streakSeed[i] = Rand(0.5f, 1f);
                int v = i * 4;
                uvs[v] = new Vector2(0f, 0f); uvs[v + 1] = new Vector2(0f, 1f); uvs[v + 2] = new Vector2(1f, 1f); uvs[v + 3] = new Vector2(1f, 0f);
                int t = i * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2; tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
            streakMesh = new Mesh { name = "HbStreaks" };
            streakMesh.MarkDynamic();
            streakMesh.vertices = streakVerts; streakMesh.uv = uvs; streakMesh.colors = streakCols; streakMesh.triangles = tris;
            streakMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 400f);
            streakGo = AddMesh("streaks", streakMesh);
        }

        static GameObject AddMesh(string name, Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = additive;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        // ── 모델 ─────────────────────────────────────────────

        static void LoadPlanet(Transform holder, int index, float radius)
        {
            int s = serial;
            Transform fit = holder.GetChild(0);
            Action<bool> done = ok =>
            {
                if (s != serial || holder == null) return;
                if (!ok || !Fit(holder, radius * 2f, false))
                {
                    Clear(fit);
                    FallbackPlanet(fit, index);
                    Fit(holder, radius * 2f, false);
                }
                pending--;
            };
            if (ModelLoader == null || !ModelLoader(PlanetModels[index], fit, done)) done(false);
        }

        // tryStage: 이번에 읽어 볼 단계. 그 단계의 모델이 없으면 한 단계씩 내려가고, 0 이면 기본 탐사선 모델을 읽습니다.
        static void LoadShip(int stage, int tryStage)
        {
            int s = serial;
            Transform fit = shipHolder.GetChild(0);
            string name = tryStage >= 1 ? string.Format(ShipModelFormat, tryStage) : ShipModelFallback;
            Action<bool> done = ok =>
            {
                if (s != serial || shipHolder == null) return;
                shipEuler = ShipEuler;
                if (tryStage >= 1 && tryStage < ShipEulerByStage.Length && ShipEulerByStage[tryStage] != Vector3.zero) shipEuler = ShipEulerByStage[tryStage];
                if (ok && Fit(shipHolder, ShipLength, true)) { ShipModelName = name; pending--; return; }
                Clear(fit);
                if (tryStage >= 1) { LoadShip(stage, tryStage - 1 >= MinShipStage ? tryStage - 1 : 0); return; }
                shipEuler = Vector3.zero;
                ShipModelName = null;
                FallbackShip(fit);
                Fit(shipHolder, ShipLength, true);
                pending--;
            };
            if (ModelLoader == null || !ModelLoader(name, fit, done)) done(false);
        }

        static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                Transform c = t.GetChild(i);
                c.SetParent(null, false);
                HbUI.Kill(c.gameObject);
            }
        }

        /// <summary>holder 아래 모델의 크기를 재서, 가장 긴 쪽이 size 가 되고 가운데가 holder 위치에 오게 맞춥니다.</summary>
        internal static bool Fit(Transform holder, float size, bool isShip)
        {
            Transform fit = holder.GetChild(0);
            holder.localRotation = Quaternion.identity;
            fit.localPosition = Vector3.zero;
            fit.localScale = Vector3.one;
            fit.localRotation = isShip ? Quaternion.Euler(shipEuler) : Quaternion.identity;
            Renderer[] rs = fit.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return false;
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (longest < 1e-5f) return false;
            float k = size / longest;
            fit.localScale = Vector3.one * k;
            fit.localPosition = (holder.position - b.center) * k;
            if (isShip) shipHalfHeight = Mathf.Max(0.15f, b.size.y * k * 0.5f);
            for (int i = 0; i < rs.Length; i++)
            {
                rs[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rs[i].receiveShadows = false;
            }
            return true;
        }

        static void FallbackPlanet(Transform fit, int index)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            HbUI.Kill(go.GetComponent<Collider>());
            go.transform.SetParent(fit, false);
            var mat = new Material(FindShader("Standard", "Legacy Shaders/Diffuse"));
            Sprite tex = PlanetTextures[index] != null ? HbSprites.LoadStreaming(PlanetTextures[index]) : null;
            if (tex != null) mat.mainTexture = tex.texture;
            else mat.color = PlanetTints[index];
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.08f);
            glowMats.Add(mat);   // 대신할 도형의 재질도 장면을 닫을 때(Teardown) 함께 지운다
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static void FallbackShip(Transform fit)
        {
            Shader sh = FindShader("Standard", "Legacy Shaders/Diffuse");
            var white = new Material(sh) { color = new Color(0.93f, 0.95f, 0.97f) };
            var teal = new Material(sh) { color = new Color(0.10f, 0.62f, 0.66f) };
            var dark = new Material(sh) { color = new Color(0.10f, 0.12f, 0.16f) };
            glowMats.Add(white); glowMats.Add(teal); glowMats.Add(dark);   // 장면을 닫을 때(Teardown) 함께 지운다
            Part(fit, PrimitiveType.Capsule, new Vector3(0f, 0f, 0f), new Vector3(90f, 0f, 0f), new Vector3(1f, 1.2f, 1f), white);
            Part(fit, PrimitiveType.Capsule, new Vector3(0f, -0.22f, -0.05f), new Vector3(90f, 0f, 0f), new Vector3(1.02f, 1.05f, 0.7f), teal);
            Part(fit, PrimitiveType.Cylinder, new Vector3(-0.62f, -0.1f, -0.85f), new Vector3(90f, 0f, 0f), new Vector3(0.42f, 0.4f, 0.42f), dark);
            Part(fit, PrimitiveType.Cylinder, new Vector3(0.62f, -0.1f, -0.85f), new Vector3(90f, 0f, 0f), new Vector3(0.42f, 0.4f, 0.42f), dark);
            Part(fit, PrimitiveType.Cube, new Vector3(0f, -0.05f, -0.2f), Vector3.zero, new Vector3(2.1f, 0.08f, 0.6f), white);
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            HbUI.Kill(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        // ── 매 프레임 ────────────────────────────────────────

        static void Tick(float dt)
        {
            if (root == null) return;
            if (!ready)
            {
                waited += dt;
                if (pending > 0 && waited < LoadTimeout) return;
                if (pending > 0)
                {
                    // 너무 오래 걸리면 기다리지 않고 대신할 도형으로 시작합니다.
                    serial++;
                    if (fromHolder.GetComponentsInChildren<Renderer>().Length == 0) { Clear(fromHolder.GetChild(0)); FallbackPlanet(fromHolder.GetChild(0), fromIndex); Fit(fromHolder, FromRadius * 2f, false); }
                    if (toHolder.GetComponentsInChildren<Renderer>().Length == 0) { Clear(toHolder.GetChild(0)); FallbackPlanet(toHolder.GetChild(0), toIndex); Fit(toHolder, ToRadius * 2f, false); }
                    if (shipHolder.GetComponentsInChildren<Renderer>().Length == 0) { Clear(shipHolder.GetChild(0)); shipEuler = Vector3.zero; FallbackShip(shipHolder.GetChild(0)); Fit(shipHolder, ShipLength, true); }
                    pending = 0;
                }
                ready = true;
                cam.enabled = true;
                Apply(0f);
                Action cb = onReady;
                onReady = null;
                if (cb != null) cb();
                return;
            }

            if (launching)
            {
                // 이륙: 끝나면 번쩍이며 이동 장면으로 넘어갑니다.
                launchTime += dt;
                launch = Mathf.Clamp01(launchTime / Mathf.Max(0.05f, TakeoffSeconds));
                if (onProgress != null) onProgress(0f);
                if (root == null) return;
                if (launch >= 1f)
                {
                    launching = false;
                    HbScreenFx.Flash(Color.Lerp(Color.white, PlanetTints[fromIndex], 0.25f), 0.45f, 0.7f);
                }
            }
            else if (playing)
            {
                playTime += dt;
                float p = Mathf.Clamp01(playTime / playDuration);
                target = p;
                if (onProgress != null) onProgress(p);
                if (p >= 1f)
                {
                    playing = false;
                    Action cb = onArrived;
                    onArrived = null;
                    if (cb != null) cb();
                    if (root == null) return;
                }
            }

            clock += dt;
            shown = Mathf.Lerp(shown, target, 1f - Mathf.Exp(-10f * dt));
            if (Mathf.Abs(shown - target) < 0.0005f) shown = target;
            Apply(dt);
        }

        static float Smooth(float a, float b, float x)
        {
            float k = Mathf.Clamp01((x - a) / (b - a));
            return k * k * (3f - 2f * k);
        }

        /// <summary>진행도 하나로 카메라, 행성, 탐사선, 별 선, 빛을 모두 놓습니다. 위치는 장면 기준(탐사선이 원점, 앞이 +Z).</summary>
        static void Apply(float dt)
        {
            bool takeoff = launch < 1f;
            if (takeoff != launchLook)
            {
                // 이륙 장면에서는 도착 행성과 별 선을 감추고, 떠나는 행성을 발밑에 크게 놓습니다.
                launchLook = takeoff;
                toHolder.gameObject.SetActive(!takeoff);
                toGlow.gameObject.SetActive(!takeoff);
                streakGo.SetActive(!takeoff);
                fromHolder.localScale = Vector3.one * (takeoff ? TakeoffPlanetRadius / FromRadius : 1f);
                for (int i = 0; i < DustCount; i++) dust[i].gameObject.SetActive(takeoff);
                if (takeoff)
                {
                    // 모델의 가장 높은 곳을 재서 그곳이 지면(y = 0)이 되게 합니다(고리나 굴곡이 있는 행성 모델 대비).
                    // 돌리지 않은 채로 잽니다. 기울이면 경계 상자가 부풀어 실제 꼭대기보다 높게 나옵니다.
                    fromHolder.localPosition = Vector3.zero;
                    fromHolder.localRotation = Quaternion.identity;
                    launchPlanetY = -TakeoffPlanetRadius;
                    Renderer[] rs = fromHolder.GetComponentsInChildren<Renderer>();
                    if (rs.Length > 0)
                    {
                        float top = rs[0].bounds.max.y;
                        for (int i = 1; i < rs.Length; i++) top = Mathf.Max(top, rs[i].bounds.max.y);
                        launchPlanetY = -(top - root.position.y);
                    }
                }
            }
            if (takeoff) { ApplyTakeoff(); return; }

            float t = shown;
            float speed = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);          // 가운데에서 가장 빠름
            float cruise = Mathf.Pow(speed, 1.6f);

            // 탐사선: 아주 느리게 흔들리고 기웁니다.
            shipHolder.localPosition = new Vector3(0f, Mathf.Sin(clock * 0.9f) * 0.07f, 0f);
            shipHolder.localRotation = Quaternion.Euler(Mathf.Sin(clock * 0.5f) * 1.5f, Mathf.Sin(clock * 0.37f) * 2f, Mathf.Sin(clock * 0.62f) * 5f);

            // 떠나온 행성은 뒤로 멀어지고, 도착할 행성은 끝으로 갈수록 빠르게 다가옵니다.
            float away = Smooth(0f, 0.7f, t);
            fromHolder.localPosition = Vector3.Lerp(new Vector3(-9f, -4.5f, -19f), new Vector3(-16f, -26f, -210f), away);
            fromHolder.localRotation = Quaternion.Euler(12f, clock * 2.2f, 0f);
            float near = Mathf.Lerp(Smooth(0f, 1f, t), t * t, 0.6f);
            toHolder.localPosition = Vector3.Lerp(new Vector3(9f, 9f, 230f), new Vector3(4.2f, 5.5f, 25f), near);
            toHolder.localRotation = Quaternion.Euler(-8f, 40f + clock * 2.6f, 6f);

            // 카메라: 탐사선 앞쪽에서 시작해 뒤로 돌아 들어간 뒤, 천천히 반대편으로 흘러갑니다.
            float turn = Smooth(0.04f, 0.46f, t);
            float yaw = Mathf.Lerp(152f, 20f, turn) - 30f * Smooth(0.46f, 1f, t) + Mathf.Sin(clock * 0.21f) * 2f;
            float dist = Mathf.Lerp(7.4f, 6.2f, turn) + 1.4f * cruise;
            float height = Mathf.Lerp(0.6f, 1.3f, turn);
            float rad = yaw * Mathf.Deg2Rad;
            Vector3 camPos = new Vector3(Mathf.Sin(rad) * dist, height, -Mathf.Cos(rad) * dist);
            Vector3 look = new Vector3(0f, 0.2f - 1.0f * turn, 3.5f * turn);
            cam.transform.localPosition = camPos;
            cam.transform.localRotation = Quaternion.LookRotation(look - camPos, Vector3.up);
            cam.transform.localPosition += cam.transform.localRotation * (HbScreenFx.ShakeOffset * 3f);
            cam.fieldOfView = 56f + 12f * cruise;

            // 빛 번짐: 행성 둘레와 엔진
            Billboard(fromGlow, fromHolder.localPosition, FromRadius * 2.9f);
            Billboard(toGlow, toHolder.localPosition, ToRadius * 2.9f);
            Engine(cruise);

            // 주광의 색을 도착할 행성 쪽으로 물들입니다.
            keyLight.color = Color.Lerp(Color.white, PlanetTints[toIndex], 0.15f + 0.5f * Smooth(0.5f, 1f, t));
            cam.backgroundColor = Color.Lerp(new Color(0.008f, 0.014f, 0.035f, 1f), PlanetTints[toIndex] * 0.10f, Smooth(0.75f, 1f, t));

            UpdateStreaks(dt, cruise);
        }

        /// <summary>
        /// 이륙 장면. 떠나는 행성을 발밑에 크게 놓고(지면이 y = 0), 탐사선이 떠올라 기수를 들고 솟구칩니다.
        ///   0.00 ~ 0.28  먼지를 일으키며 제자리에서 떠오릅니다.
        ///   0.20 ~ 0.60  기수를 들고 가속합니다.
        ///   0.60 ~ 1.00  행성이 아래로 멀어지고 하늘이 우주로 어두워집니다.
        /// </summary>
        static void ApplyTakeoff()
        {
            float u = launch;
            float lift = Smooth(0f, 0.28f, u);
            float climb = Mathf.Pow(Mathf.Clamp01((u - 0.2f) / 0.8f), 2.3f);
            float pitch = Smooth(0.16f, 0.55f, u);
            float h = 1.3f * lift + 36f * climb;
            float thrust = Mathf.Clamp01(0.04f * Smooth(0f, 0.08f, u) + 0.9f * Smooth(0.22f, 0.55f, u));

            // 탐사선: 떠오른 뒤 기수를 들고, 든 쪽으로 조금 나아갑니다. 처음에는 엔진 떨림이 있습니다.
            float rumble = (1f - Smooth(0.3f, 0.7f, u)) * Smooth(0f, 0.05f, u);
            Vector3 ship = new Vector3(Mathf.Sin(clock * 47f) * 0.015f * rumble, shipHalfHeight + h, 16f * climb);
            shipHolder.localPosition = ship;
            shipHolder.localRotation = Quaternion.Euler(-72f * pitch, Mathf.Sin(clock * 0.37f) * 1.5f, Mathf.Sin(clock * 0.62f) * 3f * (1f - pitch));

            // 떠나는 행성: 꼭대기가 지면(y = 0)에 오도록 발밑에 놓습니다.
            fromHolder.localPosition = new Vector3(0f, launchPlanetY - TakeoffGroundOffset, 0f);
            fromHolder.localRotation = Quaternion.identity;

            // 카메라: 낮은 곳에서 올려다보다가, 탐사선을 따라 오르며 뒤로 물러납니다.
            // 높이 오른 뒤에는 탐사선과 지면 사이를 봐서, 멀어지는 행성이 화면 아래에 남습니다.
            Vector3 camPos = new Vector3(5.0f + 7f * climb, 2.5f + h * 0.5f, -7.0f - 26f * climb);
            Vector3 look = new Vector3(ship.x, Mathf.Lerp(ship.y - 1.6f, ship.y * 0.5f, Smooth(0.2f, 0.55f, u)), ship.z * 0.5f);
            camPos.y += Mathf.Sin(clock * 53f) * 0.03f * rumble;
            cam.transform.localPosition = camPos;
            cam.transform.localRotation = Quaternion.LookRotation(look - camPos, Vector3.up);
            cam.transform.localPosition += cam.transform.localRotation * (HbScreenFx.ShakeOffset * 3f);
            cam.fieldOfView = 52f + 6f * Smooth(0.3f, 1f, u);

            // 하늘: 행성 색의 대기에서 우주로
            Color sky = Color.Lerp(PlanetTints[fromIndex] * 0.26f, new Color(0.008f, 0.014f, 0.035f, 1f), Smooth(0.35f, 0.95f, u));
            sky.a = 1f;
            cam.backgroundColor = sky;
            keyLight.color = Color.Lerp(Color.white, PlanetTints[fromIndex], 0.2f);
            Billboard(fromGlow, fromHolder.localPosition, TakeoffPlanetRadius * 2.9f);
            Engine(thrust);

            // 먼지: 발밑에서 바깥으로 퍼지며 옅어집니다. 탐사선이 높이 오르면 그칩니다.
            float blow = 1f - Smooth(0.35f, 0.6f, u);
            for (int i = 0; i < DustCount; i++)
            {
                float age = Mathf.Repeat(clock * (0.55f + 0.5f * dustSeed[i]) + dustSeed[i] * 7f, 1f);
                float ang = (i + dustSeed[i]) * (Mathf.PI * 2f / DustCount);
                float r = 0.6f + (3.5f + 3f * dustSeed[i]) * age;
                Vector3 p = new Vector3(Mathf.Cos(ang) * r, 0.15f + 0.7f * age * dustSeed[i], Mathf.Sin(ang) * r);
                Billboard(dust[i], p, 1.4f + 3.6f * age);
                float a = Mathf.Sin(age * Mathf.PI) * 0.22f * blow * Smooth(0f, 0.06f, u);
                Color c = dustMat[i].color;
                dustMat[i].color = new Color(c.r, c.g, c.b, a);
                dustMat[i].SetColor("_TintColor", new Color(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f, a * 0.5f));
            }
        }

        /// <summary>엔진 불빛과 꼬리. power 0~1.</summary>
        static void Engine(float power)
        {
            float cruise = power;
            Vector3 rear = shipHolder.localPosition + shipHolder.localRotation * new Vector3(0f, 0f, -ShipLength * 0.52f);
            float flicker = 1f + 0.12f * Mathf.Sin(clock * 31f);
            Billboard(engineGlow, rear, (0.55f + 0.5f * cruise) * flicker);
            // 엔진 꼬리: 탐사선 뒤로 길게 늘어난 빛
            float len = (1.5f + 9f * cruise) * Mathf.Clamp01(0.25f + cruise * 4f);
            Vector3 mid = rear + shipHolder.localRotation * new Vector3(0f, 0f, -len * 0.5f);
            Vector3 toCam = (cam.transform.localPosition - mid).normalized;
            Vector3 axis = shipHolder.localRotation * Vector3.forward;
            Vector3 side = Vector3.Cross(axis, toCam).normalized;
            engineTrail.localPosition = mid;
            engineTrail.localRotation = Quaternion.LookRotation(Vector3.Cross(side, axis), axis);
            engineTrail.localScale = new Vector3(0.32f + 0.2f * cruise, len, 1f);
        }

        static void Billboard(Transform t, Vector3 pos, float size)
        {
            t.localPosition = pos;
            t.localRotation = cam.transform.localRotation;
            t.localScale = new Vector3(size, size, 1f);
        }

        static void UpdateStreaks(float dt, float cruise)
        {
            float v = 3f + 150f * cruise;                 // 장면 단위/초
            float length = 0.25f + v * 0.045f;
            float alpha = 0.25f + 0.6f * cruise;
            Vector3 camPos = cam.transform.localPosition;
            for (int i = 0; i < StreakCount; i++)
            {
                Vector3 p = streakPos[i];
                p.z -= v * streakSeed[i] * dt;
                if (p.z < -50f) p.z += 120f;
                streakPos[i] = p;
                float l = length * streakSeed[i];
                Vector3 side = Vector3.Cross(Vector3.forward, camPos - p).normalized * (0.05f + 0.05f * streakSeed[i]);
                Vector3 a = p - Vector3.forward * l, b = p + Vector3.forward * l;
                int k = i * 4;
                streakVerts[k] = a - side; streakVerts[k + 1] = b - side; streakVerts[k + 2] = b + side; streakVerts[k + 3] = a + side;
                Color c = new Color(0.72f, 0.92f, 1f, alpha * streakSeed[i]);
                streakCols[k] = streakCols[k + 1] = streakCols[k + 2] = streakCols[k + 3] = c;
            }
            streakMesh.vertices = streakVerts;
            streakMesh.colors = streakCols;
        }

        internal static void ResetStatics()
        {
            root = null; cam = null; keyLight = null; fillLight = null;
            shipHolder = null; fromHolder = null; toHolder = null;
            fromGlow = null; toGlow = null; engineGlow = null; engineTrail = null;
            additive = null; streakMesh = null; starMesh = null; quadMesh = null;
            streakGo = null; dust = null; dustMat = null; glowMats.Clear();
            launch = 1f; launching = false; launchLook = false; launchTime = 0f;
            ModelLoader = null; ReleaseModels = null;
            onReady = null; onArrived = null; onProgress = null;
            ready = false; registered = false; playing = false; playBlack = false;
            serial = 0; pending = 0; playSerial = 0;
            waited = 0f; target = 0f; shown = 0f; playTime = 0f; clock = 0f;
        }
    }
}
