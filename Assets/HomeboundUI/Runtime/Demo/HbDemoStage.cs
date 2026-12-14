using System.Collections.Generic;
using UnityEngine;

namespace HbUiKit
{
    /// <summary>
    /// 데모용 작은 3D 무대. 광물 하나, 기지 하나, 숨은 광물 다섯 개를 세워 두고
    /// 채굴 타격, 스캔, 강화 모델 교체 연출(HbStage)을 눈으로 확인합니다. 게임 코드와는 무관합니다.
    /// 게임의 모델(ore_gold, base_stage2, base_stage3)을 읽을 수 있으면 그 모델로, 아니면 단순한 도형으로 세웁니다.
    /// </summary>
    public static class HbDemoStage
    {
        public static bool IsActive { get { return root != null; } }
        public static Camera Camera { get { return cam; } }
        /// <summary>아직 읽는 중인 모델 수.</summary>
        public static int Loading { get; private set; }

        static readonly Vector3 Origin = new Vector3(0f, -4000f, 0f);
        static readonly Vector3[] HiddenSpots =
        {
            new Vector3(-1.2f, 0f, 0.6f), new Vector3(1.0f, 0f, 2.4f), new Vector3(3.9f, 0f, 2.2f),
            new Vector3(-4.6f, 0f, 3.6f), new Vector3(5.6f, 0f, 4.6f)
        };

        static Transform root, ore, baseOld, baseNew;
        static readonly List<Transform> hidden = new List<Transform>();
        static Camera cam, previousCamera;
        static int hits, serial;
        static bool upgraded;

        public static void Show()
        {
            Hide();
            serial++;
            hits = 0; upgraded = false; Loading = 0;
            var go = new GameObject("HbDemoStage");
            if (Application.isPlaying) Object.DontDestroyOnLoad(go);
            root = go.transform;
            root.position = Origin;

            var camGo = new GameObject("camera");
            camGo.transform.SetParent(root, false);
            camGo.transform.localPosition = new Vector3(0f, 3.4f, -9.5f);
            camGo.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, 1.1f, 0.5f) - camGo.transform.localPosition);
            cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.05f, 0.10f, 1f);
            cam.fieldOfView = 40f;
            cam.depth = 40f;
            cam.farClipPlane = 200f;

            var lightGo = new GameObject("light");
            lightGo.transform.SetParent(root, false);
            lightGo.transform.rotation = Quaternion.Euler(42f, -32f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.None;

            Primitive(root, PrimitiveType.Cylinder, new Vector3(0f, -0.05f, 1.5f), new Vector3(17f, 0.05f, 17f), new Color(0.15f, 0.19f, 0.26f));

            ore = Prop("ore", "ore_gold", new Vector3(2.7f, 0f, -0.6f), 1.7f, PrimitiveType.Sphere, new Color(1f, 0.78f, 0.25f));
            baseOld = Prop("baseOld", "base_stage2", new Vector3(-2.9f, 0f, 1.2f), 3.4f, PrimitiveType.Cube, new Color(0.80f, 0.84f, 0.90f));
            baseNew = Prop("baseNew", "base_stage3", new Vector3(-2.9f, 0f, 1.2f), 3.9f, PrimitiveType.Cylinder, new Color(0.25f, 0.85f, 0.90f));
            baseNew.gameObject.SetActive(false);

            hidden.Clear();
            for (int i = 0; i < HiddenSpots.Length; i++)
            {
                Transform h = Primitive(root, PrimitiveType.Sphere, HiddenSpots[i] + new Vector3(0f, 0.3f, 0f), Vector3.one * 0.6f, new Color(0.35f, 0.95f, 1f)).transform;
                h.gameObject.SetActive(false);
                hidden.Add(h);
            }

            previousCamera = HbWorldFx.Camera;
            HbWorldFx.Camera = cam;
        }

        public static void Hide()
        {
            if (root == null) return;
            serial++;
            HbWorldFx.Camera = previousCamera;
            previousCamera = null;
            HbUI.Kill(root.gameObject);
            root = null; cam = null; ore = null; baseOld = null; baseNew = null;
            hidden.Clear();
            if (HbTravelScene.ReleaseModels != null && !HbTravelScene.IsActive) HbTravelScene.ReleaseModels();
        }

        /// <summary>광물을 한 번 칩니다. 네 번째에 깨지고 조각이 화물칸으로 날아갑니다.</summary>
        public static void Mine()
        {
            if (ore == null || !ore.gameObject.activeSelf) return;
            hits++;
            HbStage.MineHit(ore, hits, 4, HbTheme.Gold);
            if (hits < 4) return;
            hits = 0;
            Transform o = ore;
            int s = serial;
            HbWorldFx.FloatText(o.position + Vector3.up * 1.2f, "+3", HbTheme.Gold);
            HbWorldFx.FlyToCargo(1, o.position, 3);
            HbTween.Delay(0.14f, () => { if (s == serial && o != null) o.gameObject.SetActive(false); });
            HbTween.Delay(1.2f, () =>
            {
                if (s != serial || o == null) return;
                o.gameObject.SetActive(true);
                Vector3 b = o.localScale;
                HbTween.Run(0.3f, k => { if (o != null) o.localScale = b * k; }, () => { if (o != null) o.localScale = b; }, HbEase.OutBack);
            });
        }

        /// <summary>스캔을 쏩니다. 링이 닿는 순서대로 숨은 광물이 드러납니다.</summary>
        public static void Scan()
        {
            if (root == null) return;
            Vector3 origin = root.position + new Vector3(0f, 0f, -1.6f);
            var spots = new List<Vector3>();
            for (int i = 0; i < hidden.Count; i++) { hidden[i].gameObject.SetActive(false); spots.Add(hidden[i].position); }
            HbStage.Sfx("scan_fire");
            HbStage.Ring(origin, HbTheme.Accent, 1500f);
            HbScreenFx.Vignette(0.3f, 0.12f);
            HbTween.Delay(0.45f, () => HbScreenFx.Vignette(0f, 0.6f));
            int s = serial;
            HbStage.ScanReveal(origin, spots, 7f, i =>
            {
                if (s != serial || i >= hidden.Count || hidden[i] == null) return;
                hidden[i].gameObject.SetActive(true);
                HbStage.Squash(hidden[i], 2.5f, 0.25f);
            });
        }

        /// <summary>기지를 강화합니다. 누를 때마다 두 모델이 번갈아 바뀝니다.</summary>
        public static void Upgrade()
        {
            if (baseOld == null || baseNew == null) return;
            upgraded = !upgraded;
            if (upgraded) HbStage.SwapModel(baseOld, baseNew);
            else HbStage.SwapModel(baseNew, baseOld);
            HbStage.SpendText(baseOld.position + Vector3.up * 2.6f, 240);
            HbToast.Show("강화 완료", "기지 Lv " + (upgraded ? 3 : 2), HbToastKind.Reward);
        }

        // ── 만들기 ───────────────────────────────────────────

        static GameObject Primitive(Transform parent, PrimitiveType type, Vector3 localPos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            HbUI.Kill(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Shader sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Legacy Shaders/Diffuse");
            var mat = new Material(sh) { color = color };
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.15f);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>도형으로 먼저 세워 두고, 게임의 모델을 읽을 수 있으면 다 읽은 뒤 바꿔 끼웁니다.</summary>
        static Transform Prop(string name, string model, Vector3 localPos, float size, PrimitiveType fallbackType, Color color)
        {
            var holderGo = new GameObject(name);
            Transform holder = holderGo.transform;
            holder.SetParent(root, false);
            holder.localPosition = localPos;
            var fit = new GameObject("fit").transform;
            fit.SetParent(holder, false);
            float h = fallbackType == PrimitiveType.Cylinder ? size * 0.35f : size * 0.7f;
            GameObject fallback = Primitive(holder, fallbackType, new Vector3(0f, fallbackType == PrimitiveType.Cylinder ? h : h * 0.5f, 0f),
                fallbackType == PrimitiveType.Cylinder ? new Vector3(size * 0.6f, h, size * 0.6f) : Vector3.one * h, color);

            int s = serial;
            if (HbTravelScene.ModelLoader != null)
            {
                bool accepted = HbTravelScene.ModelLoader(model, fit, ok =>
                {
                    Loading = Mathf.Max(0, Loading - 1);
                    if (s != serial || holder == null) return;
                    if (!ok || !HbTravelScene.Fit(holder, size, false)) return;
                    HbUI.Kill(fallback);
                    // 바닥에 닿게 내립니다.
                    Renderer[] rs = fit.GetComponentsInChildren<Renderer>(true);
                    Bounds b = rs[0].bounds;
                    for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                    fit.position += Vector3.up * (root.position.y - b.min.y);
                });
                if (accepted) Loading++;
            }
            return holder;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            root = null; cam = null; previousCamera = null; ore = null; baseOld = null; baseNew = null;
            hidden.Clear();
            hits = 0; serial = 0; upgraded = false;
        }
    }
}
