using UnityEngine;
using UnityEngine.SceneManagement;

// 우주 비행 장면의 조명.
// 예전에는 비행 중에도 떠나온 행성의 태양색·주변광을 그대로 써서, 용암 행성에서 출발하면 지구 귀환이 붉게 보였다.
//  - 모든 행성 간 비행: 중립적인 우주 조명 (흰 햇빛 + 어두운 남색 주변광)
//  - 지구 귀환(엔딩): 별도 씬 "EarthReturn"을 만들어 비행 장면을 그 씬에 담고, 지구에 맞는 조명을 쓴다.
//    비행이 끝나면 씬을 내리고, 목적지 행성에 들어갈 때 EnterPlanet이 그 행성의 조명을 다시 깐다.
public partial class GameManager
{
    Scene earthReturnScene;

    // 행성 간 비행용 우주 조명
    void ApplySpaceLighting(bool earthReturn)
    {
        if (sun != null)
        {
            // 카메라 뒤쪽 위에서 앞(+Z, 목적지 행성 쪽)으로 비춘다: 다가오는 행성의 보이는 면이 밝다
            sun.color = earthReturn ? new Color(1f, 0.98f, 0.94f) : new Color(0.96f, 0.97f, 1f);
            sun.intensity = earthReturn ? 1.35f : 1.15f;
            sun.transform.rotation = Quaternion.Euler(18f, -28f, 0f);
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        if (earthReturn)
        {
            // 지구의 어두운 면이 너무 까맣지 않게, 바다와 대기 빛을 닮은 푸른 주변광
            RenderSettings.ambientSkyColor = new Color(0.22f, 0.28f, 0.40f);
            RenderSettings.ambientEquatorColor = new Color(0.12f, 0.15f, 0.22f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.06f, 0.09f);
        }
        else
        {
            RenderSettings.ambientSkyColor = new Color(0.18f, 0.20f, 0.27f);
            RenderSettings.ambientEquatorColor = new Color(0.11f, 0.12f, 0.16f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.05f, 0.07f);
        }
        RenderSettings.fog = false;
    }

    // 지구 귀환 전용 씬을 만들고 비행 장면을 옮긴다
    void MoveToEarthReturnScene(GameObject root)
    {
        if (!earthReturnScene.IsValid() || !earthReturnScene.isLoaded)
            earthReturnScene = SceneManager.CreateScene("EarthReturn");
        if (root != null && root.transform.parent == null)
            SceneManager.MoveGameObjectToScene(root, earthReturnScene);
        GameLog.Write("지구 귀환 씬 시작 (EarthReturn)");
    }

    // 지구 귀환이 끝나면 씬을 내린다 (안에 남은 오브젝트도 함께 사라진다)
    void UnloadEarthReturnScene()
    {
        if (earthReturnScene.IsValid() && earthReturnScene.isLoaded)
            SceneManager.UnloadSceneAsync(earthReturnScene);
        earthReturnScene = default;
    }
}
