using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// (예전 규칙) 기지/탐사선 강화 보상: 강화할 때마다 세 가지 중 하나를 고르던 창 (1·2·3 키 또는 마우스).
// 지금은 강화 보상 대신 갈림길(Forks.cs)이 뜬다. 밀린 보상(rewardPending)은 불러올 때 0으로 비우고(GameState.Load) 더는 늘지 않으므로
// 이 창은 열리지 않는다. 예전에 고른 보상 배율(Data.rewards)은 그대로 남는다. 새 UI에서는 아예 열지 않는다 (OpenRewardPanel).
public partial class GameManager
{
    GameObject rewardPanel;
    Text rewardTitle;
    readonly List<Button> rewardBtns = new List<Button>();
    readonly List<Text> rewardLabels = new List<Text>();
    int[] rewardOpts;
    bool rewardOpen;

    // 강화 레벨별 노바 대사 (예전 Lv1~12 표. 지금 강화 최대는 회차별로 다르다: Balance.EvolveCapAt)
    static readonly string[] EvolveLines =
    {
        "",
        "기지·탐사선 Lv 1! 얼음 행성 항로가 열렸어요. 비 새는 곳도 하나 줄었고요.",
        "Lv 2. 탐사선이 제법 우주선 티가 나요. 크리스탈 행성까지 갈 수 있어요.",
        "Lv 3! 용암 행성 항로 확보. 이 정도면 지구에 자랑하러 가도 되겠어요.",
        "Lv 4. 지금 할 수 있는 최대 강화예요. 지구에 다녀오면 더 올릴 수 있대요.",
        "Lv 5. 지구에서 보내 준 설계도로 증축했어요. 설계도에 커피 자국이 있었어요.",
        "Lv 6. 에너지 탱크가 두 배로 커졌어요. 지구 도시 하나는 거뜬해요.",
        "Lv 7. 지구에 사진 보낼게요. 제 쪽이 잘 나왔어요.",
        "Lv 8! 지금 할 수 있는 최대 강화예요. 다음 탐사에선 끝까지 올릴 수 있대요.",
        "Lv 9. 장거리 통신기 설치 완료. 그 수상한 신호가 더 잘 들려요.",
        "Lv 10. 이 기지, 이제 작은 도시 같아요. 시장 선거 나가도 돼요.",
        "Lv 11. 엔진 소리가 달라졌어요. 성계 끝까지 들릴 것 같아요.",
        "Lv 12, 최종 강화! 탐사선이 성계 밖까지 날 수 있어요. …어디 가고 싶은 데 있어요?",
    };

    void OpenRewardPanel()
    {
        if (state.Data.rewardPending <= 0) return;
        // 새 UI: 옛 보상 창을 띄우지 않는다. 밀린 보상은 불러올 때처럼 비워서 갈림길(Forks.cs)이 막히지 않게 한다
        if (UseNewUi) { state.Data.rewardPending = 0; return; }
        EnsureRewardUI();
        rewardOpts = state.RewardOptions();
        int lv = state.Level(Balance.Up.BaseEvolve);
        rewardTitle.text = "<b>기지·탐사선 Lv " + lv + " 강화 보상</b>\n<size=18><color=#c8d4e0>하나를 고르세요 (1 · 2 · 3)  ·  보상은 다음 탐사에도 남습니다</color></size>";
        for (int i = 0; i < 3; i++)
        {
            var r = Balance.Rewards[rewardOpts[i]];
            int have = state.Data.rewards[rewardOpts[i]];
            rewardLabels[i].text = "<color=#ffd76a>" + (i + 1) + "</color>  <b>" + r.name + "</b>   <size=17><color=#9fe8ff>" + r.desc + "</color></size>"
                                 + (have > 0 && rewardOpts[i] != Balance.RewardStarData ? "  <size=15><color=#9aa8b8>(보유 " + have + ")</color></size>" : "");
        }
        rewardPanel.SetActive(true);
        rewardPanel.transform.SetAsLastSibling();
        // 노바 대사는 어두운 막 위에 보이게. 일시정지 직후에는 대화창이 잠깐 꺼져 있다가 다시 켜지므로 켜짐 여부와 상관없이 올린다
        if (novaRoot != null) novaRoot.transform.SetAsLastSibling();
        rewardOpen = true;
        rewardOpenFrame = Time.frameCount;
        hud.SetActive(false);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null) es.SetSelectedGameObject(rewardBtns[0].gameObject);
    }

    void EnsureRewardUI()
    {
        if (rewardPanel != null) return;
        var canvas = uiCanvas.transform;
        rewardPanel = MakeScreen(canvas, new Color(0.01f, 0.02f, 0.05f, 0.7f));
        var box = MakeBox(rewardPanel.transform, new Vector2(720, 430));
        box.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, 80);   // 아래쪽 노바 대화창과 겹치지 않게
        rewardTitle = MakeLabel(box, "", 30, 84);
        rewardTitle.supportRichText = true;
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var b = MakeButton(box, out var lab, 62, 21, TextAnchor.MiddleLeft);
            lab.supportRichText = true;
            var cb = b.colors;
            cb.selectedColor = new Color(1f, 0.8f, 0.4f, 1f);
            cb.highlightedColor = new Color(0.85f, 0.92f, 1f, 1f);
            b.colors = cb;
            var nav = b.navigation;
            nav.mode = Navigation.Mode.Vertical;
            b.navigation = nav;
            b.onClick.AddListener(() => PickReward(idx));
            rewardBtns.Add(b);
            rewardLabels.Add(lab);
        }
        rewardPanel.SetActive(false);
    }

    void UpdateRewardPanel()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) PickReward(0);
        else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) PickReward(1);
        else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) PickReward(2);
        else if (rewardOpen) EnsureSelected(rewardBtns[0]);
    }

    // 보상 고르기 (오토플레이도 같은 함수를 쓴다)
    // 보상 창이 열린 프레임: 강화를 산 Enter·스페이스가 같은 프레임에 첫 번째 보상 버튼까지 눌러 버리지 않게 건너뛴다
    int rewardOpenFrame = -1;

    void PickReward(int i)
    {
        if (!rewardOpen || rewardOpts == null || i < 0 || i >= rewardOpts.Length) return;
        if (Time.frameCount == rewardOpenFrame) return;
        int k = rewardOpts[i];
        state.ChooseReward(k);
        state.Save();
        Sfx.Play("ui_confirm");
        ShowFeedback("보상: " + Balance.Rewards[k].name + " (" + Balance.Rewards[k].desc + ")");
        if (UseNewUi) HbUiKit.HomeboundUiBridge.OnReward();   // 새 UI: 약한 금빛 번쩍임 (보상 이름은 위 알림이 보상 카드로 뜬다)
        GameLog.Write("강화 보상 선택: Lv" + state.Level(Balance.Up.BaseEvolve) + " → " + Balance.Rewards[k].name);
        int lv = state.Level(Balance.Up.BaseEvolve);
        if (lv > 0 && lv < EvolveLines.Length) NovaSayNow(EvolveLines[lv], 3.4f);

        if (state.Data.rewardPending > 0) { OpenRewardPanel(); return; }   // 밀린 보상이 더 있으면 이어서 고른다
        rewardOpen = false;
        uiConsumedFrame = Time.frameCount;   // 보상을 Enter로 고른 키가 같은 프레임에 강화 구매로 이어지지 않게
        rewardPanel.SetActive(false);
        if (!inTitle && !paused) hud.SetActive(true);
        // 예전 UI: 강화 창이 열린 채라면 커서를 그대로 둔다 (잠그고 숨기면 강화 창을 보이지 않는 마우스로 눌러야 했다). 아니면 FPS 시점으로 돌아간다
        bool keepCursor = !UseNewUi && upPanelOpen && AtBase();   // 새 UI에서는 이 창이 열리지 않는다 (OpenRewardPanel)
        Cursor.lockState = keepCursor ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = keepCursor;
    }
}
