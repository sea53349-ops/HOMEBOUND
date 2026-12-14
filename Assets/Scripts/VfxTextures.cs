using System.Collections.Generic;
using System.IO;
using UnityEngine;

// 이펙트 텍스처: Flow(Nano Banana 3)로 만든 검은 바탕 스프라이트를 StreamingAssets/Art/VFX에서 읽어
// 빛을 더하는(Additive) 재질로 만든다. 텍스처·재질은 경로마다 한 번만 만들고 계속 재사용한다.
// 파일이 없으면 fallback(기존 단색 재질)을 돌려주므로 예전 모습 그대로 동작한다.
public partial class GameManager
{
    public const string VfxBeamTex = "Art/VFX/fx_beam.png";          // 광물 빛 기둥·채굴 빨림 빛줄기 (u = 아래→위)
    public const string VfxStarStreakTex = "Art/VFX/fx_star_streak.png"; // 비행 별 줄기 (u = 꼬리→머리)
    public const string VfxHitFlashTex = "Art/VFX/fx_hit_flash.png";  // 곡괭이 타격 섬광

    static readonly Dictionary<string, Texture2D> vfxTexCache = new Dictionary<string, Texture2D>();
    static readonly Dictionary<string, Material> vfxMatCache = new Dictionary<string, Material>();

    static Texture2D LoadVfxTexture(string relativePath)
    {
        if (vfxTexCache.TryGetValue(relativePath, out var cached)) return cached;
        Texture2D tex = null;
        string path = Path.Combine(Application.streamingAssetsPath, relativePath);
        if (File.Exists(path))
        {
            // 멀리서 가는 줄기가 지글거리지 않도록 밉맵을 만든다
            tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            // 그래픽 카드에 올린 뒤 메인 메모리 사본은 버린다 (이 텍스처는 읽지 않는다)
            if (ImageConversion.LoadImage(tex, File.ReadAllBytes(path), true))
            {
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Trilinear;
                tex.name = Path.GetFileNameWithoutExtension(path);
            }
            else
            {
                Destroy(tex);
                tex = null;
            }
        }
        vfxTexCache[relativePath] = tex;
        return tex;
    }

    // 빛을 더해 그리는 이펙트 재질 (Legacy Shaders/Particles/Additive: 빌드 항상 포함 목록에 이미 있음).
    // 색은 LineRenderer/파티클의 정점 색이나 MaterialPropertyBlock의 _TintColor로 준다.
    static Material VfxAdditiveMat(string relativePath, Material fallback)
    {
        if (vfxMatCache.TryGetValue(relativePath, out var m) && m != null) return m;
        var tex = LoadVfxTexture(relativePath);
        var shader = Shader.Find("Legacy Shaders/Particles/Additive");
        if (tex == null || shader == null) return fallback;   // 파일·셰이더가 없으면 예전 단색 모습
        m = new Material(shader) { name = "Vfx_" + tex.name, mainTexture = tex };
        vfxMatCache[relativePath] = m;
        return m;
    }

    static Material BeamMat => VfxAdditiveMat(VfxBeamTex, LineMat);
    static Material StarStreakMat => VfxAdditiveMat(VfxStarStreakTex, LineMat);
    static Material HitFlashMat => VfxAdditiveMat(VfxHitFlashTex, null);
}
