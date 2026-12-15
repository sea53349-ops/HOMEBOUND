using UnityEngine;
using UnityEngine.UI;

// 세이브 칸 선택: 타이틀의 [처음부터] [이어하기], 일시정지의 [저장하고 종료하기]가 같은 칸 선택 화면을 쓴다.
public partial class GameManager
{
    enum SlotMode { None, NewGame, Continue, Save }

    SlotMode slotMode = SlotMode.None;   // 지금 칸 선택 화면이 무슨 일을 하는지
    GameObject slotPanel;
    Text slotTitleText;
    Text slotHintText;
    Button[] slotBtns;
    Text[] slotBtnTexts;
    int pendingSlot = -1;                // 덮어쓰기 확인을 기다리는 칸 (한 번 더 누르면 덮어쓴다)
    bool slotHidPause;                   // 칸 선택 창을 여느라 일시정지 창을 숨겼다
    Button continueBtn;                  // 타이틀의 [이어하기]

    void BuildSlotPanel(Transform canvas)
    {
        slotPanel = MakeScreen(canvas, new Color(0f, 0f, 0f, 0.6f));
        var box = MakeBox(slotPanel.transform, new Vector2(560, 520));
        slotTitleText = MakeLabel(box, "<b>세이브 선택</b>", 40, 60);

        slotBtns = new Button[GameState.SlotCount];
        slotBtnTexts = new Text[GameState.SlotCount];
        for (int i = 0; i < GameState.SlotCount; i++)
        {
            int slot = i + 1;
            var btn = MakeButton(box, out slotBtnTexts[i], 96, 24, TextAnchor.MiddleCenter);
            var cb = btn.colors;
            cb.selectedColor = new Color(1f, 0.8f, 0.4f, 1f);
            cb.highlightedColor = new Color(0.85f, 0.92f, 1f, 1f);
            btn.colors = cb;
            var nav = btn.navigation;
            nav.mode = Navigation.Mode.Vertical;
            btn.navigation = nav;
            btn.onClick.AddListener(() => { Sfx.Play("ui_confirm"); OnSlotChosen(slot); });
            slotBtns[i] = btn;
        }

        slotHintText = MakeLabel(box, "", 18, 56);
        slotHintText.color = new Color(0.78f, 0.84f, 0.9f);
        MakeMenuButton(box, "뒤로", CloseSlotPanel, out _);
        slotPanel.SetActive(false);
    }

    // 칸 선택 화면을 연다. mode에 따라 제목과 동작이 정해진다.
    void OpenSlotPicker(SlotMode mode)
    {
        slotMode = mode;
        pendingSlot = -1;
        slotOpenFrame = Time.frameCount;
        slotSwallowClick = Input.GetMouseButton(0);
        slotTitleText.text = mode == SlotMode.NewGame ? "<b>처음부터 - 시작할 칸</b>"
                           : mode == SlotMode.Continue ? "<b>이어하기 - 불러올 칸</b>"
                           : "<b>저장하고 종료하기 - 저장할 칸</b>";
        slotHintText.text = mode == SlotMode.Continue ? "비어 있는 칸은 고를 수 없습니다" : "이미 세이브가 있는 칸은 한 번 더 눌러야 덮어씁니다";
        RefreshSlotButtons();
        // 일시정지 창이 반투명한 칸 선택 창 뒤로 비쳐 글자가 겹쳐 보였다: 칸을 고르는 동안 숨긴다 (닫으면 다시 보인다)
        if (pausePanel != null && pausePanel.activeSelf) { pausePanel.SetActive(false); slotHidPause = true; }
        slotPanel.SetActive(true);
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null && slotBtns.Length > 0) es.SetSelectedGameObject(slotBtns[0].gameObject);
    }

    void RefreshSlotButtons()
    {
        for (int i = 0; i < slotBtns.Length; i++)
        {
            int slot = i + 1;
            bool has = GameState.SlotHasData(slot);
            slotBtnTexts[i].text = "세이브 " + slot + "\n" + (pendingSlot == slot ? "<color=#ffb36b>한 번 더 누르면 덮어씁니다</color>" : GameState.SlotSummary(slot));
            slotBtns[i].interactable = slotMode != SlotMode.Continue || has;
        }
    }

    void CloseSlotPanel()
    {
        if (slotPanel == null) return;
        slotPanel.SetActive(false);
        slotMode = SlotMode.None;
        pendingSlot = -1;
        if (slotHidPause)
        {
            slotHidPause = false;
            if (paused && pausePanel != null)
            {
                pausePanel.SetActive(true);
                var es = UnityEngine.EventSystems.EventSystem.current;
                if (es != null && pauseFirstBtn != null) es.SetSelectedGameObject(pauseFirstBtn.gameObject);
            }
        }
    }

    // 새 UI의 키트 메뉴(타이틀·일시정지)는 키나 마우스를 누르는 순간 이 창을 연다. 같은 Enter나 같은 마우스 누름이
    // 막 나타난 칸 버튼까지 눌러, 빈 칸에 바로 저장하거나 새 게임을 시작해 버리지 않게 한다.
    int slotOpenFrame = -1;
    bool slotSwallowClick;   // 창을 연 마우스 버튼을 아직 떼지 않았다: 그 누름으로 생긴 클릭 한 번은 버린다

    void HbSlotGuardTick()
    {
        if (slotSwallowClick && !Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0)) slotSwallowClick = false;
    }

    void OnSlotChosen(int slot)
    {
        if (Time.frameCount == slotOpenFrame) return;
        if (slotSwallowClick) { slotSwallowClick = false; return; }
        // 덮어쓰기 확인: 이미 세이브가 있는 칸은 두 번 눌러야 한다 (이어하기는 불러오기라 확인하지 않는다)
        bool overwrite = slotMode == SlotMode.NewGame || slotMode == SlotMode.Save;
        if (overwrite && GameState.SlotHasData(slot) && pendingSlot != slot)
        {
            pendingSlot = slot;
            RefreshSlotButtons();
            return;
        }

        switch (slotMode)
        {
            case SlotMode.NewGame:
                GameState.Slot = slot;
                state.ResetData();
                state.Save();
                CloseSlotPanel();
                ResetRunSession();   // 이전 판의 매장지 재생 예약이 남아 광물이 겹쳐 생기던 문제 (Prestige.cs)
                // 새 세이브의 행성은 오프닝이 끝날 때 한 번만 만든다 (Story.cs OpeningSequence의 정리 구간이 EnterPlanet(0)을 부른다:
                // 건너뛰어도, 연출이 오류로 끊겨도 그 구간은 반드시 지난다). 여기서도 만들면 곧바로 검은 화면에 가려질
                // 행성(바위·매장지 320곳·잔돌)을 한 번 더 만들었다 버린다. 오프닝이 이미 돌고 있어 새로 시작되지 않는 경우에만 여기서 만든다.
                if (openingPlaying) EnterPlanet(0);
                StartGame();
                HbGameLoaded();   // 새 UI: 새 게임 값으로 HUD를 조용히 새로 그린다
                StartCoroutine(OpeningSequence());   // 스토리: 연료가 떨어져 불시착하는 오프닝 (처음부터만)
                break;

            case SlotMode.Continue:
                if (!GameState.SlotHasData(slot)) return;
                state.LoadSlot(slot);
                double away = state.OfflineSeconds;   // 저장한 뒤 꺼져 있던 시간: 아래에서 저장하기 전에 잰다 (Idle.cs)
                _ = EnsureTierModelsAsync();   // 2회차 이상 세이브면 그 회차의 기지·탐사선 모델을 마저 불러온다
                CloseSlotPanel();
                ResetRunSession();
                EnterPlanet(0);   // 불러온 세이브로 기지와 광물을 다시 만든다
                MigrateStoryFlags();   // 스토리 이전 세이브: 이미 지난 대사는 건너뛴다
                StartGame();
                HbGameLoaded();   // 새 UI: 불러온 값으로 HUD를 조용히 새로 그린다 ("+N" 표시·연료 축하가 잘못 뜨지 않게)
                // 오프라인 보상을 먼저 받고, 보상 창을 연 채로 껐다면 그다음에 다시 고르게 한다 (갈림길은 그 뒤에 Update가 띄운다)
                if (!OfferOfflineReward(away) && state.Data.rewardPending > 0) OpenRewardPanel();
                break;

            case SlotMode.Save:
                GameState.Slot = slot;
                state.Save();
                CloseSlotPanel();
                ReturnToTitle();  // 저장한 뒤 타이틀로 (종료 대신 타이틀로 돌아가 다시 고를 수 있게)
                break;
        }
    }
}
