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
        var at = GameState.RunEndResumeOf(state.Data);
        if (at == GameState.RunEndResume.Summary) ShowRunEnd();
        else if (at == GameState.RunEndResume.Reward) OfferRunReward();
    }

    // 탐사 중에 연구 창만 연다 (기지에서. 호출 위치는 강화 창·기지 메뉴 담당이 정한다). 열었으면 true
    public bool OpenResearchPanel()
    {
        if (expeditionOpen || inTitle || paused || traveling || endingFlight || forkOpen || KitModalUp) return false;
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
        if (harmonyArchiveLabel != null) harmonyArchiveLabel.text = HarmonyArchiveTitle;   // 기록 보관함 이름 (HarmonyLogs.cs)
        // 마지막 회차(3회차)는 지구 도착 때 이 화면을 거치지 않고 미지의 행성 엔딩으로 간다 (GameManager.EndingSequence). 엔딩 뒤 첫 이어하기에 Resume으로 연다
        departLabel.text = ExpDepartText;
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null) es.SetSelectedGameObject(departBtn.gameObject);
    }

    void EnsureExpeditionUI()
    {
        if (expeditionPanel != null && !Mathf.Approximately(expBuiltScale, HbTheme.FontScale)) HbResearchRebuild();   // 글자 크기가 바뀐 뒤 처음 연다
        if (expeditionPanel != null) return;
        EnsureExpeditionUIKit();   // 강화 창과 같은 홀로그램 화면 (아래). 예전 창 코드는 2026-12-15에 뺐다 (Backup_Code/옛UI_2026-12-15)
    }

    void RefreshExpeditionUI()
    {
        if (perkCost != null) RefreshExpeditionUIKit();
    }

    // ---------- 새 UI 연구 창 (강화 창과 같은 홀로그램 패널·카드, 글자 24px 이상) ----------
    // 배치 (원본 캔버스, 키트와 같은 0.5 기준. 세로는 21:9에서 약 935, 16:10에서 약 1140):
    //   제목 줄(보유 항성 데이터) · 안내 · 연구 다섯 줄(왼쪽 그림 칸 + 이름·효과 + 오른쪽 비용·상태) · 버튼 두 개 · 조작 안내 · 무한 모드 기록을
    //   한 묶음(Stack)으로 쌓아 화면 세로 가운데에 둔다. 예전에는 위쪽 660px에 몰려 아래 40%가 비어 있었다.
    //   노바 말풍선과 알림은 이 창 양옆 바깥에 뜬다 (HbBridgeAccess.cs HbCenterWindowPx → HbHud.SetCenterWindow)
    //   글자 크기 설정이 바뀌면 창을 새로 만든다 (expBuiltScale, HbResearchRebuild): 예전에는 처음 만든 크기 그대로 남아 '크게'가 반영되지 않았다
    Text[] perkCost;      // 연구 줄 오른쪽 위: 비용
    Text[] perkState;     // 연구 줄 오른쪽 아래: 연구 가능 / N 부족 / 최대
    RawImage[] perkIcon;  // 연구 줄 왼쪽 그림 (research_*.png, 회차 보상 카드와 같은 그림)
    Text expHold;         // 제목 줄 오른쪽: 보유 항성 데이터 (이 창에서 가장 중요한 값)
    Text expRecord;       // 맨 아래: 무한 모드 최고 기록 (없으면 숨김)
    float expBuiltScale = -1f;   // 창을 만든 때의 글자 크기 배수
    const float ExpW = 1040f, ExpTitleH = 64f, ExpBtnH = 60f, ExpKeysH = 32f, ExpGap = 8f, ExpPad = 24f;
    const float ExpThumbW = 88f, ExpThumbH = 66f;   // 연구 그림 칸 (그림 512×384와 같은 4:3)
    static bool ExpLarge => HbTheme.FontScale > 1.01f;
    // 안내 세 줄 (줄 간격 1.0, 24px 한 줄이 약 36px). 예전 88에서는 세 줄이 칸을 넘쳐 머리 줄·첫 연구 줄에 5px까지 붙었다
    static float ExpInfoH => ExpLarge ? 140f : 120f;   // 크게(29px 한 줄 약 44px). 21:9 크게에서도 묶음 높이 924 < 캔버스 935
    static float ExpRowH => ExpLarge ? 96f : 84f;     // 이름·효과 두 줄 + 위아래 여백
    static float ExpRecordH => ExpLarge ? 76f : 64f;  // 무한 모드 기록 두 줄 (기록 · 목표 n/7)

    void EnsureExpeditionUIKit()
    {
        expBuiltScale = HbTheme.FontScale;
        expeditionPanel = new GameObject("ResearchScreen", typeof(RectTransform), typeof(Image));
        expeditionPanel.transform.SetParent(uiCanvas.transform, false);
        var dim = expeditionPanel.GetComponent<Image>();
        dim.color = new Color(HbHolo.NavyDeep.r, HbHolo.NavyDeep.g, HbHolo.NavyDeep.b, 0.92f);
        StretchFull(dim.rectTransform);
        var hex = HbHolo.Child(expeditionPanel.transform, "Hex");
        HbHolo.Tiled(hex, HbHolo.Hex(), new Color(HbHolo.Cyan.r, HbHolo.Cyan.g, HbHolo.Cyan.b, 0.03f));
        StretchFull(hex.rectTransform);

        int n = Balance.Perks.Length;
        float total = ExpTitleH + ExpGap + ExpInfoH + ExpGap + n * (ExpRowH + ExpGap) + ExpBtnH + ExpGap + ExpKeysH + ExpGap + ExpRecordH;
        var stackGo = new GameObject("Stack", typeof(RectTransform));
        stackGo.transform.SetParent(expeditionPanel.transform, false);
        var stack = (RectTransform)stackGo.transform;
        PlaceRect(stack, Vector2.zero, new Vector2(ExpW, total), new Vector2(0.5f, 0.5f));
        var top = stack;

        // 제목 줄: 왼쪽 "연구", 오른쪽 보유 항성 데이터(금색, 가장 크게)
        float y = 0f;
        var head = HbHolo.BuildPanel(top, "Header");
        PlaceRect(head.rectTransform, new Vector2(0, -y), new Vector2(ExpW, ExpTitleH), new Vector2(0.5f, 1f));
        expTitle = BText(head.transform, BF(36), TextAnchor.MiddleLeft, true);
        var tr = expTitle.rectTransform;
        tr.anchorMin = Vector2.zero; tr.anchorMax = new Vector2(0.6f, 1f);
        tr.offsetMin = new Vector2(ExpPad, 0f); tr.offsetMax = Vector2.zero;
        expHold = BText(head.transform, BF(30), TextAnchor.MiddleRight, true);
        var hr = expHold.rectTransform;
        hr.anchorMin = new Vector2(0.4f, 0f); hr.anchorMax = Vector2.one;
        hr.offsetMin = Vector2.zero; hr.offsetMax = new Vector2(-ExpPad, 0f);
        y += ExpTitleH + ExpGap;

        // 안내 (한~세 줄): 이번 탐사 결과, 연구 설명, 회차 수치
        expInfo = BText(top, BF(24), TextAnchor.MiddleCenter, false);
        expInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
        expInfo.lineSpacing = 1.0f;
        PlaceRect(expInfo.rectTransform, new Vector2(0, -y), new Vector2(ExpW, ExpInfoH), new Vector2(0.5f, 1f));
        y += ExpInfoH + ExpGap;

        // 연구 줄: 왼쪽 그림 칸 / 이름·레벨, 효과 / 오른쪽 비용, 상태. 고른 줄은 강화 창의 '고른 칸' 카드로 바뀐다
        perkCost = new Text[n];
        perkState = new Text[n];
        perkIcon = new RawImage[n];
        float textX = ExpPad - 8f + ExpThumbW + 16f;
        for (int k = 0; k < n; k++)
        {
            int idx = k;
            var b = ExpCard(top, "Perk" + k, new Vector2(0, -y), new Vector2(ExpW, ExpRowH));
            b.onClick.AddListener(() => TryBuyPerk(idx));
            perkIcon[k] = ExpThumb(b.transform, k);
            var lab = BText(b.transform, BF(24), TextAnchor.MiddleLeft, false);
            lab.lineSpacing = 1.0f;
            var lr = lab.rectTransform;
            lr.anchorMin = Vector2.zero; lr.anchorMax = new Vector2(0.74f, 1f);
            lr.offsetMin = new Vector2(textX, 4f); lr.offsetMax = new Vector2(0f, -4f);
            float rightW = ExpW * 0.26f - ExpPad;
            var cost = BText(b.transform, BF(26), TextAnchor.UpperRight, true);
            PlaceRect(cost.rectTransform, new Vector2(-ExpPad, -10f), new Vector2(rightW, BF(26) + 6f), new Vector2(1f, 1f));
            var st = BText(b.transform, BF(24), TextAnchor.LowerRight, false);
            PlaceRect(st.rectTransform, new Vector2(-ExpPad, 10f), new Vector2(rightW, BF(24) + 6f), new Vector2(1f, 0f));
            perkBtns.Add(b);
            perkLabels.Add(lab);
            perkCost[k] = cost;
            perkState[k] = st;
            y += ExpRowH + ExpGap;
        }

        // 버튼 두 개 (나란히): 기록 보관함 · 출발/돌아가기. 조작 안내는 버튼 아래 한 줄
        float bw = (ExpW - ExpGap) * 0.5f;
        var arch = ExpCard(top, "Archive", new Vector2(-(bw + ExpGap) * 0.5f, -y), new Vector2(bw, ExpBtnH));
        arch.onClick.AddListener(ShowHarmonyArchive);   // 찾은 기록 조각을 다시 읽는다 (HarmonyLogs.cs)
        var al = BText(arch.transform, BF(26), TextAnchor.MiddleCenter, true);
        al.text = HarmonyArchiveTitle;   // 이름이 밝혀지기 전에는 "??? 호 기록 보관함" (창을 열 때마다 다시 쓴다)
        harmonyArchiveLabel = al;
        StretchFull(al.rectTransform);
        departBtn = ExpCard(top, "Depart", new Vector2((bw + ExpGap) * 0.5f, -y), new Vector2(bw, ExpBtnH));
        departBtn.onClick.AddListener(DepartNextExpedition);
        departLabel = BText(departBtn.transform, BF(26), TextAnchor.MiddleCenter, true);
        StretchFull(departLabel.rectTransform);
        y += ExpBtnH + ExpGap;
        var keys = BText(top, BF(24), TextAnchor.MiddleCenter, false);
        keys.text = "<color=" + TcDim + ">↑↓ 고르기 · Enter 연구 · Esc 닫기</color>";
        PlaceRect(keys.rectTransform, new Vector2(0, -y), new Vector2(ExpW, ExpKeysH), new Vector2(0.5f, 1f));
        y += ExpKeysH + ExpGap;

        // 무한 모드 최고 기록 (RunEnd.Records.cs EndlessRecordSummary). 기록이 없으면 줄을 숨긴다 (RefreshExpeditionUIKit)
        expRecord = BText(top, BF(24), TextAnchor.MiddleCenter, false);
        expRecord.horizontalOverflow = HorizontalWrapMode.Wrap;
        expRecord.lineSpacing = 1.05f;
        PlaceRect(expRecord.rectTransform, new Vector2(0, -y), new Vector2(ExpW, ExpRecordH), new Vector2(0.5f, 1f));
        expRecord.gameObject.SetActive(false);

        expeditionPanel.transform.SetAsLastSibling();
        expeditionPanel.SetActive(false);
    }

    // 연구 줄 왼쪽 그림 칸: 강화 창 썸네일과 같은 틀(HbHolo.Slot) 안에 research_<이름>.png.
    // 그림이 없으면 연구 색(남보라) 칸만 보인다 (HbBridgeAccess.cs HbResearchArt)
    RawImage ExpThumb(Transform row, int k)
    {
        var frame = HbHolo.Child(row, "Thumb");
        HbHolo.Sliced(frame, HbHolo.Slot());
        PlaceRect(frame.rectTransform, new Vector2(ExpPad - 8f, 0f), new Vector2(ExpThumbW, ExpThumbH), new Vector2(0f, 0.5f));
        var go = new GameObject("Art", typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(frame.transform, false);
        var img = go.GetComponent<RawImage>();
        img.raycastTarget = false;
        StretchFull(img.rectTransform);
        HbHolo.Inset(img.rectTransform, 3f);
        string path = HbResearchArt(k);
        var sp = path != null ? HbSprites.LoadStreaming(path) : null;
        if (sp != null) img.texture = sp.texture;
        else img.color = new Color(ResearchAccent.r, ResearchAccent.g, ResearchAccent.b, 0.35f);
        return img;
    }

    string ExpDepartText => expMode == ExpMode.Depart ? "다음 탐사 출발" : expMode == ExpMode.Resume ? "탐사 계속" : "탐사로 돌아가기";

    // 글자 크기 설정이 바뀌었다 (HbMenus.cs HbFontChanged, 또는 창을 다시 열 때 크기가 다르면): 새 크기로 다시 만든다. 떠 있었으면 바로 다시 띄운다
    void HbResearchRebuild()
    {
        if (expeditionPanel == null) return;
        bool was = expeditionPanel.activeSelf;
        expeditionPanel.SetActive(false);
        Destroy(expeditionPanel);
        expeditionPanel = null;
        perkLabels.Clear();
        perkBtns.Clear();
        perkCost = null; perkState = null; perkIcon = null;
        EnsureExpeditionUIKit();
        if (!was) return;
        expeditionPanel.SetActive(true);
        RefreshExpeditionUI();
        departLabel.text = ExpDepartText;
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null) es.SetSelectedGameObject(departBtn.gameObject);
    }

    // 홀로그램 카드 버튼: 평소 Normal, 마우스를 올리거나 키보드로 고르면 Selected 카드로 바뀐다
    Button ExpCard(Transform parent, string name, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        HbHolo.Sliced(img, HbHolo.CardSprite(HbHolo.Card.Normal));
        PlaceRect(img.rectTransform, pos, size, new Vector2(0.5f, 1f));
        var b = go.GetComponent<Button>();
        b.targetGraphic = img;
        b.transition = Selectable.Transition.SpriteSwap;
        var ss = new SpriteState();
        ss.highlightedSprite = HbHolo.CardSprite(HbHolo.Card.Selected);
        ss.selectedSprite = HbHolo.CardSprite(HbHolo.Card.Selected);
        ss.pressedSprite = HbHolo.CardSprite(HbHolo.Card.Selected);
        b.spriteState = ss;
        var nav = b.navigation;
        nav.mode = Navigation.Mode.Automatic;
        b.navigation = nav;
        return b;
    }

    void RefreshExpeditionUIKit()
    {
        var d = state.Data;
        expTitle.text = "<color=" + TcText + ">" + (expMode == ExpMode.Browse ? "연구" : "지구 도착 · 탐사 완료") + "</color>";
        expHold.text = "<size=" + BF(24) + "><color=" + TcDim + ">항성 데이터</color></size>  <color=" + TcGold + ">" + HbNum(d.starData) + "</color>";
        if (expMode == ExpMode.Browse)
            expInfo.text = "<color=" + TcDim + ">항성 데이터로 연구합니다. 연구는 바로 효과가 있고 다음 탐사에도 남습니다</color>";
        else
            expInfo.text = "이번 탐사로 항성 데이터 <color=" + TcGold + ">+" + HbNum(lastStarGain) + "</color>"
                         + "\n<color=" + TcDim + ">" + (d.finalSeen && d.runEndRun == Balance.FinalExpedition
                                  ? "무한 모드가 열렸습니다. 강화·화물·기지를 그대로 가지고 계속 탐사합니다"   // 마지막 엔딩 뒤 첫 이어하기
                                  : "지구에 에너지가 더 필요합니다. 강화·화물·기지는 그대로 이어집니다") + "</color>"
                         + "\n<color=" + TcDim + ">" + (expMode == ExpMode.Depart ? "다음 탐사" : "이번 탐사") + "  ·  강화 비용 </color><color=" + TcGold + ">×" + Balance.Ratio(state.CostExpScale)
                         + "</color><color=" + TcDim + ">  ·  목표 광물 </color><color=" + TcGold + ">×" + Balance.Ratio(state.ExpScale) + "</color>";
        string record = HbEndlessRecordRich();   // 1줄 기록(금색) · 2줄 목표(흐리게). 무한 탐사를 아직 안 끝냈으면 null
        if (expRecord != null)
        {
            expRecord.gameObject.SetActive(record != null);
            if (record != null) expRecord.text = record;
        }
        for (int k = 0; k < Balance.Perks.Length; k++)
        {
            var p = Balance.Perks[k];
            int lv = d.perks[k];
            bool maxed = Balance.PerkMaxed(k, lv);
            bool can = state.CanBuyPerk(k);
            double cost = Balance.PerkCost(k, lv);
            // 살 수 없는 줄은 이름·그림을 흐리게, 비용을 빨갛게 한다 (강화 창과 같은 규칙).
            // 상태 줄에 모자란 양을 적되, 보유가 0이라 모자란 양이 비용과 같으면 같은 숫자를 두 번 적지 않고 '데이터 부족'만 적는다
            string nameCol = maxed ? TcGold : can ? TcText : TcDim;
            perkLabels[k].text = "<color=" + nameCol + ">" + BoldFor(perkLabels[k], p.name) + "  Lv " + lv + "</color>"
                               + "\n<color=" + TcDim + ">" + Balance.PerkLine(k, lv) + "</color>";
            if (perkIcon != null && perkIcon[k] != null && perkIcon[k].texture != null)
                perkIcon[k].color = maxed || can ? Color.white : new Color(0.55f, 0.58f, 0.64f, 1f);
            if (maxed)
            {
                perkCost[k].text = "";
                perkState[k].text = "<color=" + TcGold + ">최대 레벨</color>";
            }
            else
            {
                perkCost[k].text = "<color=" + (can ? TcText : TcBad) + ">◆ " + HbNum(cost) + "</color>";
                double shortBy = System.Math.Max(1, System.Math.Ceiling(cost - d.starData));
                perkState[k].text = can ? "<color=" + TcGood + ">연구 가능</color>"
                                  : shortBy >= cost ? "<color=" + TcBad + ">데이터 부족</color>"
                                  : "<color=" + TcBad + ">" + HbNum(shortBy) + " 부족</color>";
            }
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
        _ = EnsureTierModelsAsync();   // 새 회차에서 열리는 기지·탐사선 단계 모델을 불러온다
        landedPlanet = -1;   // 새 회차의 첫 착륙에도 정밀 착륙이 돈다
        EnterPlanet(0);
        ResetLook();   // 새 회차 첫 착륙도 정해진 시선으로 (GameManager.Input.cs)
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
        if (!resumed) { HbResearchClosed(); return; }   // 강화 창에서 열었으면 강화 창으로 돌아간다 (HbUpgradeBuild.cs)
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
        HbToast.Show("정밀 착륙", "내려오며 가까운 매장지 " + n + "곳을 찾았습니다", HbToastKind.Info);
        GameLog.Write("정밀 착륙: " + n + "곳");
    }

    // 플레이 중이 아닌 화면이므로 Update의 앞부분에서 부른다
    void UpdateExpeditionPanel()
    {
        if (!expeditionOpen) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (expMode == ExpMode.Browse && (Input.GetKeyDown(KeyCode.Escape) || (Time.frameCount != hbResearchOpenFrame && KeyDown(KeyResearch, KeyCode.Q)))) { CloseExpeditionScreen(); return; }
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
