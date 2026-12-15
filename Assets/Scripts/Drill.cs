using UnityEngine;

// 시추 설비: 지금 서 있는 행성에 기지가 있으면 그 행성의 광석이 일정 시간마다 창고에 쌓인다.
// 다른 행성의 기지는 쌓지 않는다 (사용자 피드백 2026-12-15: 기지 네 곳이 다른 행성 광물까지 한꺼번에 줘서
//   용암·보라로 사는 강화를 얼음 행성에 서서 다 살 수 있었다. 밸런스는 Tools/balance_sim.py의 drill_local 규칙).
// 강화할수록 주기가 짧아진다. 비행 중(행성 사이)에는 쌓이지 않는다. 게임이 꺼져 있던 동안도 쌓이지 않는다 (Balance.OfflineRewardEnabled).
public partial class GameManager
{
    float drillTimer = -1f;   // 다음 시추까지 남은 시간 (-1이면 아직 시작 전)
    const float DrillNoticeEvery = 60f;   // 시추 알림 간격 (초): 매번 띄우면 너무 잦았다
    float drillNoticeTimer = DrillNoticeEvery;
    readonly double[] drillSum = new double[Balance.OreName.Length];   // 지난 알림 뒤로 쌓인 양 (광물별. 행성을 옮기면 옮긴 행성 몫이 따로 쌓인다)

    // 시추가 쌓이는 행성 (없으면 -1): 지금 서 있는 행성. 비행 중이면 -1 (기지가 있는지는 GameState.DrillTick이 본다)
    int DrillPlanet => traveling ? -1 : planetIndex;

    void UpdateDrill(float dt)
    {
        if (paused || inTitle || !state.HasDrill) return;
        float interval = state.DrillInterval;
        if (drillTimer < 0f) drillTimer = interval;
        drillTimer -= dt;
        if (drillTimer > 0f) return;
        drillTimer += interval;

        int p = DrillPlanet;
        int ore = state.DrillTick(p, out double amount);   // 지금 행성 기지만, 그 행성 광물만 (GameState.DrillTick)
        if (ore >= 0)
        {
            drillSum[ore] += amount;
            if (!AtBase()) PileAdd(p, amount);   // 기지 곁에 없을 때 쌓인 양은 기지 위에 "+N 쌓임"으로 띄운다 (Idle.cs)
            SaveSoon();
        }

        // 알림은 DrillNoticeEvery초마다 그동안 쌓인 양을 합쳐 한 장 (그동안 머문 행성의 광물만. 보통 하나)
        drillNoticeTimer -= interval;
        if (drillNoticeTimer > 0f) return;
        drillNoticeTimer = DrillNoticeEvery;
        var sb = new System.Text.StringBuilder();
        for (int o = 0; o < drillSum.Length; o++)
        {
            if (drillSum[o] > 0)
            {
                if (sb.Length > 0) sb.Append("  ·  ");
                sb.Append(Balance.OreName[o]).Append(" +").Append(Balance.Format(drillSum[o]));
            }
            drillSum[o] = 0;
        }
        if (sb.Length == 0) return;
        string line = sb.ToString();
        if (UseNewUi) HbUiKit.HbToast.Show("기지 생산 · 1분", line, HbUiKit.HbToastKind.Reward);
        else ShowFeedback("기지 생산 (1분): " + line);
    }
}
