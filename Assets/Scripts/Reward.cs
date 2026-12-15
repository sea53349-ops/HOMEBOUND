using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// (예전 규칙) 기지/탐사선 강화 보상: 강화할 때마다 세 가지 중 하나를 고르던 창 (1·2·3 키 또는 마우스).
// 지금은 강화 보상 대신 갈림길(Forks.cs)이 뜬다. 밀린 보상(rewardPending)은 불러올 때 0으로 비우고(GameState.Load) 더는 늘지 않으므로
// 이 창은 열리지 않는다. 예전에 고른 보상 배율(Data.rewards)은 그대로 남는다. 새 UI에서는 아예 열지 않는다 (OpenRewardPanel).
public partial class GameManager
{

    // 기지·탐사선 강화를 산 순간의 노바 대사 (NovaOnEvolveBought). 레벨 숫자는 강화 알림이 이미 적으므로 대사에는 넣지 않는다.
    // 레벨은 회차를 넘어 이어진다: Lv1·2·3이 얼음·크리스탈·용암 행성을 열고(GameState.IsPlanetUnlocked), 회차별 최대는 3·6·9(Balance.EvolveCapByRun).
    // 그래서 Lv1~3은 첫 탐사, 4~6은 두 번째, 7~9는 마지막 탐사에서만 나온다. 화면에 회차 숫자는 적지 않는다.
    // Lv7은 마지막 탐사의 '수상한 신호'(Story.cs FuelLines 셋째 묶음, 미지의 행성 엔딩)의 첫 복선이다. 연료 10% 대사보다 먼저 나와도 뒤에 나와도 맞게 쓴다
    // 두 문장 이하, 해요체 (AutoPlayTests_Narrative.cs가 검사한다)
    static readonly string[] EvolveLines =
    {
        "",
        "얼음 행성 항로가 열렸어요. 비 새는 곳도 하나 줄었고요.",   // 첫 탐사에서는 '다음 행성' 대사(Tutorial.cs UpdateHopHint)가 대신 말한다
        "탐사선이 제법 우주선 티가 나요. 이제 크리스탈 행성까지 갈 수 있어요.",
        "용암 행성 항로까지 열렸어요. 이번 탐사에선 여기가 끝이고, 지구에 다녀오면 더 키울 수 있대요.",
        "지구에서 보내 준 설계도로 증축했어요. 설계도에 커피 자국이 있었던 건 비밀이에요.",
        "에너지 탱크가 두 배로 커졌어요. 이 정도면 지구 도시 하나는 거뜬해요.",
        "이번 탐사에선 여기가 끝이에요. 다음엔 기지가 마지막 모습까지 클 수 있대요.",
        "장거리 통신기를 달았어요. 성계 바깥에서 희미하게 뭔가 잡히는데, 아직은 잡음 같아요.",
        "이 기지, 이제 작은 도시 같아요. 시장 선거에 나가도 되겠어요.",
        "기지도 탐사선도 마지막 모습이에요. 이제 성계 밖까지 날 수 있어요.",
    };

    // 무한 모드(Lv 10부터): 외형은 그대로이고 강화만 더 오른다. 한 탐사에 세 번 사므로 세 가지를 돌려 쓴다
    static readonly string[] EvolveEndlessLines =
    {
        "겉모습은 그대로지만 속은 더 튼튼해졌어요. 어디까지 가나 봐요.",
        "엔진 출력이 또 올랐어요. 계기판 숫자가 모자랄 지경이에요.",
        "기지 설비를 한 번 더 손봤어요. 하모니 호 사람들이 봤으면 부러워했을 거예요.",
    };
    static string EvolveEndlessLine(int lv) => EvolveEndlessLines[((lv % EvolveEndlessLines.Length) + EvolveEndlessLines.Length) % EvolveEndlessLines.Length];

    // 레벨에 맞는 강화 대사 (없으면 null)
    static string EvolveLineFor(int lv)
    {
        if (lv <= 0) return null;
        if (lv < EvolveLines.Length) return string.IsNullOrEmpty(EvolveLines[lv]) ? null : EvolveLines[lv];
        return EvolveEndlessLine(lv);
    }

    // ---------- 강화 순간의 차례 ----------
    // 기지·탐사선 강화를 사면 같은 순간에 갈림길 카드(1~2장)와 카드 반응, 강화 대사, (첫 탐사 첫 강화면) 다음 행성 대사와 큰 카드가 몰린다.
    // 차례: 갈림길 카드 → 카드 반응(Forks.cs, NovaSayFirst) → 노바가 EvolveNovaGap초 조용해지면 강화 대사 → 다음 행성 대사 → 2.5초 뒤 큰 카드.
    // 기다리는 동안 연료 % 대사는 끼어들지 않는다 (Story.cs CheckStoryTriggers). 너무 오래 막히면(비행 중 등) EvolveNovaMaxWait초 뒤 그냥 말한다
    const float EvolveNovaGap = 1.5f, EvolveNovaMaxWait = 45f;
    string evolveNovaPending;
    int evolveNovaLevel;
    float evolveNovaWait;

    // 기지·탐사선 강화를 산 순간 (GameManager.Hud.BuyUpgrade). 바로 말하지 않고 갈림길이 끝날 때까지 줄 밖에서 기다린다
    void NovaOnEvolveBought(int level)
    {
        // 첫 탐사의 첫 강화: '다음 행성' 대사가 같은 말(얼음 행성이 열림)을 하므로 강화 대사는 건너뛴다
        if (level == 1 && state.Data.expedition == 1 && !state.Data.hopHintShown) return;
        evolveNovaPending = EvolveLineFor(level);
        evolveNovaLevel = level;
        evolveNovaWait = 0f;
    }

    // 강화 순간의 안내가 아직 끝나지 않았다: 갈림길 카드가 떠 있거나 고를 차례다
    bool EvolveForksBusy => forkOpen || state.ForkDue >= 0;

    // 강화 대사나 다음 행성 안내가 차례를 기다리는 중 (연료 % 대사가 먼저 끼어들지 않게)
    bool EvolveMomentHolding => evolveNovaPending != null || HopHintWaiting;

    // 매 프레임 (Tutorial.cs UpdateHopHint). 갈림길을 다 고르고 반응 대사가 끝난 뒤 강화 대사를 줄에 넣는다
    void UpdateEvolveNova(float dt)
    {
        if (evolveNovaPending == null) return;
        if (state.Level(Balance.Up.BaseEvolve) != evolveNovaLevel) { evolveNovaPending = null; return; }   // 다른 세이브를 불러왔다
        evolveNovaWait += dt;
        bool late = evolveNovaWait >= EvolveNovaMaxWait;
        if (!late && (EvolveForksBusy || novaQuietT < EvolveNovaGap)) return;
        NovaEnqueue(evolveNovaPending);
        GameLog.Write("노바 강화 대사 Lv " + evolveNovaLevel);
        evolveNovaPending = null;
    }

    void OpenRewardPanel()
    {
        if (state.Data.rewardPending <= 0) return;
        // 옛 보상 창을 띄우지 않는다. 밀린 보상은 불러올 때처럼 비워서 갈림길(Forks.cs)이 막히지 않게 한다
        // (창·고르기 코드는 2026-12-15에 뺐다. 원문: Backup_Code/옛UI_2026-12-15/)
        state.Data.rewardPending = 0;
    }
}
