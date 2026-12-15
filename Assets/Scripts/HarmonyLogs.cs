using HbUiKit;

// 하모니 호의 기록 조각: 2·3회차에 행성마다 처음 스캔으로 광물을 찾으면 조각 하나가 함께 잡힌다 (회차당 4개, 모두 8개).
// 2회차 조각은 '먼저 온 탐사선이 있었다', 3회차 조각은 '그들이 지도를 그려 신호로 보냈다'까지 알려 주고,
// 엔딩(UnknownPlanet.cs)의 신호탑 기록에서 그 지도가 오프닝에 받은 광물 지도였다는 반전으로 이어진다.
// 3회차 뒤(자유 탐사)에는 아직 못 찾은 조각이 행성마다 이어서 잡힌다. 찾은 조각은 세이브에 비트로 남는다 (SaveData.harmonyLogs).
public partial class GameManager
{
    const int HarmonyLogCount = 8;

    static readonly string[] HarmonyLogLines =
    {
        "[하모니 호 기록 1] 대원 넷. 연료 계산이 틀렸다. 이 성계에서 보충하기로 한다.",
        "[하모니 호 기록 2] 금빛 광석이 촉매가 된다. 우리가 처음 알아냈다는 데 의미를 둔다.",
        "[하모니 호 기록 3] 보라 결정으로 코어를 채웠다. 반쯤. 지구는 아직 멀다.",
        "[하모니 호 기록 4] 엔진이 견디지 못했다. 연료를 싣고도 다시 뜨지 못한다.",
        "[하모니 호 기록 5] 남은 대원 둘. 누가 같은 실수를 하지 않게 지도를 그린다.",
        "[하모니 호 기록 6] 네 행성의 광맥을 모두 적었다. 청색, 금빛, 보라, 용암.",
        "[하모니 호 기록 7] 신호탑을 세울 자리를 찾았다. 성계 바깥의 이름 없는 행성.",
        "[하모니 호 기록 8] 신호를 보낸다. 받는 사람이 누구든, 집에 돌아가기를.",
    };

    static readonly string[] HarmonyNovaLines =
    {
        "우리보다 먼저 온 탐사선이 있었네요. 하모니 호…? 처음 듣는 이름이에요.",
        "우리랑 똑같은 걸 캤어요. 이상하게 반갑네요.",
        "반쯤에서 멈춘 기록이에요. 그다음이 왠지 신경 쓰여요.",
        "…이 사람들, 집에 갔을까요?",
        "지도요? 우리도 처음에 지도를 받았잖아요.",
        "우리가 받은 지도랑 순서가 똑같아요. 우연이겠죠?",
        "성계 바깥… 우리가 언젠가 가야 할 쪽이에요.",
        "…가 봐야겠어요. 그 행성에.",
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
    void TryFindHarmonyLog(int found)
    {
        int run = state.Data.expedition;
        if (found <= 0 || run < 2 || planetIndex < 0 || planetIndex >= 4) return;
        if (HarmonyFoundThisRun(planetIndex)) return;   // 한 회차에 행성마다 하나
        bool early = (state.Data.harmonyLogs & (1 << planetIndex)) == 0, late = (state.Data.harmonyLogs & (1 << (4 + planetIndex))) == 0;
        // 앞 조각(2회차 몫)부터 찾는다: 2회차에 놓친 조각은 3회차에 먼저 나오고, 3회차 몫은 그 뒤(자유 탐사)에 이어서 나온다
        int idx = early ? planetIndex : run >= 3 && late ? 4 + planetIndex : -1;
        if (idx < 0) return;
        state.Data.harmonyLogs |= 1 << idx;
        harmonyRunMask |= 1 << planetIndex;
        state.Save();
        int n = HarmonyLogsFound;
        GameLog.Write("하모니 호 기록 조각 " + (idx + 1) + " 발견 (" + n + "/" + HarmonyLogCount + ")");
        if (UseNewUi) HbToast.Show("신호 수신 · 기록 조각 " + n + " / " + HarmonyLogCount, "스캔에 옛 탐사선의 기록이 함께 잡혔습니다", HbToastKind.Reward);
        else ShowFeedback("하모니 호 기록 조각 " + n + " / " + HarmonyLogCount);
        Sfx.Play("scan_find");
        NovaEnqueue(HarmonyLogLines[idx]);
        NovaEnqueue(HarmonyNovaLines[idx]);
        HbAchievements.Report(AchHarmony, n);
    }

    int harmonyRunMask;   // 이번에 켠 뒤 이 회차에서 조각을 찾은 행성 (한 회차에 행성마다 하나)
    int harmonyRunMaskRun;

    bool HarmonyFoundThisRun(int p)
    {
        if (harmonyRunMaskRun != state.Data.expedition) { harmonyRunMaskRun = state.Data.expedition; harmonyRunMask = 0; }
        return (harmonyRunMask & (1 << p)) != 0;
    }
}
