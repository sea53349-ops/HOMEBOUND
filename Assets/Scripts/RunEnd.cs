using HbUiKit;
using UnityEngine;

// 지구 도착 (회차 끝): 기록 화면 → 회차 보상 고르기 → 연구·출발 창 (Prestige.cs)
//  - 기록 화면 (키트 HbSummary): 걸린 시간, 강화 횟수, 고른 갈림길, 받은 항성 데이터, 찾은 하모니 호 기록
//  - 회차 보상 (설계안 6장): 연구(항성 데이터로 사는 영구 효과) 가운데 세 가지가 카드로 나오고, 하나를 골라 1레벨을 거저 올린다.
//    따로 화폐를 두지 않고 기존 연구에 합쳤다: 회차 보상도 연구 레벨로 남아 다음 탐사부터 계속 효과가 있다.
//  - 기록은 CompleteExpedition이 세이브에 남기고(SaveData.runEnd*), 어디까지 봤는지는 runEndStep에 적는다.
//    기록 화면이나 보상 카드에서 게임을 꺼도, 마지막 엔딩처럼 이 화면을 거치지 않아도 이어하기 때 그 자리부터 다시 뜬다 (Prestige.ResumeRunEnd)
public partial class GameManager
{
    static string Clock(double seconds)
    {
        int s = Mathf.Max(0, (int)seconds);
        return (s / 60) + ":" + (s % 60).ToString("00");
    }

    // 기록 화면 → 보상 카드. 둘 다 끝나면 연구·출발 창을 쓸 수 있다
    void ShowRunEnd()
    {
        var d = state.Data;
        d.runEndStep = 1;
        int logs = 0;
        for (int i = 0; i < HarmonyLogCount; i++) if ((d.harmonyLogs & (1 << i)) != 0) logs++;
        var stats = new[]
        {
            new HbStat("걸린 시간", Clock(d.runEndSeconds)),
            new HbStat("강화", d.runEndUpgrades, "번"),
            new HbStat("갈림길", ForkSummaryOf(d.runEndForks, d.runEndRun)),
            new HbStat("항성 데이터", (long)System.Math.Round(d.runEndGain), "개"),
            new HbStat("하모니 호 기록", logs + " / " + HarmonyLogCount),
        };
        // 제목에 회차 숫자를 쓰지 않는다. 마지막 엔딩은 미지의 행성을 거쳐 돌아왔다
        bool final = d.finalSeen && d.runEndRun == Balance.FinalExpedition;
        HbSummary.Show(final ? "귀향" : "탐사 완료", final ? "미지의 행성을 지나 지구 도착" : "지구 도착", stats, () =>
        {
            HbSummary.Hide();
            state.Data.runEndStep = 2;   // 기록은 봤다: 여기서 꺼도 다음엔 보상 카드부터
            state.Save();
            OfferRunReward();
        });
    }

    void OfferRunReward()
    {
        state.Data.runEndStep = 2;
        // 최대가 아닌 연구 가운데 세 가지 (회차마다 다른 조합. 같은 회차를 다시 띄워도 같은 카드)
        var rng = new System.Random(state.Data.runEndRun * 31 + 7);
        var pool = new System.Collections.Generic.List<int>();
        for (int k = 0; k < Balance.Perks.Length; k++) if (!Balance.PerkMaxed(k, state.Data.perks[k])) pool.Add(k);
        int n = Mathf.Min(3, pool.Count);
        if (n == 0) { state.Data.runEndStep = 3; state.Save(); return; }   // 모든 연구가 최대면 보상 카드 없이 연구 창으로
        var pick = new int[n];
        var cards = new HbChoiceCard[n];
        for (int i = 0; i < n; i++)
        {
            int j = rng.Next(pool.Count);
            pick[i] = pool[j];
            pool.RemoveAt(j);
            var p = Balance.Perks[pick[i]];
            int lv = state.Data.perks[pick[i]];
            cards[i] = new HbChoiceCard(p.name, Balance.PerkLine(pick[i], lv) + "\n\n연구 1레벨을 거저 올립니다.\n다음 탐사에도 남습니다.", "연구 Lv " + lv + " → " + (lv + 1));
        }
        HbChoice.Show("다음 탐사에 가져갈 것 하나", "회차 보상", cards, i =>
        {
            int k = pick[i];
            state.Data.perks[k]++;
            state.Data.runRewards[k]++;
            state.Data.runEndStep = 3;   // 보상까지 받았다: 남은 건 연구·출발 창
            state.Save();
            Sfx.Play("upgrade");
            GameLog.Write("회차 보상: " + Balance.Perks[k].name + " Lv " + state.Data.perks[k]);
            if (expeditionOpen && expeditionPanel != null) RefreshExpeditionUI();
            uiConsumedFrame = Time.frameCount;
        });
    }
}
