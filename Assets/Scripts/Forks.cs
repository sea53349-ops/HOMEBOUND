using System.Collections.Generic;
using HbUiKit;
using UnityEngine;

// 강화 갈림길: 기지/탐사선 강화를 살 때마다(회차의 1~3번째) 하나를 고른다 (키트의 HbChoice 카드 화면). 이것이 강화 보상이다.
//   나르는 방식 → 스캔 방식 → 캐는 방식 → 버는 방식, 그리고 첫 재해 뒤 재해 대응. 1회차는 두 장 중 하나.
//   2회차부터(무한 모드 포함) 나르는·캐는·스캔 방식에 세 번째 카드가 붙는다: 배율이 아니라 다니는 방식을 바꾸는 카드다
//     자동 전송(돌아가지 않고 계속 캔다) · 재생 채굴(한 자리를 돌며 캔다) · 메아리 스캔(먼 광맥을 따라 길을 정한다)
//   강화 목록에 이미 있는 기능(드론·광역 채굴)을 키우는 카드는 넣지 않는다 (강화와 겹쳐 고를 이유가 흐려진다).
// 고른 것은 그 회차 동안 바꿀 수 없고, 다음 회차가 시작되면 비워져 다시 고른다 (GameState.Data.forks).
// 효과 수치는 Balance.Fork*, 효과를 곱하는 곳은 GameState (CargoCapAt, DepositAt, MineTime, ScanRadius, Submit, DrillAt, DroneDeliver, AddCargo),
//   재생 채굴은 Prestige.ScheduleRegrow, 메아리 스캔은 아래 ForkScanEcho.
// 강화를 사면 바로 뜬다. 고르지 않고 끄면 이어하기 뒤에 다시 뜬다. 다른 키트 화면(오프라인 보상·회차 끝)이 떠 있으면 닫힌 뒤에 뜬다.
public partial class GameManager
{
    bool forkOpen;
    float forkHoldUntil;        // 다른 화면이 닫힌 직후 바로 겹쳐 뜨지 않게 잠깐 기다린다
    int autoSendShown;          // '자동 전송' 알림을 띄운 횟수 (GameState.AutoSendCount와 비교)

    static readonly string[] ForkTitles = { "나르는 방식", "캐는 방식", "버는 방식", "재해 대응", "스캔 방식" };

    // 카드 (1번, 2번, 2회차부터 일부는 3번). run: 카드를 고른 회차 (기록 화면은 끝낸 회차로 부른다)
    HbChoiceCard[] ForkCards(int k) => ForkCards(k, state.Data.expedition);

    HbChoiceCard[] ForkCards(int k, int run)
    {
        bool third = run >= Balance.ForkThirdFromRun;
        switch (k)
        {
            case Balance.ForkHaul:
                return Cards(third,
                    new HbChoiceCard("큰 화물칸", "화물 한도 +50%\n\n한 번 나갈 때 더 많이 캐서 직접 나릅니다.", "1 · 많이 싣기"),
                    new HbChoiceCard("궤도 수송", "다른 행성으로 떠날 때 실은 화물에도\n정제 배율이 붙습니다\n\n기지에 들르지 않고 바로 다음 행성으로 갑니다.", "2 · 떠나며 보관"),
                    new HbChoiceCard("자동 전송", "화물칸이 가득 차면 실은 광물의 절반이\n기지 창고로 바로 날아갑니다 (정제 없음)\n\n돌아가지 않고 계속 캡니다.", "3 · 멈추지 않기"));
            case Balance.ForkDig:
                return Cards(third,
                    new HbChoiceCard("깊은 채굴", "광물 하나에서 나오는 양 +30%\n\n큰 덩어리를 천천히 캡니다.", "1 · 많이 캐기"),
                    new HbChoiceCard("빠른 채굴", "채굴 시간 -30%\n\n작게 자주 캐며 돌아다닙니다.", "2 · 빨리 캐기"),
                    new HbChoiceCard("재생 채굴", "캔 매장지가 절반 시간 만에\n같은 자리에 다시 자랍니다\n\n기지 가까운 광맥을 돌며 캡니다.", "3 · 한자리 돌기"));
            case Balance.ForkHazard:
                return new[]
                {
                    new HbChoiceCard("회피 반응", "낙하 경고가 1.5배 길게 보입니다\n원 가장자리에서 아슬아슬하게 피하면 화물 +5%\n눈보라 속에서 덜 느려집니다", "1 · 피하기"),
                    new HbChoiceCard("방호막", "재해에 맞아도 잃는 화물 절반\n기지·탐사선 주변 안전 구역 2배\n\n재해를 신경 쓰지 않고 일합니다.", "2 · 버티기"),
                };
            case Balance.ForkScan:
                // 크리스탈 규칙(스캔한 광물이 다시 숨는다)은 2회차부터라 1회차 카드에는 적지 않는다
                string crystal = run >= Balance.CrystalHideFromRun ? "크리스탈 행성에서 광물이 2배 오래 보입니다\n" : "";
                return Cards(third,
                    new HbChoiceCard("집중 스캔", "스캔 대기시간 절반 · 범위 -20%\n" + crystal + "\n자주 스캔하며 찾아다닙니다.", "1 · 자주 스캔"),
                    new HbChoiceCard("넓은 스캔", "스캔 범위 +50%\n\n한 번에 넓게 찾아 두고 캡니다.", "2 · 넓게 스캔"),
                    new HbChoiceCard("메아리 스캔", "스캔이 끝나면 범위 밖에서 가장 가까운\n매장지 " + Balance.ForkEchoCount + "곳이 더 드러납니다\n\n먼 광맥을 따라 길을 정합니다.", "3 · 멀리 짚기"));
            default:
                return new[]
                {
                    new HbChoiceCard("현장 정제", "기지에서 직접 제출할 때 +70%\n\n자주 돌아와 제출하는 플레이.", "1 · 직접 제출"),
                    new HbChoiceCard("무인 기지", "시추 설비와 드론이 나르는 양 +45%\n\n멀리 있어도 기지가 법니다.", "2 · 자동 생산"),
                };
        }
    }

    static HbChoiceCard[] Cards(bool third, HbChoiceCard a, HbChoiceCard b, HbChoiceCard c) => third ? new[] { a, b, c } : new[] { a, b };

    // 고른 카드에 대한 노바 반응 (해요체, 두 문장 이하)
    static readonly Dictionary<string, string> ForkNovaLines = new Dictionary<string, string>
    {
        { "큰 화물칸", "화물칸을 넓혔어요. 한 번 나가면 꽉 채워서 돌아와요." },
        { "궤도 수송", "떠날 때 실은 화물도 정제해 둘게요. 기지에 안 들러도 돼요." },
        { "자동 전송", "가득 차면 절반은 제가 기지로 쏴 둘게요. 정제는 못 하니 그건 감안해요." },
        { "깊은 채굴", "한 덩어리에서 더 많이 뽑아낼게요. 천천히, 꼼꼼하게요." },
        { "빠른 채굴", "팔 속도를 올렸어요. 작게 자주 캐며 돌아다녀요." },
        { "재생 채굴", "캔 자리가 금방 다시 자라요. 기지 근처를 돌며 캐면 좋겠어요." },
        { "현장 정제", "기지에 직접 내리면 더 많이 정제돼요. 자주 들러 주세요." },
        { "무인 기지", "기지가 알아서 벌게 해 둘게요. 멀리 나가도 괜찮아요." },
        { "회피 반응", "경고를 길게 보여 줄게요. 아슬아슬하게 피하면 덤이 있어요." },
        { "방호막", "방호막을 켰어요. 맞아도 덜 잃어요." },
        { "집중 스캔", "스캔을 자주 쓸 수 있게 맞췄어요. 범위는 조금 좁아요." },
        { "넓은 스캔", "스캔 범위를 넓혔어요. 한 번에 멀리 보고 움직여요." },
        { "메아리 스캔", "스캔이 끝나면 먼 광맥도 몇 곳 짚어 줄게요. 그쪽으로 길을 잡아요." },
    };

    // 고를 갈림길이 있으면 띄운다 (Update에서 매 프레임 본다: 보상 창·다른 화면이 닫힌 뒤에 뜬다)
    void TryOfferFork()
    {
        ForkAutoSendTick();
        UpdateLandingReveal();   // 연구 '정밀 착륙' (Prestige.cs). 플레이 중 매 프레임 여기를 지난다
        // 오프라인 보상·회차 끝·도전 과제 화면이 떠 있거나 막 닫혔으면 기다린다 (두 화면이 겹치거나 닫는 Enter가 카드를 고르지 않게)
        if (KitModalUp || runEndResuming) { forkHoldUntil = Time.unscaledTime + 0.6f; return; }
        if (Time.unscaledTime < forkHoldUntil) return;
        // 비행 중·일시정지 중에는 띄우지 않는다 (도착한 뒤에 나온다)
        if (forkOpen || rewardOpen || expeditionOpen || traveling || paused || state.Data.rewardPending > 0) return;
        int k = state.ForkDue;
        if (k < 0) return;
        forkOpen = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var cards = ForkCards(k);
        GameLog.Write("갈림길 제시: " + ForkTitles[k] + " (" + cards.Length + "장)");
        // 처음 보는 갈림길: 무엇인지 한 줄로 알려 준다 (첫 탐사의 첫 갈림길)
        bool first = state.Data.expedition <= 1 && state.ForksChosen == 0;
        string caption = first
            ? "갈림길 · 이번 탐사를 어떤 방식으로 할지 하나 고릅니다. 다음 탐사에서 다시 고를 수 있어요"
            : "강화 갈림길 " + (state.ForksChosen + 1) + " / " + Balance.ForkCount + "  ·  이번 탐사 동안 바꿀 수 없습니다";
        HbChoice.Show(caption, ForkTitles[k], cards, pick =>
            {
                state.ChooseFork(k, pick + 1);
                state.Save();
                forkOpen = false;
                uiConsumedFrame = Time.frameCount;   // 고른 Enter가 같은 프레임에 강화 구매로 이어지지 않게
                Sfx.Play("upgrade");
                ShowFeedback("갈림길: " + cards[pick].title + " — 이번 탐사 동안 유지됩니다");
                GameLog.Write("갈림길 선택: " + ForkTitles[k] + " → " + cards[pick].title);
                NovaSayNow(ForkNovaLines.TryGetValue(cards[pick].title, out var line) ? line : "기록해 둘게요. 이번 탐사는 이 방식으로 가요.", 3.5f);
                if (state.ForksChosen >= Balance.ForkCount) HbAchievements.Add(AchForks);   // 한 회차에 갈림길을 모두 골랐다
                bool keepCursor = !UseNewUi && upPanelOpen && AtBase();
                Cursor.lockState = keepCursor ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = keepCursor;
            });
    }

    // 갈림길 '자동 전송'이 화물을 보냈으면 알린다 (GameState.AddCargo가 센다)
    void ForkAutoSendTick()
    {
        int n = state.AutoSendCount;
        if (n == autoSendShown) return;
        autoSendShown = n;
        string amount = Balance.Format(state.AutoSentLast);
        if (UseNewUi) HbToast.Show("자동 전송", "+" + amount + " 광물을 기지 창고로 보냈습니다 (정제 없음)", HbToastKind.Info);
        else ShowFeedback("자동 전송: +" + amount + " → 기지 창고 (정제 없음)");
        Sfx.Play("collect");
        HbAchievements.Add(AchFullCargo);   // 가득 찬 순간이 자동 전송으로 바로 비워져도 '만선'은 센다
    }

    // 갈림길 '메아리 스캔': 스캔이 끝나면 범위 밖에서 가장 가까운 매장지 몇 곳을 더 드러낸다 (HarmonyLogs.TryFindHarmonyLog에서 부른다)
    int ForkScanEcho()
    {
        if (!state.ForkIs(Balance.ForkScan, 3) || probe == null) return 0;
        int n = RevealNearest(scanOrigin, Balance.ForkEchoCount);
        if (n == 0) return 0;
        if (UseNewUi) HbToast.Show("메아리 스캔", "먼 광맥 " + n + "곳을 더 찾았습니다. 빛 기둥을 따라가 보세요", HbToastKind.Info);
        else ShowFeedback("메아리 스캔: 먼 광맥 " + n + "곳 표시");
        GameLog.Write("메아리 스캔: " + n + "곳");
        return n;
    }

    // 아직 안 드러난 매장지 가운데 origin에서 가장 가까운 count곳을 스캔으로 찾은 것처럼 드러낸다 (메아리 스캔, 정밀 착륙). 드러낸 수
    int RevealNearest(Vector3 origin, int count)
    {
        if (count <= 0) return 0;
        var far = new List<Deposit>();
        foreach (var d in deposits) if (!d.scanned) far.Add(d);
        if (far.Count == 0) return 0;
        far.Sort((a, b) => Dist(origin, a.pos).CompareTo(Dist(origin, b.pos)));
        int n = Mathf.Min(count, far.Count);
        for (int i = 0; i < n; i++)
        {
            var d = far[i];
            d.scanned = true;
            d.revealT = 0f;
            d.shownAt = Time.time;
            state.MarkScanned(d.index);
            d.beamAge = 0f;
            d.beamSettled = false;
            ShowDeposit(d, true);
            SpawnPing(d.pos, 1.6f);
            SpawnSparks(d);
        }
        return n;
    }

    // 강화 창·회차 기록에 띄우는 이번 회차 갈림길 요약 ("큰 화물칸 · 집중 스캔 (2/5)"). 다섯 칸을 다 쓰면 강화 창 머리에 넘쳐 고른 것만 쓴다
    string ForkSummary() => ForkSummaryOf(state.Data.forks, state.Data.expedition);

    string ForkSummaryOf(int[] picks, int run)
    {
        var sb = new System.Text.StringBuilder();
        int chosen = 0;
        foreach (int k in new[] { Balance.ForkHaul, Balance.ForkScan, Balance.ForkDig, Balance.ForkEarn, Balance.ForkHazard })
        {
            int c = picks != null && k < picks.Length ? picks[k] : 0;
            var cards = ForkCards(k, run);
            if (c <= 0 || c > cards.Length) continue;
            chosen++;
            if (sb.Length > 0) sb.Append("  ·  ");
            sb.Append(cards[c - 1].title);
        }
        if (sb.Length == 0) return "아직 없음";
        return sb + "  (" + chosen + "/" + Balance.ForkCount + ")";
    }

    void CloseKitModals()
    {
        if (HbChoice.IsVisible) HbChoice.Hide();
        if (HbIdle.IsVisible) HbIdle.Collect();   // 받기 화면은 받은 것으로 친다 (닫기만 하는 함수가 없다)
        if (HbAchievements.IsVisible) HbAchievements.Hide();
        if (HbSummary.IsVisible) HbSummary.Hide(0f);
        forkOpen = false;
        runEndResuming = false;
        autoSendShown = state.AutoSendCount;
    }

    // 키트의 고르기·받기 화면이 떠 있는가 (떠 있는 동안 게임 조작을 멈춘다)
    bool KitModalUp => HbChoice.IsVisible || HbIdle.IsVisible || HbSummary.IsVisible || HbAchievements.IsVisible;
}
