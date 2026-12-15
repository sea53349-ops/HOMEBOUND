using HbUiKit;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 인크리멘탈: 귀환 = 다음 탐사 (프레스티지)
//  - 지구 귀환 크레딧이 끝나면 이번 탐사에서 캔 광물로 항성 데이터를 받고, 광물·업그레이드·기지를 처음으로 되돌린다.
//  - 이 화면에서 항성 데이터로 영구 연구(채굴·정제·시추·화물칸 효율)를 사고 '다음 탐사 출발'로 새 탐사를 시작한다.
//  - 매장지는 캐고 나서 Balance.DepositRegrowSeconds초 뒤 같은 자리에 다시 자란다.
public partial class GameManager
{
    GameObject expeditionPanel;
    Text expTitle, expInfo;
    readonly List<Text> perkLabels = new List<Text>();
    readonly List<Button> perkBtns = new List<Button>();
    Button departBtn;
    Text departLabel;
    bool expeditionOpen;
    double lastStarGain;

    // 연구·출발 창을 연 이유
    //   Depart: 지구에 막 도착 (출발 버튼 = 새 회차 시작)
    //   Resume: 이어하기 때 못 끝낸 회차 끝 화면을 이어서 (이미 새 회차라 버튼은 창만 닫는다. 마지막 엔딩 뒤 첫 이어하기도 여기)
    //   Browse: 탐사 중에 연구만 하러 (기지에서 연다. 버튼·Esc는 창만 닫는다)
    enum ExpMode { Depart, Resume, Browse }
    ExpMode expMode;
    bool runEndResuming;     // 이어하기로 회차 끝 화면을 다시 거치는 중 (갈림길은 그 뒤에 뜬다, Forks.cs)
    double resumeAway = -1;  // 그 뒤에 줄 오프라인 보상 시간 (Idle.cs)

    void OpenExpeditionPanel()
    {
        endingFlight = false;
        Sfx.StopAmbience();
        // 지구 도착 대사는 귀환 비행 끝에 지구를 보여 주며 이미 했다 (GameManager.EndingSequence): 말하던 대사는 끊지 않고 이어 둔다
        bool lineSaid = earthLineSaid;
        earthLineSaid = false;
        if (!lineSaid) ClearNova();
        int doneRun = state.Data.expedition;
        AchieveRunDone(state.Data.runSeconds);
        lastStarGain = state.CompleteExpedition();   // 기록 화면에 쓸 이번 회차 기록도 함께 남긴다 (SaveData.runEnd*)
        // 지구 도착: 지구에 에너지가 더 필요하다며 다음 회차로 (회차마다 다른 대사)
        if (!lineSaid)
        {
            if (doneRun > Balance.FinalExpedition) NovaSayNow("무한 모드 배달 완료. 지구가 이제 우리 이름을 외웠대요.", 5f);
            else if (doneRun < EarthLines.Length) NovaSayNow(EarthLines[doneRun], 6f);   // 받는 순간 바로 초기화하고 저장한다 (여기서 꺼도 진행이 남는다)
        }
        state.Save();
        GameLog.Write("탐사 완료: 항성 데이터 +" + lastStarGain + " → 다음 탐사 " + state.Data.expedition + "회차");
        lastStage = -1;
        regrowAt.Clear();
        endingReadyNotified = false;   // 다음 회차에도 '귀환 준비 완료' 알림이 나오게

        ShowExpeditionScreen(ExpMode.Depart);
        // 새 회차에서 열리는 기지·탐사선 단계 모델(텍스처 2048² 여러 장)을 이 결과 화면에서 미리 불러온다.
        // 출발 버튼을 누른 뒤에 불러오면 새 회차 첫 몇 초 동안 화면이 여러 번 멈춘다
        _ = EnsureTierModelsAsync();
        ShowRunEnd();   // 기록 화면 → 회차 보상 고르기. 그동안 아래 창은 입력을 받지 않는다 (Update)
    }

    // 이어하기 직후: 저장해 둔 회차 끝 화면이 남아 있으면 그 자리부터 다시 띄운다 (Idle.ResumeAfterLoad)
    //   기록 화면을 안 봤으면 기록 → 보상 → 연구, 보상을 안 받았으면 보상 → 연구, 연구 창에서 껐으면 연구 창만
    void ResumeRunEnd(double away)
    {
        resumeAway = away;
        runEndResuming = true;
        lastStarGain = state.Data.runEndGain;
        GameLog.Write("미뤄 둔 회차 끝 화면 이어서: 단계 " + state.Data.runEndStep);
        ShowExpeditionScreen(ExpMode.Resume);
        if (state.Data.runEndStep == 1) ShowRunEnd();
        else if (state.Data.runEndStep == 2) OfferRunReward();
    }

    // 탐사 중에 연구 창만 연다 (기지에서. 호출 위치는 강화 창·기지 메뉴 담당이 정한다). 열었으면 true
    public bool OpenResearchPanel()
    {
        if (expeditionOpen || inTitle || paused || traveling || endingFlight || forkOpen || rewardOpen || KitModalUp) return false;
        ShowExpeditionScreen(ExpMode.Browse);
        GameLog.Write("연구 창 열기 (탐사 중)");
        return true;
    }

    void ShowExpeditionScreen(ExpMode mode)
    {
        expMode = mode;
        EnsureExpeditionUI();
        paused = false;
        hud.SetActive(false);
        expeditionPanel.SetActive(true);
        expeditionOpen = true;
        // 지구 도착 대사가 어두운 화면 밑에 깔려 읽히지 않았다: 노바 대화창을 맨 위로
        if (novaRoot != null) novaRoot.transform.SetAsLastSibling();   // 꺼져 있어도 순서는 미리 올려 둔다
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        RefreshExpeditionUI();
        // 마지막 회차(3회차)는 지구 도착 때 이 화면을 거치지 않고 미지의 행성 엔딩으로 간다 (GameManager.EndingSequence). 엔딩 뒤 첫 이어하기에 Resume으로 연다
        departLabel.text = mode == ExpMode.Depart ? "다음 탐사 출발" : mode == ExpMode.Resume ? "탐사 계속" : "탐사로 돌아가기";
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null) es.SetSelectedGameObject(departBtn.gameObject);
    }

    void EnsureExpeditionUI()
    {
        if (expeditionPanel != null) return;
        var canvas = uiCanvas.transform;
        expeditionPanel = MakeScreen(canvas, new Color(0.01f, 0.02f, 0.05f, 0.92f));
        // 연구 다섯 줄 + 기록 보관함 버튼이 들어가게 예전(700)보다 높다
        var box = MakeBox(expeditionPanel.transform, new Vector2(780, 860));
        box.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, 80);   // 아래쪽 노바 대화창과 겹치지 않게
        expTitle = MakeLabel(box, "", 40, 60);
        expInfo = MakeLabel(box, "", 20, 92);   // 설명이 세 줄로 넘어가도 잘리지 않게
        expInfo.supportRichText = true;
        FitText(expInfo, 14);
        for (int k = 0; k < Balance.Perks.Length; k++)
        {
            int idx = k;
            var b = MakeButton(box, out var lab, 62, 19, TextAnchor.MiddleLeft);
            lab.supportRichText = true;
            var cb = b.colors;
            cb.selectedColor = new Color(1f, 0.8f, 0.4f, 1f);
            cb.highlightedColor = new Color(0.85f, 0.92f, 1f, 1f);
            b.colors = cb;
            var nav = b.navigation;
            nav.mode = Navigation.Mode.Vertical;
            b.navigation = nav;
            b.onClick.AddListener(() => TryBuyPerk(idx));
            perkBtns.Add(b);
            perkLabels.Add(lab);
        }
        MakeMenuButton(box, "하모니 호 기록 보관함", ShowHarmonyArchive, out _);   // 찾은 기록 조각을 다시 읽는다 (HarmonyLogs.cs)
        departBtn = MakeMenuButton(box, "다음 탐사 출발", DepartNextExpedition, out departLabel);
        MakeLabel(box, "<color=#9aa8b8>↑↓로 고르고 Enter로 연구 · 연구는 다음 탐사에도 남습니다</color>", 15, 24).supportRichText = true;
        expeditionPanel.transform.SetAsLastSibling();
        expeditionPanel.SetActive(false);
    }

    void RefreshExpeditionUI()
    {
        var d = state.Data;
        if (expMode == ExpMode.Browse)
        {
            expTitle.text = "<b>연구</b>";
            expInfo.text = "항성 데이터 보유 <color=#9fe8ff>" + Balance.Format(d.starData) + "</color>"
                         + "\n<size=16><color=#c8d4e0>연구는 바로 효과가 있고 다음 탐사에도 남습니다</color></size>";
        }
        else
        {
            expTitle.text = "<b>지구 도착 · 탐사 완료</b>";
            expInfo.text = "항성 데이터 <color=#ffd76a>+" + Balance.Format(lastStarGain) + "</color>   보유 <color=#9fe8ff>" + Balance.Format(d.starData) + "</color>"
                         // 설명과 회차 수치를 각각 한 줄로 나눈다 (한 줄로 이으면 끝의 "×10)"만 다음 줄로 떨어졌다)
                         + ("\n<size=16><color=#c8d4e0>" + (d.finalSeen && d.runEndRun == Balance.FinalExpedition
                                  ? "무한 모드가 열렸습니다. 강화·화물·기지를 그대로 가지고 계속 탐사합니다"   // 마지막 엔딩 뒤 첫 이어하기
                                  : "지구에 에너지가 더 필요합니다. 강화·화물·기지는 그대로 이어집니다") + "</color></size>"
                              + "\n<size=15><color=#9fb4c8>" + (expMode == ExpMode.Depart ? "다음 탐사" : "이번 탐사") + "   ·   강화 비용 <color=#ffd76a>×" + Balance.Format(state.CostExpScale) + "</color>   ·   목표 광물 <color=#ffd76a>×" + Balance.Format(state.ExpScale) + "</color></color></size>");
        }
        for (int k = 0; k < Balance.Perks.Length; k++)
        {
            var p = Balance.Perks[k];
            int lv = d.perks[k];
            bool maxed = Balance.PerkMaxed(k, lv);
            bool can = state.CanBuyPerk(k);
            // 곱 연구는 (1 + 레벨당 효과)^레벨, 덧셈 연구(긴 정박)는 레벨당 × 레벨 (Balance.PerkLine)
            perkLabels[k].text = "<b>" + p.name + "</b>  Lv " + lv + "   <size=15><color=#c8d4e0>" + Balance.PerkLine(k, lv) + "</color></size>"
                               + "\n<size=16>" + (maxed ? "<color=#9aa8b8>최대 레벨" : (can ? "<color=#9fe8ff>" : "<color=#ff7a6a>") + "항성 데이터 " + Balance.Format(Balance.PerkCost(k, lv))) + "</color></size>";
        }
    }

    void TryBuyPerk(int k)
    {
        if (state.BuyPerk(k))
        {
            Sfx.Play("upgrade");
            state.Save();
        }
        else Sfx.Play("fail");
        RefreshExpeditionUI();
    }

    // 출발 버튼: 지구 도착이면 새 회차를 시작하고, 이어하기·탐사 중이면 창만 닫는다
    void DepartNextExpedition()
    {
        if (!expeditionOpen) return;
        if (expMode != ExpMode.Depart) { CloseExpeditionScreen(); return; }
        expeditionOpen = false;
        expeditionPanel.SetActive(false);
        state.Data.runEndStep = 0;   // 회차 끝 화면을 다 거쳤다
        state.Save();
        fuelShown = -1f;
        _ = EnsureTierModelsAsync();   // 새 회차에서 열리는 기지·탐사선 단계 모델을 불러온다
        landedPlanet = -1;   // 새 회차의 첫 착륙에도 정밀 착륙이 돈다
        EnterPlanet(0);
        StartGame();
        HbGameLoaded();   // 새 UI: 새 회차 값으로 HUD를 조용히 새로 그린다
        GameLog.Write("다음 탐사 출발: " + state.Data.expedition + "회차");
        SayRunStartLine();
    }

    void SayRunStartLine()
    {
        int e = state.Data.expedition;
        if (e < RunStartLines.Length && RunStartLines[e].Length > 0) NovaEnqueue(RunStartLines[e]);
        else if (state.IsFreeRun) NovaEnqueue(FreeRunLine(e));   // 엔딩 뒤 자유 탐사 (Story.cs)
    }

    // 이어하기·탐사 중에 연 창을 닫고 탐사로 돌아간다 (행성은 이미 만들어져 있다)
    void CloseExpeditionScreen()
    {
        bool resumed = expMode == ExpMode.Resume;
        expeditionOpen = false;
        expeditionPanel.SetActive(false);
        hud.SetActive(true);
        uiConsumedFrame = Time.frameCount;   // 닫은 Enter·Esc가 게임 조작으로 이어지지 않게
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        if (!resumed) return;
        runEndResuming = false;
        state.Data.runEndStep = 0;
        state.Save();
        HbGameLoaded();
        SayRunStartLine();   // 회차 시작 대사는 출발 버튼에서 하던 것이라 아직 안 했다
        // 그다음 오프라인 보상, 그다음(Update) 갈림길 순서
        double away = resumeAway;
        resumeAway = -1;
        if (!(away > 0 && OfferOfflineReward(away)) && state.Data.rewardPending > 0) OpenRewardPanel();
    }

    // 연구 '정밀 착륙': 행성에 내린 뒤 첫 조작 프레임에 착륙 지점에서 가까운 매장지 몇 곳을 드러낸다.
    // 행성 이동·새 회차·이어하기마다 한 번 (landedPlanet을 -1로 비우는 곳: 비행 중, ResetRunSession, 출발)
    int landedPlanet = -1;
    void UpdateLandingReveal()
    {
        if (traveling || endingFlight) { landedPlanet = -1; return; }
        if (landedPlanet == planetIndex || probe == null || deposits.Count == 0) return;
        landedPlanet = planetIndex;
        int n = RevealNearest(probe.position, state.LandingReveal);
        if (n <= 0) return;
        if (UseNewUi) HbToast.Show("정밀 착륙", "내려오며 가까운 매장지 " + n + "곳을 찾았습니다", HbToastKind.Info);
        else ShowFeedback("정밀 착륙: 매장지 " + n + "곳 발견");
        GameLog.Write("정밀 착륙: " + n + "곳");
    }

    // 플레이 중이 아닌 화면이므로 Update의 앞부분에서 부른다
    void UpdateExpeditionPanel()
    {
        if (!expeditionOpen) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (expMode == ExpMode.Browse && Input.GetKeyDown(KeyCode.Escape)) { CloseExpeditionScreen(); return; }
        EnsureSelected(departBtn);
    }

    // ---------- 매장지 재생 ----------
    readonly Dictionary<int, float> regrowAt = new Dictionary<int, float>();
    readonly Dictionary<int, (Vector3 pos, float rot)> depositHome = new Dictionary<int, (Vector3, float)>();
    float regrowCheck;

    // 갈림길 '재생 채굴'이면 절반 시간에 다시 자란다 (Forks.cs)
    void ScheduleRegrow(int index) => regrowAt[index] = Time.time + Balance.DepositRegrowSeconds * (state.ForkIs(Balance.ForkDig, 3) ? Balance.ForkRegrowMul : 1f);

    bool DepositAlive(int index)
    {
        foreach (var d in deposits) if (d.index == index) return true;
        return false;
    }

    // 세이브를 새로 시작하거나 불러올 때: 이전 판의 재생 예약·귀환 알림 상태를 지운다
    void ResetRunSession()
    {
        regrowAt.Clear();
        endingReadyNotified = false;
        landedPlanet = -1;
        // 불러온 세이브에 캔 매장지가 남아 있으면 지금부터 재생 시간을 잰다 (불러오자마자 전부 자라 있던 문제)
        var harvested = state.Data.harvested;
        for (int i = 0; i < harvested.Length; i++) if (harvested[i]) ScheduleRegrow(i);
        // 이전 판(다른 칸)의 화면·대기시간 상태가 새 판에 이어지지 않게 한다
        fuelShown = -1f;
        lastStage = -1;
        droneTimer = 0f;
        areaCooldownLeft = 0f;
        drillTimer = -1f;
        System.Array.Clear(drillSum, 0, drillSum.Length);
        ResetBasePile();
        CloseKitModals();
        tutShownStep = -1;
        tutStartSet = false;
        tutFarWarned = false;
        tutNovaPending = null;
        tutHomePending = false;   // 끝낸 직후 칸을 바꿔도 '집으로 가는 길'이 다른 판에 뜨지 않게 (Tutorial.cs)
    }

    void UpdateRegrow(float dt)
    {
        regrowCheck -= dt;
        if (regrowCheck > 0f || regrowAt.Count == 0) return;
        regrowCheck = 1f;
        List<int> due = null;
        foreach (var kv in regrowAt)
            if (Time.time >= kv.Value) (due ??= new List<int>()).Add(kv.Key);
        if (due == null) return;
        var def = Balance.Planets[planetIndex];
        int offset = Balance.DepositOffset(planetIndex);
        foreach (int index in due)
        {
            regrowAt.Remove(index);
            // 이미 그 자리에 광물이 있으면(세이브를 다시 불러와 모두 자란 상태) 아무것도 하지 않는다: 겹쳐 생겨 두 번 캐지고 스캔 기록이 지워졌다
            if (index >= offset && index < offset + def.deposits && DepositAlive(index)) continue;
            state.ClearHarvested(index);
            state.ClearScanned(index);
            // 지금 행성의 매장지면 그 자리에 바로 다시 놓는다 (다른 행성은 그 행성에 들어갈 때 생긴다)
            if (index >= offset && index < offset + def.deposits && depositHome.TryGetValue(index, out var home))
                SpawnDepositObject(def, index, home.pos, home.rot);
        }
    }
}
