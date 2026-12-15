using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

// 엔딩의 3D 행성 (크레딧 배경 위의 지나온 행성들, 노바 마지막 대사 뒤의 지구).
// 예전에는 Art/UI/ui_planet_*.png를 Image로 띄웠는데, 그림에 어두운 네모 배경이 있어 네모가 떠다니는 것처럼 보였다.
// 이제 게임이 쓰는 VARCO 행성 모델(StreamingAssets/Models/planet_*.glb)을 원점에서 아주 먼 곳에 하나씩 세우고,
// 전용 카메라로 투명하게 지운 RenderTexture에 그려 RawImage로 얹는다. 행성 바깥은 알파 0이라 네모가 생기지 않는다.
// 카메라는 꺼 두고 보일 때만 손으로 그린다(Render). 그동안 게임의 안개·주변광·다른 조명은 이 행성에 닿지 않게 잠깐 바꿨다 되돌린다.
// 정리: 이 컴포넌트를 붙인 UI 오브젝트가 사라지면(연출이 끝나거나 끊기거나 장면이 바뀌어도) 행성·카메라·RenderTexture를 함께 지운다.
public class CreditOrbs : MonoBehaviour
{
    // ---- 조정 값 ----
    public static int Layer = 31;                       // 행성만 그리는 레이어 (게임은 쓰지 않는 칸)
    public static int TexSize = 768;                    // RenderTexture 한 변 (화면에서 지름 약 500px)
    public static int TexAA = 4;                        // 테두리 계단 줄이기 (MSAA)
    public static float Fov = 16f;                      // 카메라 화각. 행성(지름 2)이 그림 폭의 FillRatio를 차지하게 거리를 맞춘다
    public static float FillRatio = 0.86f;
    public static float SpinSpeed = 7f;                 // 자전 (도/초)
    public static float AxisTilt = 16f;                 // 자전축 기울기 (도)
    public static Color KeyColor = new Color(1f, 0.95f, 0.88f);
    public static float KeyIntensity = 1.05f;           // 앞 왼쪽 위에서 비추는 햇빛
    public static Vector3 KeyDir = new Vector3(42f, -38f, 0f);    // 햇빛 방향 (오일러, 카메라 기준)
    public static Color RimColor = new Color(0.55f, 0.8f, 1f);
    public static float RimIntensity = 1.5f;            // 뒤 오른쪽에서 가장자리만 밝히는 은은한 림 조명
    public static Vector3 RimDir = new Vector3(-10f, 150f, 0f);     // 뒤 왼쪽 (햇빛 반대편 가장자리)
    public static Color Ambient = new Color(0.07f, 0.075f, 0.09f);   // 그늘 쪽이 완전히 까맣지 않게
    public static Vector3 Origin = new Vector3(-30000f, -30000f, 0f);  // 게임·이동 장면(0,4000,0)과 겹치지 않는 먼 곳
    public static float Spacing = 100f;                 // 행성끼리 떨어진 거리 (서로의 카메라에 들어가지 않게)

    public class Orb
    {
        public GameObject root;
        public Transform spin;
        public Camera cam;
        public RenderTexture rt;
        public List<Material> mats;   // 지구처럼 이 행성만을 위해 만든 재질 (함께 지운다)
        public float angle;
    }

    readonly List<Orb> orbs = new List<Orb>();
    static int slotCounter;

    // 템플릿을 복제해 행성 하나를 세운다. tpl이 없거나 그릴 것이 없으면 null
    public Orb Add(GameObject tpl, List<Material> ownedMats = null)
    {
        if (tpl == null) return null;
        var o = new Orb();
        int slot = slotCounter++ % 64;
        o.root = new GameObject("CreditOrb" + slot);
        o.root.transform.position = Origin + new Vector3(slot * Spacing, 0f, 0f);
        var tilt = new GameObject("Tilt").transform;
        tilt.SetParent(o.root.transform, false);
        tilt.localRotation = Quaternion.Euler(0f, 0f, AxisTilt);
        o.spin = new GameObject("Spin").transform;
        o.spin.SetParent(tilt, false);
        var m = Instantiate(tpl, o.spin);
        m.SetActive(true);
        m.transform.localPosition = Vector3.zero;
        m.transform.localRotation = Quaternion.identity;
        m.transform.localScale = Vector3.one;
        var rs = m.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) { Destroy(o.root); return null; }
        // 지름 2, 가운데를 자전 중심에
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        float max = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        if (max > 0f) m.transform.localScale = Vector3.one * (2f / max);
        b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        m.transform.position += o.spin.position - b.center;
        foreach (var r in rs)
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        foreach (var t in o.root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
        int mask = 1 << Layer;

        // 빛: 햇빛 + 림 (이 레이어만 비춘다)
        AddLight(o.root.transform, "Key", KeyColor, KeyIntensity, KeyDir, mask);
        AddLight(o.root.transform, "Rim", RimColor, RimIntensity, RimDir, mask);

        o.rt = new RenderTexture(TexSize, TexSize, 24, RenderTextureFormat.ARGB32)
        {
            name = "CreditOrbRT",
            antiAliasing = Mathf.Max(1, TexAA),
            useMipMap = false,
        };
        o.rt.Create();
        var camGo = new GameObject("CreditOrbCam");
        camGo.transform.SetParent(o.root.transform, false);
        float dist = 1f / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad) / Mathf.Max(0.1f, FillRatio);
        camGo.transform.localPosition = new Vector3(0f, 0f, -dist);
        camGo.transform.localRotation = Quaternion.identity;
        o.cam = camGo.AddComponent<Camera>();
        o.cam.enabled = false;   // Render()로 손으로 그린다
        o.cam.clearFlags = CameraClearFlags.SolidColor;
        o.cam.backgroundColor = new Color(0f, 0f, 0f, 0f);   // 행성 바깥은 투명
        o.cam.cullingMask = mask;
        o.cam.fieldOfView = Fov;
        o.cam.nearClipPlane = Mathf.Max(0.05f, dist - 3f);
        o.cam.farClipPlane = dist + 3f;
        o.cam.allowHDR = false;
        o.cam.allowMSAA = true;
        o.cam.targetTexture = o.rt;
        o.cam.useOcclusionCulling = false;
        o.mats = ownedMats;
        o.angle = Random.Range(0f, 360f);
        orbs.Add(o);
        return o;
    }

    static void AddLight(Transform parent, string name, Color c, float intensity, Vector3 euler, int mask)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localRotation = Quaternion.Euler(euler);
        var l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = c;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
        l.cullingMask = mask;
        l.renderMode = LightRenderMode.ForcePixel;
    }

    // 자전시키고 RenderTexture에 그린다. 안 보이는 동안(알파 0)은 부르지 않는다
    static readonly List<Light> lightBuf = new List<Light>();
    static readonly List<int> maskBuf = new List<int>();
    public static void Render(Orb o, float dt)
    {
        if (o == null || o.cam == null || o.spin == null) return;
        o.angle += SpinSpeed * dt;
        o.spin.localRotation = Quaternion.Euler(0f, -o.angle, 0f);
        int bit = 1 << Layer;
        // 게임의 안개·주변광·조명을 잠깐 막는다 (그린 뒤 그대로 되돌린다)
        bool fog = RenderSettings.fog;
        var probe = RenderSettings.ambientProbe;
        lightBuf.Clear(); maskBuf.Clear();
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            if (l == null || !l.enabled || l.transform.IsChildOf(o.root.transform)) continue;
            if ((l.cullingMask & bit) == 0) continue;
            lightBuf.Add(l); maskBuf.Add(l.cullingMask);
            l.cullingMask &= ~bit;
        }
        try
        {
            RenderSettings.fog = false;
            var sh = new UnityEngine.Rendering.SphericalHarmonicsL2();
            sh.AddAmbientLight(Ambient);
            RenderSettings.ambientProbe = sh;
            o.cam.Render();
        }
        finally
        {
            RenderSettings.fog = fog;
            RenderSettings.ambientProbe = probe;
            for (int i = 0; i < lightBuf.Count; i++) if (lightBuf[i] != null) lightBuf[i].cullingMask = maskBuf[i];
            lightBuf.Clear(); maskBuf.Clear();
        }
    }

    public void ReleaseAll()
    {
        foreach (var o in orbs)
        {
            if (o == null) continue;
            if (o.cam != null) o.cam.targetTexture = null;
            if (o.rt != null) { o.rt.Release(); Destroy(o.rt); }
            if (o.root != null) Destroy(o.root);
            if (o.mats != null) foreach (var m in o.mats) if (m != null) Destroy(m);
        }
        orbs.Clear();
    }

    void OnDestroy() => ReleaseAll();

    // 가장자리가 투명한 둥근 빛 번짐 그림 (행성 뒤 대기 빛). 네모가 생기지 않게 끝은 완전히 0
    static Texture2D haloTex;
    public static Texture2D HaloTexture()
    {
        if (haloTex != null) return haloTex;
        const int n = 128;
        haloTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "CreditOrbHalo" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                // 행성 가장자리(반지름 약 0.62) 근처가 가장 밝고 바깥 끝(1)에서 0
                float a = r >= 1f ? 0f : Mathf.Pow(1f - Mathf.Clamp01((r - 0.55f) / 0.45f), 2.2f) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(r / 0.55f));
                px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(a)));
            }
        haloTex.SetPixels32(px);
        haloTex.Apply(false, true);
        return haloTex;
    }
}

public partial class GameManager
{
    // 엔딩 행성 조정 값 (UI 쪽)
    public static float CreditHaloScale = 1.45f;   // 대기 빛 번짐 크기 (행성 그림 대비)
    public static float CreditHaloAlpha = 0.22f;   // 대기 빛 번짐 세기 (0이면 없음)
    // 행성별 대기 빛 색 (암석, 얼음, 크리스탈, 용암, 지구)
    static readonly Color[] CreditHaloColor =
    {
        new Color(1f, 0.78f, 0.55f), new Color(0.6f, 0.85f, 1f), new Color(0.8f, 0.6f, 1f), new Color(1f, 0.5f, 0.25f), new Color(0.45f, 0.75f, 1f),
    };

    // 엔딩 지구 모델 (크레딧·노바 마지막 대사용). 엔딩에 들어서자마자 미리 읽어 둬 크레딧 순간 멈칫하지 않게 한다
    Task<GameObject> creditEarthTask;
    List<Material> creditEarthMats;

    void PreloadCreditEarth()
    {
        if (creditEarthTask != null) return;
        creditEarthTask = LoadGlbTemplateRaw("Models/planet_earth.glb", 2f);
    }

    GameObject CreditEarthReady()
    {
        if (creditEarthTask == null || !creditEarthTask.IsCompleted || creditEarthTask.IsFaulted) return null;
        var e = creditEarthTask.Result;
        if (e != null && creditEarthMats == null) creditEarthMats = FixEarthMaterials(e);   // 흰 구로 보이지 않게 (EarthMaterial.cs)
        return e;
    }

    // 엔딩이 끝나면 지구 템플릿과 재질을 내린다
    void ReleaseCreditEarth()
    {
        var task = creditEarthTask;
        creditEarthTask = null;
        if (task != null && task.IsCompleted && !task.IsFaulted && task.Result != null) Destroy(task.Result);
        if (creditEarthMats != null) foreach (var m in creditEarthMats) if (m != null) Destroy(m);
        creditEarthMats = null;
    }

    // parent 아래에 행성 그림(RawImage) + 뒤의 대기 빛 번짐(Image 아님, 둥근 RawImage)을 만든다. 둘 다 처음엔 투명
    RawImage MakeOrbImage(Transform parent, string name, out RawImage halo, int colorIndex)
    {
        halo = null;
        if (CreditHaloAlpha > 0f)
        {
            var hg = new GameObject(name + "Halo", typeof(RectTransform), typeof(RawImage));
            hg.transform.SetParent(parent, false);
            halo = hg.GetComponent<RawImage>();
            halo.texture = CreditOrbs.HaloTexture();
            halo.raycastTarget = false;
            var hc = CreditHaloColor[Mathf.Clamp(colorIndex, 0, CreditHaloColor.Length - 1)];
            halo.color = new Color(hc.r, hc.g, hc.b, 0f);
            halo.rectTransform.anchorMin = halo.rectTransform.anchorMax = halo.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        }
        var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<RawImage>();
        img.raycastTarget = false;
        img.color = new Color(1f, 1f, 1f, 0f);
        img.rectTransform.anchorMin = img.rectTransform.anchorMax = img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        return img;
    }

    // 행성 그림·빛 번짐 자리와 세기를 맞춘다 (지름 d, 가운데 pos, 알파 a)
    static void PlaceOrbImage(RawImage img, RawImage halo, Vector2 pos, float d, float a)
    {
        if (img != null)
        {
            img.rectTransform.anchoredPosition = pos;
            img.rectTransform.sizeDelta = new Vector2(d, d);
            img.color = new Color(1f, 1f, 1f, a);
        }
        if (halo != null)
        {
            halo.rectTransform.anchoredPosition = pos;
            float hd = d * CreditHaloScale;
            halo.rectTransform.sizeDelta = new Vector2(hd, hd);
            var c = halo.color;
            halo.color = new Color(c.r, c.g, c.b, a * CreditHaloAlpha);
        }
    }
}
