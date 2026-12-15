using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// (예전 규칙) 기지/탐사선 강화 보상: 강화할 때마다 세 가지 중 하나를 고르던 창 (1·2·3 키 또는 마우스).
// 지금은 강화 보상 대신 갈림길(Forks.cs)이 뜬다. 밀린 보상(rewardPending)은 불러올 때 0으로 비우고(GameState.Load) 더는 늘지 않으므로
// 이 창은 열리지 않는다. 예전에 고른 보상 배율(Data.rewards)은 그대로 남는다. 새 UI에서는 아예 열지 않는다 (OpenRewardPanel).
public partial class GameManager
{

    // 강화 레벨별 노바 대사 (예전 UI의 보상 창에서만 쓴다. 새 UI는 이 창을 열지 않는다).
    // 지금 상한에 맞춘다: Lv1·2·3이 얼음·크리스탈·용암 행성을 열고(GameState.IsPlanetUnlocked), 회차별 최대는 3·6·9(Balance.EvolveCapByRun),
    // 외형은 9에서 멈추고 무한 모드는 회차마다 +3 (EvolveEndlessLine). 화면에 회차 숫자는 적지 않는다
    static readonly string[] EvolveLines =
    {
        "",
        "기지·탐사선 Lv 1, 얼음 행성 항로가 열렸어요. 비 새는 곳도 하나 줄었고요.",
        "Lv 2, 탐사선이 제법 우주선 티가 나요. 크리스탈 행성까지 갈 수 있어요.",
        "Lv 3, 용암 행성 항로까지 열렸어요. 이번 탐사에선 여기가 최대라, 지구에 다녀오면 더 올릴 수 있대요.",
        "Lv 4, 지구에서 보내 준 설계도로 증축했어요. 설계도에 커피 자국이 있었어요.",
        "Lv 5, 에너지 탱크가 두 배로 커졌어요. 지구 도시 하나는 거뜬해요.",
        "Lv 6, 이번 탐사에선 여기가 최대예요. 다음 탐사에선 기지가 마지막 모습까지 클 수 있대요.",
        "Lv 7, 장거리 통신기를 달았어요. 그 수상한 신호가 더 잘 들려요.",
        "Lv 8, 이 기지 이제 작은 도시 같아요. 시장 선거 나가도 돼요.",
        "Lv 9, 기지도 탐사선도 마지막 모습이에요. 이제 성계 밖까지 날 수 있어요.",
    };
    // 무한 모드(Lv 10부터): 외형은 그대로이고 강화만 더 오른다
    static string EvolveEndlessLine(int lv) => "Lv " + lv + ", 겉모습은 그대로지만 속은 더 튼튼해졌어요. 어디까지 가나 봐요.";

    void OpenRewardPanel()
    {
        if (state.Data.rewardPending <= 0) return;
        // 옛 보상 창을 띄우지 않는다. 밀린 보상은 불러올 때처럼 비워서 갈림길(Forks.cs)이 막히지 않게 한다
        // (창·고르기 코드는 2026-12-15에 뺐다. 원문: Backup_Code/옛UI_2026-12-15/)
        state.Data.rewardPending = 0;
    }
}
