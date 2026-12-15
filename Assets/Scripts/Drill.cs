using UnityEngine;

// 시추 설비: 기지가 세워진 행성마다 그 행성의 광석이 일정 시간마다 창고에 쌓인다.
// 강화할수록 주기가 짧아진다. 이동 중에도 돌아간다. 게임이 꺼져 있던 동안은 쌓이지 않는다 (오프라인 보상 꺼짐: Balance.OfflineRewardEnabled).
public partial class GameManager
{
    float drillTimer = -1f;   // 다음 시추까지 남은 시간 (-1이면 아직 시작 전)
    const float DrillNoticeEvery = 60f;   // 시추 알림 간격 (초): 매번 띄우면 너무 잦았다
    float drillNoticeTimer = DrillNoticeEvery;
    readonly double[] drillSum = new double[Balance.OreName.Length];   // 지난 알림 뒤로 쌓인 양

    void UpdateDrill(float dt)
    {
        if (paused || inTitle || !state.HasDrill) return;
        float interval = state.DrillInterval;
        if (drillTimer < 0f) drillTimer = interval;
        drillTimer -= dt;
        if (drillTimer > 0f) return;
        drillTimer += interval;

        bool any = false;
        for (int p = 0; p < Balance.Planets.Length; p++)
        {
            if (!state.IsBaseBuilt(p)) continue;
            int ore = Balance.Planets[p].ore;
            double amount = state.DrillAmount;   // 무한 강화·시추 효율 연구 반영
            state.Data.warehouse[ore] += amount;
            drillSum[ore] += amount;
            if (p != planetIndex || !AtBase()) PileAdd(p, amount);   // 기지 곁에 없을 때 쌓인 양은 기지 위에 띄운다 (Idle.cs)
            any = true;
        }
        if (any) SaveSoon();

        // 알림은 DrillNoticeEvery초마다 그동안 쌓인 양을 합쳐 한 장. 다른 행성 기지의 생산을 알려 주는 것이라 지금 행성 몫은 빼고 적는다
        drillNoticeTimer -= interval;
        if (drillNoticeTimer > 0f) return;
        drillNoticeTimer = DrillNoticeEvery;
        int here = planetIndex >= 0 && planetIndex < Balance.Planets.Length ? Balance.Planets[planetIndex].ore : -1;
        var sb = new System.Text.StringBuilder();
        for (int o = 0; o < drillSum.Length; o++)
        {
            if (drillSum[o] > 0 && o != here)
            {
                if (sb.Length > 0) sb.Append("  ·  ");
                sb.Append(Balance.OreName[o]).Append(" +").Append(Balance.Format(drillSum[o]));
            }
            drillSum[o] = 0;
        }
        if (sb.Length == 0) return;
        if (UseNewUi) HbUiKit.HbToast.Show("기지 생산 · 1분", sb.ToString(), HbUiKit.HbToastKind.Reward);
        else ShowFeedback("기지 생산 (1분): " + sb);
    }
}
