// 무한 모드 최고 기록·목표 사다리 요약 (메타 진행 담당). 타이틀·연구 창(UI 담당)이 EndlessRecordSummary를 불러 보여 준다.
//   목표 사다리 수치는 Balance.EndlessGoals, 판정·보상은 GameState.PayEndlessGoals (CompleteExpedition에서 한 번씩)
//   화면에 회차 숫자를 쓰지 않는다: 무한 모드는 '끝낸 무한 탐사 n번'처럼 횟수로 적는다
public partial class GameManager
{
    // 두 줄 요약 (null이면 보여 줄 기록이 없다: 무한 모드 탐사를 아직 하나도 끝내지 않았다)
    //   1줄: "무한 모드 · 끝낸 탐사 5번 · 최단 7:12 · 최고 데이터 48"
    //   2줄: "목표 3/7 · 다음: 무한 탐사 7번 끝내기 (5/7)"  (모두 이루면 "목표 7/7 · 모두 이뤘어요")
    internal string EndlessRecordSummary() => EndlessRecordSummaryOf(state != null ? state.Data : null);

    // 세이브 칸 하나의 요약 (타이틀에서 칸별로 보여 줄 때. GameState.SlotSummary와 같은 쓰임)
    internal static string EndlessRecordSummaryOf(SaveData d)
    {
        if (d == null || d.freeRuns <= 0) return null;
        string line1 = "무한 모드 · 끝낸 탐사 " + d.freeRuns + "번"
            + (d.freeBestSeconds > 0 ? " · 최단 " + Clock(d.freeBestSeconds) : "")
            + (d.freeBestGain > 0 ? " · 최고 데이터 " + Balance.Format(d.freeBestGain) : "");
        int total = Balance.EndlessGoals.Length, done = 0;
        for (int i = 0; i < total; i++) if ((d.ladderDone & (1 << i)) != 0) done++;
        int next = GameState.NextEndlessGoal(d);
        string line2 = "목표 " + done + "/" + total + " · " + (next < 0 ? "모두 이뤘어요" : "다음: " + GameState.EndlessGoalText(next) + " (" + EndlessGoalProgress(d, next) + ")");
        return line1 + "\n" + line2;
    }

    // 목표 진행 ("5/7", "312/600")
    static string EndlessGoalProgress(SaveData d, int i)
    {
        var g = Balance.EndlessGoals[i];
        return g.freeRuns > 0 ? System.Math.Min(d.freeRuns, g.freeRuns) + "/" + g.freeRuns
            : Balance.Format(System.Math.Min(d.starDataTotal, g.dataTotal)) + "/" + Balance.Format(g.dataTotal);
    }

    // 회차 끝 기록 화면의 사다리 한 줄 (RunEnd.ShowRunEnd). 이번에 이룬 목표가 있으면 이름과 보상, 무한 모드면 다음 목표. 그 밖에는 null
    static string EndlessLadderLine(SaveData d)
    {
        if (d == null) return null;
        if (d.runEndLadder != 0)
        {
            var names = new System.Collections.Generic.List<string>();
            for (int i = 0; i < Balance.EndlessGoals.Length; i++) if ((d.runEndLadder & (1 << i)) != 0) names.Add(Balance.EndlessGoals[i].name);
            return string.Join(", ", names) + " · 항성 데이터 +" + Balance.Format(d.runEndLadderGain);
        }
        if (d.runEndRun <= Balance.FinalExpedition && !GameState.RunEndIsFinal(d)) return null;
        int next = GameState.NextEndlessGoal(d);
        if (next < 0) return null;
        return GameState.EndlessGoalText(next) + " (" + EndlessGoalProgress(d, next) + ") · 보상 +" + Balance.Format(GameState.EndlessGoalReward(d, next));
    }
}
