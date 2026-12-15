using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): 타이틀·일시정지 메뉴, 타이틀로 돌아가기, 종료, 조작법 패널
public partial class GameManager
{
    // ---------- 타이틀 / 일시정지 메뉴 ----------

    void BuildMenus(Transform canvas)
    {
        hud.SetActive(false);

        // 타이틀 화면: 시작 전에는 게임이 돌지 않는다. 배치는 TitleScreen.cs (왼쪽 로고·세로 메뉴, 오른쪽 장면, 로딩 화면)
        var menu = BuildTitleLayout(canvas);
        loadFill = null;
        startBtn = MakeMenuButton(menu, "처음부터", () => OpenSlotPicker(SlotMode.NewGame), out startLabel);
        continueBtn = MakeMenuButton(menu, "이어하기", () => OpenSlotPicker(SlotMode.Continue), out _);
        MakeMenuButton(menu, "설정", OpenSettingsPanel, out _);
        MakeMenuButton(menu, "종료", QuitGame, out _);
        loadLabel = startLabel;

        // 일시정지 메뉴 (Esc)
        pausePanel = MakeScreen(canvas, new Color(0f, 0f, 0f, 0.55f));
        var pauseBox = MakeBox(pausePanel.transform, new Vector2(460, 480));
        MakeLabel(pauseBox, "<b>일시정지</b>", 44, 70);
        pauseFirstBtn = MakeMenuButton(pauseBox, "계속하기", ResumeGame, out _);
        MakeMenuButton(pauseBox, "저장하고 종료하기", () => OpenSlotPicker(SlotMode.Save), out _);
        MakeMenuButton(pauseBox, "설정", OpenSettingsPanel, out _);
        MakeMenuButton(pauseBox, "종료", QuitGame, out _);
        pausePanel.SetActive(false);
        BuildSlotPanel(canvas);

        // 조작법: 시작 직후 중앙 상단에 잠깐 보이고, 일시정지 때는 구석에 보인다 (마지막에 만들어 가장 위에 그린다)
        controlsPanel = new GameObject("Controls", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        controlsPanel.transform.SetParent(canvas, false);
        var cImg = controlsPanel.GetComponent<Image>();
        cImg.color = new Color(0.02f, 0.04f, 0.08f, 0.75f);
        ApplyUiFrame(cImg, "Art/UI/ui_hud_frame_fit.png", UiFrameBorder);
        cImg.raycastTarget = false;
        controlsGroup = controlsPanel.GetComponent<CanvasGroup>();
        controlsGroup.blocksRaycasts = false;
        controlsGroup.interactable = false;
        hintText = MakeText(controlsPanel.transform, 17, TextAnchor.MiddleLeft);
        hintText.text = string.Join("\n", ControlsLeft);
        hintText.lineSpacing = 1.12f;
        hintText.horizontalOverflow = HorizontalWrapMode.Overflow;   // 줄이 접히면 다섯 줄 칸이 무너진다
        var hintRight = MakeText(controlsPanel.transform, 17, TextAnchor.MiddleLeft);
        hintRight.text = string.Join("\n", ControlsRight);
        hintRight.lineSpacing = 1.12f;
        hintRight.horizontalOverflow = HorizontalWrapMode.Overflow;
        // 두 열의 실제 글 너비로 칸 너비를 정한다 (고정 너비일 때는 오른쪽이 크게 비어 글이 왼쪽으로 쏠려 보였다)
        float lw = Mathf.Ceil(hintText.preferredWidth) + 8f, rw = Mathf.Ceil(hintRight.preferredWidth) + 8f;
        controlsW = Mathf.Max(640f, ControlsPad * 2f + lw + ControlsGap + rw);
        float colX = (controlsW - (lw + ControlsGap + rw)) * 0.5f;   // 최소 너비보다 좁으면 가운데로 모은다
        Place(hintText.rectTransform, new Vector2(colX, 0), new Vector2(lw, 176), new Vector2(0, 0.5f));
        Place(hintRight.rectTransform, new Vector2(colX + lw + ControlsGap, 0), new Vector2(rw, 176), new Vector2(0, 0.5f));
        LayoutControls();
        controlsPanel.SetActive(false);
    }

    void UpdateTitle()
    {
        UpdateLoadingAndTitleArt();
        float p = loadTotal > 0 ? Mathf.Clamp01((float)loadDone / loadTotal) : 0f;
        if (loadFill != null) loadFill.rectTransform.anchorMax = new Vector2(p, 1f);
        loadLabel.text = worldReady ? "처음부터" : "불러오는 중... " + Mathf.RoundToInt(p * 100f) + "%";
        startBtn.interactable = worldReady;
        continueBtn.interactable = worldReady;
        // 키보드로도 메뉴를 고를 수 있게: 선택된 버튼이 없으면 '처음부터'를 고른다 (↑↓ + Enter). 칸 선택 화면이 열려 있으면 건드리지 않는다.
        // 칸 선택 창이 없으면 키트 타이틀 메뉴가 입력을 받는다
        if (worldReady && slotMode != SlotMode.None && slotBtns != null && slotBtns.Length > 0) EnsureSelected(slotBtns[0]);   // 칸 선택 창 안에서 선택을 잃지 않게
    }

    Button pauseFirstBtn;

    static void EnsureSelected(Button b)
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es == null || b == null) return;
        var cur = es.currentSelectedGameObject;
        if (cur == null || !cur.activeInHierarchy) es.SetSelectedGameObject(b.gameObject);
    }

    // 메뉴 버튼을 Enter·스페이스로 누른 프레임: 같은 키가 기지 강화 구매로 한 번 더 먹지 않게 그 프레임은 강화 입력을 건너뛴다
    int uiConsumedFrame = -1;

    void StartGame()
    {
        if (!worldReady) return;
        inTitle = false;
        uiConsumedFrame = Time.frameCount;
        StopTitleMusic();
        PreloadShardModels();   // 이미 불렀으면 아무 일도 하지 않는다
        paused = false;
        Sfx.SetPaused(false);   // 일시정지 → 저장하고 타이틀 → 이어하기로 오면 소리가 일시정지 상태(작은 음량, 배경음 멈춤)로 남아 있었다
        titlePanel.SetActive(false);
        HbTitleHide();   // 새 UI: 키트 타이틀 메뉴가 남아 있으면 내린다
        pausePanel.SetActive(false);
        hud.SetActive(true);
        Cursor.lockState = CursorLockMode.Locked;   // FPS 시점: 커서를 화면 가운데에 잠근다
        Cursor.visible = false;
    }

    void TogglePause()
    {
        if (paused) ResumeGame();
        else PauseGame();
    }

    void PauseGame()
    {
        paused = true;
        Sfx.SetPaused(true);
        hud.SetActive(false);
        HbPauseShow();   // 키트 일시정지 화면 (조작법 표 포함, HbMenus.cs)
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void ResumeGame()
    {
        CloseSlotPanel();
        CloseSettingsPanel();
        HbPauseHide();   // 새 UI: 키트 일시정지·설정 화면을 내린다
        paused = false;
        uiConsumedFrame = Time.frameCount;
        Sfx.SetPaused(false);
        pausePanel.SetActive(false);
        hud.SetActive(true);
        controlsPanel.SetActive(false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void ReturnToTitle()
    {
        endingFlight = false;
        Sfx.StopAmbience();
        CancelDrone();   // 나르던 화물을 이 세이브에 넣고 저장한다 (다음에 불러온 칸으로 들어가지 않게)
        state.Save();
        HbPauseHide();   // 새 UI: 키트 일시정지·설정 화면이 남아 있으면 내린다
        CloseKitModals();   // 갈림길·오프라인 보상·회차 결과 화면이 떠 있으면 고르지 않고 닫는다 (다음 이어하기에서 다시 뜬다)
        // 연구·출발 창 상태도 비운다: 남아 있으면 다음에 불러온 게임에서 창 없이 expeditionOpen만 켜져 Update가 막혔다.
        // 회차 끝 단계(runEndStep)는 세이브에 있으므로 다음 이어하기가 그 자리부터 다시 띄운다 (Prestige.ResumeRunEnd)
        expeditionOpen = false;
        if (expeditionPanel != null) expeditionPanel.SetActive(false);
        expMode = ExpMode.Depart;
        runEndResuming = false;
        resumeAway = -1;
        paused = false;
        Sfx.SetPaused(false);
        inTitle = true;
        StartTitleMusic();
        ClearNova();
        ClearBigNotices();   // 기다리던 가운데 안내가 다음에 불러온 게임에서 뒤늦게 뜨지 않게 (Tutorial.cs 대기열)
        ResetLook();   // 시선·흔들림·돌아보기 연출을 비운다 (다음 판에 이어지지 않게, GameManager.Input.cs)
        pausePanel.SetActive(false);
        hud.SetActive(false);
        controlsPanel.SetActive(false);
        titlePanel.SetActive(true);
        ClearFade();   // 엔딩이 검은 화면으로 끝난 뒤 타이틀로 올 때
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void QuitGame()
    {
        GameLog.Write("'종료' 버튼으로 종료 요청");
        GameLog.QuitReason = "'종료' 버튼";
        state.Save();
        Application.Quit();
    }

    // 조작법 패널: 일시정지(Esc) 중에만 화면 아래쪽에 보인다. 플레이 중에는 보이지 않는다.
    void UpdateControls(float dt)
    {
        controlsPanel.SetActive(false);   // 조작법 표는 키트 일시정지 화면에 있다
        if (!paused) return;
        // 칸 선택 창이 열려 있으면(일시정지 창은 숨김) 그 창 안에서 선택을 지킨다. 아니면 키트 일시정지 화면이 입력을 받는다
        if (slotMode != SlotMode.None && slotBtns != null && slotBtns.Length > 0) EnsureSelected(slotBtns[0]);
    }

    const float ControlsPad = 48f, ControlsGap = 96f;   // 조작 안내 칸 안쪽 여백, 두 열 사이 간격
    float controlsW = 1000f;                            // BuildMenus에서 글 너비로 다시 정한다

    void LayoutControls()
    {
        Place(controlsPanel.GetComponent<RectTransform>(), new Vector2(0, 24), new Vector2(controlsW, 200), new Vector2(0.5f, 0));
    }
}
