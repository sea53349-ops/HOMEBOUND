using HbUiKit;
using UnityEngine;

// 도전 과제 (설계안 7장): 엔딩 뒤에도 할 거리를 남긴다. 기록과 달성 알림·목록 화면은 키트의 HbAchievements가 맡는다 (PlayerPrefs, 세이브 칸과 상관없이 하나).
// 목록은 타이틀 메뉴 '도전 과제'에서 본다. 달성하면 그때 하고 있는 세이브에 항성 데이터 +1 (Balance.AchievementStarData). 손 기술(타이밍)이나 화물 무게에 기대는 과제는 없다: 고르기·자동화·탐험 쪽으로 둔다.
public partial class GameManager
{
    const string AchFirstReturn = "first_return", AchForks = "forks", AchFrost = "frost_hunter", AchDrone = "drone",
        AchFullCargo = "full_cargo", AchBases = "bases", AchOneScan = "one_scan", AchEvolveMax = "evolve_max",
        AchSpeedrun = "speedrun", AchHarmony = "harmony", AchRuns = "runs";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void DefineAchievements()
    {
        HbAchievements.All.Clear();   // 키트 기본 목록(타이밍·화물 무게 과제 포함) 대신 이 게임의 목록을 쓴다
        HbAchievements.Define(AchFirstReturn, "첫 귀환", "지구에 처음 도착한다");
        HbAchievements.Define(AchForks, "갈림길", "한 번의 탐사에서 강화 갈림길 다섯을 모두 고른다");
        // 예전 '자리를 비운 사이'(id "idle", 오프라인 보상 받기)를 바꿨다. 같은 id를 쓰면 이미 달성한 사람에게 새 과제가 거저 달성으로 남아 새 id를 쓴다
        HbAchievements.Define(AchFrost, "서리 사냥꾼", "눈보라가 지나가기 전에 서리 매장지를 모두 캔다");
        HbAchievements.Define(AchDrone, "택배 기사", "드론을 50번 보낸다", 50);
        HbAchievements.Define(AchFullCargo, "만선", "화물칸을 30번 가득 채운다", 30);
        HbAchievements.Define(AchBases, "네 개의 집", "네 행성 모두에 탐사기지를 세운다");
        HbAchievements.Define(AchOneScan, "눈 감고도", "스캔 한 번에 광물 10곳을 새로 찾는다", 10);
        HbAchievements.Define(AchEvolveMax, "최종 강화", "기지·탐사선 강화를 Lv 9까지 올린다");
        HbAchievements.Define(AchSpeedrun, "20분", "한 번의 탐사를 20분 안에 끝낸다");
        HbAchievements.Define(AchHarmony, "하모니 호의 기록", "하모니 호의 기록 조각을 모두 모은다", HarmonyLogCount);
        HbAchievements.Define(AchRuns, "다시, 또다시", "탐사를 5번 끝낸다", 5);
        HbAchievements.Unlocked -= OnAchievementUnlocked;   // 도메인을 다시 불러오지 않는 설정에서 두 번 붙지 않게
        HbAchievements.Unlocked += OnAchievementUnlocked;
    }

    // 달성 보상: 지금 하고 있는 세이브에 항성 데이터 +1 (연구에 쓴다). 도전 과제는 칸과 상관없이 한 번뿐이라 보상도 한 번뿐이다
    static void OnAchievementUnlocked(string id)
    {
        var gm = Hb;
        if (gm == null || gm.inTitle || gm.state == null) return;
        gm.state.Data.starData += Balance.AchievementStarData;
        gm.state.Save();
        GameLog.Write("도전 과제 보상: " + id + " → 항성 데이터 +" + Balance.AchievementStarData);
        if (UseNewUi) HbToast.Show("도전 과제 보상", "항성 데이터 +" + Balance.Format(Balance.AchievementStarData) + " · 연구에 쓸 수 있습니다", HbToastKind.Reward);
        if (gm.expeditionOpen && gm.expeditionPanel != null) gm.RefreshExpeditionUI();
    }

    // 한 회차를 끝냈을 때 (지구 도착 · 마지막 엔딩)
    void AchieveRunDone(double runSeconds)
    {
        HbAchievements.Unlock(AchFirstReturn);
        HbAchievements.Add(AchRuns);
        if (runSeconds > 0 && runSeconds < 20 * 60) HbAchievements.Unlock(AchSpeedrun);
    }
}
