using System.Collections.Generic;
using UnityEngine;
using HbUiKit;

// 새 UI 마감(11-4): 설정의 '광물 모양 표시'를 켜면, 스캔으로 드러난 광물 위에 종류별 표식을 띄운다.
//  - 색을 구분하기 어려운 사람도 종류를 알 수 있게 모양으로 나눈다. HUD 광물 칸의 표식(HbHud.SetOreShapes)과 같은 짝이다:
//      청색 결정 = 마름모, 금빛 광석 = 원, 보라 성운 결정 = 세모, 용암 결정 = 네모
//  - 그림 파일은 쓰지 않는다. 표식 네 개를 한 장(128x128)에 코드로 그리고, 재질 하나·메시 하나로 한 번에 그린다.
//    매장지마다 오브젝트를 만들지 않으므로 매장지가 수백 개여도 드러난 것 가운데 가까운 것만(HbMarkMax) 네모 한 장씩 든다.
//  - 흰 바탕 + 어두운 테두리라 밝은 얼음 땅에서도 어두운 용암 땅에서도 읽힌다. 멀수록 조금 키워 멀리서도 모양이 보인다.
//  - UseNewUi가 false거나 설정이 꺼져 있으면 아무것도 만들지 않는다.
public partial class GameManager
{
    // ---------- 조정 값 ----------
    public static float HbMarkRange = 80f;        // 이 거리 안의 광물에만 표식을 띄운다(m)
    public static float HbMarkFade = 20f;         // 끝 거리에서 이만큼 앞부터 흐려진다(m)
    public static float HbMarkHeight = 1.9f;      // 광물 바닥에서 표식 가운데까지의 높이(m)
    public static float HbMarkSizeNear = 0.36f;   // 가까울 때의 크기(m)
    public static float HbMarkSizeFar = 0.95f;    // 멀 때의 최대 크기(m) (1.7이면 하늘에 큰 흰 마름모가 떠 보였다)
    public static float HbMarkSizePerMeter = 0.018f;  // 거리 1m마다 커지는 크기

    const int HbMarkMax = 128;    // 한 번에 그리는 표식 수의 상한
    const int HbMarkCell = 64;    // 표식 한 칸의 크기(px). 2x2로 한 장에 담는다

    GameObject hbMarkGo;
    Mesh hbMarkMesh;
    MeshRenderer hbMarkRenderer;
    static Material hbMarkMat;
    static Texture2D hbMarkTex;
    int hbMarkDrawn;
    bool hbMarkForce;   // 화면 검수용: 설정을 건드리지 않고 표식을 켠다 (UiShots.cs)
    readonly List<Vector3> hbMarkVerts = new List<Vector3>(HbMarkMax * 4);
    readonly List<Vector2> hbMarkUvs = new List<Vector2>(HbMarkMax * 4);
    readonly List<Color32> hbMarkCols = new List<Color32>(HbMarkMax * 4);
    readonly List<int> hbMarkTris = new List<int>(HbMarkMax * 6);

    // 탐사 중 매 프레임, 카메라 위치가 정해진 뒤(UpdateCamera 다음)에 부른다
    void HbOreMarksUpdate()
    {
        if (!UseNewUi || !(HbSettings.OreShapes || hbMarkForce) || cam == null) { HbOreMarksClear(); return; }
        if (!HbOreMarksEnsure()) return;

        hbMarkVerts.Clear(); hbMarkUvs.Clear(); hbMarkCols.Clear(); hbMarkTris.Clear();
        Transform ct = cam.transform;
        Vector3 cp = ct.position, right = ct.right, up = ct.up, fwd = ct.forward;
        float range = Mathf.Max(1f, HbMarkRange);
        float fade = Mathf.Clamp(HbMarkFade, 0.01f, range);
        int n = 0;
        for (int i = 0; i < deposits.Count && n < HbMarkMax; i++)
        {
            Deposit d = deposits[i];
            if (!d.scanned || d.t == null) continue;   // 스캔으로 드러났고 아직 캐지 않은 것만
            Vector3 c = d.pos + Vector3.up * HbMarkHeight;
            Vector3 to = c - cp;
            if (Vector3.Dot(to, fwd) <= 0.3f) continue;   // 카메라 뒤
            float dist = to.magnitude;
            if (dist > range) continue;

            float half = Mathf.Clamp(dist * HbMarkSizePerMeter, HbMarkSizeNear, HbMarkSizeFar) * 0.5f;
            byte a = (byte)(255f * Mathf.Clamp01((range - dist) / fade));
            var col = new Color32(255, 255, 255, a);
            Vector3 r = right * half, u = up * half;
            int v0 = hbMarkVerts.Count;
            hbMarkVerts.Add(c - r - u); hbMarkVerts.Add(c - r + u); hbMarkVerts.Add(c + r + u); hbMarkVerts.Add(c + r - u);
            int ore = Mathf.Clamp(d.ore, 0, 3);
            float u0 = (ore & 1) * 0.5f, w0 = (ore >> 1) * 0.5f;
            hbMarkUvs.Add(new Vector2(u0, w0)); hbMarkUvs.Add(new Vector2(u0, w0 + 0.5f));
            hbMarkUvs.Add(new Vector2(u0 + 0.5f, w0 + 0.5f)); hbMarkUvs.Add(new Vector2(u0 + 0.5f, w0));
            hbMarkCols.Add(col); hbMarkCols.Add(col); hbMarkCols.Add(col); hbMarkCols.Add(col);
            hbMarkTris.Add(v0); hbMarkTris.Add(v0 + 1); hbMarkTris.Add(v0 + 2);
            hbMarkTris.Add(v0); hbMarkTris.Add(v0 + 2); hbMarkTris.Add(v0 + 3);
            n++;
        }

        if (n == 0 && hbMarkDrawn == 0) { if (hbMarkRenderer.enabled) hbMarkRenderer.enabled = false; return; }
        hbMarkDrawn = n;
        hbMarkMesh.Clear();
        hbMarkMesh.SetVertices(hbMarkVerts);
        hbMarkMesh.SetUVs(0, hbMarkUvs);
        hbMarkMesh.SetColors(hbMarkCols);
        hbMarkMesh.SetTriangles(hbMarkTris, 0, false);
        hbMarkMesh.bounds = new Bounds(cp, Vector3.one * (range * 2f + 10f));
        hbMarkRenderer.enabled = n > 0;
    }

    // 행성을 치울 때(ClearPlanet), 설정을 껐을 때: 그리던 표식을 지운다 (여러 번 불러도 된다)
    void HbOreMarksClear()
    {
        if (hbMarkGo == null || hbMarkDrawn == 0) return;
        hbMarkDrawn = 0;
        hbMarkMesh.Clear();
        hbMarkRenderer.enabled = false;
    }

    bool HbOreMarksEnsure()
    {
        if (hbMarkGo != null) return true;
        if (hbMarkMat == null)
        {
            Shader sh = Shader.Find("Sprites/Default");   // 빛 기둥·고리(LineMat)와 같은 셰이더: 빌드에 늘 들어 있다
            if (sh == null) return false;
            hbMarkTex = HbOreMarkTexture();
            hbMarkMat = new Material(sh) { mainTexture = hbMarkTex, name = "HbOreMarks" };
        }
        hbMarkGo = new GameObject("HbOreMarks");
        hbMarkMesh = new Mesh { name = "HbOreMarks" };
        hbMarkMesh.MarkDynamic();
        hbMarkGo.AddComponent<MeshFilter>().sharedMesh = hbMarkMesh;
        hbMarkRenderer = hbMarkGo.AddComponent<MeshRenderer>();
        hbMarkRenderer.sharedMaterial = hbMarkMat;
        hbMarkRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        hbMarkRenderer.receiveShadows = false;
        hbMarkRenderer.enabled = false;
        return true;
    }

    // 광물 색 (청색 결정, 금빛 광석, 보라 성운 결정, 용암 결정): 표식 속을 반투명하게 채운다
    static readonly Color32[] HbMarkOreCol =
    {
        new Color32(90, 175, 255, 255), new Color32(255, 200, 70, 255), new Color32(185, 115, 255, 255), new Color32(255, 120, 50, 255),
    };

    // 표식 네 개를 2x2로 그린 그림: 흰 윤곽선 + 광물 색 반투명 속 + 바깥 옅은 그늘.
    // 칸 순서는 광물 번호(0 왼쪽 아래, 1 오른쪽 아래, 2 왼쪽 위, 3 오른쪽 위)
    static Texture2D HbOreMarkTexture()
    {
        const int S = HbMarkCell;
        var tex = new Texture2D(S * 2, S * 2, TextureFormat.RGBA32, true);
        tex.name = "HbOreMarks";
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Trilinear;
        var px = new Color32[S * 2 * S * 2];
        const float Line = 4.5f;   // 흰 윤곽선 두께(px)
        const float Halo = 4f;     // 바깥 그늘 폭(px): 밝은 얼음 땅에서도 윤곽이 읽히게
        for (int k = 0; k < 4; k++)
        {
            int ox = (k & 1) * S, oy = (k >> 1) * S;
            Color oc = HbMarkOreCol[k];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float fx = x + 0.5f - S * 0.5f, fy = y + 0.5f - S * 0.5f;
                    float d = HbOreMarkDist(k, fx, fy);   // 도형 바깥 테두리까지의 거리 (안쪽이 음수)
                    // 층: 그늘(바깥) → 광물 색 속(반투명) → 흰 윤곽선
                    float halo = Mathf.Clamp01(1f - d / Halo) * Mathf.Clamp01(d + 0.5f) * 0.45f;
                    Color c = new Color(0.02f, 0.04f, 0.08f, halo);
                    float fill = Mathf.Clamp01(0.5f - d) * 0.55f;
                    c = Color.Lerp(c, new Color(oc.r, oc.g, oc.b, 1f), fill > 0f ? 1f : 0f);
                    c.a = Mathf.Max(c.a, fill);
                    float line = Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(0.5f + d + Line);
                    c = Color.Lerp(c, Color.white, line);
                    c.a = Mathf.Max(c.a, line);
                    px[(oy + y) * S * 2 + ox + x] = c;
                }
            }
        }
        tex.SetPixels32(px);
        tex.Apply(true, true);
        return tex;
    }

    // 표식 도형까지의 거리(px). 0 마름모, 1 원, 2 세모(위로 뾰족), 3 네모
    static float HbOreMarkDist(int shape, float x, float y)
    {
        const float R = 24f;
        switch (shape)
        {
            case 0: return (Mathf.Abs(x) + Mathf.Abs(y) - R) * 0.7071f;
            case 1: return Mathf.Sqrt(x * x + y * y) - R * 0.88f;
            case 2:
            {
                // 세 변 바깥쪽 거리 가운데 가장 큰 값: 꼭짓점 (0, R), (±R, -R*0.8)
                float bottom = -R * 0.8f - y;
                float nx = R * 1.8f, ny = R, len = Mathf.Sqrt(nx * nx + ny * ny);   // 오른쪽 변의 바깥 법선
                float side = (Mathf.Abs(x) * nx + (y - R) * ny) / len;
                return Mathf.Max(bottom, side);
            }
            default: return Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) - R * 0.8f;
        }
    }
}
