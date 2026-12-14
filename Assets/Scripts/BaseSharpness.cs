using UnityEngine;

// 기지·탐사선 모델 텍스처가 멀리서나 비스듬히 볼 때 흐릿해 보이던 문제.
//  - 이방성 필터를 최대(16)로 올려서 바닥과 비스듬한 면의 선명도를 되찾는다
//  - 밉맵 바이어스를 살짝 낮춰(-0.35) 텍스처가 한 단계 더 선명한 쪽을 쓰게 한다
//  - 텍스처 원본(1024·2048)은 그대로 둔다. 파일 용량은 늘지 않는다.
public partial class GameManager
{
    static readonly string[] SharpTexProps = { "_BaseMap", "_BaseColorTexture", "_MainTex", "_BumpMap", "_NormalTexture", "_MetallicGlossMap", "_EmissionMap", "_OcclusionMap" };

    static void SharpenModelTextures(GameObject root)
    {
        if (root == null) return;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                foreach (var prop in SharpTexProps)
                {
                    if (!m.HasProperty(prop)) continue;
                    var tex = m.GetTexture(prop) as Texture2D;
                    if (tex == null || tex.anisoLevel >= 16 && Mathf.Approximately(tex.mipMapBias, -0.2f)) continue;
                    tex.anisoLevel = 16;
                    tex.mipMapBias = -0.2f;   // 너무 낮으면 먼 장식이 반짝여서 -0.2로 완화
                    if (tex.filterMode != FilterMode.Trilinear) tex.filterMode = FilterMode.Trilinear;
                }
            }
        }
    }
}
