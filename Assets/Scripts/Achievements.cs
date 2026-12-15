using HbUiKit;
using UnityEngine;

// 도전 과제 (설계안 7장): 엔딩 뒤에도 할 거리를 남긴다. 기록과 달성 알림·목록 화면은 키트의 HbAchievements가 맡는다 (PlayerPrefs, 세이브 칸과 상관없이 하나).
// 목록은 타이틀 메뉴 '도전 과제'에서 본다. 달성하면 그때 하고 있는 세이브에 항성 데이터를 준다: 이 세이브의 한 탐사 최고 데이터 × 20% (GameState.AchievementRewardOf, Balance.AchievementGainShare). 손 기술(타이밍)이나 화물 무게에 기대는 과제는 없다: 고르기·자동화·탐험 쪽으로 둔다.
public partial class GameManager
{
    const string AchFirstReturn = "first_return", AchForks = "forks", AchFrost = "frost_hunter", AchDrone = "drone",
        AchFullCargo = "full_cargo", AchBases = "bases", AchOneScan = "one_scan", AchEvolveMax = "evolve_max",
        AchSpeedrun = "speedrun", AchHarmony = "harmony", AchRuns = "runs",
        AchForkCards = "fork_cards", AchFreeRuns = "free_runs", AchFreeBest = "free_best", AchFreeFast = "free_fast";
    // 세이브의 보상 비트 순서 (SaveData.achRewarded). 뒤에만 붙인다: 순서를 바꾸면 옛 세이브의 비트가 다른 과제를 가리킨다
    //   예전 '갈림길'(id "forks": 한 탐사에서 다섯을 모두 고른다)은 새 트리거에서 강화만 하면 저절로 되어 '모든 길'로 바꿨다. 자리(1번)는 비워 둔다
    static readonly string[] AchIds = { AchFirstReturn, AchForks, AchFrost, AchDrone, AchFullCargo, AchBases, AchOneScan, AchEvolveMax,
        AchSpeedrun, AchHarmony, AchRuns, AchForkCards, AchFreeRuns, AchFreeBest, AchFreeFast };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void DefineAchievements()
    {
        HbAchievements.All.Clear();   // 키트 기본 목록(타이밍·화물 무게 과제 포함) 대신 이 게임의 목록을 쓴다
        HbAchievements.Define(AchFirstReturn, "첫 귀환", "지구에 처음 도착한다");
        HbAchievements.Define(AchForkCards, "모든 길", "갈림길 카드 " + GameState.ForkCardTotal + "장을 모두 한 번씩 골라 본다", GameState.ForkCardTotal);
        // 예전 '자리를 비운 사이'(id "idle", 오프라인 보상 받기)를 바꿨다. 같은 id를 쓰면 이미 달성한 사람에게 새 과제가 거저 달성으로 남아 새 id를 쓴다
        HbAchievements.Define(AchFrost, "재해 매장지 사냥꾼", "재해가 끝나기 전에 그 재해의 매장지(빛 기둥)를 모두 캔다");   // id는 예전 '서리 사냥꾼' 그대로 (달성 기록 유지)
        HbAchievements.Define(AchDrone, "택배 기사", "드론을 50번 보낸다", 50);
        HbAchievements.Define(AchFullCargo, "만선", "화물칸을 30번 가득 채운다", 30);
        HbAchievements.Define(AchBases, "네 개의 집", "네 행성 모두에 탐사기지를 세운다");
        HbAchievements.Define(AchOneScan, "눈 감고도", "스캔 한 번에 광물 10곳을 새로 찾는다", 10);
        HbAchievements.Define(AchEvolveMax, "최종 강화", "기지·탐사선 강화를 Lv 9까지 올린다");
        HbAchievements.Define(AchSpeedrun, "20분", "한 번의 탐사를 " + (Balance.AchSpeedrunSeconds / 60) + "분 안에 끝낸다");
        DefineHarmonyAchievement();   // 조각을 하나도 찾기 전에는 이름을 ???로 (HarmonyLogs.cs)
        HbAchievements.Define(AchRuns, "다시, 또다시", "탐사를 5번 끝낸다", 5);
        // 무한 모드 (엔딩 뒤)
        HbAchievements.Define(AchFreeRuns, "끝없는 항로", "무한 모드 탐사를 3번 끝낸다", 3);
        HbAchievements.Define(AchFreeBest, "기록 경신", "무한 모드에서 최단 기록을 한 번 더 줄인다");
        // sim(balance_sim.py free) 무한 탐사 한 판 6~8분(최적 플레이). 실제 플레이는 걷기·카드·재해로 1.5~2배라 15분은 잘 짠 판이면 닿는다
        HbAchievements.Define(AchFreeFast, "궤도 위의 일상", "무한 모드 탐사를 " + (Balance.AchFreeFastSeconds / 60) + "분 안에 끝낸다");
        HbAchievements.Unlocked -= OnAchievementUnlocked;   // 도메인을 다시 불러오지 않는 설정에서 두 번 붙지 않게
        HbAchievements.Unlocked += OnAchievementUnlocked;
    }

    // 달성 보상: 지금 하고 있는 세이브에 항성 데이터 (연구에 쓴다. 한 탐사 최고 데이터의 20%, 최소 1). 달성 기록은 칸과 상관없이 하나지만 보상은 세이브 칸마다 한 번씩:
    //   받은 과제는 세이브의 비트(SaveData.achRewarded)에 남기고, 다른 칸이나 이 패치 전에 달성한 과제는 이어하기 때 몰아서 준다.
    //   AchIds 1번(없어진 옛 '갈림길')은 보상을 주지 않는다 (GameState.AchNoRewardMask)
    static void OnAchievementUnlocked(string id)
    {
        var gm = Hb;
        if (gm == null || gm.inTitle || gm.state == null) return;
        gm.PayPendingAchievements(false);
    }

    // 달성했지만 이 세이브가 아직 보상을 받지 않은 과제를 모두 준다. 준 개수
    int PayPendingAchievements(bool onLoad)
    {
        if (state == null) return 0;
        var unlocked = new bool[System.Math.Min(AchIds.Length, 31)];
        for (int i = 0; i < unlocked.Length; i++) unlocked[i] = HbAchievements.IsUnlocked(AchIds[i]);
        int pay = GameState.AchievementPayMask(state.Data.achRewarded, unlocked);
        int n = 0;
        for (int i = 0; i < unlocked.Length; i++) if ((pay & (1 << i)) != 0) n++;
        if (n == 0) return 0;
        state.Data.achRewarded |= pay;
        double gain = n * GameState.AchievementRewardOf(state.Data);
        state.Data.starData += gain;
        state.Save();
        GameLog.Write("도전 과제 보상: " + n + "개 → 항성 데이터 +" + gain + (onLoad ? " (이어하기 때 몰아서)" : ""));
        HbToast.Show("도전 과제 보상", (onLoad ? "이 기록에서 아직 받지 않은 과제 " + n + "개 · " : "") + "항성 데이터 +" + Balance.Format(gain) + " · 연구에 쓸 수 있어요", HbToastKind.Reward);
        if (expeditionOpen && expeditionPanel != null) RefreshExpeditionUI();
        return n;
    }

    // 한 회차를 끝냈을 때 (지구 도착 · 마지막 엔딩)
    // CompleteExpedition 전에 부른다 (무한 모드 기록은 아직 이번 회차를 넣기 전 값)
    void AchieveRunDone(double runSeconds)
    {
        HbAchievements.Unlock(AchFirstReturn);
        HbAchievements.Add(AchRuns);
        if (runSeconds > 0 && runSeconds < Balance.AchSpeedrunSeconds) HbAchievements.Unlock(AchSpeedrun);
        if (state.Data.expedition > Balance.FinalExpedition)
        {
            HbAchievements.Report(AchFreeRuns, state.Data.freeRuns + 1);
            if (runSeconds > 0 && state.Data.freeBestSeconds > 0 && runSeconds < state.Data.freeBestSeconds) HbAchievements.Unlock(AchFreeBest);
            if (runSeconds > 0 && runSeconds < Balance.AchFreeFastSeconds) HbAchievements.Unlock(AchFreeFast);
        }
    }
}
