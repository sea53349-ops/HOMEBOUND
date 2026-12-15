using UnityEngine;

// 행성 규칙 (설계안 5장): 크리스탈 행성의 광물은 스캔한 뒤 Balance.CrystalVisibleSeconds초만 보이고 다시 숨는다.
// 2회차부터 켠다 (Balance.CrystalHideFromRun): 회차마다 같은 행성을 돌더라도 하는 방식이 달라지게.
// 캐고 있는 광물은 숨지 않는다. 숨은 광물은 스캔 기록도 지워져 다시 스캔해야 보인다 (광역 채굴·표식도 보이는 것만 쓴다).
public partial class GameManager
{
    float crystalCheck;

    bool CrystalRuleOn => planetIndex >= 0 && planetIndex < Balance.Planets.Length
        && Balance.Planets[planetIndex].ore == Balance.CrystalOre && state.Data.expedition >= Balance.CrystalHideFromRun;

    void UpdateCrystalRule(float dt)
    {
        if (!CrystalRuleOn) return;
        crystalCheck -= dt;
        if (crystalCheck > 0f) return;
        crystalCheck = 0.25f;
        var target = IsMining() ? TargetDeposit() : null;
        float now = Time.time;
        foreach (var d in deposits)
        {
            if (d == null || d.t == null || !d.scanned) continue;
            if (d.shownAt < 0f) { d.shownAt = now; continue; }   // 불러온 세이브에서 이미 보이던 광물은 지금부터 잰다
            if (d == target || d.progress > 0f) { d.shownAt = now; continue; }   // 캐는 중이면 계속 보인다
            if (now - d.shownAt < CrystalVisibleSeconds) continue;
            d.scanned = false;
            d.shownAt = -1f;
            state.ClearScanned(d.index);
            ShowDeposit(d, false);
            if (d.beam != null) { Destroy(d.beam.gameObject); d.beam = null; }   // 다시 스캔하면 빛 기둥을 새로 세운다
            if (d.core != null) { Destroy(d.core.gameObject); d.core = null; }
        }
    }

    // 크리스탈 행성에 내렸을 때 한 번 알린다 (규칙이 켜진 회차)
    void CrystalRuleLanded(int p)
    {
        if (p < 0 || p >= Balance.Planets.Length || Balance.Planets[p].ore != Balance.CrystalOre || state.Data.expedition < Balance.CrystalHideFromRun) return;
        if (UseNewUi) HbUiKit.HbToast.Show("행성 규칙", "이곳의 광물은 스캔한 뒤 " + (int)CrystalVisibleSeconds + "초만 보입니다", HbUiKit.HbToastKind.Warn);
        else ShowFeedback("이곳의 광물은 스캔한 뒤 " + (int)CrystalVisibleSeconds + "초만 보입니다");
    }

    // 갈림길 '집중 스캔': 2배 오래 보인다
    float CrystalVisibleSeconds => Balance.CrystalVisibleSeconds * (state.ForkIs(Balance.ForkScan, 1) ? Balance.ForkFocusCrystalMul : 1f);
}
