using HbUiKit;
using UnityEngine;
using UnityEngine.UI;

// 자동화의 보상 (설계안 4장): 자리를 비운 사이 쌓인 것을 보여 준다.
//  - 오프라인 보상 (지금은 꺼 둠: Balance.OfflineRewardEnabled = false): 이어하기 직후, 꺼져 있던 시간(최대 2시간)만큼 시추 설비가 쌓은 양을 한 화면으로 보여 주고 받는다.
//    켜 있을 때 생산량의 Balance.IdleRate배. 기준 시각은 저장할 때마다 적는다 (GameState.Save → lastSeenUtc).
//  - 기지 위 숫자: 다른 곳에 있는 동안 이 행성 기지에 쌓인 시추량을 기지 위에 띄운다. 기지에 다가가면 광물이 보유량 칸으로 날아든다.
//  - 생산 알림: 시추 설비가 1분 동안 쌓은 양을 알림 카드 한 장으로 묶어 보여 준다 (Drill.cs).
public partial class GameManager
{
    readonly double[] basePile = new double[Balance.Planets.Length];   // 플레이어가 기지 곁을 떠난 뒤 행성마다 쌓인 시추량
    Text pileLabel;
    double pileShownValue = -1;

    // 이어하기 직후 (SaveSlots.cs): 화면 순서를 정한다. 한 번에 하나만 뜬다
    //   1) 못 끝낸 회차 끝 화면(기록 → 회차 보상 → 연구, 마지막 엔딩 뒤 첫 이어하기 포함) → 회차 시작 대사 → 2) 오프라인 보상(꺼져 있으면 건너뜀) → 3) 갈림길(Update의 TryOfferFork)
    void ResumeAfterLoad(double away)
    {
        PayPendingAchievements(true);   // 이 세이브가 아직 받지 않은 도전 과제 보상 (다른 칸·패치 전 달성분, Achievements.cs)
        if (GameState.RunEndResumeOf(state.Data) != GameState.RunEndResume.None) { ResumeRunEnd(away); return; }   // 오프라인 보상은 연구 창을 닫은 뒤 (Prestige.CloseExpeditionScreen)
        if (!OfferOfflineReward(away) && state.Data.rewardPending > 0) OpenRewardPanel();
    }

    // 이어하기 직후 부른다. 화면을 띄웠으면 true (받은 뒤 밀린 강화 보상 창을 연다)
    bool OfferOfflineReward(double seconds)
    {
        if (!Balance.OfflineRewardEnabled) return false;   // 오프라인 보상은 꺼 두었다 (화면 검수 -uishots도 띄우지 않는다)
        seconds = System.Math.Min(seconds, state.IdleCap);
        if (seconds < Balance.IdleMinSeconds || !state.HasDrill) return false;
        var gain = state.OfflineGain(seconds);
        var names = new string[gain.Length];
        var amounts = new long[gain.Length];
        bool any = false;
        for (int k = 0; k < gain.Length; k++)
        {
            names[k] = Balance.OreName[k];
            amounts[k] = (long)System.Math.Min(gain[k], long.MaxValue / 4);
            if (amounts[k] > 0) any = true;
        }
        if (!any) return false;
        GameLog.Write("오프라인 보상 제시: " + HbIdle.Duration(seconds));
        HbIdle.CapSeconds = state.IdleCap;
        HbIdle.MinSeconds = Balance.IdleMinSeconds;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        return HbIdle.ShowReport(seconds, names, amounts, () =>
        {
            for (int k = 0; k < gain.Length; k++) state.Data.warehouse[k] += gain[k];
            state.Save();
            Sfx.Play("collect");
            // 도전 과제 '자리를 비운 사이'는 '서리 사냥꾼'으로 바뀌었다 (Achievements.cs)
            GameLog.Write("오프라인 보상 받음");
            uiConsumedFrame = Time.frameCount;
            if (!inTitle)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                if (state.Data.rewardPending > 0) OpenRewardPanel();
            }
        });
    }

    // 시추 설비가 행성 p의 기지에 쌓았다 (Drill.cs)
    void PileAdd(int p, double amount)
    {
        if (p >= 0 && p < basePile.Length) basePile[p] += amount;
    }

    // 매 프레임: 지금 행성 기지 위에 쌓인 양을 띄우고, 기지에 오면 받는 연출을 한다
    void UpdateBasePile()
    {
        if (planetIndex < 0 || planetIndex >= basePile.Length) return;
        double pile = basePile[planetIndex];
        if (pile > 0 && AtBase())
        {
            basePile[planetIndex] = 0;
            int ore = Balance.Planets[planetIndex].ore;
            Vector3 at = BaseOrigin + Vector3.up * 6f;
            HbWorldFx.Camera = cam;
            HbWorldFx.FloatText(at, "+" + Balance.Format(pile), HbTheme.Gold, 40);
            HbWorldFx.FlyOre(ore, at, 5);
            HbStage.Sfx("collect");
            pile = 0;
        }
        bool show = pile >= 1 && HbExploring;
        if (show && pileLabel == null)
        {
            pileLabel = HbUI.Label("basePile", HbHud.FxLayer, "", 30, HbTheme.Gold, TextAnchor.MiddleCenter, true);
            HbUI.Place(pileLabel.rectTransform, HbUI.MC, HbUI.MC, Vector2.zero, new Vector2(360f, 44f));
            pileLabel.raycastTarget = false;
        }
        if (pileLabel == null) return;
        Vector2 local = Vector2.zero;
        HbWorldFx.Camera = cam;
        if (show && !HbWorldFx.ToLocal(BaseOrigin + Vector3.up * (BaseMaxR(planetIndex) * 0.6f + 4f), out local)) show = false;
        if (pileLabel.gameObject.activeSelf != show) pileLabel.gameObject.SetActive(show);
        if (!show) return;
        pileLabel.rectTransform.anchoredPosition = local;
        if (pile != pileShownValue)   // 쌓인 양이 바뀐 프레임에만 글자를 새로 만든다
        {
            pileShownValue = pile;
            pileLabel.text = "+" + Balance.Format(pile) + " 쌓임";
        }
    }

    void ResetBasePile()
    {
        System.Array.Clear(basePile, 0, basePile.Length);
        if (pileLabel != null) pileLabel.gameObject.SetActive(false);
    }
}
