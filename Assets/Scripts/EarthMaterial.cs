using UnityEngine;

// 엔딩 지구 모델의 재질 정리 (EndingCredits.cs에서 옮김: 크레딧 기능은 삭제했고 지구 재질은 계속 쓴다)
public partial class GameManager
{
    // VARCO 지구 GLB는 금속·거칠기 맵이 섞여 있어 흰 구처럼 보인다.
    // 기본 컬러 텍스처만 가져와 비금속 재질로 바꾼다.
    // 만든 재질 목록을 돌려준다. 호출한 쪽이 지구 연출이 끝난 뒤 Destroy로 해제한다 (GameObject만 지우면 재질이 남는다).
    static System.Collections.Generic.List<Material> FixEarthMaterials(GameObject earth)
    {
        var made = new System.Collections.Generic.List<Material>();
        if (earth == null) return made;
        var shader = Shader.Find("Standard");
        foreach (var r in earth.GetComponentsInChildren<Renderer>())
        {
            var src = r.sharedMaterial;
            Texture tex = FindEarthBaseTexture(src);
            var m = new Material(shader);
            made.Add(m);
            m.mainTexture = tex;
            // 텍스처가 없으면 흰 구 대신 지구 같은 청록색으로 둔다. 텍스처가 있으면 glTF의 베이스 컬러 값을 쓴다.
            m.color = tex != null ? FindEarthBaseColor(src) : new Color(0.22f, 0.42f, 0.78f);
            if (tex == null) Debug.LogWarning("지구 모델의 베이스 텍스처를 찾지 못해 기본 색으로 표시합니다");
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Glossiness", 0.25f);
            r.sharedMaterial = m;
        }
        return made;
    }

    // glTFast 재질은 셰이더마다 텍스처 속성 이름이 다르다. 알려진 이름을 차례로 찾는다.
    static Texture FindEarthBaseTexture(Material src)
    {
        if (src == null) return null;
        foreach (var n in new[] { "_BaseColorTexture", "_BaseMap", "_MainTex" })
        {
            if (!src.HasProperty(n)) continue;
            var t = src.GetTexture(n);
            if (t != null) return t;
        }
        return src.mainTexture;
    }

    static Color FindEarthBaseColor(Material src)
    {
        if (src == null) return Color.white;
        foreach (var n in new[] { "_BaseColorFactor", "_BaseColor", "_Color" })
        {
            if (src.HasProperty(n)) return src.GetColor(n);
        }
        return Color.white;
    }
}
