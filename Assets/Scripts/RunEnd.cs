using HbUiKit;
using UnityEngine;

// 지구 도착 (회차 끝): 기록 화면 → 회차 보상 고르기 → 연구·출발 창 (Prestige.cs)
//  - 기록 화면 (키트 HbSummary): 걸린 시간, 강화 횟수, 고른 갈림길, 받은 항성 데이터, 찾은 하모니 호 기록
//  - 회차 보상 (설계안 6장): 연구 카드 둘 + 유물(이번 탐사의 규칙을 바꾸는 것) 하나 가운데 하나를 고른다. 연구는 1레벨을 거저 올린다.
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
        bool prev = d.runEndPrevSeconds > 0;   // 앞 회차 기록이 있으면 '지난 탐사 대비'를 붙인다
        var stats = new System.Collections.Generic.List<HbStat>
        {
            new HbStat("걸린 시간", Clock(d.runEndSeconds) + (prev ? "  (지난 탐사 " + ClockDelta(d.runEndSeconds - d.runEndPrevSeconds) + ")" : "")),
            new HbStat("강화", d.runEndUpgrades, "번"),
            new HbStat("갈림길", ForkSummaryOf(d.runEndForks, d.runEndRun)),
            new HbStat("항성 데이터", Balance.Format(d.runEndGain) + "개" + (prev && d.runEndPrevGain > 0 ? "  (지난 탐사 " + (d.runEndGain >= d.runEndPrevGain ? "+" : "−") + Balance.Format(System.Math.Abs(d.runEndGain - d.runEndPrevGain)) + ")" : "")),
            // 이번 탐사에 찾은 조각 (예전에는 모은 총수를 적어 이번 탐사 몫인지 알 수 없었다)
            new HbStat("하모니 호 기록", "이번 탐사 " + d.runEndHarmony + "개  ·  모두 " + logs + " / " + HarmonyLogCount),
        };
        // 무한 모드 기록 (끝낸 회차가 무한 모드일 때)
        if (d.runEndRun > Balance.FinalExpedition && d.freeRuns > 0)
            stats.Add(new HbStat("무한 모드 기록", (d.runEndFreeBest ? "최단 기록 경신! " : "") + "최단 " + Clock(d.freeBestSeconds) + "  ·  최고 데이터 " + Balance.Format(d.freeBestGain) + "  ·  " + d.freeRuns + "번째"));
        // 제목에 회차 숫자를 쓰지 않는다. 마지막 엔딩은 미지의 행성을 거쳐 돌아왔다
        bool final = d.finalSeen && d.runEndRun == Balance.FinalExpedition;
        HbSummary.Show(final ? "귀향" : "탐사 완료", final ? "미지의 행성을 지나 지구 도착" : "지구 도착", stats.ToArray(), () =>
        {
            HbSummary.Hide();
            state.Data.runEndStep = 2;   // 기록은 봤다: 여기서 꺼도 다음엔 보상 카드부터
            state.Save();
            OfferRunReward();
        });
    }

    // 지난 탐사와의 시간 차이 ("−1:20 빠름" / "+0:45 느림")
    static string ClockDelta(double diff) => diff <= 0 ? "−" + Clock(-diff) + " 빠름" : "+" + Clock(diff) + " 느림";

    // 회차 보상: 연구 카드 둘 + 규칙을 바꾸는 유물 하나 (Balance.Relic*). 연구가 하나뿐이면 연구 하나 + 유물.
    //   카드에는 연구의 지금 레벨·효과와 다음 레벨·효과를 나란히 적는다
    void OfferRunReward()
    {
        state.Data.runEndStep = 2;
        // 최대가 아닌 연구 가운데 세 가지 (회차마다 다른 조합. 같은 회차를 다시 띄워도 같은 카드)
        var rng = new System.Random(state.Data.runEndRun * 31 + 7);
        var pool = new System.Collections.Generic.List<int>();
        for (int k = 0; k < Balance.Perks.Length; k++) if (!Balance.PerkMaxed(k, state.Data.perks[k])) pool.Add(k);
        int n = Mathf.Min(2, pool.Count);
        bool relic = state.Data.relicRun == 0;   // 유물은 한 회차에 하나 (이어하기로 다시 띄워도 두 번 받지 않게)
        int relicId = (state.Data.runEndRun + rng.Next(Balance.RelicCount)) % Balance.RelicCount;
        if (n == 0 && !relic) { state.Data.runEndStep = 3; state.Save(); return; }   // 줄 것이 없으면 보상 카드 없이 연구 창으로
        var pick = new int[n + (relic ? 1 : 0)];   // 연구 번호, 유물은 -1
        var cards = new HbChoiceCard[pick.Length];
        for (int i = 0; i < n; i++)
        {
            int j = rng.Next(pool.Count);
            pick[i] = pool[j];
            pool.RemoveAt(j);
            var p = Balance.Perks[pick[i]];
            int lv = state.Data.perks[pick[i]];
            cards[i] = new HbChoiceCard(p.name,
                "연구 1레벨을 거저 올려요. 계속 남아요.\n\n· 지금 Lv " + lv + " · " + string.Format(p.desc, Balance.PerkValue(pick[i], lv))
                + "\n· 받으면 Lv " + (lv + 1) + " · " + string.Format(p.desc, Balance.PerkValue(pick[i], lv + 1)), "연구");
        }
        if (relic)
        {
            pick[n] = -1;
            cards[n] = new HbChoiceCard(Balance.RelicNames[relicId], "이번 탐사의 규칙을 바꿔요. 이번 탐사에만.\n\n" + state.RelicLine(relicId).Replace("\n", "\n· ").Insert(0, "· "), "유물");
        }
        HbChoice.Show("다음 탐사에 가져갈 것 하나 · 연구는 계속, 유물은 이번 탐사에만", "회차 보상", cards, i =>
        {
            int k = pick[i];
            if (k >= 0)
            {
                state.Data.perks[k]++;
                state.Data.runRewards[k]++;
                GameLog.Write("회차 보상: " + Balance.Perks[k].name + " Lv " + state.Data.perks[k]);
            }
            else
            {
                state.ApplyRelic(relicId);
                GameLog.Write("회차 보상: 유물 " + Balance.RelicNames[relicId]);
            }
            state.Data.runEndStep = 3;   // 보상까지 받았다: 남은 건 연구·출발 창
            state.Save();
            Sfx.Play("upgrade");
            if (expeditionOpen && expeditionPanel != null) RefreshExpeditionUI();
            uiConsumedFrame = Time.frameCount;
        });
    }
}
