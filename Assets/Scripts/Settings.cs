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

    GameObject settingsPanel;
    Button[] settingsBtns;
    Text[] settingsTexts;
    bool settingsOpen;
    bool settingsHidPause;                      // 설정 창을 여느라 일시정지 창을 숨겼다

    // 저장된 설정을 읽어 적용한다 (Awake에서 조명을 만든 뒤 한 번)
    void LoadSettings()
    {
        optVolume = Mathf.Clamp(PlayerPrefs.GetInt(PrefVolume, VolumeSteps), 0, VolumeSteps);
        MouseSens = Mathf.Clamp(PlayerPrefs.GetFloat(PrefSens, SensDefault), SensMin, SensMax);
        optQuality = Mathf.Clamp(PlayerPrefs.GetInt(PrefQuality, QualityDefault), 0, QualityNames.Length - 1);
        optWindowed = PlayerPrefs.GetInt(PrefWindowed, Screen.fullScreen ? 0 : 1) == 1;
        ApplyVolume();
        ApplyQuality();
        // 화면 모드는 저장된 값이 있을 때만 건드린다 (처음 실행은 Unity가 정한 화면 그대로)
        // 새 UI: 화면 모드와 해상도는 키트 설정 화면이 바꾸고 Unity가 스스로 기억한다. 여기서 1600×900으로 되돌리지 않는다
        if (!UseNewUi && PlayerPrefs.HasKey(PrefWindowed)) ApplyScreenMode();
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

    void ApplyScreenMode()
    {
        if (optWindowed) Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
        else
        {
            var r = Screen.currentResolution;
            Screen.SetResolution(r.width, r.height, FullScreenMode.FullScreenWindow);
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

    void BuildSettingsPanel(Transform canvas)
    {
        settingsPanel = MakeScreen(canvas, new Color(0f, 0f, 0f, 0.6f));
        var box = MakeBox(settingsPanel.transform, new Vector2(620, 560));
        MakeLabel(box, "<b>설정</b>", 40, 60);

        const int rows = 4;
        settingsBtns = new Button[rows + 1];
        settingsTexts = new Text[rows];
        for (int i = 0; i < rows; i++)
        {
            int row = i;
            var btn = MakeMenuButton(box, "", () => ChangeSetting(row, +1, true), out settingsTexts[i]);
            settingsTexts[i].supportRichText = true;
            settingsBtns[i] = btn;
        }
        var hint = MakeLabel(box, "<color=#9aa8b8>↑↓ 고르기 · ←→ 또는 Enter로 바꾸기 · Esc 닫기</color>", 16, 28);
        hint.supportRichText = true;
        settingsBtns[rows] = MakeMenuButton(box, "뒤로", CloseSettingsPanel, out _);

        // 위아래 이동은 이 창 안에서만 돈다 (뒤에 깔린 타이틀·일시정지 버튼으로 넘어가지 않게)
        for (int i = 0; i < settingsBtns.Length; i++)
        {
            var nav = settingsBtns[i].navigation;
            nav.mode = Navigation.Mode.Explicit;
            nav.selectOnUp = settingsBtns[(i - 1 + settingsBtns.Length) % settingsBtns.Length];
            nav.selectOnDown = settingsBtns[(i + 1) % settingsBtns.Length];
            settingsBtns[i].navigation = nav;
        }
        settingsPanel.SetActive(false);
    }

    void OpenSettingsPanel()
    {
        if (UseNewUi) { HbSettingsOpen(); return; }   // 새 UI: 설정 화면은 키트 것 하나만 쓴다 (HbMenus.cs)
        if (settingsPanel == null) return;
        settingsOpen = true;
        RefreshSettingsTexts();
        if (pausePanel != null && pausePanel.activeSelf) { pausePanel.SetActive(false); settingsHidPause = true; }
        settingsPanel.transform.SetAsLastSibling();
        settingsPanel.SetActive(true);
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null) es.SetSelectedGameObject(settingsBtns[0].gameObject);
    }

    void CloseSettingsPanel()
    {
        if (UseNewUi) { HbSettingsClose(); return; }
        if (settingsPanel == null || !settingsOpen) return;
        settingsOpen = false;
        settingsPanel.SetActive(false);
        SaveSettings();
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (settingsHidPause)
        {
            settingsHidPause = false;
            if (paused && pausePanel != null)
            {
                pausePanel.SetActive(true);
                if (es != null && pauseFirstBtn != null) es.SetSelectedGameObject(pauseFirstBtn.gameObject);
            }
        }
        else if (inTitle && !UseNewUi && es != null && startBtn != null) es.SetSelectedGameObject(startBtn.gameObject);   // 새 UI의 타이틀은 키트 메뉴가 다시 뜬다
    }

    // row: 0 음량, 1 마우스 감도, 2 그래픽 품질, 3 화면 모드. wrap이면 끝에서 처음으로 돈다 (누르기·Enter), 아니면 끝에서 멈춘다 (←→)
    void ChangeSetting(int row, int dir, bool wrap)
    {
        switch (row)
        {
            case 0:
                optVolume = Step(optVolume, dir, 0, VolumeSteps, wrap);
                ApplyVolume();
                break;
            case 1:
                int steps = Mathf.RoundToInt((SensMax - SensMin) / SensStep);
                int cur = Mathf.RoundToInt((MouseSens - SensMin) / SensStep);
                MouseSens = SensMin + SensStep * Step(cur, dir, 0, steps, wrap);
                break;
            case 2:
                optQuality = Step(optQuality, dir, 0, QualityNames.Length - 1, wrap);
                ApplyQuality();
                break;
            case 3:
                optWindowed = !optWindowed;
                ApplyScreenMode();
                break;
        }
        RefreshSettingsTexts();
    }

    static int Step(int v, int dir, int min, int max, bool wrap)
    {
        v += dir;
        if (v > max) return wrap ? min : max;
        if (v < min) return wrap ? max : min;
        return v;
    }

    void RefreshSettingsTexts()
    {
        settingsTexts[0].text = SettingLine("음량", optVolume * 10 + "%");
        settingsTexts[1].text = SettingLine("마우스 감도", MouseSens.ToString("0.0") + (Mathf.Approximately(MouseSens, SensDefault) ? " (기본)" : ""));
        settingsTexts[2].text = SettingLine("그래픽 품질", QualityNames[optQuality] + (optQuality == 0 ? " (그림자 끔)" : ""));
        settingsTexts[3].text = SettingLine("화면", optWindowed ? "창 모드 (1600×900)" : "전체 화면");
    }

    static string SettingLine(string name, string value) => name + "   <color=#ffd76a>◀ " + value + " ▶</color>";

    // 타이틀·일시정지처럼 Update가 일찍 끝나는 화면에서 열리므로 Update 맨 앞에서 부른다. 열려 있으면 true (다른 메뉴 처리를 건너뛴다)
    bool UpdateSettingsPanel()
    {
        if (!settingsOpen) return false;
        if (Input.GetKeyDown(KeyCode.Escape)) { Sfx.Play("ui_move", 0.6f); CloseSettingsPanel(); return true; }
        var es = UnityEngine.EventSystems.EventSystem.current;
        var sel = es != null ? es.currentSelectedGameObject : null;
        if (sel == null || !sel.activeInHierarchy) { if (es != null) es.SetSelectedGameObject(settingsBtns[0].gameObject); return true; }
        int dir = Input.GetKeyDown(KeyCode.RightArrow) ? 1 : Input.GetKeyDown(KeyCode.LeftArrow) ? -1 : 0;
        if (dir != 0)
            for (int i = 0; i < settingsTexts.Length; i++)
                if (settingsBtns[i].gameObject == sel) { Sfx.Play("ui_move", 0.6f); ChangeSetting(i, dir, false); break; }
        return true;
    }
}
