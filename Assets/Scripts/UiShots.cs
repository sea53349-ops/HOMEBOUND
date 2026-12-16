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
        bool tools = Array.IndexOf(Environment.GetCommandLineArgs(), "-toolshots") >= 0;   // 채굴 도구만 찍는다
        bool ending = EndingShotsRequested();   // 엔딩 무대의 하모니 호만 찍는다 (EndingShots.cs)
        bool fx = FxClipRequested();   // 이펙트 짧은 영상 프레임 (FxClip.cs)
        bool drone = Array.IndexOf(Environment.GetCommandLineArgs(), "-droneshots") >= 0;   // 드론 표시 4상태 × 화면비 3종만 찍는다
        bool audit = Array.IndexOf(Environment.GetCommandLineArgs(), "-auditshots") >= 0;   // 4차 수정 검수 장면 (화면비·크게·재해·행성·이어하기)
        uiShotDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Screenshots", tools ? "tools" : ending ? "ending" : fx ? "fxclip" : drone ? "drone" : audit ? "audit" : "ui"));
        Directory.CreateDirectory(uiShotDir);
        foreach (var f in Directory.GetFiles(uiShotDir, "*.png")) File.Delete(f);
        StartCoroutine(tools ? ToolShotsRun() : ending ? EndingShotsRun() : fx ? FxClipRun() : drone ? DroneShotsRun() : audit ? AuditShotsRun() : UiShotsRun());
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

    bool uiShotForceMine;   // 캡처용: 마우스를 누르지 않아도 채굴 중으로 본다

    // 채굴 도구 5종을 손에 든 모습: 도구마다 들어 올린 순간과 내리친 순간
    IEnumerator ToolShotsRun()
    {
        float waited = 0f;
        while (!worldReady && waited < 120f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(2f);
        GameState.Slot = 1;
        state.ResetData();
        var d = state.Data;
        d.tutorialVer = 1; d.tutorialStep = 6;
        d.keyGuideShown = true; d.hopHintShown = true;
        state.AddCargo(0, Balance.BaseBuildCost);
        state.TryBuildBase(0);
        for (int i = 0; i < d.cargo.Length; i++) d.cargo[i] = 0;
        ResetRunSession();
        EnterPlanet(0);
        StartGame();
        HbGameLoaded();
        yield return new WaitForSeconds(2.5f);
        ClearNova();

        uiShotForceMine = true;
        for (int k = 0; k < Balance.MiningTools.Length; k++)
        {
            d.levels[(int)Balance.Up.Mining] = Balance.MiningTools[k].minLevel;
            d.levels[(int)Balance.Up.Cargo] = 16;   // 높은 레벨 도구는 한 번에 화물칸(30)을 채워 채굴이 멈추고 도구가 내려가 찍히지 않았다
            for (int i = 0; i < d.cargo.Length; i++) d.cargo[i] = 0;
            // 도구마다 아직 남은 광물 앞에 선다 (높은 레벨 도구는 금방 다 캐 버린다)
            Deposit near = null;
            float best = float.MaxValue;
            foreach (var dep in deposits)
            {
                if (dep.t == null || dep.progress > 0.01f) continue;
                float dist = Dist(dep.pos, probe.position);
                if (dist < best) { best = dist; near = dep; }
            }
            if (near != null)
            {
                if (!near.scanned) { near.scanned = true; state.MarkScanned(near.index); ShowDeposit(near, true); }
                Vector3 side = probe.position - near.pos; side.y = 0f;
                side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
                Vector3 stand = near.pos + side * 2.2f;
                probe.position = new Vector3(stand.x, SurfaceY(stand.x, stand.z) + 0.5f, stand.z);
                UiShotsFace(near.pos + Vector3.up * 0.4f);
                uiShotForceMine = false;
                yield return new WaitForSeconds(1.5f);   // 솟아오르는 연출
                near.revealT = -1f;
                uiShotForceMine = true;
            }
            yield return null;
            // 휘두르기 0.5초 주기: 시작 직후(들어 올림)와 0.25초 뒤(내리침)
            swingT = 0f;
            yield return Shot("tool" + k + "_a_raise", 0.0f);
            swingT = 0.35f;   // 박힌 순간 (SwingCurve 0.66~0.78)
            yield return Shot("tool" + k + "_b_strike", 0.0f);
            ClearNova();
        }
        uiShotForceMine = false;
        yield return new WaitForSeconds(0.5f);
        Application.Quit();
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
        UiShotsSettleForks();   // 기지/탐사선 레벨 때문에 갈림길 창이 떠서 HUD 캡처를 가리지 않게
        yield return new WaitForSeconds(0.3f);
        UiShotsSettleForks();
        yield return Shot("10_hud_landing", 2.5f);
        HbFontAudit("10_hud_landing");

        // 스캔 + 알림 + 노바 대사
        foreach (var dep in deposits) { if (Dist(dep.pos, probe.position) < 40f && !dep.scanned) { dep.scanned = true; state.MarkScanned(dep.index); ShowDeposit(dep, true); } }
        ShowFeedback("스캔 완료: 자원 6개 발견");
        NovaEnqueue("화면 검수용 대사예요. 새 말풍선이 글 길이에 맞게 뜨는지, 다른 패널과 겹치지 않는지 봐 주세요.");
        yield return Shot("11_hud_scan_toast_nova", 2.5f);
        HbFontAudit("11_hud_scan_toast_nova");

        // 화물 가득
        state.AddCargo(0, state.CargoCap);
        ShowFeedback("화물칸이 가득 찼습니다. 기지에서 F로 제출하세요");
        yield return Shot("12_hud_cargo_full", 1.5f);
        HbFontAudit("12_hud_cargo_full");

        // 재해 경고 띠와 진행 중
        hazardPhase = HazardPhase.Idle; hazardWait = 0.01f;
        probe.position = new Vector3(40f, SurfaceY(40f, 10f) + 0.5f, 10f);
        yield return Shot("13_hazard_warning", 2f);
        HbFontAudit("13_hazard_warning");
        hazardT = 0.05f;
        yield return Shot("14_hazard_active", 3.5f);
        HazardHitFx(true);   // 재해에 맞은 순간: 붉은 테두리·흔들림
        yield return Shot("15_hazard_hit", 0.1f);
        ResetHazard();

        // 기지 앞: 강화 창
        ClearNova();
        probe.position = new Vector3(LandingX, SurfaceY(LandingX, 0f) + 0.5f, 0f);
        yield return Shot("20_at_base", 1.2f);
        SubmitCargo();
        yield return Shot("21_submitted", 1.0f);
        OpenUpgradePanel(true);
        yield return Shot("22_upgrade_panel", 1.2f);
        HbFontAudit("22_upgrade_panel");
        OpenUpgradePanel(false);

        // 강화 갈림길 카드 (Forks.cs): 1회차·2회차의 다섯 장 모두 (회차마다 문구가 다르다)
        yield return UiShotsForkCards();
        UiShotsSettleForks();   // 남은 갈림길을 미리 골라, 뒤의 캡처(레벨을 올리는 장면)에서 갈림길 창이 화면을 가리지 않게 한다

        // 오프라인 보상 (Idle.cs)
        if (d.levels[(int)Balance.Up.Drill] < 1) d.levels[(int)Balance.Up.Drill] = 1;
        OfferOfflineReward(3 * 3600);
        yield return Shot("26_offline_reward", 0.8f);
        HbFontAudit("26_offline_reward");
        if (HbIdle.IsVisible) HbIdle.Collect();
        yield return new WaitForSeconds(0.4f);

        // 행성 이동 목록, 인벤토리
        if (parkedProbe != null) { Vector3 pp = parkedProbe.transform.position; probe.position = new Vector3(pp.x + 2.5f, probe.position.y, pp.z); }
        yield return null;
        travelPanelOpen = true;
        yield return Shot("24_travel_panel", 0.8f);
        HbFontAudit("24_travel_panel");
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
        UiShotsSettleForks();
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
        yield return UiShotsAspects();

        GameLog.Write("화면 캡처 끝");
        yield return new WaitForSeconds(0.5f);
        Application.Quit();
    }

    // 뒤 단계에서 추가한 화면(키트 일시정지·설정·조작 키 바꾸기·강화 창)을 찍는 자리. 
    IEnumerator UiShotsExtra()
    {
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
        HbFontAudit("65_kit_upgrade");

        // 잠긴 줄을 고른 상태 (심층 스캐너: 선행 강화 조건)
        HbUpgradePanel.MoveSelection(1);
        HbUpgradePanel.MoveSelection(1);
        yield return Shot("66_kit_upgrade_locked_row", 0.6f);

        // 무한 강화가 목표를 넘은 상태, 큰 비용 표기, 이번 회차 상한에 닿은 기지/탐사선 강화
        // (예전에는 목표 +1을 넣어 "Lv 9 / 8"처럼 실제 게임에서 나올 수 없는 값을 찍었다. 이번 회차 최대에 맞춘다)
        d.levels[(int)Balance.Up.Mining] = state.MaxLevelNow((int)Balance.Up.Mining);
        d.levels[(int)Balance.Up.Cargo] = 5;
        d.levels[(int)Balance.Up.BaseEvolve] = state.EvolveCap;
        UiShotsSettleForks();
        d.warehouse[3] = 2500000;
        HbUpgradePanel.MoveSelection(1);
        HbUpgradePanel.MoveSelection(1);
        yield return Shot("67_kit_upgrade_over_goal", 0.8f);
        HbFontAudit("67_kit_upgrade_over_goal");
        OpenUpgradePanel(false);
        HbUiShotsCloseOverlays();
        yield return Shot("68_kit_closed", 0.6f);   // 모두 닫은 뒤 탐사 화면으로 돌아왔는지

        // 연구 창 (탐사 중에 기지에서 연 상태)
        if (OpenResearchPanel())
        {
            yield return Shot("69_research", 0.8f);
            HbFontAudit("69_research");
            CloseExpeditionScreen();
            yield return null;
        }

        // ── 70번대: 2단계(연출)와 5단계(튜토리얼) ──
        ClearNova();
        for (int i = 0; i < d.cargo.Length; i++) d.cargo[i] = 0;   // 화물칸을 비워 캘 수 있게

        // 채굴: 가장 가까운 광물 앞에서 타격 한 번, 이어서 다 캔 직후 ("+N"과 화물칸으로 날아가는 아이콘)
        Deposit near = null;
        float best = float.MaxValue;
        foreach (var dep in deposits)
        {
            if (dep.t == null) continue;
            float dist = Dist(dep.pos, probe.position);
            if (dist < best) { best = dist; near = dep; }
        }
        if (near != null)
        {
            if (!near.scanned) { near.scanned = true; state.MarkScanned(near.index); ShowDeposit(near, true); }
            Vector3 side = probe.position - near.pos; side.y = 0f;
            side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
            Vector3 stand = near.pos + side * 2.2f;
            probe.position = new Vector3(stand.x, SurfaceY(stand.x, stand.z) + 0.5f, stand.z);
            UiShotsFace(near.pos + Vector3.up * 0.4f);
            yield return new WaitForSeconds(1.5f);   // 솟아오르는 연출이 끝나기를 기다린다
            near.revealT = -1f;
            near.progress = 0.5f;
            HbMineHit(near);
            yield return Shot("70_mine_hit", 0.05f);
            hbDirectTarget = near;
            Harvest(near);
            hbDirectTarget = null;
            yield return Shot("71_harvest_plus_fly", 0.3f);
        }

        // 제출 직후: 화물칸을 거의 채워 제출 (광물이 보유량 숫자로 날아가는 중 + 약한 금빛)
        state.AddCargo(0, System.Math.Max(0, state.CargoCap - state.CargoTotal));
        probe.position = new Vector3(LandingX, SurfaceY(LandingX, 0f) + 0.5f, 0f);
        UiShotsFace(HbBaseFxPos());
        yield return null;
        SubmitCargo();
        yield return Shot("72_submit_fly", 0.35f);

        // 스캔 요약 알림 (새로 찾은 것은 없고 보이는 것이 3곳일 때)
        HbToast.ClearAll();
        HomeboundUiBridge.OnScanSummary(0, 3);
        yield return Shot("73_scan_summary", 0.8f);
        HbFontAudit("73_scan_summary");
        HbToast.ClearAll();

        // 기지 건설 직후: 기지를 등진 채 지은 상황에서 카메라가 돌아보는 중간과 끝
        yaw = Mathf.Repeat(yaw + 180f, 360f); pitch = 4f;
        yield return null;
        HbBaseBuilt();
        yield return Shot("74_build_lookback_mid", 0.2f);
        yield return Shot("75_build_lookback_end", 0.6f);

        // 튜토리얼 안내 카드: 1단계(이동)
        HbTutorial.Stop();
        d.tutorialStep = 0; tutStartSet = false; tutShownStep = -1;
        yield return Shot("76_tutorial_step1", 1.0f);

        // 튜토리얼 안내 카드: 6단계(강화), 강화 창을 연 상태. 강화를 하나도 사지 않은 상태로 잠깐 되돌린다
        int[] keepLevels = (int[])d.levels.Clone();
        for (int i = 0; i < d.levels.Length; i++)
            d.levels[i] = i == (int)Balance.Up.Engine || i == (int)Balance.Up.Scanner ? 1 : 0;
        HbTutorial.Stop();
        d.tutorialStep = TutorialDone - 1; tutShownStep = -1;
        ClearNova();
        OpenUpgradePanel(true);
        yield return Shot("77_tutorial_upgrade_step", 1.2f);
        HbFontAudit("77_tutorial_upgrade_step");
        OpenUpgradePanel(false);
        HbTutorial.Stop();
        System.Array.Copy(keepLevels, d.levels, keepLevels.Length);
        d.tutorialStep = TutorialDone; tutShownStep = -1; tutNovaPending = null;
        ClearNova();
        yield return null;

        // 도착 배너가 떠 있는 동안 일시정지를 열면 배너가 바로 내려가 메뉴를 가리지 않아야 한다
        HomeboundUiBridge.OnTravelArrived(Balance.Planets[0].name, Balance.Planets[0].desc, true);
        yield return Shot("78_arrival_banner", 0.9f);
        HbFontAudit("78_arrival_banner");
        if (!paused) PauseGame();
        yield return Shot("79_pause_right_after_banner", 0.4f);
        HbUiShotsCloseOverlays();
        yield return null;

        // 회차 끝 기록 화면과 회차 보상 카드 (가장 긴 경우: 무한 모드 기록 줄, 지난 탐사 대비). 고르지 않고 닫는다
        {
            int run0 = d.runEndRun, step0 = d.runEndStep, free0 = d.freeRuns;
            double best0 = d.freeBestSeconds, gain0 = d.freeBestGain, prevS0 = d.runEndPrevSeconds, prevG0 = d.runEndPrevGain, rs0 = d.runEndSeconds, rg0 = d.runEndGain;
            bool fb0 = d.runEndFreeBest;
            d.runEndRun = Balance.FinalExpedition + 2; d.freeRuns = 12; d.freeBestSeconds = 3725; d.freeBestGain = 12345678;
            d.runEndFreeBest = true; d.runEndSeconds = 3725; d.runEndGain = 12345678; d.runEndPrevSeconds = 4100; d.runEndPrevGain = 9876543;
            ShowRunEnd();
            yield return Shot("79b_run_summary", 5.0f);   // 줄이 하나씩 나온다
            HbFontAudit("79b_run_summary");
            HbSummary.Hide(0f);
            yield return new WaitForSeconds(0.3f);
            OfferRunReward();
            yield return Shot("79c_run_reward", 1.0f);
            HbFontAudit("79c_run_reward");
            HbChoice.Hide();
            d.runEndRun = run0; d.runEndStep = step0; d.freeRuns = free0; d.freeBestSeconds = best0; d.freeBestGain = gain0;
            d.runEndPrevSeconds = prevS0; d.runEndPrevGain = prevG0; d.runEndSeconds = rs0; d.runEndGain = rg0; d.runEndFreeBest = fb0;
            yield return new WaitForSeconds(0.4f);
        }

        // ── 80번대: 마감 (광물 모양 표시, 글자 크기 '크게', 연료가 오르는 까닭) ──
        // 사용자의 실제 설정을 바꾸지 않는다: 두 설정 모두 PlayerPrefs에 쓰지 않는 길로만 켜고, 끝나면 처음 값으로 되돌린다.
        bool large0 = HbSettings.LargeText;
        HbToast.ClearAll();
        ClearNova();

        // 광물 모양 표시: 주변 광물을 드러내고, 조금 떨어진 광물 쪽을 본다 (광물 위의 표식 + 오른쪽 위 광물 칸의 표식)
        hbMarkForce = true;
        HbHud.SetOreShapes(true);
        near = null; best = float.MaxValue;
        foreach (var dep in deposits)
        {
            if (dep.t == null) continue;
            float dist = Dist(dep.pos, probe.position);
            if (dist < 45f && !dep.scanned) { dep.scanned = true; state.MarkScanned(dep.index); ShowDeposit(dep, true); }
            if (dist > 8f && dist < best) { best = dist; near = dep; }
        }
        if (near != null) UiShotsFace(near.pos + Vector3.up * 1.2f);
        yield return Shot("80_ore_shapes", 2.2f);

        // 글자 크기 '크게'(1.2배): HUD + 알림 카드 + 말풍선
        HbSettings.SetLargeText(true, false);
        ShowFeedback("스캔 완료: 자원 6개 발견");
        NovaEnqueue("글자 크기 '크게' 검수용 대사예요. 말풍선과 알림 카드의 글자가 상자 밖으로 넘치지 않는지 봐 주세요.");
        yield return Shot("81_large_hud", 2.5f);
        HbFontAudit("81_large_hud");
        ClearNova();
        HbToast.ClearAll();

        // '크게': 강화 창
        probe.position = new Vector3(LandingX, SurfaceY(LandingX, 0f) + 0.5f, 0f);
        yield return null;
        OpenUpgradePanel(true);
        yield return Shot("82_large_upgrade", 1.2f);
        HbFontAudit("82_large_upgrade");
        OpenUpgradePanel(false);
        yield return null;
        if (OpenResearchPanel())
        {
            yield return Shot("82b_large_research", 0.8f);
            HbFontAudit("82b_large_research");
            CloseExpeditionScreen();
            yield return null;
        }
        travelPanelOpen = true;
        yield return Shot("82c_large_travel", 0.8f);
        HbFontAudit("82c_large_travel");
        travelPanelOpen = false;

        // '크게': 일시정지(조작법 표 포함)와 설정
        if (!paused) PauseGame();
        yield return Shot("83_large_pause", 1.0f);
        HbFontAudit("83_large_pause");
        HbPause.MoveSelection(1);
        if (HbPause.Selected == 1) HbPause.Confirm();
        yield return Shot("84_large_settings", 0.8f);
        HbFontAudit("84_large_settings");
        HbUiShotsCloseOverlays();
        HbSettings.SetLargeText(large0, false);   // 처음 값으로 (저장하지 않는다)
        hbMarkForce = false;
        HbHud.SetOreShapes(HbSettings.OreShapes);
        yield return null;

        // 연료가 오르는 까닭: 기지 쪽을 본 채로 연료 값이 오르면, 그 자리에서 연료 막대로 빛 조각이 날아간다.
        // (원본 규칙: 연료는 제출이 아니라 채굴량·강화 레벨·기지 수로 오른다. 여기서는 값만 올려 연출을 확인한다)
        UiShotsFace(HbBaseFxPos());
        yield return new WaitForSeconds(0.6f);   // 새로 만든 HUD가 지금 연료 값을 먼저 받게 한다
        float fuel0 = HbFuel01;
        HomeboundUiBridge.NoteFuelCause(HbBaseFxPos());
        for (int s = 0; s < Balance.Stages.Length - 1 && HbFuel01 < fuel0 + 0.02f; s++)
            if (Balance.Stages[s].ore >= 0) state.AddMined(Balance.Stages[s].ore, state.StageGoal(s) * 0.4);
        for (int i = 0; i < d.levels.Length && HbFuel01 < fuel0 + 0.02f; i++)
            if (state.IsOpenInRun(i) && d.levels[i] < state.GoalLevel(i)) d.levels[i] = state.GoalLevel(i);
        if (HbFuel01 <= fuel0) GameLog.Write("화면 캡처 85: 연료 값을 더 올릴 수 없어 날아가는 연출이 찍히지 않습니다");
        yield return Shot("85_fuel_fly", 0.3f);
        yield return Shot("86_fuel_after", 1.0f);
    }

    // 글자 검사 (화면 캡처 때만): 키트 캔버스에 지금 보이는 글자들의 그려지는 범위를 계산해,
    // 서로 겹치거나 화면 밖으로 나가는 것을 게임 로그에 적는다. 글자 크기 '크게'에서 잘리는 곳을 찾는 데 쓴다.
    void HbFontAudit(string shot)
    {
        int found = 0;
        var rects = new System.Collections.Generic.List<Rect>();
        var names = new System.Collections.Generic.List<string>();
        var corners = new Vector3[2];
        foreach (var cv in FindObjectsByType<Canvas>())
        {
            if (!cv.isRootCanvas || !cv.gameObject.activeInHierarchy) continue;   // 키트 캔버스와 예전 캔버스(연구 창·행성 이동 목록) 모두
            rects.Clear(); names.Clear();
            foreach (var t in cv.GetComponentsInChildren<UnityEngine.UI.Text>(false))
            {
                if (!t.enabled || string.IsNullOrEmpty(t.text) || t.color.a < 0.05f) continue;
                float alpha = 1f;
                foreach (var g in t.GetComponentsInParent<CanvasGroup>()) alpha *= g.alpha;
                if (alpha < 0.05f) continue;
                Rect r = t.rectTransform.rect;
                bool wrap = t.horizontalOverflow == HorizontalWrapMode.Wrap;
                float pw = wrap ? Mathf.Min(t.preferredWidth, r.width) : t.preferredWidth;
                float ph = t.preferredHeight * 0.8f;   // 줄 간격 여백을 뺀 글자 높이쯤
                int al = (int)t.alignment;
                float hx = (al % 3) * 0.5f, vy = 1f - (al / 3) * 0.5f;
                float x0 = Mathf.Lerp(r.xMin, r.xMax - pw, hx), y0 = Mathf.Lerp(r.yMin, r.yMax - ph, vy);
                corners[0] = t.rectTransform.TransformPoint(new Vector3(x0, y0, 0f));
                corners[1] = t.rectTransform.TransformPoint(new Vector3(x0 + pw, y0 + ph, 0f));
                var sr = Rect.MinMaxRect(corners[0].x, corners[0].y, corners[1].x, corners[1].y);
                string path = cv.name + "/…/" + (t.transform.parent != null ? t.transform.parent.name + "/" : "") + t.name + " \"" + (t.text.Length > 14 ? t.text.Substring(0, 14) + "…" : t.text) + "\"";
                if (sr.xMin < -2f || sr.yMin < -2f || sr.xMax > Screen.width + 2f || sr.yMax > Screen.height + 2f)
                {
                    found++;
                    GameLog.Write("글자 검사 [" + shot + "] 화면 밖: " + path);
                }
                rects.Add(sr); names.Add(path);
            }
            for (int a = 0; a < rects.Count; a++)
            {
                for (int b = a + 1; b < rects.Count; b++)
                {
                    float ox = Mathf.Min(rects[a].xMax, rects[b].xMax) - Mathf.Max(rects[a].xMin, rects[b].xMin);
                    float oy = Mathf.Min(rects[a].yMax, rects[b].yMax) - Mathf.Max(rects[a].yMin, rects[b].yMin);
                    if (ox < 4f || oy < 4f) continue;
                    found++;
                    if (found <= 24) GameLog.Write("글자 검사 [" + shot + "] 겹침 " + Mathf.RoundToInt(ox) + "x" + Mathf.RoundToInt(oy) + "px: " + names[a] + "  ×  " + names[b]);
                }
            }
        }
        GameLog.Write("글자 검사 [" + shot + "] 끝: 의심 " + found + "건 (글자 배수 " + HbTheme.FontScale + ", 화면 " + Screen.width + "x" + Screen.height + ")");
    }

    // 갈림길 카드 다섯 장을 회차별로 찍는다. 기지/탐사선 레벨을 '회차 시작 + 1·2·3'으로 맞춰 차례로 띄우고, 끝나면 처음 값으로 되돌린다
    IEnumerator UiShotsForkCards()
    {
        var d = state.Data;
        int ev = (int)Balance.Up.BaseEvolve;
        int exp0 = d.expedition, lv0 = d.levels[ev];
        bool hasStart = d.runStartLevels != null && ev < d.runStartLevels.Length;
        int start0 = hasStart ? d.runStartLevels[ev] : 0;
        int[] forks0 = d.forks != null ? (int[])d.forks.Clone() : new int[Balance.ForkCount];
        if (HbChoice.IsVisible) HbChoice.Confirm();
        yield return new WaitForSeconds(0.4f);
        for (int run = 1; run <= 2; run++)
        {
            d.expedition = run;
            d.forks = new int[Balance.ForkCount];
            for (int step = 1; step <= 3; step++)
            {
                if (hasStart) d.runStartLevels[ev] = 0;
                d.levels[ev] = step;
                for (int guard = 0; guard < 3 && state.ForkDue >= 0; guard++)
                {
                    int k = state.ForkDue;
                    forkHoldUntil = 0f;
                    if (!forkOpen) TryOfferFork();
                    float w = 0f;
                    while (!HbChoice.IsVisible && w < 3f) { w += Time.unscaledDeltaTime; yield return null; }
                    string name = "25_fork_r" + run + "_" + k;
                    yield return Shot(name, 0.8f);
                    HbFontAudit(name);
                    if (HbChoice.IsVisible) HbChoice.Confirm();
                    yield return new WaitForSeconds(0.5f);
                }
            }
        }
        d.expedition = exp0;
        d.levels[ev] = lv0;
        if (hasStart) d.runStartLevels[ev] = start0;
        d.forks = forks0;
        yield return null;
    }

    // 캡처용: 지금 고를 수 있는 갈림길을 모두 1번으로 골라 둔다 (떠 있던 갈림길 창도 닫는다)
    void UiShotsSettleForks()
    {
        if (HbChoice.IsVisible) HbChoice.Confirm();
        for (int guard = 0; guard < 10; guard++)
        {
            int k = state.ForkDue;
            if (k < 0) break;
            state.ChooseFork(k, state.ForkOffered(k)[0]);   // 무한 모드는 두 장만 나오고 빠지는 카드가 돈다
        }
    }

    // 16:9가 아닌 화면비(16:10, 21:9): 탐사 HUD, 큰 안내 카드, 강화 창, 일시정지. 끝나면 처음 해상도로 되돌린다.
    // 창 모드로 바꾸므로 모니터보다 큰 해상도는 운영체제가 줄일 수 있다 (로그에 실제 크기를 적는다)
    IEnumerator UiShotsAspects()
    {
        int w0 = Screen.width, h0 = Screen.height;
        FullScreenMode m0 = Screen.fullScreenMode;
        var sizes = new[] { new Vector2Int(1600, 1000), new Vector2Int(1920, 822) };   // 16:10, 21:9 (모니터 1920x1080 안에 들어가는 크기)
        string[] tags = { "1610", "219" };
        HbUiShotsCloseOverlays();
        UiShotsSettleForks();
        for (int a = 0; a < sizes.Length; a++)
        {
            Screen.SetResolution(sizes[a].x, sizes[a].y, FullScreenMode.Windowed);
            yield return new WaitForSeconds(1.0f);
            GameLog.Write("화면 캡처 화면비 " + tags[a] + ": 실제 " + Screen.width + "x" + Screen.height);
            probe.position = new Vector3(LandingX, SurfaceY(LandingX, 0f) + 0.5f, 0f);
            HbGameLoaded();
            yield return Shot("9" + a + "0_r" + tags[a] + "_hud", 2.0f);
            HbFontAudit("9" + a + "0_r" + tags[a] + "_hud");

            ShowBigNoticeKit("다른 행성으로 가려면", "탐사선 앞에서 " + KeyLabel(KeyInteract, "F") + ", 그다음 1 2 3 4",
                "열린 행성을 고르면 바로 이동합니다. 다른 행성에 남은 연료를 모으러 가세요", 0, 4f);
            yield return Shot("9" + a + "1_r" + tags[a] + "_notice", 1.2f);
            HbFontAudit("9" + a + "1_r" + tags[a] + "_notice");
            ClearBigNotices();

            // 갈림길 카드 세 장 (2회차 '나르는 방식'): 화면 세로가 짧을 때 카드 묶음이 줄어 노바 말풍선 자리를 비우는지
            {
                var dd = state.Data;
                int exp0 = dd.expedition;
                int[] forks0 = (int[])dd.forks.Clone();
                dd.expedition = 2;
                dd.forks = new int[Balance.ForkCount];
                HbChoice.Show(ForkCaption(Balance.ForkHaul), ForkTitles[Balance.ForkHaul], ForkCards(Balance.ForkHaul, out _), _ => { });
                NovaEnqueue("화면비 검수: 카드와 말풍선이 겹치지 않는지 봐 주세요.");
                yield return Shot("9" + a + "5_r" + tags[a] + "_fork", 1.5f);
                HbFontAudit("9" + a + "5_r" + tags[a] + "_fork");
                HbChoice.Hide();
                ClearNova();
                dd.expedition = exp0;
                dd.forks = forks0;
                yield return new WaitForSeconds(0.4f);
            }

            OpenUpgradePanel(true);
            yield return Shot("9" + a + "2_r" + tags[a] + "_upgrade", 1.2f);
            HbFontAudit("9" + a + "2_r" + tags[a] + "_upgrade");
            OpenUpgradePanel(false);
            yield return null;
            if (OpenResearchPanel())
            {
                yield return Shot("9" + a + "4_r" + tags[a] + "_research", 0.8f);
                HbFontAudit("9" + a + "4_r" + tags[a] + "_research");
                CloseExpeditionScreen();
                yield return null;
            }

            if (!paused) PauseGame();
            yield return Shot("9" + a + "3_r" + tags[a] + "_pause", 1.0f);
            HbUiShotsCloseOverlays();
        }
        Screen.SetResolution(w0, h0, m0);
        yield return new WaitForSeconds(0.5f);
    }

    // 드론 재사용 대기 표시(HbDroneBadge): 준비 · 운반/재사용 대기 · 재해로 출격 금지 · 재해 중 기지 대기를 16:9, 16:10, 21:9에서 찍는다
    //   Build\HOMEBOUND.exe -uishots -droneshots → Screenshots/drone
    IEnumerator DroneShotsRun()
    {
        float waited = 0f;
        while (!worldReady && waited < 120f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(2f);
        GameState.Slot = 1;
        state.ResetData();
        var d = state.Data;
        d.tutorialVer = 1; d.tutorialStep = 6;
        d.keyGuideShown = true; d.hopHintShown = true;
        state.AddCargo(0, Balance.BaseBuildCost);
        state.TryBuildBase(0);
        d.warehouse[0] = 1840; d.warehouse[1] = 35;
        d.levels[(int)Balance.Up.Drone] = 1;
        ResetRunSession();
        EnterPlanet(0);
        StartGame();
        HbGameLoaded();
        UiShotsSettleForks();
        yield return new WaitForSeconds(0.3f);
        UiShotsSettleForks();
        ClearNova();

        int w0 = Screen.width, h0 = Screen.height;
        FullScreenMode m0 = Screen.fullScreenMode;
        var sizes = new[] { new Vector2Int(w0, h0), new Vector2Int(1600, 1000), new Vector2Int(1920, 822) };
        string[] tags = { "169", "1610", "219" };
        for (int a = 0; a < sizes.Length; a++)
        {
            if (a > 0) { Screen.SetResolution(sizes[a].x, sizes[a].y, FullScreenMode.Windowed); yield return new WaitForSeconds(1.0f); }
            GameLog.Write("드론 캡처 화면비 " + tags[a] + ": 실제 " + Screen.width + "x" + Screen.height);
            probe.position = new Vector3(40f, SurfaceY(40f, 10f) + 0.5f, 10f);
            ResetHazard();
            CancelDrone();

            // 1) 준비: 재사용 대기 시간이 끝났다
            droneTimer = 0f;
            yield return Shot(tags[a] + "_drone_1_ready", 1.5f);
            HbFontAudit(tags[a] + "_drone_1_ready");

            // 2) 운반 중 · 재사용 대기: 화물을 실어 보낸 직후
            state.AddCargo(0, 30);
            TrySendDrone(true);
            yield return Shot(tags[a] + "_drone_2_cooldown", 2.0f);
            HbFontAudit(tags[a] + "_drone_2_cooldown");
            CancelDrone();

            // 3) 재해 경고 중 출격 금지
            droneTimer = 0f;
            hazardPhase = HazardPhase.Idle; hazardWait = 0.01f;
            yield return new WaitForSeconds(0.3f);
            hazardT = 60f;   // 경고 단계를 붙잡아 둔다
            yield return Shot(tags[a] + "_drone_3_grounded", 1.2f);
            HbFontAudit(tags[a] + "_drone_3_grounded");

            // 4) 재해 중 기지 대기: 경고 중에 기지에 닿은 드론
            state.AddCargo(0, 30);
            StartDroneTrip();
            droneT = 0.999f;
            hazardT = 60f;
            yield return Shot(tags[a] + "_drone_4_sheltered", 1.2f);
            HbFontAudit(tags[a] + "_drone_4_sheltered");
            ResetHazard();
            CancelDrone();
            ClearNova();
        }
        Screen.SetResolution(w0, h0, m0);
        yield return new WaitForSeconds(0.5f);
        GameLog.Write("드론 캡처 끝");
        Application.Quit();
    }

    // ---------- 4차 수정 검수 (-uishots -auditshots → Screenshots/audit) ----------
    // 화면비(16:9·16:10·21:9)와 글자 '크게'마다: 착륙 첫 시야 HUD, 강화 창 + 노바·알림, 연구 창(데이터 부족·무한 기록),
    // 갈림길(1회차·2회차 세 장·무한), 기록 화면·회차 보상(새 유물), 재해 경고 띠, 눈보라 + 겹친 원, 화면 밖 화살표, 타이틀 기록.
    // 16:9에서만: 로딩 팁, 행성 4종 지면, 이륙 먼지(얼음·용암), 회차 끝 → 저장 → 이어하기(runEndStep 1·2·3, 엔딩 뒤)
    IEnumerator AuditShotsRun()
    {
        // 로딩 화면 (팁)
        yield return Shot("A00_loading", 0.8f);
        float waited = 0f;
        while (!worldReady && waited < 120f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(3f);

        GameState.Slot = 1;
        state.ResetData();
        var d = state.Data;
        d.tutorialVer = 1; d.tutorialStep = 6;
        d.keyGuideShown = true; d.hopHintShown = true;
        state.AddCargo(0, Balance.BaseBuildCost);
        state.TryBuildBase(0);
        state.AddMined(0, 260);
        d.warehouse[0] = 1840; d.warehouse[1] = 35;
        d.levels[(int)Balance.Up.Drone] = 1;
        ResetRunSession();
        EnterPlanet(0);
        StartGame();
        HbGameLoaded();
        UiShotsSettleForks();
        yield return new WaitForSeconds(0.3f);
        UiShotsSettleForks();
        ClearNova();

        int w0 = Screen.width, h0 = Screen.height;
        FullScreenMode m0 = Screen.fullScreenMode;
        bool large0 = HbSettings.LargeText;
        var sizes = new[] { new Vector2Int(w0, h0), new Vector2Int(w0, h0), new Vector2Int(1600, 1000), new Vector2Int(1920, 822) };
        string[] tags = { "169", "169L", "1610", "219" };
        for (int a = 0; a < sizes.Length; a++)
        {
            string tg = tags[a];
            if (a >= 2) { Screen.SetResolution(sizes[a].x, sizes[a].y, FullScreenMode.Windowed); yield return new WaitForSeconds(1.0f); }
            HbSettings.SetLargeText(a == 1, false);
            yield return null;
            GameLog.Write("검수 캡처 " + tg + ": 실제 " + Screen.width + "x" + Screen.height + " 글자 배수 " + HbTheme.FontScale);
            yield return AuditOneAspect(tg, a == 0);
        }
        HbSettings.SetLargeText(large0, false);
        Screen.SetResolution(w0, h0, m0);
        yield return new WaitForSeconds(1.0f);

        // ── 16:9 전용 ──
        yield return AuditPlanets();
        yield return AuditHarmony();
        yield return AuditResume();
        yield return AuditTail();
        yield return AuditEnding();

        GameLog.Write("검수 캡처 끝");
        yield return new WaitForSeconds(0.5f);
        Application.Quit();
    }

    IEnumerator AuditOneAspect(string tg, bool full)
    {
        var d = state.Data;
        HbUiShotsCloseOverlays();
        ClearNova();
        HbToast.ClearAll();
        ResetHazard();
        d.finalSeen = false; d.expedition = 1;

        // 1) 착륙 첫 시야 (기지 앞, 처음 방향)
        probe.position = new Vector3(LandingX, SurfaceY(LandingX, 0f) + 0.5f, 0f);
        yaw = 180f; pitch = 0f;
        HbGameLoaded();
        droneTimer = 29.4f;
        yield return Shot(tg + "_01_hud_landing", 2.0f);
        HbFontAudit(tg + "_01_hud_landing");

        // 2) 강화 창 + 노바 말풍선 + 알림
        OpenUpgradePanel(true);
        yield return new WaitForSeconds(0.6f);
        NovaEnqueue("화면 검수: 강화 창 밖 왼쪽에 이 말풍선이 떠야 해요.");
        ShowFeedback("검수 알림: 창 밖 오른쪽에 떠야 합니다");
        yield return Shot(tg + "_02_upgrade_nova_toast", 1.5f);
        HbFontAudit(tg + "_02_upgrade_nova_toast");
        OpenUpgradePanel(false);
        ClearNova();
        HbToast.ClearAll();
        yield return null;

        // 3) 연구 창: 데이터 부족 + 무한 기록 두 줄
        double sd0 = d.starData; int fr0 = d.freeRuns; double fbs0 = d.freeBestSeconds, fbg0 = d.freeBestGain;
        d.starData = 2; d.freeRuns = 5; d.freeBestSeconds = 432; d.freeBestGain = 48;
        HbUiShotsCloseOverlays();
        if (OpenResearchPanel())
        {
            yield return Shot(tg + "_03_research", 1.0f);
            HbFontAudit(tg + "_03_research");
            CloseExpeditionScreen();
            yield return null;
        }
        else GameLog.Write("검수 캡처: 연구 창을 열지 못함 " + tg);

        // 4) 갈림길: 1회차 나르는 방식, 2회차 버는 방식(세 장, 만선 정제), 무한 모드
        {
            int exp0 = d.expedition; int[] forks0 = (int[])d.forks.Clone();
            var cases = new[] { (1, Balance.ForkHaul, "r1_haul"), (2, Balance.ForkEarn, "r2_earn"), (Balance.FinalExpedition + 1, Balance.ForkEarn, "free_earn"), (Balance.FinalExpedition + 1, Balance.ForkHaul, "free_haul") };
            foreach (var c in cases)
            {
                if (!full && c.Item3 == "free_haul") continue;
                d.expedition = c.Item1;
                d.finalSeen = c.Item1 > Balance.FinalExpedition;
                d.forks = new int[Balance.ForkCount];
                HbChoice.Show(ForkCaption(c.Item2), ForkTitles[c.Item2], ForkCards(c.Item2, out _), _ => { });
                yield return Shot(tg + "_04_fork_" + c.Item3, 1.2f);
                HbFontAudit(tg + "_04_fork_" + c.Item3);
                HbChoice.Hide();
                yield return new WaitForSeconds(0.4f);
            }
            d.expedition = exp0; d.finalSeen = false; d.forks = forks0;
        }

        // 5) 기록 화면(무한 목표 줄)과 회차 보상 4장 (새 유물 그림)
        {
            int run0 = d.runEndRun, step0 = d.runEndStep, rr0 = d.relicRun, rp0 = d.relicPrevOffer;
            double prevS0 = d.runEndPrevSeconds, prevG0 = d.runEndPrevGain, rs0 = d.runEndSeconds, rg0 = d.runEndGain;
            bool fb0 = d.runEndFreeBest;
            d.runEndRun = Balance.FinalExpedition + 2; d.freeRuns = 12; d.freeBestSeconds = 3725; d.freeBestGain = 12345678;
            d.runEndFreeBest = true; d.runEndSeconds = 3725; d.runEndGain = 12345678; d.runEndPrevSeconds = 4100; d.runEndPrevGain = 9876543;
            ShowRunEnd();
            yield return Shot(tg + "_05_run_summary", 5.0f);
            HbFontAudit(tg + "_05_run_summary");
            HbSummary.Hide(0f);
            yield return new WaitForSeconds(0.3f);
            // 직전 회차에 나온 유물 비트로 두 장을 골라 새 그림 5종을 모두 띄운다 (방호 부표·두 갈래 / 지름길·데이터 코어 / 과적 허가)
            int all = (1 << Balance.RelicCount) - 1;
            var pairs = full ? new[] { new[] { Balance.RelicAegis, Balance.RelicTwinPath }, new[] { Balance.RelicShortcut, Balance.RelicDataCore }, new[] { Balance.RelicOverload, Balance.RelicAegis } }
                             : new[] { new[] { Balance.RelicAegis, Balance.RelicOverload } };
            for (int i = 0; i < pairs.Length; i++)
            {
                d.relicRun = 0;
                d.relicPrevOffer = all & ~((1 << pairs[i][0]) | (1 << pairs[i][1]));
                OfferRunReward();
                yield return Shot(tg + "_06_run_reward_" + i, 1.2f);
                HbFontAudit(tg + "_06_run_reward_" + i);
                HbChoice.Hide();
                yield return new WaitForSeconds(0.4f);
            }
            d.runEndRun = run0; d.runEndStep = step0; d.relicRun = rr0; d.relicPrevOffer = rp0;
            d.runEndPrevSeconds = prevS0; d.runEndPrevGain = prevG0; d.runEndSeconds = rs0; d.runEndGain = rg0; d.runEndFreeBest = fb0;
        }

        // 6) 재해 경고 띠 (처음 만난 재해: 큰 띠 두 줄) — 암석 행성
        yield return AuditHazardWarn(tg + "_07_hazard_warn_rock");

        // 7) 타이틀 (무한 기록 두 줄)
        {
            d.freeRuns = 5; d.freeBestSeconds = 432; d.freeBestGain = 48;
            HbUiShotsCloseOverlays();
            ReturnToTitle();
            yield return Shot(tg + "_08_title_records", 2.5f);
            HbFontAudit(tg + "_08_title_records");
            StartGame();
            HbGameLoaded();
            yield return new WaitForSeconds(0.5f);
        }
        d.starData = sd0; d.freeRuns = fr0; d.freeBestSeconds = fbs0; d.freeBestGain = fbg0;

        // 8) 튜토리얼 첫 카드 (16:9 보통·크게만 해도 되지만 모든 화면비에서 본다)
        HbTutorial.Stop();
        d.tutorialStep = 0; tutStartSet = false; tutShownStep = -1;
        yield return Shot(tg + "_09_tutorial_step1", 1.2f);
        HbFontAudit(tg + "_09_tutorial_step1");
        HbTutorial.Stop();
        d.tutorialStep = TutorialDone; tutShownStep = -1; tutNovaPending = null;
        ClearNova();
        yield return null;
    }

    // 지금 행성에서 재해 경고를 처음 만난 것처럼 띄워 찍는다 (큰 경고 띠). 끝나면 재해를 치운다
    IEnumerator AuditHazardWarn(string name)
    {
        int kind = HazardKind;
        ClearNova();
        HbToast.ClearAll();
        state.Data.hazardSeen[kind] = false;
        if (hazardSeenMemo != null && kind < hazardSeenMemo.Length) hazardSeenMemo[kind] = false;
        probe.position = new Vector3(40f, SurfaceY(40f, 10f) + 0.5f, 10f);
        yaw = 180f; pitch = 4f;
        hazardPhase = HazardPhase.Idle; hazardWait = 0.01f;
        yield return Shot(name, 2.0f);
        HbFontAudit(name);
        ResetHazard();
        ClearNova();
        yield return null;
    }

    // 행성 4종: 지면(조금 내려다본다), 얼음 밝기, 용암 균열, 재해(눈보라 + 겹친 원, 화면 밖 화살표), 이륙 먼지
    IEnumerator AuditPlanets()
    {
        var d = state.Data;
        HbUiShotsCloseOverlays();
        d.levels[(int)Balance.Up.BaseEvolve] = 3;
        UiShotsSettleForks();
        for (int p = 0; p < Balance.Planets.Length; p++)
        {
            state.AddCargo(Balance.Planets[p].ore, Balance.BaseBuildCost);
            EnterPlanet(p);
            state.TryBuildBase(p);
            RefreshBase();
            UiShotsSettleForks();
            ClearNova();
            HbToast.ClearAll();
            // 기지에서 조금 떨어진 곳에서 앞쪽 바닥을 본다
            probe.position = new Vector3(30f, SurfaceY(30f, 25f) + 0.5f, 25f);
            yaw = 200f; pitch = 18f;
            yield return Shot("P" + p + "_ground_down", 2.5f);
            yaw = 200f; pitch = 3f;
            yield return Shot("P" + p + "_ground_level", 0.8f);

            if (p == 1) yield return AuditBlizzard();
            if (p == 1)
            {
                // 눈보라 + 겹친 원(유성): 경고 → 진행
                d.hazardSeen[1] = true;
                if (hazardSeenMemo != null) hazardSeenMemo[1] = true;
                probe.position = new Vector3(40f, SurfaceY(40f, 10f) + 0.5f, 10f);
                yaw = 180f; pitch = 12f;
                hazardPhase = HazardPhase.Idle; hazardWait = 0.01f;
                yield return null; yield return null;
                overlapType = 0; overlapDelay = 0f; overlapWarned = false;
                yield return new WaitForSeconds(0.3f);
                hazardT = 0.05f;
                yield return Shot("P1_blizzard_overlap", 4.5f);
                HbFontAudit("P1_blizzard_overlap");
                // 하늘을 보면 바닥의 원이 화면 아래 밖으로: 아래쪽 화살표와 노바 패널 간격
                pitch = -40f;
                NovaEnqueue("화면 검수: 아래쪽 화살표와 이 말풍선이 겹치지 않는지 봐 주세요.");
                yield return Shot("P1_blizzard_arrow_down", 1.2f);
                HbFontAudit("P1_blizzard_arrow_down");
                ResetHazard();
                ClearNova();
            }
            if (p == 3)
            {
                // 용암: 처음 만난 분출 경고 띠 + 진행 중 원 화살표
                yield return AuditHazardWarn("P3_hazard_warn_lava");
                d.hazardSeen[3] = true;
                if (hazardSeenMemo != null) hazardSeenMemo[3] = true;
                probe.position = new Vector3(40f, SurfaceY(40f, 10f) + 0.5f, 10f);
                yaw = 180f; pitch = 12f;
                hazardPhase = HazardPhase.Idle; hazardWait = 0.01f;
                yield return new WaitForSeconds(0.3f);
                hazardT = 0.05f;
                yield return Shot("P3_erupt_active", 3.5f);
                pitch = -40f;
                NovaEnqueue("화면 검수: 아래쪽 화살표와 이 말풍선이 겹치지 않는지 봐 주세요.");
                yield return Shot("P3_erupt_arrow_down", 1.2f);
                HbFontAudit("P3_erupt_arrow_down");
                ResetHazard();
                ClearNova();
            }
            if (p == 1 || p == 3)
            {
                // 이륙 먼지: 세워 둔 탐사선 옆에서 이륙
                if (parkedProbe != null) { Vector3 pp = parkedProbe.transform.position; probe.position = new Vector3(pp.x + 2.5f, probe.position.y, pp.z); }
                yield return new WaitForSeconds(0.5f);
                StartCoroutine(TravelTo(p == 1 ? 3 : 0));
                yield return Shot("P" + p + "_takeoff_dust_a", 0.35f);
                yield return Shot("P" + p + "_takeoff_dust_b", 0.0f);
                // 6차 검수: 3D 먼지(연기 + 튀는 돌) 시간 흐름
                string[] dk = { "c", "d", "e", "f", "g", "h" };
                for (int k = 0; k < dk.Length; k++) yield return Shot("P" + p + "_takeoff_dust_" + dk[k], 0.35f);
                float wt = 0f;
                while (traveling && wt < 30f) { wt += Time.deltaTime; yield return null; }
                yield return new WaitForSeconds(1.0f);
            }
        }
    }

    // 5차 검수 추가: 21:9 글자 크게 연구 창, 새 게임(오프닝 그대로) 뒤 시간대별 화면 (튜토리얼 첫 카드)
    IEnumerator AuditTail()
    {
        HbUiShotsCloseOverlays();
        if (HbSummary.IsVisible) HbSummary.Hide(0f);
        if (HbChoice.IsVisible) HbChoice.Hide();
        if (expeditionOpen) CloseExpeditionScreen();
        yield return new WaitForSeconds(0.4f);

        // 21:9 + 크게 연구 창 (무한 기록 두 줄)
        {
            int w0 = Screen.width, h0 = Screen.height; FullScreenMode m0 = Screen.fullScreenMode; bool large0 = HbSettings.LargeText;
            var d = state.Data;
            Screen.SetResolution(1920, 822, FullScreenMode.Windowed);
            yield return new WaitForSeconds(1.0f);
            HbSettings.SetLargeText(true, false);
            yield return null;
            d.starData = 2; d.freeRuns = 5; d.freeBestSeconds = 432; d.freeBestGain = 48;
            if (inTitle) { StartGame(); HbGameLoaded(); yield return new WaitForSeconds(0.5f); }
            HbUiShotsCloseOverlays();
            if (OpenResearchPanel())
            {
                yield return Shot("219L_03_research", 1.0f);
                HbFontAudit("219L_03_research");
                CloseExpeditionScreen();
            }
            else GameLog.Write("검수 캡처: 21:9 크게 연구 창을 열지 못함");
            HbSettings.SetLargeText(large0, false);
            Screen.SetResolution(w0, h0, m0);
            yield return new WaitForSeconds(1.0f);
        }

        // 새 게임: 타이틀 → 처음부터 → 빈 칸 3 → 오프닝 → 끝난 뒤 5·12·22·30초
        HbUiShotsCloseOverlays();
        ReturnToTitle();
        yield return new WaitForSeconds(1.0f);
        OpenSlotPicker(SlotMode.NewGame);
        yield return null; yield return null;
        OnSlotChosen(3);
        float ow = 0f;
        while (!openingPlaying && ow < 3f) { ow += Time.deltaTime; yield return null; }
        while (openingPlaying && ow < 60f) { ow += Time.deltaTime; yield return null; }
        GameLog.Write("새 게임 검수: 오프닝 끝 (" + ow.ToString("0.0") + "초) tutorialStep=" + state.Data.tutorialStep);
        float[] marks = { 0f, 5f, 12f, 22f, 30f };
        float t = 0f;
        foreach (var mk in marks)
        {
            while (t < mk) { t += Time.deltaTime; yield return null; }
            GameLog.Write("새 게임 검수 t=" + mk + " tutorialStep=" + state.Data.tutorialStep + " tutCardWait=" + tutCardWait.ToString("0.0"));
            yield return Shot("N0_newgame_t" + ((int)mk).ToString("00"), 0f);
            t += 0.1f;
        }
    }

    // 회차 끝 → 저장 → 타이틀 → 이어하기: runEndStep 1·2·3, 마지막 엔딩 뒤. 어느 화면에서 다시 시작했는지 로그에 적고 찍는다
    IEnumerator AuditResume()
    {
        string[] names = { "step1", "step2", "step3", "after_ending" };
        for (int c = 0; c < names.Length; c++)
        {
            HbUiShotsCloseOverlays();
            if (HbSummary.IsVisible) HbSummary.Hide(0f);
            if (HbChoice.IsVisible) HbChoice.Hide();
            if (expeditionOpen) CloseExpeditionScreen();
            yield return new WaitForSeconds(0.4f);

            GameState.Slot = 1;
            state.ResetData();
            var d = state.Data;
            d.tutorialVer = 1; d.tutorialStep = TutorialDone;
            d.keyGuideShown = true; d.hopHintShown = true;
            bool final = c == 3;
            d.expedition = final ? Balance.FinalExpedition : 1;
            d.runSeconds = 1830;
            state.AddCargo(0, Balance.BaseBuildCost);
            state.TryBuildBase(0);
            state.AddMined(0, 5000);
            if (final) d.finalSeen = true;
            state.CompleteExpedition();
            d = state.Data;
            if (!final) d.runEndStep = c + 1;
            GameLog.Write("이어하기 검수 [" + names[c] + "] 저장: runEndStep=" + d.runEndStep + " runEndRun=" + d.runEndRun + " expedition=" + d.expedition + " finalSeen=" + d.finalSeen);
            state.Save();
            yield return new WaitForSeconds(1.0f);
            ReturnToTitle();
            yield return new WaitForSeconds(1.0f);

            // 메모리 상태를 지우고 파일에서 다시 읽는다 (타이틀 → 이어하기 → 칸 1)
            state.ResetData();
            OpenSlotPicker(SlotMode.Continue);
            yield return null; yield return null;
            OnSlotChosen(1);
            yield return new WaitForSeconds(2.5f);
            var ld = state.Data;
            GameLog.Write("이어하기 검수 [" + names[c] + "] 결과: inTitle=" + inTitle + " expeditionOpen=" + expeditionOpen + " expMode=" + expMode
                + " 기록화면=" + HbSummary.IsVisible + " 카드=" + HbChoice.IsVisible + " runEndStep=" + ld.runEndStep + " expedition=" + ld.expedition + " finalSeen=" + ld.finalSeen);
            yield return Shot("R" + c + "_resume_" + names[c], 0.5f);
            // 기록 화면이면 넘겨서 보상 카드로 가는지
            if (HbSummary.IsVisible)
            {
                HbSummary.Hide(0f);
                state.Data.runEndStep = 2; state.Save(); OfferRunReward();
                yield return Shot("R" + c + "_resume_" + names[c] + "_next", 1.2f);
                GameLog.Write("이어하기 검수 [" + names[c] + "] 다음: 카드=" + HbChoice.IsVisible + " runEndStep=" + state.Data.runEndStep);
            }
        }
        HbUiShotsCloseOverlays();
        if (HbChoice.IsVisible) HbChoice.Hide();
    }

    // 6차 검수: 눈보라 — 맑은 하늘 비교, 처음 만난 눈보라 카드·띠, 두 번째 눈보라의 왼쪽 재해 줄 반짝임, 진행 중 안개(수평·바닥·하늘 4방향)
    IEnumerator AuditBlizzard()
    {
        var d = state.Data;
        ClearNova(); HbToast.ClearAll(); ResetHazard();
        probe.position = new Vector3(40f, SurfaceY(40f, 10f) + 0.5f, 10f);
        for (int k = 0; k < 4; k++) { yaw = k * 90f; pitch = -22f; yield return Shot("B0_clear_sky_y" + (k * 90).ToString("000"), 0.6f); }

        d.hazardSeen[1] = false;
        if (hazardSeenMemo != null) hazardSeenMemo[1] = false;
        hazardIntroShown[1] = false;
        yaw = 180f; pitch = 4f;
        hazardPhase = HazardPhase.Idle; hazardWait = 0.01f;
        yield return Shot("B1_first_card", 1.2f);
        HbFontAudit("B1_first_card");
        yield return Shot("B1_first_band", 4.0f);
        HbFontAudit("B1_first_band");
        ResetHazard(); ClearNova(); HbToast.ClearAll();
        yield return new WaitForSeconds(0.8f);

        d.hazardSeen[1] = true;
        if (hazardSeenMemo != null) hazardSeenMemo[1] = true;
        hazardPhase = HazardPhase.Idle; hazardWait = 0.01f;
        float[] pt = { 0.12f, 0.25f, 0.25f, 0.25f, 0.25f, 0.25f, 0.3f, 0.4f };
        for (int i = 0; i < pt.Length; i++) yield return Shot("B2_line_pulse_" + i, pt[i]);
        hazardT = 0.05f;   // 경고를 건너뛰고 진행으로
        yield return Shot("B3_active_t1", 1.2f);
        yield return Shot("B3_active_t5", 4.0f);
        HbFontAudit("B3_active_t5");
        yaw = 200f; pitch = 3f;
        yield return Shot("B4_fog_level", 0.6f);
        pitch = 28f;
        yield return Shot("B4_fog_ground", 0.6f);
        for (int k = 0; k < 4; k++) { yaw = k * 90f; pitch = -22f; yield return Shot("B4_fog_sky_y" + (k * 90).ToString("000"), 0.6f); }
        GameLog.Write("눈보라 검수: fogDensity=" + RenderSettings.fogDensity.ToString("0.000") + " 이동배율=" + HazardSpeedMul.ToString("0.00") + " 채굴배율=" + HazardMineMul.ToString("0.00"));
        ResetHazard(); ClearNova(); HbToast.ClearAll();
        yield return new WaitForSeconds(0.5f);
    }

    // 6차 검수: 하모니 잔해 — 2회차 세이브로 행성마다 잔해 위치, 스캔 신호(65m 밖), 곁 조사 안내, ??? 표기(기록 화면·연구 창·보관함)
    IEnumerator AuditHarmony()
    {
        var d = state.Data;
        HbUiShotsCloseOverlays(); ClearNova(); HbToast.ClearAll(); ResetHazard();
        int exp0 = d.expedition; bool fs0 = d.finalSeen;
        d.expedition = 2; d.finalSeen = false; d.harmonyLogs = 0; d.harmonyRunMask = 0; d.harmonySignalMask = 0;
        for (int p = 0; p < 4; p++)
        {
            EnterPlanet(p);
            UiShotsSettleForks(); ClearNova(); HbToast.ClearAll();
            yield return new WaitForSeconds(1.0f);
            if (harmonyRelic == null) { GameLog.Write("하모니 검수: 행성 " + p + " 잔해 없음"); continue; }
            Vector3 c = harmonyRelicBounds.center, ext = harmonyRelicBounds.extents;
            Vector3 dir = new Vector3(LandingX - c.x, 0f, -c.z);
            dir = dir.sqrMagnitude < 0.01f ? Vector3.forward : dir.normalized;
            GameLog.Write("하모니 검수 행성 " + p + ": 중심 " + c + " 크기 " + harmonyRelicBounds.size + " 바닥y " + harmonyRelicBounds.min.y.ToString("0.00") + " 지면y " + SurfaceY(c.x, c.z).ToString("0.00"));

            probe.position = new Vector3(LandingX, SurfaceY(LandingX, 0f) + 0.5f, 0f);
            UiShotsFace(c);
            yield return Shot("H" + p + "_a_before_scan_landing", 1.0f);

            Vector3 far = c + dir * 65f;
            probe.position = new Vector3(far.x, SurfaceY(far.x, far.z) + 0.5f, far.z);
            UiShotsFace(c);
            yield return new WaitForSeconds(0.6f);
            HarmonyScanTick(c, 9999f);
            yield return Shot("H" + p + "_b_signal_flash_65m", 0.25f);
            yield return Shot("H" + p + "_c_signal_65m", 2.0f);
            ClearNova(); HbToast.ClearAll();

            for (int s = 0; s < 2; s++)
            {
                Vector3 side = Quaternion.Euler(0f, s == 0 ? 70f : -110f, 0f) * dir;
                Vector3 m = c + side * (Mathf.Max(ext.x, ext.z) + 12f);
                probe.position = new Vector3(m.x, SurfaceY(m.x, m.z) + 0.5f, m.z);
                UiShotsFace(new Vector3(c.x, harmonyRelicBounds.min.y + 1f, c.z));
                yield return Shot("H" + p + "_d_close_" + (s == 0 ? "l" : "r"), 1.0f);
            }

            Vector3 n = c + dir * (Mathf.Abs(dir.x) * ext.x + Mathf.Abs(dir.z) * ext.z + 2.0f);
            probe.position = new Vector3(n.x, SurfaceY(n.x, n.z) + 0.5f, n.z);
            UiShotsFace(c);
            yield return Shot("H" + p + "_e_near_hint", 1.2f);
            HbFontAudit("H" + p + "_e_near_hint");
            GameLog.Write("하모니 검수 행성 " + p + ": 곁 조사 가능=" + HarmonyInteractReady() + " 간격=" + HarmonyRelicGap(probe.position).ToString("0.0") + "m 신호잡음=" + HarmonySignalCaughtOf(d, p));
        }

        // 기록 화면(??? 호 기록) · 연구 창 보관함 버튼 · 보관함
        {
            int run0 = d.runEndRun; int rh0 = d.runEndHarmony;
            d.runEndRun = 2; d.runEndHarmony = 0;
            ShowRunEnd();
            yield return Shot("H9_run_summary_unknown", 5.0f);
            HbFontAudit("H9_run_summary_unknown");
            HbSummary.Hide(0f);
            d.runEndRun = run0; d.runEndHarmony = rh0;
            yield return new WaitForSeconds(0.3f);
            HbUiShotsCloseOverlays();
            if (OpenResearchPanel())
            {
                yield return Shot("H9_research_unknown", 1.0f);
                HbFontAudit("H9_research_unknown");
                ShowHarmonyArchive();
                yield return Shot("H9_archive_unknown", 1.0f);
                if (HbSummary.IsVisible) HbSummary.Hide(0f);
                CloseExpeditionScreen();
            }
            else GameLog.Write("하모니 검수: 연구 창을 열지 못함");
        }
        d.expedition = exp0; d.finalSeen = fs0; d.harmonySignalMask = 0;
        ClearNova(); HbToast.ClearAll();
        yield return new WaitForSeconds(0.5f);
    }

    // 6차 검수: 엔딩 — 노바 마지막 대사 4조각(검은 화면 위 희미한 지구 그림), 마지막 줄 어두워짐, 크레딧 진입
    IEnumerator AuditEnding()
    {
        HbUiShotsCloseOverlays();
        HbTutorial.Stop();
        ClearNova(); HbToast.ClearAll();
        if (HbSummary.IsVisible) HbSummary.Hide(0f);
        if (HbChoice.IsVisible) HbChoice.Hide();
        yield return new WaitForSeconds(0.5f);
        hud.SetActive(false);
        yield return Fade(0f, 1f, 0.6f);
        StartCoroutine(NovaFarewell());
        string last = null; int idx = 0; float guard = 0f;
        while (guard < 60f && idx < 4)
        {
            guard += Time.unscaledDeltaTime;
            if (novaCur != null && !ReferenceEquals(novaCur, last))
            {
                last = novaCur;
                float need = novaCur.Length / NovaCharsPerSec + 0.4f, wt = 0f;
                while (novaCur != null && ReferenceEquals(novaCur, last) && novaT < need && wt < 8f) { wt += Time.unscaledDeltaTime; yield return null; }
                GameLog.Write("엔딩 검수: 조각 " + idx + " \"" + last + "\" 지구 그림 알파=" + (farewellBackdrop != null ? farewellBackdrop.color.a.ToString("0.00") : "없음"));
                yield return Shot("E" + idx + "_farewell", 0f);
                idx++;
            }
            yield return null;
        }
        yield return Shot("E4_farewell_last_dim", 4.0f);
        float g2 = 0f;
        while (farewellBackdrop != null && g2 < 30f) { g2 += Time.unscaledDeltaTime; yield return null; }
        HideNova();
        StartCoroutine(CreditsRoll());
        yield return Shot("E5_credits_a", 2.5f);
        yield return Shot("E5_credits_b", 6.0f);
    }

#if UNITY_EDITOR
    // 검수용 개발 빌드를 다른 폴더에 만든다 (Build\HOMEBOUND.exe가 실행 중이라 잠겨 있을 때).
    //   Unity.exe -batchmode -quit -projectPath . -executeMethod GameManager.AuditBuild -auditOut <폴더>\HOMEBOUND.exe
    public static void AuditBuild()
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-auditOut");
        string outExe = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Build_audit/HOMEBOUND.exe";
        var report = UnityEditor.BuildPipeline.BuildPlayer(new UnityEditor.BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Main.unity" },
            locationPathName = outExe,
            target = UnityEditor.BuildTarget.StandaloneWindows64,
            options = UnityEditor.BuildOptions.Development,
        });
        Debug.Log("[AuditBuild] 결과: " + report.summary.result + " (" + report.summary.totalErrors + " errors) → " + outExe);
        UnityEditor.EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }
#endif

    // 카메라가 한 지점을 보게 한다 (캡처용)
    void UiShotsFace(Vector3 at)
    {
        Vector3 to = at - (probe.position + Vector3.up * EyeHeight);
        if (to.sqrMagnitude < 0.01f) return;
        yaw = Mathf.Repeat(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 360f);
        pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(to.normalized.y, -1f, 1f)) * Mathf.Rad2Deg, -80f, 80f);
    }

    // 키트 화면이 남아 있으면 모두 닫는다
    void HbUiShotsCloseOverlays()
    {
        if (HbSettings.IsVisible) HbSettings.Hide();   // 조작 키 바꾸기 화면도 함께 닫힌다
        if (paused) ResumeGame();
        if (HbPause.IsVisible) HbPause.Hide();
        if (upPanelOpen) OpenUpgradePanel(false);
    }
}

// 연출 검수: 이륙 장면 연속 프레임(먼지 방식 1 = 3D 먼지, 0 = 빛만) × 암석·얼음·용암, 노바 마지막 대사의 3D 지구, 크레딧의 3D 행성.
// 개발 빌드를 -liftshots 로 켠다 (-uishots 없이). 찍은 그림은 -liftOut <폴더>, 없으면 Screenshots/lift.
//   HOMEBOUND.exe -liftshots -liftOut <폴더> -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
// 이륙은 Time.captureDeltaTime(1/30초)으로 시간을 고정해 4프레임(0.13초)마다 찍는다: 컴퓨터가 느려도 같은 순간이 찍힌다
public partial class GameManager
{
    static bool LiftShotsRequested() => Debug.isDebugBuild && !Application.isEditor && Array.IndexOf(Environment.GetCommandLineArgs(), "-liftshots") >= 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void LiftShotsPreBoot()
    {
        if (!LiftShotsRequested()) return;
        GameState.SaveDirOverride = Path.Combine(Application.temporaryCachePath, "liftshots_save");
        if (Directory.Exists(GameState.SaveDirOverride)) Directory.Delete(GameState.SaveDirOverride, true);
        Directory.CreateDirectory(GameState.SaveDirOverride);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void LiftShotsBoot()
    {
        if (!LiftShotsRequested() || Hb == null) return;
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-liftOut");
        Hb.uiShotDir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Screenshots", "lift"));
        Directory.CreateDirectory(Hb.uiShotDir);
        Application.runInBackground = true;   // 다른 창이 앞에 와도 멈추지 않게 (캡처 도중 창 포커스를 잃으면 게임이 멈춰 캡처가 끊겼다)
        Hb.StartCoroutine(Hb.LiftShotsRun());
    }

    IEnumerator LiftShotsRun()
    {
        float waited = 0f;
        while (!worldReady && waited < 120f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(3f);
        GameState.Slot = 1;
        state.ResetData();
        var d = state.Data;
        d.tutorialVer = 1; d.tutorialStep = TutorialDone;
        d.keyGuideShown = true; d.hopHintShown = true;
        d.levels[(int)Balance.Up.BaseEvolve] = 3;
        ResetRunSession();
        EnterPlanet(0);
        StartGame();
        HbGameLoaded();
        UiShotsSettleForks();
        yield return new WaitForSeconds(1.5f);
        ClearNova();

        // -liftmodes 10 (찍을 먼지 방식 순서), -liftplanets 013, -liftnoend (엔딩 장면 빼기), -liftonlyend (이륙 빼기)
        var la = Environment.GetCommandLineArgs();
        string ArgOf(string key, string def) { int ix = Array.IndexOf(la, key); return ix >= 0 && ix + 1 < la.Length ? la[ix + 1] : def; }
        bool onlyEnd = Array.IndexOf(la, "-liftonlyend") >= 0, noEnd = Array.IndexOf(la, "-liftnoend") >= 0;
        var planets = new System.Collections.Generic.List<int>();
        foreach (char ch in ArgOf("-liftplanets", "013")) if (ch >= '0' && ch <= '3') planets.Add(ch - '0');
        var modes = new System.Collections.Generic.List<int>();
        foreach (char ch in ArgOf("-liftmodes", "10")) if (ch == '0' || ch == '1') modes.Add(ch - '0');
        if (onlyEnd) modes.Clear();
        StartCoroutine(LiftShotsHeartbeat());
        int mode0 = TravelDustMode;
        foreach (int mode in modes)
        {
            TravelDustMode = mode;
            foreach (int p in planets)
            {
                state.AddCargo(Balance.Planets[p].ore, Balance.BaseBuildCost);
                EnterPlanet(p);
                state.TryBuildBase(p);
                RefreshBase();
                UiShotsSettleForks();
                ClearNova(); HbToast.ClearAll(); ResetHazard();
                yield return new WaitForSeconds(1.5f);
                ClearNova(); HbToast.ClearAll(); ResetHazard();
                if (parkedProbe == null) { GameLog.Write("이륙 검수: 행성 " + p + " 세워 둔 탐사선 없음"); continue; }
                // 플레이어가 탐사선 곁(겉모습 가장자리에서 2.5m)에 서서 출발한다
                Bounds pb = RendererBounds(parkedProbe);
                Vector3 pp = pb.center;
                float px = pp.x + pb.extents.x + 2.5f;
                probe.position = new Vector3(px, SurfaceY(px, pp.z) + 0.5f, pp.z);
                UiShotsFace(pp + Vector3.up * 1.5f);
                yield return new WaitForSeconds(0.6f);
                HbVisitedReset();   // 처음 가는 행성 길이(TravelLiftFirst)로
                int dest = p == 0 ? 1 : p == 1 ? 3 : 0;
                Time.captureDeltaTime = 1f / 30f;
                StartCoroutine(TravelTo(dest));
                for (int f = 0; f <= 48; f++)
                {
                    yield return new WaitForEndOfFrame();
                    if (f % 4 == 0)
                    {
                        ScreenCapture.CaptureScreenshot(Path.Combine(uiShotDir, "L" + mode + "_P" + p + "_f" + f.ToString("00") + ".png"));
                        GameLog.Write("이륙 검수: 방식 " + mode + " 행성 " + p + " 프레임 " + f);
                    }
                    yield return null;
                }
                Time.captureDeltaTime = 0f;
                float wt = 0f;
                while (traveling && wt < 30f) { wt += Time.deltaTime; yield return null; }
                yield return new WaitForSeconds(1.0f);
            }
        }
        TravelDustMode = mode0;
        if (noEnd) { Application.Quit(); yield break; }

        // 노바 마지막 대사 뒤 3D 지구 (중간에 끊어 정리 경로도 본다)
        HbUiShotsCloseOverlays();
        HbTutorial.Stop();
        ClearNova(); HbToast.ClearAll();
        if (HbSummary.IsVisible) HbSummary.Hide(0f);
        if (HbChoice.IsVisible) HbChoice.Hide();
        yield return new WaitForSeconds(0.5f);
        hud.SetActive(false);
        EnsureTravelUI();   // 검은 화면(fadeImage)은 첫 비행 때 만들어진다: 비행 없이 바로 온 경우에도 있게
        yield return Fade(0f, 1f, 0.6f);
        var fw = StartCoroutine(NovaFarewell());
        yield return new WaitForSecondsRealtime(4f);
        yield return Shot("F0_farewell_earth_4s", 0f);
        GameLog.Write("엔딩 검수: 검은 화면 알파=" + (fadeImage != null ? fadeImage.color.a.ToString("0.00") + " 보임=" + fadeImage.isActiveAndEnabled : "없음")
            + " 지구 그림=" + (farewellBackdrop != null ? "알파 " + farewellBackdrop.color.a.ToString("0.00") + " 텍스처 " + (farewellBackdrop.texture != null) + " 보임 " + farewellBackdrop.isActiveAndEnabled + " 크기 " + farewellBackdrop.rectTransform.rect.size : "없음")
            + " 지구 모델=" + (creditEarthTask == null ? "안 읽음" : creditEarthTask.IsCompleted ? (creditEarthTask.Result != null ? "있음" : "실패") : "읽는 중"));
        yield return new WaitForSecondsRealtime(5f);
        yield return Shot("F1_farewell_earth_9s", 0f);
        StopCoroutine(fw);
        ClearFarewellBackdrop();
        HideNova();
        yield return null; yield return null;
        GameLog.Write("엔딩 검수: 대사 끊은 뒤 남은 3D 행성 " + CountCreditOrbRoots());

        // 크레딧: 1.5초마다 (장이 바뀌며 겹치는 순간에 같은 행성이 둘로 보이지 않는지)
        StartCoroutine(CreditsRoll());
        for (int k = 0; k < 18; k++) yield return Shot("C" + k.ToString("00") + "_credits_" + (k * 1.5f + 1.5f).ToString("00.0") + "s", 1.5f);
        float cw = 0f;
        while (GameObject.Find("CreditsCanvas") != null && cw < 40f) { cw += Time.unscaledDeltaTime; yield return null; }
        yield return null; yield return null;
        GameLog.Write("엔딩 검수: 크레딧 끝난 뒤 남은 3D 행성 " + CountCreditOrbRoots());
        ReleaseCreditEarth();
        yield return new WaitForSeconds(0.5f);
        Application.Quit();
    }

    // 멈춤 진단: 5초마다 살아 있다고 적는다 (게임 전체가 멈췄는지, 캡처 순서만 멈췄는지 가른다)
    IEnumerator LiftShotsHeartbeat()
    {
        while (true)
        {
            yield return new WaitForSecondsRealtime(5f);
            GameLog.Write("이륙 검수 살아 있음: 행성 " + planetIndex + " traveling=" + traveling + " 시간 " + Time.realtimeSinceStartup.ToString("0"));
        }
    }

    static int CountCreditOrbRoots()
    {
        int n = 0;
        foreach (var c in FindObjectsByType<Camera>(FindObjectsInactive.Include)) if (c != null && c.name == "CreditOrbCam") n++;
        return n;
    }
}

// 환경 검수: 행성 4곳(착륙 시야·지평선 4방향·스캔한 광물 빛 기둥·기지), 미지의 행성, 지구 도착, 타이틀 배경.
// 안개·조명 값을 바꾼 뒤 전후를 비교하려고 쓴다. 개발 빌드를 -envshots 로 켠다 (-uishots 없이).
//   HOMEBOUND.exe -envshots -envOut <폴더> -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
public partial class GameManager
{
    static bool EnvShotsRequested() => Debug.isDebugBuild && !Application.isEditor && Array.IndexOf(Environment.GetCommandLineArgs(), "-envshots") >= 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void EnvShotsPreBoot()
    {
        if (!EnvShotsRequested()) return;
        GameState.SaveDirOverride = Path.Combine(Application.temporaryCachePath, "envshots_save");
        if (Directory.Exists(GameState.SaveDirOverride)) Directory.Delete(GameState.SaveDirOverride, true);
        Directory.CreateDirectory(GameState.SaveDirOverride);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void EnvShotsBoot()
    {
        if (!EnvShotsRequested() || Hb == null) return;
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-envOut");
        Hb.uiShotDir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Screenshots", "env"));
        Directory.CreateDirectory(Hb.uiShotDir);
        Hb.StartCoroutine(Hb.EnvShotsRun());
    }

    IEnumerator EnvShotsRun()
    {
        float waited = 0f;
        while (!worldReady && waited < 120f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(3f);
        yield return Shot("T0_title", 0.5f);

        GameState.Slot = 1;
        state.ResetData();
        var d = state.Data;
        d.tutorialVer = 1; d.tutorialStep = TutorialDone;
        d.keyGuideShown = true; d.hopHintShown = true;
        d.levels[(int)Balance.Up.BaseEvolve] = 3;
        ResetRunSession();
        EnterPlanet(0);
        StartGame();
        HbGameLoaded();
        UiShotsSettleForks();
        yield return new WaitForSeconds(1.5f);

        for (int p = 0; p < Balance.Planets.Length; p++)
        {
            state.AddCargo(Balance.Planets[p].ore, Balance.BaseBuildCost);
            EnterPlanet(p);
            state.TryBuildBase(p);
            RefreshBase();
            UiShotsSettleForks();
            ClearNova(); HbToast.ClearAll(); ResetHazard();
            yield return new WaitForSeconds(1.5f);
            ClearNova(); HbToast.ClearAll(); ResetHazard();
            GameLog.Write("환경 검수 행성 " + p + ": fog=" + RenderSettings.fog + " " + RenderSettings.fogMode + " 농도=" + RenderSettings.fogDensity.ToString("0.0000")
                + " 색=" + RenderSettings.fogColor + " 해=" + (sun != null ? sun.intensity.ToString("0.00") : "-"));

            // 1) 기지 쪽 수평 시야 (검수 P*_ground_level과 같은 자리)
            probe.position = new Vector3(30f, SurfaceY(30f, 25f) + 0.5f, 25f);
            yaw = 200f; pitch = 3f;
            yield return Shot("V" + p + "_a_base_level", 0.8f);
            // 2) 지평선·하늘 4방향 (조금 올려다본다)
            probe.position = new Vector3(40f, SurfaceY(40f, 10f) + 0.5f, 10f);
            for (int k = 0; k < 4; k++) { yaw = k * 90f; pitch = -6f; yield return Shot("V" + p + "_b_horizon_y" + (k * 90).ToString("000"), 0.5f); }
            // 3) 스캔한 광물: 반경 90m 안 광물을 모두 드러내고 먼 쪽을 본다 (빛 기둥이 안개에 묻히지 않는지)
            int shown = 0;
            foreach (var dep in deposits)
            {
                if (dep.t == null || dep.scanned) continue;
                if (Dist(dep.pos, probe.position) > 90f) continue;
                dep.scanned = true; state.MarkScanned(dep.index); ShowDeposit(dep, true); dep.revealT = -1f; shown++;
            }
            GameLog.Write("환경 검수 행성 " + p + ": 드러낸 광물 " + shown);
            yaw = 270f; pitch = 4f;
            yield return Shot("V" + p + "_c_ore_beams_w", 1.0f);
            yaw = 90f;
            yield return Shot("V" + p + "_c_ore_beams_e", 0.5f);
            // 4) 기지를 가까이서 (모델 밝기·그림자)
            probe.position = new Vector3(14f, SurfaceY(14f, 9f) + 0.5f, 9f);
            UiShotsFace(new Vector3(BaseOrigin.x, SurfaceY(BaseOrigin.x, BaseOrigin.z) + 3f, BaseOrigin.z));
            yield return Shot("V" + p + "_d_base_close", 0.6f);
        }

        // 지구 도착 (귀환 비행 끝 지구 앞). 비행이 끝나면 첫 행성으로 돌아온다
        {
            ClearNova(); HbToast.ClearAll(); ResetHazard();
            var earthTask = LoadGlbTemplate("Models/planet_earth.glb", 40f);
            yield return new WaitUntil(() => earthTask.IsCompleted);
            var earth = earthTask.IsFaulted ? null : earthTask.Result;
            FixEarthMaterials(earth);
            StartCoroutine(TravelTo(0, "지구로 귀환", earth, EarthArriveHold, "환경 검수: 지구 도착"));
            yield return null;
            float tw = 0f; int n = 0;
            while (traveling && tw < 60f && n < 12)
            {
                yield return new WaitForSeconds(2.5f);
                tw += 2.5f;
                if (traveling) yield return Shot("W" + (n++).ToString("00") + "_earth_" + ((int)tw) + "s", 0f);
            }
            float tw2 = 0f;
            while (traveling && tw2 < 40f) { tw2 += Time.deltaTime; yield return null; }
            if (earth != null) Destroy(earth);
            yield return new WaitForSeconds(1.5f);
        }

        // 미지의 행성
        StartCoroutine(UnknownPlanetStage());
        waited = 0f;
        while (unknownWreck == null && waited < 60f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(7f);
        GameLog.Write("환경 검수 미지의 행성: fog=" + RenderSettings.fog + " " + RenderSettings.fogMode + " " + RenderSettings.fogStartDistance + "~" + RenderSettings.fogEndDistance + " 색=" + RenderSettings.fogColor);
        yield return Shot("U0_firstperson", 0f);
        float y0 = yaw;
        for (int k = 1; k < 4; k++) { yaw = y0 + k * 90f; pitch = -4f; yield return Shot("U" + k + "_yaw" + (k * 90), 0.4f); }
        GameLog.Write("환경 검수 끝 (미지의 행성 무대는 그대로 두고 끈다)");
        yield return new WaitForSeconds(0.5f);
        Application.Quit();
    }
}

// ---------- 용암 분출 연속 프레임 (개발 빌드 전용, 재해 담당이 덧붙임) ----------
//   HOMEBOUND.exe -lavashots -screen-width 1600 -screen-height 900 -screen-fullscreen 0
//   → <실행 파일 폴더>\..\Screenshots\lava\L*.png. -uishots 없이 따로 켠다 (UiShotsBoot는 건드리지 않는다)
public partial class GameManager
{
    static bool LavaShotsRequested()
        => Debug.isDebugBuild && !Application.isEditor && Array.IndexOf(Environment.GetCommandLineArgs(), "-lavashots") >= 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void LavaShotsPreBoot()
    {
        if (!LavaShotsRequested()) return;
        GameState.SaveDirOverride = Path.Combine(Application.temporaryCachePath, "lavashots_save");   // 실제 세이브를 건드리지 않는다
        if (Directory.Exists(GameState.SaveDirOverride)) Directory.Delete(GameState.SaveDirOverride, true);
        Directory.CreateDirectory(GameState.SaveDirOverride);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void LavaShotsBoot()
    {
        if (!LavaShotsRequested()) return;
        var gm = FindAnyObjectByType<GameManager>();
        if (gm == null) return;
        gm.uiShotDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Screenshots", "lava"));
        Directory.CreateDirectory(gm.uiShotDir);
        gm.StartCoroutine(gm.LavaShotsRun());
    }

    IEnumerator LavaShotsRun()
    {
        float waited = 0f;
        while (!worldReady && waited < 120f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(2f);
        GameState.Slot = 1;
        state.ResetData();
        var d = state.Data;
        d.tutorialVer = 1; d.tutorialStep = 6;
        d.keyGuideShown = true; d.hopHintShown = true;
        for (int k = 0; k < d.hazardSeen.Length; k++) d.hazardSeen[k] = true;
        ResetRunSession();
        EnterPlanet(3);
        StartGame();
        HbGameLoaded();
        yield return new WaitForSeconds(3f);
        ClearNova();
        HbToast.ClearAll();
        hazardPhase = HazardPhase.Idle; hazardWait = 9999f;
        probe.position = new Vector3(40f, SurfaceY(40f, 10f) + 0.5f, 10f);
        yaw = 180f; pitch = 8f;
        yield return new WaitForSeconds(1f);

        // 두 번: 정면 낮은 시선 / 조금 내려다보는 시선. 원 3개 (6·9·12m 앞), 경고 2.5초 → 분출 → 식음
        for (int pass = 0; pass < 2; pass++)
        {
            pitch = pass == 0 ? 6f : 22f;
            yield return null;
            Vector3 fwd = cam.transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            hazardPhase = HazardPhase.Active; hazardT = 30f; hazardSpawnT = 9999f;
            Time.captureFramerate = 30;
            for (int i = 0; i < 3; i++)
            {
                Vector3 at = probe.position + fwd * (6f + 3f * i) + side * (i - 1) * 3.5f;
                at.y = SurfaceY(at.x, at.z);
                SpawnStrike(at, 1);
            }
            float[] marks = { 0.5f, 1.4f, 2.2f, 2.6f, 2.75f, 3.0f, 3.4f, 4.0f, 5.0f, 6.5f };
            float t = 0f;
            foreach (var m in marks)
            {
                while (t < m) { hazardSpawnT = 9999f; t += 1f / 30f; yield return null; }
                yield return new WaitForEndOfFrame();
                string name = "L" + pass + "_t" + Mathf.RoundToInt(m * 100f).ToString("000");
                ScreenCapture.CaptureScreenshot(Path.Combine(uiShotDir, name + ".png"));
                GameLog.Write("화면 캡처: " + name);
            }
            Time.captureFramerate = 0;
            ResetHazard();
            hazardWait = 9999f;
            yield return new WaitForSeconds(2f);
        }
        GameLog.Write("용암 분출 프레임 끝");
        yield return new WaitForSeconds(1f);
        Application.Quit();
    }
}
