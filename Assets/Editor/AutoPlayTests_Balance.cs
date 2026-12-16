using System;
using UnityEngine;

// 밸런스: 광물 단단함·채굴 팔·엔진 Lv16·엔진 세이브 이관 테스트. AutoPlayBuild.TestRules에서 부른다 (연결은 통합 담당). 이 파일은 밸런스 담당만 고친다.
//   수치 근거는 Balance.OreHardness 위 설명과 Tools/balance_sim.py
public static partial class AutoPlayBuild
{
    // 광물 하나의 타격 수 (곡괭이 0.5초에 한 번, 최소 2 = HbStaging.HbMineHitsTotal)
    static int BalanceHits(int run, int ore, int miningLv)
    {
        var g = new GameState(); g.ResetData();
        g.Data.expedition = run;
        g.Data.levels[(int)Balance.Up.Mining] = miningLv;
        return Math.Max(2, Mathf.CeilToInt(g.MineSecondsAt(ore) / 0.5f));
    }

    static bool TestsBalance()
    {
        bool ok = true;
        const int L = 3;

        // 1) 채굴 팔을 이번 회차에 안 올리면 그 회차 뒤 행성 광물이 확연히 느리다 (지난 회차 최대 vs 이번 회차 최대)
        ok &= Check("밸런스: 1회차 용암 Lv0이 Lv8의 3배 이상 타격", BalanceHits(1, L, 0) >= 3 * BalanceHits(1, L, 8));
        ok &= Check("밸런스: 2회차 용암 Lv8이 Lv16의 3배 이상 타격", BalanceHits(2, L, 8) >= 3 * BalanceHits(2, L, 16));
        ok &= Check("밸런스: 3회차 용암 Lv16이 Lv20의 2.5배 이상 타격", BalanceHits(3, L, 16) * 2 >= 5 * BalanceHits(3, L, 20));
        // 2) 적정 강화(회차 최대)면 1회차 첫 광물(4~5타)과 비슷하다: 2~6타
        for (int run = 1; run <= 4; run++)
        {
            int h = BalanceHits(run, L, Balance.RunLevelCap(run));
            ok &= Check("밸런스: " + run + "회차 용암 적정 강화 " + h + "타 (2~6)", h >= 2 && h <= 6);
        }
        ok &= Check("밸런스: 1회차 첫 광물 Lv0 4~5타", BalanceHits(1, 0, 0) >= 4 && BalanceHits(1, 0, 0) <= 5);
        // 3) 단단함은 회차·광물이 뒤로 갈수록 커진다 (무한 모드 포함)
        for (int r = 1; r < 8; r++) ok &= Check("밸런스: 회차 단단함 증가 " + r + "→" + (r + 1), Balance.RunHardnessAt(r + 1) > Balance.RunHardnessAt(r));
        for (int o = 0; o < Balance.OreHardness.Length - 1; o++) ok &= Check("밸런스: 광물 단단함 증가 " + o, Balance.OreHardness[o + 1] > Balance.OreHardness[o]);
        ok &= Check("밸런스: 광물 단단함 표 길이 = 광물 수", Balance.OreHardness.Length == Balance.OreName.Length);
        // 4) 새 도구로 바뀌는 레벨에서 채굴 속도가 크게 뛴다 (레벨 하나 ×1.1보다 훨씬)
        for (int k = 1; k < Balance.MiningTools.Length; k++)
        {
            int lv = Balance.MiningTools[k].minLevel;
            ok &= Check("밸런스: 새 도구 Lv" + lv + " 속도 ×" + Balance.MineToolBoost + " 이상", Balance.MinePower(lv) >= Balance.MinePower(lv - 1) * Balance.MineToolBoost);
        }
        ok &= Check("밸런스: 회차 기본 채굴량 증가", Balance.BaseYield(2) > Balance.BaseYield(1) && Balance.BaseYield(4) > Balance.BaseYield(3));

        // 5) 엔진: 최대 Lv16, 최고 속도 22m/s 그대로, 1회차에도 Lv16까지
        var e = new GameState(); e.ResetData();
        int eng = (int)Balance.Up.Engine;
        ok &= Check("밸런스: 엔진 최대 Lv16", Balance.Upgrades[eng].maxLevel == 16 && e.MaxLevelNow(eng) == 16);
        e.Data.levels[eng] = 16;
        ok &= Check("밸런스: 엔진 Lv16 = 22m/s", Mathf.Approximately(e.MoveSpeed, 22f));
        e.Data.levels[eng] = 2;
        ok &= Check("밸런스: 엔진 Lv2 = 8m/s (예전 Lv1)", Mathf.Approximately(e.MoveSpeed, 8f));
        ok &= Check("밸런스: 다른 강화의 1회차 최대는 Lv8 그대로", e.MaxLevelNow((int)Balance.Up.Scanner) == 8 && e.MaxLevelNow((int)Balance.Up.Mining) == 8);

        // 6) 세이브 이관 (형식 3 전): 엔진 레벨 ×2 (최대 16), 형식 3은 그대로
        var d = new SaveData { saveVersion = 2 };
        d.levels[eng] = 5; d.runStartLevels = new int[Balance.Upgrades.Length]; d.runStartLevels[eng] = 3;
        GameState.MigrateEngineLevels(d);
        ok &= Check("밸런스: 이관 형식 2 엔진 Lv5 → Lv10, 회차 시작 Lv3 → Lv6", d.levels[eng] == 10 && d.runStartLevels[eng] == 6);
        var d8 = new SaveData { saveVersion = 0 }; d8.levels[eng] = 9;
        GameState.MigrateEngineLevels(d8);
        ok &= Check("밸런스: 이관 최대 Lv16으로 자름", d8.levels[eng] == 16);
        var d3 = new SaveData { saveVersion = 3 }; d3.levels[eng] = 5;
        GameState.MigrateEngineLevels(d3);
        ok &= Check("밸런스: 형식 3 세이브는 그대로", d3.levels[eng] == 5);
        ok &= Check("밸런스: 세이브 형식 3 이상", SaveData.CurrentVersion >= 3);
        // 따라잡기 가격 (Balance.CatchUpCost): 2회차에 정제 Lv1(1회차 최대 8 아래)은 1회차 값, Lv8(2회차에 새로 열린 레벨)은 2회차 값
        {
            int rf = (int)Balance.Up.Refine, ev = (int)Balance.Up.BaseEvolve;
            var g1 = new GameState(); g1.ResetData(); g1.Data.expedition = 1;
            var g2 = new GameState(); g2.ResetData(); g2.Data.expedition = 2;
            ok &= Check("밸런스: 따라잡기 - 2회차의 밀린 레벨은 1회차 회차 배율", g2.CostRunFor(rf, 1) == 1 && g2.IsCatchUpPrice(rf));
            ok &= Check("밸런스: 따라잡기 - 2회차의 새 레벨은 2회차 회차 배율", g2.CostRunFor(rf, Balance.RunLevelCap(1)) == 2);
            ok &= Check("밸런스: 따라잡기 - 밀린 레벨 값이 2회차 새 레벨 배율의 1/5보다 쌈",
                g2.CostAt(rf, 1) * 5 < g1.CostAt(rf, 1) * GameState.CostExpScaleAt(2) / GameState.CostExpScaleAt(1));
            ok &= Check("밸런스: 따라잡기 - 기지 강화는 빼고 이번 회차 값", g2.CostRunFor(ev, 0) == 2);
            ok &= Check("밸런스: 따라잡기 - 1회차는 그대로", g1.CostRunFor(rf, 1) == 1 && !g1.IsCatchUpPrice(rf));
        }
        return ok;
    }
}
