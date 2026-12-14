using System;
using System.Collections;
using System.IO;
using UnityEngine;
using HbUiKit;

// 화면 검수용 캡처 (개발 빌드 전용). 실행 파일을 -uishots 로 켜면 정해진 화면을 차례로 띄워
// Screenshots/ui/*.png 로 찍고 스스로 끈다. 세이브는 임시 폴더를 써서 실제 세이브를 건드리지 않는다.
//   Build\HOMEBOUND.exe -uishots -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
// 출시 빌드(Debug.isDebugBuild == false)에서는 아무 일도 하지 않는다.
public partial class GameManager
{
    static bool UiShotsRequested()
    {
        if (!Debug.isDebugBuild || Application.isEditor) return false;
        return Array.IndexOf(Environment.GetCommandLineArgs(), "-uishots") >= 0;
    }

    string uiShotDir;

    // Awake 끝에서 부른다
    void UiShotsBoot()
    {
        if (!UiShotsRequested()) return;
        GameState.SaveDirOverride = Path.Combine(Application.temporaryCachePath, "uishots_save");
        if (Directory.Exists(GameState.SaveDirOverride)) Directory.Delete(GameState.SaveDirOverride, true);
        Directory.CreateDirectory(GameState.SaveDirOverride);
        uiShotDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Screenshots", "ui"));
        Directory.CreateDirectory(uiShotDir);
        foreach (var f in Directory.GetFiles(uiShotDir, "*.png")) File.Delete(f);
        StartCoroutine(UiShotsRun());
    }

    IEnumerator Shot(string name, float settle = 0.6f)
    {
        yield return new WaitForSeconds(settle);
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(uiShotDir, name + ".png"));
        GameLog.Write("화면 캡처: " + name);
        yield return null;
        yield return null;
    }

    IEnumerator UiShotsRun()
    {
        float waited = 0f;
        while (!worldReady && waited < 120f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(3f);
        yield return Shot("01_title");

        OpenSettingsPanel();
        yield return Shot("02_title_settings");
        CloseSettingsPanel();
        OpenSlotPicker(SlotMode.NewGame);
        yield return Shot("03_title_slots");
        CloseSlotPanel();

        // 새 게임 (오프닝은 건너뛴다): 1회차 2단계쯤의 상태를 만들어 HUD 값을 채운다
        GameState.Slot = 1;
        state.ResetData();
        var d = state.Data;
        d.tutorialVer = 1; d.tutorialStep = 6;
        d.keyGuideShown = true; d.hopHintShown = true;
        state.AddCargo(0, Balance.BaseBuildCost);
        state.TryBuildBase(0);
        state.AddMined(0, 260);
        d.warehouse[0] = 1840; d.warehouse[1] = 35;
        state.AddCargo(0, 22);
        ResetRunSession();
        EnterPlanet(0);
        StartGame();
        HbGameLoaded();
        yield return Shot("10_hud_landing", 2.5f);

        // 스캔 + 알림 + 노바 대사
        foreach (var dep in deposits) { if (Dist(dep.pos, probe.position) < 40f && !dep.scanned) { dep.scanned = true; state.MarkScanned(dep.index); ShowDeposit(dep, true); } }
        ShowFeedback("스캔 완료: 자원 6개 발견");
        NovaEnqueue("화면 검수용 대사예요. 새 말풍선이 글 길이에 맞게 뜨는지, 다른 패널과 겹치지 않는지 봐 주세요.");
        yield return Shot("11_hud_scan_toast_nova", 2.5f);

        // 화물 가득
        state.AddCargo(0, state.CargoCap);
        ShowFeedback("화물칸이 가득 찼습니다. 기지에서 F로 제출하세요");
        yield return Shot("12_hud_cargo_full", 1.5f);

        // 재해 경고 띠와 진행 중
        hazardPhase = HazardPhase.Idle; hazardWait = 0.01f;
        probe.position = new Vector3(40f, SurfaceY(40f, 10f) + 0.5f, 10f);
        yield return Shot("13_hazard_warning", 2f);
        hazardT = 0.05f;
        yield return Shot("14_hazard_active", 3.5f);
        ResetHazard();

        // 기지 앞: 강화 창
        ClearNova();
        probe.position = new Vector3(LandingX, SurfaceY(LandingX, 0f) + 0.5f, 0f);
        yield return Shot("20_at_base", 1.2f);
        SubmitCargo();
        yield return Shot("21_submitted", 1.0f);
        OpenUpgradePanel(true);
        yield return Shot("22_upgrade_panel", 1.2f);
        OpenUpgradePanel(false);

        // 보상 고르기
        d.rewardPending = 1;
        OpenRewardPanel();
        yield return Shot("23_reward_panel", 1.2f);
        ChooseRewardForShots();
        yield return new WaitForSeconds(0.5f);

        // 행성 이동 목록, 인벤토리
        if (parkedProbe != null) { Vector3 pp = parkedProbe.transform.position; probe.position = new Vector3(pp.x + 2.5f, probe.position.y, pp.z); }
        yield return null;
        travelPanelOpen = true;
        yield return Shot("24_travel_panel", 0.8f);
        travelPanelOpen = false;

        // 일시정지와 설정
        TogglePause();
        yield return Shot("30_pause", 1.0f);
        OpenSettingsPanel();
        yield return Shot("31_pause_settings", 0.8f);
        CloseSettingsPanel();
        if (paused) TogglePause();
        HbUiShotsCloseOverlays();

        // 다른 행성 모델 확인 (줄인 모델이 흐려 보이는지): 강화 레벨을 올려 2·3·4번 행성으로
        d.levels[(int)Balance.Up.BaseEvolve] = 3;
        for (int p = 1; p < Balance.Planets.Length; p++)
        {
            state.AddCargo(Balance.Planets[p].ore, Balance.BaseBuildCost);
            EnterPlanet(p);
            state.TryBuildBase(p);
            RefreshBase();
            foreach (var dep in deposits) { if (Dist(dep.pos, probe.position) < 30f && !dep.scanned) { dep.scanned = true; ShowDeposit(dep, true); } }
            yaw = 180f; pitch = 4f;
            yield return Shot("4" + p + "_planet_" + p, 2.5f);
        }

        // 행성 이동 연출 (띠와 도착 배너)
        StartCoroutine(TravelTo(0));
        yield return Shot("50_travel_mid", 1.8f);
        waited = 0f;
        while (traveling && waited < 30f) { waited += Time.deltaTime; yield return null; }
        yield return Shot("51_travel_arrived", 0.4f);

        yield return UiShotsExtra();

        GameLog.Write("화면 캡처 끝");
        yield return new WaitForSeconds(0.5f);
        Application.Quit();
    }

    void ChooseRewardForShots()
    {
        if (!rewardOpen || rewardOpts == null) return;
        rewardOpenFrame = -1;
        PickReward(0);
    }

    // 뒤 단계에서 추가한 화면(키트 일시정지·설정·조작 키 바꾸기·강화 창)을 찍는 자리. 새 UI일 때만 찍는다
    IEnumerator UiShotsExtra()
    {
        if (!UseNewUi) yield break;
        var d = state.Data;

        // 키트 일시정지 (조작법 표 포함)
        if (!paused) PauseGame();
        yield return Shot("60_kit_pause", 1.0f);

        // 일시정지 → 설정: 플레이어와 같은 길(선택을 '설정'으로 옮겨 확인)로 연다
        HbPause.MoveSelection(1);
        if (HbPause.Selected == 1) HbPause.Confirm();
        yield return Shot("61_kit_settings", 0.8f);

        // 설정 → 조작 키 바꾸기
        HbKeys.Show();
        yield return Shot("62_kit_keys", 0.8f);
        HbKeys.Hide();
        HbSettings.Hide();
        yield return Shot("63_kit_pause_after_settings", 0.6f);   // 설정을 닫으면 일시정지 화면으로 돌아와야 한다

        // '게임 종료'를 한 번 누른 상태 (경고 문구)
        HbPause.MoveSelection(2);
        if (HbPause.Selected == 3 && !HbPause.QuitArmed) HbPause.Confirm();
        yield return Shot("64_kit_pause_quit_armed", 0.6f);
        HbPause.MoveSelection(-3);
        if (paused) ResumeGame();
        yield return null;

        // 키트 강화 창: 기지 앞에서 F로 연 상태
        d.warehouse[0] = 1840; d.warehouse[1] = 900; d.warehouse[2] = 400;
        probe.position = new Vector3(LandingX, SurfaceY(LandingX, 0f) + 0.5f, 0f);
        yield return null;
        OpenUpgradePanel(true);
        yield return Shot("65_kit_upgrade", 1.2f);

        // 잠긴 줄을 고른 상태 (심층 스캐너: 선행 강화 조건)
        HbUpgradePanel.MoveSelection(1);
        HbUpgradePanel.MoveSelection(1);
        yield return Shot("66_kit_upgrade_locked_row", 0.6f);

        // 무한 강화가 목표를 넘은 상태, 큰 비용 표기, 이번 회차 상한에 닿은 기지/탐사선 강화
        d.levels[(int)Balance.Up.Mining] = state.GoalLevel((int)Balance.Up.Mining) + 1;
        d.levels[(int)Balance.Up.Cargo] = 5;
        d.levels[(int)Balance.Up.BaseEvolve] = state.EvolveCap;
        d.warehouse[3] = 2500000;
        HbUpgradePanel.MoveSelection(1);
        HbUpgradePanel.MoveSelection(1);
        yield return Shot("67_kit_upgrade_over_goal", 0.8f);
        OpenUpgradePanel(false);
        HbUiShotsCloseOverlays();
        yield return Shot("68_kit_closed", 0.6f);   // 모두 닫은 뒤 탐사 화면으로 돌아왔는지
    }

    // 키트 화면이 남아 있으면 모두 닫는다
    void HbUiShotsCloseOverlays()
    {
        if (!UseNewUi) return;
        if (HbSettings.IsVisible) HbSettings.Hide();   // 조작 키 바꾸기 화면도 함께 닫힌다
        if (paused) ResumeGame();
        if (HbPause.IsVisible) HbPause.Hide();
        if (upPanelOpen) OpenUpgradePanel(false);
    }
}
