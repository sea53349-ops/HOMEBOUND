using HbUiKit;

// 하모니 호의 기록 조각: 2·3회차에 행성마다 처음 스캔으로 광물을 찾으면 조각 하나가 함께 잡힌다 (회차당 4개, 모두 8개). 행성과 상관없이 찾은 순서대로 1→8.
// 정사: 하모니 호는 이 성계에서 연료를 반쯤 모았지만 엔진이 망가져 지구까지는 못 가고, 떠나기 전에 광물 지도를 그려 신호로 보낸 뒤
//   남은 연료로 성계 바깥 미지의 행성까지 날아가 연료 0%로 비상 착륙했다. 조각은 이 순서대로 적는다 (1~4 연료·엔진, 5~7 지도·신호, 8 미지의 행성으로).
// 2회차 조각은 '먼저 온 탐사선이 있었다', 3회차 조각은 '그들이 지도를 그려 신호로 보냈다'까지 알려 주고,
// 엔딩(UnknownPlanet.cs)의 신호탑 기록에서 그 지도가 오프닝에 받은 광물 지도였다는 반전으로 이어진다.
// 3회차 뒤(자유 탐사)에는 아직 못 찾은 조각이 행성마다 이어서 잡힌다. 찾은 조각은 세이브에 비트로 남는다 (SaveData.harmonyLogs).
// 이번 회차에 조각을 찾은 행성도 세이브에 남는다 (SaveData.harmonyRunMask): 불러온 뒤 같은 회차·행성에서 두 번째 조각이 나오던 문제.
// 찾은 조각은 연구 창의 '하모니 호 기록 보관함'에서 다시 읽는다 (ShowHarmonyArchive).
public partial class GameManager
{
    const int HarmonyLogCount = 8;

    static readonly string[] HarmonyLogLines =
    {
        "[하모니 호 기록 1] 대원 넷. 연료 계산이 틀렸다. 이 성계에서 보충하기로 한다.",
        "[하모니 호 기록 2] 금빛 광석이 촉매가 된다. 우리가 처음 알아냈다는 데 의미를 둔다.",
        "[하모니 호 기록 3] 보라 결정으로 코어를 채웠다. 반쯤. 지구는 아직 멀다.",
        "[하모니 호 기록 4] 엔진이 견디지 못했다. 이 엔진으로는 지구까지 못 간다.",
        "[하모니 호 기록 5] 남은 대원 둘. 누가 같은 실수를 하지 않게 지도를 그린다.",
        "[하모니 호 기록 6] 네 행성의 광맥을 모두 적었다. 청색, 금빛, 보라, 용암.",
        "[하모니 호 기록 7] 지도를 신호에 실어 보낸다. 받는 사람이 누구든, 집에 돌아가기를.",
        "[하모니 호 기록 8] 반쯤 채운 연료로 갈 수 있는 곳은 성계 바깥뿐이다. 이름 없는 행성으로 간다.",
    };

    static readonly string[] HarmonyNovaLines =
    {
        "우리보다 먼저 온 탐사선이 있었네요. 하모니 호…? 처음 듣는 이름이에요.",
        "우리랑 똑같은 걸 캤어요. 이상하게 반갑네요.",
        "반쯤에서 멈춘 기록이에요. 그다음이 왠지 신경 쓰여요.",
        "지구까지 못 간다니… 이 사람들, 그다음엔 어디로 갔을까요?",
        "지도요? 우리도 처음에 지도를 받았잖아요.",
        "우리가 받은 지도랑 순서가 똑같아요. 우연이겠죠?",
        "이 신호, 아직 어딘가를 떠돌고 있을까요?",
        "성계 바깥이면 우리가 언젠가 가야 할 쪽이에요. …가 봐야겠어요, 그 행성에.",
    };

    int HarmonyLogsFound
    {
        get
        {
            int n = 0;
            for (int i = 0; i < HarmonyLogCount; i++) if ((state.Data.harmonyLogs & (1 << i)) != 0) n++;
            return n;
        }
    }

    // 스캔이 끝났을 때 (새로 찾은 광물 수). 이번 행성의 조각이 남아 있으면 하나 찾는다
    // 스캔이 끝나는 곳이 여기 하나뿐이라 갈림길 '메아리 스캔'도 여기서 이어 붙인다 (Forks.cs)
    void TryFindHarmonyLog(int found)
    {
        found += ForkScanEcho();
        int run = state.Data.expedition;
        if (found <= 0 || run < 2 || planetIndex < 0 || planetIndex >= 4) return;
        if (HarmonyFoundThisRun(planetIndex)) return;   // 한 회차에 행성마다 하나
        // 조각은 행성 번호가 아니라 찾은 순서대로 나온다: 아직 못 찾은 조각 가운데 가장 앞 번호 (2회차 1→4, 3회차 5→8).
        //   어느 행성에서 먼저 스캔하든 이야기 순서(연료 → 엔진 → 지도 → 신호 → 미지의 행성)가 지켜진다.
        //   2회차에는 앞 네 조각까지만, 3회차부터는 놓친 앞 조각을 먼저 채운 뒤 뒤 조각. 세이브 비트는 예전처럼 '조각 번호'라 옛 세이브와 맞는다
        int idx = NextHarmonyLog(run);
        if (idx < 0) return;
        state.Data.harmonyLogs |= 1 << idx;
        state.Data.harmonyRunMask |= 1 << planetIndex;
        state.Save();
        int n = HarmonyLogsFound;
        GameLog.Write("하모니 호 기록 조각 " + (idx + 1) + " 발견 (" + n + "/" + HarmonyLogCount + ")");
        if (UseNewUi) HbToast.Show("신호 수신 · 기록 조각 " + n + " / " + HarmonyLogCount, "스캔에 옛 탐사선의 기록이 함께 잡혔습니다", HbToastKind.Reward);
        else ShowFeedback("하모니 호 기록 조각 " + n + " / " + HarmonyLogCount);
        Sfx.Play("scan_find");
        NovaEnqueueAs(HarmonyLogSpeaker, HarmonyLogLines[idx]);
        NovaEnqueue(HarmonyNovaLines[idx]);
        HbAchievements.Report(AchHarmony, n);
    }

    // 이번 회차에 나올 다음 조각 번호 (없으면 -1)
    int NextHarmonyLog(int run)
    {
        int limit = run >= 3 ? HarmonyLogCount : run == 2 ? 4 : 0;
        for (int i = 0; i < limit; i++) if ((state.Data.harmonyLogs & (1 << i)) == 0) return i;
        return -1;
    }

    // 한 회차에 행성마다 하나. 회차가 바뀌면 CompleteExpedition이 새 세이브를 만들며 비운다
    bool HarmonyFoundThisRun(int p) => (state.Data.harmonyRunMask & (1 << p)) != 0;

    // 하모니 호 기록 보관함: 찾은 조각을 순서대로 다시 읽는다 (연구 창 버튼, Prestige.cs). 못 찾은 조각은 빈칸으로 둔다
    void ShowHarmonyArchive()
    {
        if (KitModalUp) return;
        var rows = new HbStat[HarmonyLogCount];
        for (int i = 0; i < HarmonyLogCount; i++)
        {
            bool have = (state.Data.harmonyLogs & (1 << i)) != 0;
            // 글자 줄(값 없음)은 키트가 한 줄 전체 폭으로 그린다 (HbSummary)
            rows[i] = new HbStat(have ? HarmonyLogLines[i] : "[하모니 호 기록 " + (i + 1) + "] · · · 아직 찾지 못했습니다", "");
        }
        HbSummary.Show("하모니 호 기록 보관함", "찾은 기록 " + HarmonyLogsFound + " / " + HarmonyLogCount, rows, () =>
        {
            HbSummary.Hide();
            uiConsumedFrame = UnityEngine.Time.frameCount;
        });
    }
}
