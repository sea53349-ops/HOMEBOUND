using UnityEngine;
using UnityEngine.UI;
using HbUiKit;

// 새 UI 3단계: 키트의 일시정지(HbPause)·설정(HbSettings)·강화 창(HbUpgradePanel)을 게임에 잇는 자리.
//  - 게임을 멈추고 푸는 일, 저장, 구매는 모두 원본 함수가 한다 (PauseGame/ResumeGame, OpenSlotPicker, QuitGame, BuyUpgrade).
//    여기서는 화면만 키트 것으로 바꾼다. 원본은 Time.timeScale 을 쓰지 않으므로 키트도 시간을 멈추지 않는다.
//  - UseNewUi가 false면 이 파일의 함수는 불리지 않거나 아무 일도 하지 않는다.
public partial class GameManager
{
    // ---------- 시작 ----------

    // 다리를 만든 직후 한 번 (HbAfterBuildUi, UseNewUi일 때만). LoadSettings()가 먼저 돌아 예전 설정 값이 읽혀 있다
    void HbMenusInit()
    {
        // 일시정지 화면의 글자. 원본의 종료 경로는 모두 저장한다 (QuitGame, OnApplicationQuit).
        // 키트의 기본 글자("저장하지 않고 종료")는 사실과 달라, 하는 일 그대로 적는다. 한 번 더 눌러야 실행되는 것은 그대로다.
        HbPause.FreezeTime = false;
        HbPause.LabelSave = "저장하고 타이틀로";
        HbPause.LabelQuit = "게임 종료";
        HbPause.QuitWarning = "진행을 저장하고 게임을 끕니다 · 한 번 더 누르면 종료";

        HbKeysInit();   // 조작 키 목록과 화면의 키 이름 (HbInput.cs)

        // 설정: 화면은 키트 것 하나만 쓴다. 감도 범위는 예전 설정(0.5~6, 기본 3)과 같은 폭이 되게 배수 0.2~2로 둔다
        HbSettings.SensitivityMin = 0.2f;
        HbSettings.SensitivityMax = SensMax / SensDefault;
        // 그래픽 품질은 키트 설정에 없던 항목이다. 이 게임이 쓰지 않는 '채굴 타이밍' 줄 자리에 넣는다
        HbSettings.CustomLabel = "그래픽 품질";
        HbSettings.CustomValue = () => QualityNames[optQuality] + (optQuality == 0 ? " (그림자 끔)" : "");
        HbSettings.CustomAdjust = dir =>
        {
            int n = QualityNames.Length;
            optQuality = ((optQuality + dir) % n + n) % n;
            ApplyQuality();
        };
        HbSettings.Load();   // 저장된 키트 값을 읽어 적용한다 (소리 크기는 AudioListener.volume)
        if (!Mathf.Approximately(hbFontScaleSeen, HbTheme.FontScale)) HbFontChanged();   // '글자 크기: 크게'로 저장돼 있었다: 방금 만든 HUD를 새 크기로 다시 채운다

        // 예전 설정 창에서 저장한 소리 크기와 마우스 감도를 처음 한 번만 키트 값으로 넘겨받는다. 그 뒤로는 키트 값이 기준이다
        const string Migrated = "hb.migrated.opt";
        if (PlayerPrefs.GetInt(Migrated, 0) == 0)
        {
            HbSettings.SetVolume(optVolume / (float)VolumeSteps);
            HbSettings.SetMouseSensitivity(Mathf.Round(MouseSens / SensDefault * 10f) / 10f);
            PlayerPrefs.SetInt(Migrated, 1);
            PlayerPrefs.Save();
        }
        HbSettings.Changed += HbSettingsChanged;
    }

    // ---------- 설정 ----------

    bool HbSettingsUp => UseNewUi && HbSettings.IsVisible;

    // 마우스 시점 감도. 예전 UI: 설정 창의 값 그대로. 새 UI: 기본 감도 × 키트 설정의 배수 (곱하는 곳은 여기 한 곳)
    static float HbLookSens => UseNewUi ? SensDefault * HbSettings.MouseSensitivity : MouseSens;

    // 새 UI 설정의 '화면 흔들림'을 껐는가 (원본의 카메라 흔들림에도 적용한다)
    static bool HbShakeOff => UseNewUi && !HbSettings.ShakeEnabled;

    // 원본이 카메라 위치를 직접 흔드는 곳(오프닝 추락, 이륙 컷신)에 곱하는 값. 예전 UI에서는 늘 1
    static float HbShakeMul => UseNewUi ? HbScreenFx.ShakeScale : 1f;

    void HbSettingsOpen()
    {
        if (HbSettings.IsVisible) return;
        ClearUiSelection();
        HbSettings.Show();   // 타이틀에서는 HbTitleSync가 메뉴를 내렸다가 닫히면 다시 띄운다. 일시정지에서는 HbPause가 스스로 연다
    }

    void HbSettingsClose()
    {
        if (HbSettings.IsVisible) HbSettings.Hide();
    }

    // 키트 설정 값이 바뀔 때마다: 예전 설정 값(PlayerPrefs opt_*)에도 같은 뜻의 값을 적어 둔다.
    // 스위치를 꺼서 예전 설정 창으로 돌아가도 소리 크기·감도·품질·화면 모드가 어긋나지 않는다
    void HbSettingsChanged()
    {
        optVolume = Mathf.Clamp(Mathf.RoundToInt(HbSettings.Volume * VolumeSteps), 0, VolumeSteps);
        MouseSens = Mathf.Clamp(SensDefault * HbSettings.MouseSensitivity, SensMin, SensMax);
        optWindowed = !HbSettings.Fullscreen;
        SaveSettings();
        if (!Mathf.Approximately(hbFontScaleSeen, HbTheme.FontScale)) HbFontChanged();
    }

    float hbFontScaleSeen = 1f;   // 화면들을 마지막으로 맞춘 글자 크기 배수

    // 설정의 '글자 크기'가 바뀌었다: 키트가 HUD를 새로 만들었으니(HbSettings.SetLargeText) 값을 다시 채우고,
    // 이미 떠 있는 화면(말풍선, 튜토리얼 카드, 강화 창, 일시정지)은 새 크기로 다시 그리게 한다
    void HbFontChanged()
    {
        hbFontScaleSeen = HbTheme.FontScale;
        hbNovaLine = null;                        // 말하던 대사는 다음 프레임에 새 HUD 위에 다시 띄운다
        hbTutCardDirty = true;                    // 튜토리얼 카드 (HbStaging.cs HbTutCardSync)
        hbUpStamp = -1;                           // 강화 창
        HbBuildRebuild();                         // 전체 화면 강화 창 (HbUpgradeBuild.cs)
        RebuildTravelPanel();                     // 행성 이동 목록 (TravelPanel.cs)
        if (HbPause.IsVisible) hbPauseTableDirty = true;   // 일시정지 화면은 설정을 닫고 돌아올 때 다시 그린다 (HbInput.cs HbPauseTableRefresh)
        HomeboundUiBridge.OnThemeChanged();
    }

    // ---------- 일시정지 ----------

    int hbMenuClosedFrame = -1;   // 키트 일시정지 화면이 닫힌 프레임

    // 이번 프레임의 Esc를 키트 화면이 받는가 (Update의 Esc 처리가 건너뛴다).
    // 키트 화면의 갱신과 게임의 Update 가운데 어느 쪽이 먼저 도는지는 정해져 있지 않다. 어느 순서여도
    // Esc 한 번에 화면이 하나만 뜨고, 닫는 Esc가 같은 프레임에 다시 열지 않게 두 조건을 함께 본다
    bool HbEscTaken()
    {
        if (!UseNewUi) return false;
        return HbPause.IsVisible || HbSettings.IsVisible || HbKeys.IsVisible || Time.frameCount == hbMenuClosedFrame;
    }

    // PauseGame이 부른다. paused·소리·커서는 PauseGame이 이미 바꿨다
    void HbPauseShow()
    {
        HbPause.FreezeTime = false;
        HbPause.Show(HbPauseChosen);
    }

    // 키트 일시정지 화면에서 고른 것 (화면은 키트가 이미 내렸다)
    void HbPauseChosen(HbPauseChoice choice)
    {
        hbMenuClosedFrame = Time.frameCount;
        switch (choice)
        {
            case HbPauseChoice.Resume:
                ResumeGame();
                break;
            case HbPauseChoice.SaveAndQuit:
                // 원본의 '저장하고 종료하기'와 같다: 저장할 칸을 고르고(덮어쓰기는 한 번 더 확인) 타이틀로 돌아간다.
                // 칸 선택 창에서 '뒤로'를 누르면 HbPauseSync가 일시정지 화면을 다시 띄운다
                OpenSlotPicker(SlotMode.Save);
                break;
            default:
                QuitGame();   // 저장하고 끈다
                break;
        }
    }

    // 일시정지 중 매 프레임 (Update). 키트 일시정지 화면이 내려가 있고 다른 창도 없으면 다시 띄운다
    void HbPauseSync()
    {
        if (!UseNewUi || !paused || inTitle) return;
        HbPauseTableRefresh();   // 조작 키를 바꾸고 돌아왔으면 조작법 표를 다시 그린다 (HbInput.cs)
        if (slotMode != SlotMode.None || HbPause.IsVisible || HbSettings.IsVisible || HbKeys.IsVisible) return;
        HbPauseShow();
    }

    // ResumeGame·ReturnToTitle이 부른다 (여러 번 불러도 된다)
    void HbPauseHide()
    {
        if (!UseNewUi) return;
        hbMenuClosedFrame = Time.frameCount;
        hbMineWait = true;   // '계속하기'를 누른 마우스 버튼이 곧바로 채굴로 이어지지 않게 (HbInput.cs)
        if (HbSettings.IsVisible) HbSettings.Hide();   // 조작 키 바꾸기 화면도 함께 닫힌다
        if (HbPause.IsVisible) HbPause.Hide();
    }

    // ---------- 강화 창 ----------

    int[] hbUpMap;            // 키트 줄 번호 → Balance.Up 번호
    int hbUpProbeRows;        // 앞에서부터 이 줄 수까지가 '탐사선' 묶음
    HbUpgradeItem[] hbUpItems;
    long hbUpStamp = -1;
    bool hbUpShown;
    GameObject hbUpCanvasGo;

    // 줄 순서: 원본 강화 창의 두 열(탐사선 6종, 기지 6종)을 따르되, 탐사선 강화인 채집 증폭은 탐사선 묶음으로 옮긴다
    void HbUpgradeMap()
    {
        int n = Balance.Upgrades.Length;
        hbUpMap = new int[HbUpVisibleCount];
        int k = 0;
        for (int i = 0; i < n; i++) if (!Balance.IsRemoved(i) && HbUpIsProbe(i)) hbUpMap[k++] = i;
        hbUpProbeRows = k;
        for (int i = 0; i < n; i++) if (!Balance.IsRemoved(i) && !HbUpIsProbe(i)) hbUpMap[k++] = i;
    }

    // 창에 보이는 강화 수 (없앤 용암 코어는 뺀다)
    static int HbUpVisibleCount
    {
        get
        {
            int c = 0;
            for (int i = 0; i < Balance.Upgrades.Length; i++) if (!Balance.IsRemoved(i)) c++;
            return c;
        }
    }

    static bool HbUpIsProbe(int i) => i < Balance.ProbeUpgradeCount || i == (int)Balance.Up.Collect;

    // 다리가 매 프레임 부른다. 여닫는 조건은 원본 그대로다: 기지에서 F로 열고 닫고, Esc로 닫고, 기지에서 멀어지면 닫힌다 (upPanelOpen).
    // 일시정지·보상 창·이동·타이틀처럼 탐사 화면이 아닐 때는 내린다. 값이 바뀐 때에만 다시 그린다
    internal void HbUpgradeSync()
    {
        bool want = UseNewUi && HbExploring && UpgradePanelVisible();
        if (!want)
        {
            if (hbUpShown) { hbUpShown = false; HbBuildHide(); }
            return;
        }
        long stamp = HbUpgradeStamp();
        if (hbUpShown && stamp == hbUpStamp) return;
        hbUpStamp = stamp;
        hbUpItems = HbUpgradeItems();
        // 강화 창은 전체 화면 아이콘 격자로 띄운다 (HbUpgradeBuild.cs). 키트 강화 창은 이제 띄우지 않는다
        if (!hbUpShown)
        {
            hbUpShown = true;
            HbBuildShow();
        }
        else HbBuildRefresh();
    }

    // 강화 레벨·창고·회차가 바뀌면 달라지는 값 (구매, 제출, 드론·시추 입고, 회차 전환을 모두 잡는다)
    long HbUpgradeStamp()
    {
        var d = state.Data;
        long h = d.expedition;
        for (int i = 0; i < d.levels.Length; i++) h = h * 31 + d.levels[i];
        for (int i = 0; i < d.warehouse.Length; i++) h = h * 1000003 + System.BitConverter.DoubleToInt64Bits(d.warehouse[i]);
        return h;
    }

    // 잠긴 강화의 조건 글 (원본 강화 창과 같은 두 가지: 회차, 선행 강화)
    string HbUpLockNote(int i)
    {
        var def = Balance.Upgrades[i];
        if (!state.IsOpenInRun(i)) return "마지막 탐사부터";
        return Balance.Upgrades[(int)def.prereq].name + " Lv " + def.prereqLevel + " 필요";
    }

    HbUpgradeItem[] HbUpgradeItems()
    {
        if (hbUpMap == null || hbUpMap.Length != HbUpVisibleCount) HbUpgradeMap();
        int n = hbUpMap.Length;
        var items = new HbUpgradeItem[n];
        for (int k = 0; k < n; k++)
        {
            int i = hbUpMap[k];
            var def = Balance.Upgrades[i];
            string group = k < hbUpProbeRows ? "탐사선" : "탐사기지";
            if (!state.IsUnlocked(i))
            {
                items[k] = HbUpgradeItem.Locked(def.name, group, HbUpLockNote(i));
                continue;
            }

            int lvl = state.Level((Balance.Up)i);
            int goal = state.GoalLevel(i);
            bool maxed = state.IsMaxed(i);
            // 막대 기준: 최대가 있는 강화는 최대 레벨(기지/탐사선 강화는 이번 회차 상한), 무한 강화는 이번 회차 목표 레벨.
            // 무한 강화가 목표에 닿으면 0을 넘긴다: 키트가 '최대'로 보고 구매를 막지 않게 (목표를 넘겨도 계속 살 수 있다)
            //   무한 강화도 이제 회차별 최대가 있다 (Balance.RunLevelCap)
            int max = state.MaxLevelNow(i);

            string desc = HbUpDesc(i, def.desc);
            if (maxed)
            {
                desc += "\n<color=" + TcGold + ">" + (HbUpRunCapped(i) ? "지금 올릴 수 있는 최대 레벨 · 지구에 다녀오면 더 올릴 수 있습니다" : "최대 레벨입니다") + "</color>";
            }
            else
            {
                string extra = state.EffectPreview(i);
                if (extra != null) extra = "<color=" + TcGood + ">효과  " + extra + "</color>";
                if (state.IsOverGoal(i))
                    extra = (extra != null ? extra + "  ·  " : "") + "<color=" + TcWarn + ">목표 초과: 비용 ×"
                          + Balance.Format(System.Math.Pow(Balance.OverGoalCostMul, lvl - goal + 1)) + "</color>";
                if (state.NeedsUpper(i))
                    extra = (extra != null ? extra + "  ·  " : "") + "<color=" + TcGold + ">" + Balance.OreName[state.UpperOre(i)] + " "
                          + Balance.UpperAmount + "개 추가 필요</color>";
                if (extra != null) desc += "\n" + extra;
            }
            items[k] = new HbUpgradeItem(def.name, group, lvl, max, HbLong(state.Cost(i)), state.CostOre(i), state.CanBuy(i), desc);
        }
        return items;
    }

    // 기지/탐사선 강화가 이번 회차 상한에 닿았지만 다음 회차에 더 오르는가
    bool HbUpRunCapped(int i) => state.IsRunCapped(i);

    // 키트 강화 창은 레벨을 "Lv 3 / 8", 비용을 "12,345"로만 적는다. 다시 그린 직후 글자만 게임 표기로 고쳐 쓴다 (키트 파일은 고치지 않는다):
    //  - 무한 강화: "Lv 3 / 목표 8", 목표를 채운 뒤에는 "Lv 9 · 목표 달성"
    //  - 비용: Balance.Format (1만 이상은 12.3K 처럼 줄인다)
    //  - 기지/탐사선 강화가 이번 회차 상한에 닿았으면 "이번 회차 최대"
    void HbUpgradePatchRows()
    {
        if (hbUpCanvasGo == null) hbUpCanvasGo = GameObject.Find("HbUpgradeCanvas");
        if (hbUpCanvasGo == null || hbUpItems == null) return;
        Transform content = hbUpCanvasGo.transform.Find("upgrade/panel/content");
        if (content == null) return;
        for (int k = 0; k < hbUpItems.Length; k++)
        {
            if (hbUpItems[k].locked) continue;
            // 지운 줄은 프레임 끝까지 꺼진 채 남아 있다: 이름이 같은 줄 가운데 켜져 있는 것이 새 줄이다
            Transform row = null;
            string rowName = "row" + k;
            for (int c = content.childCount - 1; c >= 0 && row == null; c--)
            {
                Transform t = content.GetChild(c);
                if (t.gameObject.activeSelf && t.name == rowName) row = t;
            }
            if (row == null) continue;

            int i = hbUpMap[k];
            var def = Balance.Upgrades[i];
            int lvl = hbUpItems[k].level;

            Text cost = HbTextOf(row.Find("cost"));
            if (cost == null) continue;
            if (state.IsMaxed(i))
            {
                if (HbUpRunCapped(i)) cost.text = "지금 최대";
                continue;
            }
            string want = Balance.Format(state.Cost(i));
            if (cost.text == want) continue;
            cost.text = want;
            // 글자 폭이 달라졌으니 왼쪽의 광물 아이콘을 다시 붙인다 (키트의 배치: 오른쪽 여백 16, 아이콘과의 간격 20)
            float cw = Mathf.Ceil(cost.preferredWidth);
            cost.rectTransform.sizeDelta = new Vector2(cw + 4f, cost.rectTransform.sizeDelta.y);
            var ore = row.Find("ore") as RectTransform;
            if (ore != null) ore.anchoredPosition = new Vector2(-16f - cw - 20f, ore.anchoredPosition.y);
        }
    }

    static Text HbTextOf(Transform t) => t != null ? t.GetComponent<Text>() : null;

    static void HbSetText(Transform t, string s)
    {
        Text label = HbTextOf(t);
        if (label != null && label.text != s) label.text = s;
    }

    // HandleUpgradeInput이 부른다: 강화 창이 보이고(기지 근처), 메뉴를 닫은 프레임이 아닐 때만 여기까지 온다.
    // 일시정지·보상 창·이동 중에는 Update가 HandleUpgradeInput까지 내려오지 않으므로 그동안 키트 강화 창은 입력을 받지 않는다
    void HbUpgradeInput()
    {
        if (!hbUpShown) return;
        if (hbBuildShown) { HbBuildKeys(); return; }   // 전체 화면 격자 (HbUpgradeBuild.cs)
        if (!HbUpgradePanel.IsVisible) return;
        if (Input.GetKeyDown(KeyCode.DownArrow)) HbUpgradePanel.MoveSelection(1);
        if (Input.GetKeyDown(KeyCode.UpArrow)) HbUpgradePanel.MoveSelection(-1);
        float wheel = Input.mouseScrollDelta.y;
        if (wheel < -0.01f) HbUpgradePanel.MoveSelection(1);
        else if (wheel > 0.01f) HbUpgradePanel.MoveSelection(-1);
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            // 살 수 없는 줄: 키트는 거절 소리만 낸다. 원본의 안내 문구를 함께 띄운다
            int k = HbUpgradePanel.Selected;
            if (hbUpMap != null && k >= 0 && k < hbUpMap.Length && !state.CanBuy(hbUpMap[k]))
                ShowFeedbackAs("자원이 부족하거나 아직 잠겨 있습니다", HbToastKind.Warn);
            HbUpgradePanel.Confirm();   // 살 수 있으면 HbUpgradeBuy가 불린다 (Enter 한 번에 한 번)
        }
    }

    // 키트 강화 창에서 Enter로 고른 줄: 원본 구매 함수를 그대로 부른다
    // (효과음·알림·저장, 기지/탐사선 강화 뒤의 보상 고르기 창까지 BuyUpgrade가 한다)
    void HbUpgradeBuy(int row)
    {
        if (hbUpMap == null || row < 0 || row >= hbUpMap.Length) return;
        if (!HbExploring) return;
        BuyUpgrade(hbUpMap[row]);
        HbUpgradeSync();   // 바뀐 값으로 바로 다시 그린다. 보상 창이 열렸으면 강화 창을 내린다
    }
}
