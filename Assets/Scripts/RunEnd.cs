using HbUiKit;
using UnityEngine;

// 지구 도착 (회차 끝): 기록 화면 → 회차 보상 고르기 → 연구·출발 창 (Prestige.cs)
//  - 기록 화면 (키트 HbSummary): 걸린 시간, 강화 횟수, 고른 갈림길, 받은 항성 데이터, 찾은 하모니 호 기록
//  - 회차 보상 (설계안 6장): 연구(항성 데이터로 사는 영구 효과) 가운데 세 가지가 카드로 나오고, 하나를 골라 1레벨을 거저 올린다.
//    따로 화폐를 두지 않고 기존 연구에 합쳤다: 회차 보상도 연구 레벨로 남아 다음 탐사부터 계속 효과가 있다.
public partial class GameManager
{
    // 이번 회차 기록 (CompleteExpedition 전에 적어 둔다)
    struct RunRecord
    {
        public int run;
        public double seconds;
        public int upgrades;
        public string forks;
        public int logs;
    }

    RunRecord TakeRunRecord()
    {
        var d = state.Data;
        int bought = 0;
        for (int i = 0; i < d.levels.Length; i++)
        {
            int start = d.runStartLevels != null && i < d.runStartLevels.Length ? d.runStartLevels[i] : (i == (int)Balance.Up.Engine || i == (int)Balance.Up.Scanner ? 1 : 0);
            bought += Mathf.Max(0, d.levels[i] - start);
        }
        return new RunRecord { run = d.expedition, seconds = d.runSeconds, upgrades = bought, forks = ForkSummary(), logs = HarmonyLogsFound };
    }

    static string Clock(double seconds)
    {
        int s = Mathf.Max(0, (int)seconds);
        return (s / 60) + ":" + (s % 60).ToString("00");
    }

    // 결과 창을 연 뒤 부른다: 기록 화면 → 보상 카드. 둘 다 끝나면 연구·출발 창을 쓸 수 있다
    void ShowRunEnd(RunRecord rec, double starGain)
    {
        var stats = new[]
        {
            new HbStat("걸린 시간", Clock(rec.seconds)),
            new HbStat("강화", rec.upgrades, "번"),
            new HbStat("갈림길", rec.forks),
            new HbStat("항성 데이터", (long)System.Math.Round(starGain), "개"),
            new HbStat("하모니 호 기록", rec.logs + " / " + HarmonyLogCount),
        };
        HbSummary.Show(rec.run + "번째 탐사 완료", "지구 도착", stats, () =>
        {
            HbSummary.Hide();
            OfferRunReward();
        });
    }

    void OfferRunReward()
    {
        // 연구 네 가지 가운데 세 가지 (회차마다 다른 조합)
        var rng = new System.Random(state.Data.expedition * 31 + 7);
        var pool = new System.Collections.Generic.List<int>();
        for (int k = 0; k < Balance.Perks.Length; k++) pool.Add(k);
        int n = Mathf.Min(3, pool.Count);
        var pick = new int[n];
        var cards = new HbChoiceCard[n];
        for (int i = 0; i < n; i++)
        {
            int j = rng.Next(pool.Count);
            pick[i] = pool[j];
            pool.RemoveAt(j);
            var p = Balance.Perks[pick[i]];
            int lv = state.Data.perks[pick[i]];
            string now = Mathf.RoundToInt((float)((System.Math.Pow(1 + p.perLevel, lv) - 1) * 100)).ToString();
            string next = Mathf.RoundToInt((float)((System.Math.Pow(1 + p.perLevel, lv + 1) - 1) * 100)).ToString();
            cards[i] = new HbChoiceCard(p.name, string.Format(p.desc, now) + " → " + next + "%\n\n연구 1레벨을 거저 올립니다.\n다음 탐사에도 남습니다.", "연구 Lv " + lv + " → " + (lv + 1));
        }
        HbChoice.Show("다음 탐사에 가져갈 것 하나", "회차 보상", cards, i =>
        {
            int k = pick[i];
            state.Data.perks[k]++;
            state.Data.runRewards[k]++;
            state.Save();
            Sfx.Play("upgrade");
            GameLog.Write("회차 보상: " + Balance.Perks[k].name + " Lv " + state.Data.perks[k]);
            if (expeditionOpen && expeditionPanel != null) RefreshExpeditionUI();
            uiConsumedFrame = Time.frameCount;
        });
    }
}
