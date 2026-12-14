using UnityEngine;

// 시추 설비: 기지가 세워진 행성마다 그 행성의 광석이 일정 시간마다 창고에 쌓인다.
// 강화할수록 주기가 짧아진다. 이동 중에도 돌아가며, 게임이 실행 중일 때만 쌓인다.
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

        // (기지 시추기 모형을 위아래로 움직이던 코드는 지웠다: 단계별 기지 모델이 있으면 그 모형은 숨겨져 보이지 않았다)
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
            any = true;
        }
        if (any) SaveSoon();

        // 알림은 매번이 아니라 DrillNoticeEvery초마다 그동안 쌓인 양을 합쳐 한 번 (다른 알림이 떠 있으면 다음으로 미룬다)
        drillNoticeTimer -= interval;
        if (drillNoticeTimer > 0f || feedbackTimer > 0f) return;
        var sb = new System.Text.StringBuilder();
        for (int o = 0; o < drillSum.Length; o++)
        {
            if (drillSum[o] <= 0) continue;
            if (sb.Length > 0) sb.Append("  ");
            sb.Append(Balance.OreName[o]).Append(" +").Append(Balance.Format(drillSum[o]));
            drillSum[o] = 0;
        }
        drillNoticeTimer = DrillNoticeEvery;
        if (sb.Length > 0) ShowFeedback("시추 설비 (" + (int)DrillNoticeEvery + "초): " + sb);
    }
}
