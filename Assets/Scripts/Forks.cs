using HbUiKit;
using UnityEngine;

// 강화 갈림길: 이번 회차에 기지/탐사선 강화를 1·2·3번째로 살 때마다 둘 중 하나를 고른다 (키트의 HbChoice 카드 화면).
//   나르는 방식 → 캐는 방식 → 버는 방식. '가'는 손으로 하는 플레이, '나'는 맡겨 두는 플레이를 키운다.
// 고른 것은 그 회차 동안 바꿀 수 없고, 다음 회차가 시작되면 비워져 다시 고른다 (GameState.Data.forks).
// 효과 수치는 Balance.Fork*, 효과를 곱하는 곳은 GameState (CargoCapAt, DroneInterval, DepositAt, IsOpenInRun, AreaRadius, Submit, DrillAt, DroneDeliver).
// 강화 보상(Reward.cs)을 먼저 고르고, 보상 창이 닫힌 뒤에 뜬다. 고르지 않고 끄면 이어하기 뒤에 다시 뜬다.
public partial class GameManager
{
    bool forkOpen;

    static readonly string[] ForkTitles = { "나르는 방식", "캐는 방식", "버는 방식", "재해 대응", "스캔 방식" };

    // 카드 두 장 (가, 나)
    HbChoiceCard[] ForkCards(int k)
    {
        switch (k)
        {
            case Balance.ForkHaul:
                return new[]
                {
                    new HbChoiceCard("큰 화물칸", "화물 한도 +50%\n\n한 번 나갈 때 더 많이 캐서 직접 나릅니다.", "가 · 손으로"),
                    new HbChoiceCard("빠른 드론", "드론 재사용 대기시간 절반\n\n" + (state.HasDrone ? "드론을 더 자주 보냅니다." : "드론은 보라 광석으로 강화하면 열립니다."), "나 · 맡겨 두기"),
                };
            case Balance.ForkDig:
                bool lateArea = Balance.Upgrades[(int)Balance.Up.Signal].minExpedition > state.Data.expedition;
                return new[]
                {
                    new HbChoiceCard("깊은 채굴", "광물 하나에서 나오는 양 +30%", "가 · 손으로"),
                    new HbChoiceCard("넓은 채굴", (lateArea ? "광역 채굴(R)을 이번 탐사부터 엽니다.\n" : "") + "광역 채굴 범위 +30%\n\n한 번에 여러 광물을 캡니다.", "나 · 맡겨 두기"),
                };
            case Balance.ForkHazard:
                return new[]
                {
                    new HbChoiceCard("회피 반응", "낙하 경고가 1.5배 길게 보입니다\n원 가장자리에서 아슬아슬하게 피하면 화물 +5%\n눈보라 속에서 덜 느려집니다", "가 · 손으로"),
                    new HbChoiceCard("방호막", "재해에 맞아도 잃는 화물 절반\n기지·탐사선 주변 안전 구역 2배\n\n재해를 신경 쓰지 않고 일합니다.", "나 · 맡겨 두기"),
                };
            case Balance.ForkScan:
                return new[]
                {
                    new HbChoiceCard("집중 스캔", "스캔 대기시간 절반 · 범위 -20%\n크리스탈 행성에서 광물이 2배 오래 보입니다\n\n자주 스캔하며 찾아다닙니다.", "가 · 손으로"),
                    new HbChoiceCard("넓은 스캔", "스캔 범위 +50%\n\n한 번에 넓게 찾아 두고 캡니다.", "나 · 맡겨 두기"),
                };
            default:
                return new[]
                {
                    new HbChoiceCard("현장 정제", "기지에서 직접 제출할 때 +60%\n\n자주 돌아와 제출하는 플레이.", "가 · 손으로"),
                    new HbChoiceCard("무인 기지", "시추 설비와 드론이 나르는 양 +80%\n\n멀리 있어도 기지가 법니다.", "나 · 맡겨 두기"),
                };
        }
    }

    // 고를 갈림길이 있으면 띄운다 (Update에서 매 프레임 본다: 보상 창·다른 화면이 닫힌 뒤에 뜬다)
    void TryOfferFork()
    {
        // 비행 중·일시정지 중에는 띄우지 않는다 (도착한 뒤에 나온다)
        if (forkOpen || rewardOpen || expeditionOpen || traveling || paused || state.Data.rewardPending > 0 || KitModalUp) return;
        int k = state.ForkDue;
        if (k < 0) return;
        forkOpen = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var cards = ForkCards(k);
        GameLog.Write("갈림길 제시: " + ForkTitles[k]);
        HbChoice.Show("강화 갈림길 " + (state.ForksChosen + 1) + " / " + Balance.ForkCount + "  ·  이번 탐사 동안 바꿀 수 없습니다",
            ForkTitles[k], cards, pick =>
            {
                state.ChooseFork(k, pick + 1);
                state.Save();
                forkOpen = false;
                uiConsumedFrame = Time.frameCount;   // 고른 Enter가 같은 프레임에 강화 구매로 이어지지 않게
                Sfx.Play("upgrade");
                ShowFeedback("갈림길: " + cards[pick].title + " — 이번 탐사 동안 유지됩니다");
                GameLog.Write("갈림길 선택: " + ForkTitles[k] + " → " + cards[pick].title);
                NovaSayNow(pick == 0 ? "좋아요, 손으로 가 보죠. 팔 걷어붙일게요. 저는 팔이 없지만요." : "맡겨 두는 쪽이군요. 기계들한테 일 시키는 건 제 전문이에요.", 3f);
                if (state.ForksChosen >= Balance.ForkCount) HbAchievements.Add(AchForks);   // 한 회차에 갈림길을 모두 골랐다
                bool keepCursor = !UseNewUi && upPanelOpen && AtBase();
                Cursor.lockState = keepCursor ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = keepCursor;
            });
    }

    // 강화 창·회차 기록에 띄우는 이번 회차 갈림길 요약 ("큰 화물칸 · 집중 스캔 (2/5)"). 다섯 칸을 다 쓰면 강화 창 머리에 넘쳐 고른 것만 쓴다
    string ForkSummary()
    {
        var sb = new System.Text.StringBuilder();
        foreach (int k in new[] { Balance.ForkHaul, Balance.ForkScan, Balance.ForkDig, Balance.ForkEarn, Balance.ForkHazard })
        {
            int c = state.Fork(k);
            if (c == 0) continue;
            if (sb.Length > 0) sb.Append("  ·  ");
            sb.Append(ForkCards(k)[c - 1].title);
        }
        if (sb.Length == 0) return "아직 없음";
        return sb + "  (" + state.ForksChosen + "/" + Balance.ForkCount + ")";
    }

    void CloseKitModals()
    {
        if (HbChoice.IsVisible) HbChoice.Hide();
        if (HbIdle.IsVisible) HbIdle.Collect();   // 받기 화면은 받은 것으로 친다 (닫기만 하는 함수가 없다)
        if (HbAchievements.IsVisible) HbAchievements.Hide();
        if (HbSummary.IsVisible) HbSummary.Hide(0f);
        forkOpen = false;
    }

    // 키트의 고르기·받기 화면이 떠 있는가 (떠 있는 동안 게임 조작을 멈춘다)
    bool KitModalUp => HbChoice.IsVisible || HbIdle.IsVisible || HbSummary.IsVisible || HbAchievements.IsVisible;
}
