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

    // 이펙트 그림을 처음 쓰는 순간에 PNG를 풀면(850² 한 장에 10~20ms) 첫 스캔·첫 채굴·첫 재해·귀환 화살표·하늘 번개에서
    // 화면이 멈칫한다. 그래서 로딩 화면에서 프레임마다 한 장씩 미리 읽어 둔다.
    // 코드가 더는 쓰지 않는 옛 판 그림은 건너뛴다 (메모리만 차지한다)
    static readonly HashSet<string> VfxUnusedFiles = new HashSet<string> { "fx_arrow.png", "fx_mine_ring.png", "fx_scan_ring.png" };
    // 스프라이트(LoadSpriteCached, 따로 된 저장소)로 읽는 이펙트 그림: 파동 고리 2종(PingMat)과 귀환 화살표는 스프라이트로만 쓰고,
    // 불꽃은 두 길 모두 쓴다. 스프라이트로만 쓰는 그림을 LoadVfxTexture로 읽으면 쓰이지 않는 사본만 생긴다
    static readonly HashSet<string> VfxSpriteOnlyFiles = new HashSet<string> { "fx_arrow_v3.png", "fx_mine_ring_v2.png", "fx_scan_ring_v2.png" };
    static readonly HashSet<string> VfxSpriteAlsoFiles = new HashSet<string> { "fx_spark.png" };

    async System.Threading.Tasks.Task PreloadVfxTexturesAsync()
    {
        string[] files;
        try
        {
            string dir = Path.Combine(Application.streamingAssetsPath, "Art", "VFX");
            if (!Directory.Exists(dir)) return;
            files = Directory.GetFiles(dir, "*.png");
        }
        catch (System.Exception) { return; }
        System.Array.Sort(files, System.StringComparer.Ordinal);
        foreach (var f in files)
        {
            string name = Path.GetFileName(f);
            if (VfxUnusedFiles.Contains(name)) continue;
            string rel = "Art/VFX/" + name;   // 코드가 쓰는 경로와 같은 열쇠 ("Art/VFX/fx_….png")
            bool spriteOnly = VfxSpriteOnlyFiles.Contains(name);
            if (spriteOnly || VfxSpriteAlsoFiles.Contains(name)) LoadSpriteCached(rel);
            if (!spriteOnly) LoadVfxTexture(rel);
            await System.Threading.Tasks.Task.Yield();   // 로딩 화면이 멈추지 않게 한 장 읽고 한 프레임 쉰다
        }
        // 처음 여는 창의 그림도 미리: 강화 아이콘(HbUpgradeBuild·PlayUI), 행성 이동 목록의 행성 그림(TravelPanel).
        // 창을 처음 열 때 그 자리에서 PNG를 풀면 멈칫한다 (256² 12장, 512² 5장)
        for (int i = 0; i < Balance.Upgrades.Length; i++)
        {
            LoadSpriteCached("Art/UI/icon_up_" + i + ".png");
            if (i % 4 == 3) await System.Threading.Tasks.Task.Yield();
        }
        foreach (var p in TravelIconPaths)
        {
            LoadSpriteCached(p);
            await System.Threading.Tasks.Task.Yield();
        }
        // 눈보라 서리 비네트·눈안개 띠는 CPU로 그리는 그림이다 (HazardFx.cs): 첫 눈보라 순간에 그리지 않게 여기서 한 번 그려 둔다
        FrostVignetteTex();
        MistBandTex();
    }

    // 빛을 더해 그리는 이펙트 재질. Shader Graph로 만든 Homebound/HbVfxSprite(Resources/Shaders/HbVfxSprite.shadergraph,
    // 만드는 스크립트: Tools/make_vfx_shadergraph.py)를 쓰고, 없으면 예전 Legacy Shaders/Particles/Additive로 그린다.
    // 두 셰이더 모두 _MainTex · _TintColor · 정점 색을 같은 식(2 × 색 × 그림, SrcAlpha One)으로 쓰므로 색을 주는 코드는 그대로다.
    // 그래프가 더해 주는 것: 검은 바탕 안개 잘라내기, 판 테두리 흐리기, 흰 심, 빛 기둥의 위로 흐르는 스캔 줄
    static Shader vfxGraphShader;
    static bool vfxGraphTried;

    static Shader VfxShader()
    {
        if (!vfxGraphTried)
        {
            vfxGraphTried = true;
            vfxGraphShader = Resources.Load<Shader>("Shaders/HbVfxSprite");
            if (vfxGraphShader != null && !vfxGraphShader.isSupported) vfxGraphShader = null;
        }
        return vfxGraphShader != null ? vfxGraphShader : Shader.Find("Legacy Shaders/Particles/Additive");
    }

    // 그림마다 다른 그래프 값 (Gemini 검토: 경고 원은 테두리를 또렷하게, 빛 기둥은 흐르는 줄, 타격·별 줄기는 흰 심을 세게)
    //                                      EdgeFade BlackCut CoreBoost ScanAmt
    static void TuneVfxMat(Material m, string file)
    {
        if (!m.HasProperty("_EdgeFade")) return;   // 예전 셰이더로 그릴 때는 손대지 않는다
        float edge = 0.08f, cut = 0.035f, core = 0.5f, scan = 0f;
        switch (file)
        {
            case "fx_beam": edge = 0.04f; core = 0.6f; scan = 0.55f; break;            // 광물 빛 기둥: 위로 흐르는 스캔 줄
            case "fx_star_streak": edge = 0.03f; core = 0.85f; break;                  // 별 줄기: 머리를 하얗게
            case "fx_hit_flash": core = 0.9f; cut = 0.05f; break;                      // 타격 섬광: 흰 심을 세게, 바탕 안개 제거
            case "fx_hazard_ring": cut = 0.12f; core = 0.15f; edge = 0.02f; break;     // 경고 원: 흐린 안개를 잘라 테두리를 또렷하게, 붉은색 유지
            case "fx_ore_shatter_glow": cut = 0.08f; core = 0.7f; break;               // 부서지는 빛: 넓은 안개를 줄여 화면을 덜 가린다
            case "fx_meteor_fireball": case "fx_impact_blast": core = 0.8f; break;     // 불덩이·폭발: 흰 심 → 주황 → 붉은 가장자리
            case "fx_collect_orb": case "fx_warp_glow": core = 0.75f; break;           // 날아가는 구슬: 흰 선체 위에서도 보이게
        }
        m.SetFloat("_EdgeFade", edge);
        m.SetFloat("_BlackCut", cut);
        m.SetFloat("_CoreBoost", core);
        m.SetFloat("_ScanAmt", scan);
    }

    static Material VfxAdditiveMat(string relativePath, Material fallback)
    {
        if (vfxMatCache.TryGetValue(relativePath, out var m) && m != null) return m;
        var tex = LoadVfxTexture(relativePath);
        var shader = VfxShader();
        if (tex == null || shader == null) return fallback;   // 파일·셰이더가 없으면 예전 단색 모습
        m = new Material(shader) { name = "Vfx_" + tex.name, mainTexture = tex };
        if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
        TuneVfxMat(m, tex.name);
        vfxMatCache[relativePath] = m;
        return m;
    }

    static Material BeamMat => VfxAdditiveMat(VfxBeamTex, LineMat);
    static Material StarStreakMat => VfxAdditiveMat(VfxStarStreakTex, LineMat);
    static Material HitFlashMat => VfxAdditiveMat(VfxHitFlashTex, null);
}
