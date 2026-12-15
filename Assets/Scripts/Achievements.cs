using HbUiKit;
using UnityEngine;

// 도전 과제 (설계안 7장): 엔딩 뒤에도 할 거리를 남긴다. 기록과 달성 알림·목록 화면은 키트의 HbAchievements가 맡는다 (PlayerPrefs, 세이브 칸과 상관없이 하나).
// 목록은 타이틀 메뉴 '도전 과제'에서 본다. 손 기술(타이밍)이나 화물 무게에 기대는 과제는 없다: 고르기·자동화·탐험 쪽으로 둔다.
public partial class GameManager
{
    const string AchFirstReturn = "first_return", AchForks = "forks", AchIdle = "idle", AchDrone = "drone",
        AchFullCargo = "full_cargo", AchBases = "bases", AchOneScan = "one_scan", AchEvolveMax = "evolve_max",
        AchSpeedrun = "speedrun", AchHarmony = "harmony", AchRuns = "runs";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void DefineAchievements()
    {
        HbAchievements.All.Clear();   // 키트 기본 목록(타이밍·화물 무게 과제 포함) 대신 이 게임의 목록을 쓴다
        HbAchievements.Define(AchFirstReturn, "첫 귀환", "지구에 처음 도착한다");
        HbAchievements.Define(AchForks, "갈림길", "한 번의 탐사에서 강화 갈림길 다섯을 모두 고른다");
        HbAchievements.Define(AchIdle, "자리를 비운 사이", "게임을 껐다 켜서 기지가 쌓아 둔 광물을 받는다");
        HbAchievements.Define(AchDrone, "택배 기사", "드론을 50번 보낸다", 50);
        HbAchievements.Define(AchFullCargo, "만선", "화물칸을 30번 가득 채운다", 30);
        HbAchievements.Define(AchBases, "네 개의 집", "네 행성 모두에 탐사기지를 세운다");
        HbAchievements.Define(AchOneScan, "눈 감고도", "스캔 한 번에 광물 10곳을 새로 찾는다", 10);
        HbAchievements.Define(AchEvolveMax, "최종 강화", "기지·탐사선 강화를 Lv 12까지 올린다");
        HbAchievements.Define(AchSpeedrun, "20분", "한 번의 탐사를 20분 안에 끝낸다");
        HbAchievements.Define(AchHarmony, "하모니 호의 기록", "하모니 호의 기록 조각을 모두 모은다", HarmonyLogCount);
        HbAchievements.Define(AchRuns, "다시, 또다시", "탐사를 5번 끝낸다", 5);
    }

    // 한 회차를 끝냈을 때 (지구 도착 · 마지막 엔딩)
    void AchieveRunDone(double runSeconds)
    {
        HbAchievements.Unlock(AchFirstReturn);
        HbAchievements.Add(AchRuns);
        if (runSeconds > 0 && runSeconds < 20 * 60) HbAchievements.Unlock(AchSpeedrun);
    }
}
