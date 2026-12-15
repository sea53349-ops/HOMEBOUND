using UnityEditor;
using UnityEngine;

// 배치 모드 점검: 이펙트 Shader Graph(Resources/Shaders/HbVfxSprite)가 가져와지고 오류 없이 컴파일되는지 본다.
// Unity.exe -batchmode -quit -projectPath . -executeMethod VfxShaderCheck.Run -logFile Build/shadercheck.log
public static class VfxShaderCheck
{
    public static void Run()
    {
        const string path = "Assets/Resources/Shaders/HbVfxSprite.shadergraph";
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var sh = AssetDatabase.LoadAssetAtPath<Shader>(path);
        if (sh == null)
        {
            Debug.LogError("[VfxShaderCheck] 셰이더를 불러오지 못했습니다: " + path);
            EditorApplication.Exit(2);
            return;
        }
        bool err = ShaderUtil.ShaderHasError(sh);
        foreach (var m in ShaderUtil.GetShaderMessages(sh))
            Debug.Log("[VfxShaderCheck] " + m.severity + ": " + m.message + " (" + m.file + ":" + m.line + ")");
        string[] props = { "_MainTex", "_TintColor", "_EdgeFade", "_BlackCut", "_CoreBoost", "_ScanAmt", "_ScanFreq", "_ScanSpeed" };
        var mat = new Material(sh);
        foreach (var p in props)
            if (!mat.HasProperty(p)) { Debug.LogError("[VfxShaderCheck] 속성 없음: " + p); err = true; }
        Debug.Log("[VfxShaderCheck] name=" + sh.name + " passes=" + sh.passCount + " error=" + err);
        Object.DestroyImmediate(mat);
        EditorApplication.Exit(err ? 1 : 0);
    }
}
