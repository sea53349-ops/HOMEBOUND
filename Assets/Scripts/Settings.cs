using UnityEngine;
using UnityEngine.UI;

// 설정 창: 음량, 마우스 감도, 그래픽 품질, 화면 모드. 타이틀과 일시정지 메뉴에서 연다.
// 값은 PlayerPrefs에 남는다 (세이브 칸과 상관없이 이 컴퓨터의 설정).
//  - 줄을 누르거나 Enter: 다음 값으로 (끝에서 처음으로 돈다)
//  - ←→: 고른 줄의 값을 내리고 올린다
public partial class GameManager
{
    const string PrefVolume = "opt_volume", PrefSens = "opt_sens", PrefQuality = "opt_quality", PrefWindowed = "opt_windowed";
    const int VolumeSteps = 10;                 // 음량 0~10 (×10%)
    const float SensMin = 0.5f, SensMax = 6f, SensStep = 0.5f, SensDefault = 3f;
    static readonly string[] QualityNames = { "낮음", "보통", "높음" };
    const int QualityDefault = 2;               // 높음 = 지금까지의 고정 값 (부드러운 그림자, 120m, 4단계)

    static float MouseSens = SensDefault;       // 마우스 시점 감도 (Look에서 쓴다)
    int optVolume = VolumeSteps, optQuality = QualityDefault;
    bool optWindowed;


    // 저장된 설정을 읽어 적용한다 (Awake에서 조명을 만든 뒤 한 번)
    void LoadSettings()
    {
        optVolume = Mathf.Clamp(PlayerPrefs.GetInt(PrefVolume, VolumeSteps), 0, VolumeSteps);
        MouseSens = Mathf.Clamp(PlayerPrefs.GetFloat(PrefSens, SensDefault), SensMin, SensMax);
        optQuality = Mathf.Clamp(PlayerPrefs.GetInt(PrefQuality, QualityDefault), 0, QualityNames.Length - 1);
        optWindowed = PlayerPrefs.GetInt(PrefWindowed, Screen.fullScreen ? 0 : 1) == 1;
        ApplyVolume();
        ApplyQuality();
        // 화면 모드와 해상도는 키트 설정 화면이 바꾸고 Unity가 스스로 기억한다. 여기서 1600×900으로 되돌리지 않는다
    }

    void ApplyVolume() => AudioListener.volume = optVolume / (float)VolumeSteps;

    // 프로젝트 품질 단계의 원래 값 (높음은 이 값 그대로 쓴다). 처음 ApplyQuality 때 한 번 읽어 둔다
    static int qualityDefPixelLights = -1, qualityDefAA;
    static bool qualityDefSoftParticles;

    // 그래픽 품질: 그림자가 이 게임에서 가장 무겁다 (광물·장식 수백 개가 전부 그림자를 드리운다)
    // 낮음·보통은 점 조명(광물 빛·번개·용암 분출구·크리스탈 도깨비불 등)을 픽셀 단위로 그리는 수를 줄인다.
    // 땅이 한 덩어리 메시라 점 조명 하나마다 땅 전체를 한 번 더 그린다. 낮음은 부드러운 입자(깊이 텍스처를 한 번 더 그린다)와 MSAA도 끈다.
    // 높음(기본값)은 줄이지 않는다
    // 지금 그래픽 품질 (0 낮음, 1 보통, 2 높음). 환경 효과(잔돌·대기 파티클·크리스탈 빛 점광원 등)가 생성할 때 읽는다.
    // 바꾼 값은 다음 행성 진입부터 적용된다
    static int gfxQualityNow = QualityDefault;
    public static int GfxQuality() => gfxQualityNow;

    // 품질별 배율: 낮음 = low, 보통 = mid, 높음 = 1
    public static float GfxScale(float low, float mid) => gfxQualityNow <= 0 ? low : gfxQualityNow == 1 ? mid : 1f;

    void ApplyQuality()
    {
        gfxQualityNow = Mathf.Clamp(optQuality, 0, QualityNames.Length - 1);
        if (qualityDefPixelLights < 0)
        {
            qualityDefPixelLights = QualitySettings.pixelLightCount;
            qualityDefAA = QualitySettings.antiAliasing;
            qualityDefSoftParticles = QualitySettings.softParticles;
        }
        if (optQuality <= 0)
        {
            QualitySettings.shadows = ShadowQuality.Disable;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
            QualitySettings.pixelLightCount = Mathf.Min(1, qualityDefPixelLights);
            QualitySettings.softParticles = false;
            QualitySettings.antiAliasing = 0;
            if (sun != null) sun.shadows = LightShadows.None;
        }
        else if (optQuality == 1)
        {
            QualitySettings.shadows = ShadowQuality.HardOnly;
            QualitySettings.shadowDistance = 70f;
            QualitySettings.shadowCascades = 2;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.pixelLightCount = Mathf.Min(2, qualityDefPixelLights);
            QualitySettings.softParticles = qualityDefSoftParticles;
            QualitySettings.antiAliasing = qualityDefAA;
            if (sun != null) { sun.shadows = LightShadows.Hard; sun.shadowResolution = UnityEngine.Rendering.LightShadowResolution.Medium; }
        }
        else
        {
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowDistance = 120f;
            QualitySettings.shadowCascades = 4;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.pixelLightCount = qualityDefPixelLights;
            QualitySettings.softParticles = qualityDefSoftParticles;
            QualitySettings.antiAliasing = qualityDefAA;
            if (sun != null) { sun.shadows = LightShadows.Soft; sun.shadowResolution = UnityEngine.Rendering.LightShadowResolution.High; }
        }
    }

    void SaveSettings()
    {
        PlayerPrefs.SetInt(PrefVolume, optVolume);
        PlayerPrefs.SetFloat(PrefSens, MouseSens);
        PlayerPrefs.SetInt(PrefQuality, optQuality);
        PlayerPrefs.SetInt(PrefWindowed, optWindowed ? 1 : 0);
        PlayerPrefs.Save();
    }

    void OpenSettingsPanel()
    {
        HbSettingsOpen();   // 설정 화면은 키트 것 하나만 쓴다 (HbMenus.cs)
    }

    void CloseSettingsPanel()
    {
        HbSettingsClose();
    }

}
