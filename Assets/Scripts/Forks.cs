using System.Collections.Generic;
using HbUiKit;
using UnityEngine;

// 강화 갈림길 (키트의 HbChoice 카드 화면). 이것이 기지/탐사선 강화의 보상이다.
// 뜨는 때는 하나뿐이다 (GameState.ForkStep, 무한 모드도 같다): 이번 회차의 기지/탐사선 강화를 n번째로 산 직후
//   1번째 → 나르는 방식, 스캔 방식 · 2번째 → 캐는 방식, 재해 대응 · 3번째 → 버는 방식
//   단계 달성·재해·행성 도착으로는 뜨지 않는다. 강화 비용·광물이 바뀌어도 레벨 번호로만 묶여 있어 그대로다.
// 1회차는 두 장 중 하나. 2·3회차는 다섯 갈림길 모두 세 번째 카드가 붙는다: 배율이 아니라 다니는 방식을 바꾸는 카드다
//   자동 전송(돌아가지 않고 계속 캔다) · 재생 채굴(한 자리를 돌며 캔다) · 메아리 스캔(먼 광맥을 따라 길을 정한다)
//   · 폭풍 채굴(재해 때 밖으로 나간다) · 만선 정제(꽉 채워 돌아온다)
// 무한 모드는 세 장 가운데 두 장이 나오고 빠지는 카드가 회차마다 돈다 (GameState.ForkOfferedAt)
//   강화 목록에 이미 있는 기능(드론·광역 채굴)을 키우는 카드는 넣지 않는다 (강화와 겹쳐 고를 이유가 흐려진다).
// 고른 것은 그 회차 동안 바꿀 수 없고, 다음 회차가 시작되면 비워져 다시 고른다 (GameState.Data.forks).
// 효과 수치는 Balance.Fork*, 효과를 곱하는 곳은 GameState (CargoCapAt, DepositAt, MineTime, ScanRadius, Submit, DrillAt, DroneDeliver, AddCargo),
//   재생 채굴은 Prestige.ScheduleRegrow, 메아리 스캔은 아래 ForkScanEcho.
// 카드 글: 제목 / 요약 한 줄(해요체) / 효과 1~2줄(숫자, 명사형) / 대가·조건 1줄(있으면). 숫자는 Balance 상수와 지금 수치를 그대로 끼워 넣는다.
// 꼬리표(HbChoiceCard 세 번째 인자, 제목 위 금색 작은 글자)는 '한 줄 효과 키워드'다 ("스캔 대기 -50%"). 제목과 다른 별명을 붙이지 않는다
// 강화를 사면 바로 뜬다. 고르지 않고 끄면 이어하기 뒤에 같은 규칙으로 다시 뜬다. 다른 키트 화면(오프라인 보상·회차 끝)이 떠 있으면 닫힌 뒤에 뜬다.
public partial class GameManager
{
    bool forkOpen;
    float forkHoldUntil;        // 다른 화면이 닫힌 직후 바로 겹쳐 뜨지 않게 잠깐 기다린다
    int autoSendShown;          // '자동 전송' 알림을 띄운 횟수 (GameState.AutoSendCount와 비교)

    static readonly string[] ForkTitles = { "나르는 방식", "캐는 방식", "버는 방식", "재해 대응", "스캔 방식" };

    // 카드 (1번, 2번, 2회차부터 일부는 3번). run: 카드를 고른 회차 (기록 화면은 끝낸 회차로 부른다)
    // 이번 회차에 나오는 카드와 그 카드 번호 (1부터. 무한 모드는 세 장 가운데 두 장, GameState.ForkOfferedAt)
    HbChoiceCard[] ForkCards(int k, out int[] ids)
    {
        ids = state.ForkOffered(k);   // 유물 '두 갈래'의 두 번째 장은 첫 장을 뺀 카드 (GameState.ForkOffered)
        var all = ForkAllCards(k, state.Data.expedition);
        var outCards = new HbChoiceCard[ids.Length];
        for (int i = 0; i < ids.Length; i++) outCards[i] = all[ids[i] - 1];
        return outCards;
    }

    // 배율 → "+50%" / "-30%"
    static string ForkPct(double mul)
    {
        int p = Mathf.RoundToInt((float)((mul - 1.0) * 100.0));
        return (p >= 0 ? "+" : "") + p + "%";
    }
    static string ForkSec(float s) => s.ToString("0.##") + "초";
    static string ForkMul(double m) => "×" + m.ToString("0.0#");
    // '만선 정제'의 기준 (Balance.ForkFullShare, 지금 75%). 꼬리표·요약·노바 대사가 같은 숫자를 쓴다
    static string ForkFullPct => Mathf.RoundToInt((float)(Balance.ForkFullShare * 100)) + "%";
    // 카드 본문: 요약 / 빈 줄 / 효과 / 대가·조건(있으면, 흐리게)
    static string ForkBody(string summary, string effect, string cost = null)
        => summary + "\n\n" + effect + (string.IsNullOrEmpty(cost) ? "" : "\n<color=#8a96a8>" + cost + "</color>");

    // 카드 본문은 7줄 안 (카드 400×400, 본문 24px에 한 줄 14자 안팎): 요약 1~2줄 / 빈 줄 / 효과 2~3줄 / 대가·조건 1줄
    // 갈림길 k의 카드 세 장 (번호 순서). 세 번째 카드는 2회차부터 나온다
    HbChoiceCard[] ForkAllCards(int k, int run)
    {
        switch (k)
        {
            case Balance.ForkHaul:
            {
                double cap = state.CargoCap, refine = state.RefineMultiplier;
                return new[] {
                    new HbChoiceCard("큰 화물칸",
                        ForkBody("한 번 나가서 더 오래 캐요.",
                            "· 화물 한도 " + ForkPct(Balance.ForkCargoMul) + "\n  지금 " + Balance.Format(cap) + " → " + Balance.Format(System.Math.Round(cap * Balance.ForkCargoMul))),
                        "화물 한도 " + ForkPct(Balance.ForkCargoMul)),
                    new HbChoiceCard("궤도 수송",
                        ForkBody("기지에 안 들르고 떠나도 손해가 없어요.",
                            "· 떠날 때 실은 화물에도 정제 적용\n  지금 정제 " + ForkMul(refine),
                            "조건 · 정제 장치를 올릴수록 커짐"),
                        "떠날 때도 정제"),
                    new HbChoiceCard("자동 전송",
                        ForkBody("화물칸이 차도 돌아가지 않고 계속 캐요.",
                            "· 가득 차면 실은 광물 " + Mathf.RoundToInt((float)(Balance.ForkAutoSendShare * 100)) + "%를 창고로 바로 전송",
                            "대가 · 전송된 몫은 정제 효과 절반"),
                        "가득 차면 " + Mathf.RoundToInt((float)(Balance.ForkAutoSendShare * 100)) + "% 자동 전송") };
            }
            case Balance.ForkDig:
            {
                double dep = state.DepositAmount;
                float mt = state.MineSecondsAt(Mathf.Max(0, planetIndex));   // 지금 행성 광물 하나의 시간 (MineTime만으로는 단단함이 빠져 0.01초처럼 보인다)
                return new[] {
                    new HbChoiceCard("깊은 채굴",
                        ForkBody("같은 매장지에서 더 많이 캐요.",
                            "· 매장지 한 곳 채굴량 " + ForkPct(Balance.ForkDepositMul) + "\n  지금 " + Balance.Format(dep) + " → " + Balance.Format(System.Math.Round(dep * Balance.ForkDepositMul))),
                        "채굴량 " + ForkPct(Balance.ForkDepositMul)),
                    new HbChoiceCard("빠른 채굴",
                        ForkBody("빨리 캐고 다음 매장지로 넘어가요.",
                            "· 채굴 시간 " + ForkPct(Balance.ForkFastMineMul) + "\n  지금 " + ForkSec(mt) + " → " + ForkSec(mt * Balance.ForkFastMineMul)),
                        "채굴 시간 " + ForkPct(Balance.ForkFastMineMul)),
                    new HbChoiceCard("재생 채굴",
                        ForkBody("캔 자리가 빨리 다시 자라 가까운 곳만 돌며 캐요.",
                            "· 캔 매장지가 다시 자라는 시간\n  " + ForkSec(Balance.DepositRegrowSeconds) + " → " + ForkSec(Balance.DepositRegrowSeconds * Balance.ForkRegrowMul)),
                        "다시 자라는 시간 " + ForkPct(Balance.ForkRegrowMul)) };
            }
            case Balance.ForkHazard:
                return new[]
                {
                    new HbChoiceCard("회피 반응",
                        ForkBody("재해를 피하면서 화물을 더 얻어요.",
                            "· 붉은 원 경고 " + Balance.ForkDodgeWarnMul.ToString("0.#") + "배 길게, 눈보라 감속 절반\n"
                                + "· 원 바로 바깥에서 피하면 화물 " + ForkPct(1 + Balance.ForkDodgeGain) + " (재해 한 번에 " + Balance.ForkDodgeMaxPerHazard + "번까지)",
                            "조건 · 원 안에서 맞으면 평소대로 잃음"),
                        "경고 " + Balance.ForkDodgeWarnMul.ToString("0.#") + "배 · 피하면 화물 " + ForkPct(1 + Balance.ForkDodgeGain)),
                    new HbChoiceCard("방호막 전개",
                        ForkBody("재해에 맞아도 크게 잃지 않아요.",
                            "· 잃는 화물 " + ForkPct(Balance.ForkShieldLossMul) + " (유성우 " + Mathf.RoundToInt((float)(Balance.MeteorCargoLoss * 100)) + "% → " + Mathf.RoundToInt((float)(Balance.MeteorCargoLoss * Balance.ForkShieldLossMul * 100)) + "%)\n"
                                + "· 기지·탐사선 안전 구역 " + Balance.ForkShieldSafeMul.ToString("0.#") + "배"),
                        "잃는 화물 " + ForkPct(Balance.ForkShieldLossMul)),
                    new HbChoiceCard("폭풍 채굴",
                        ForkBody("재해가 오면 오히려 밖으로 나가 캐요.",
                            "· 재해 중 매장지 채굴량 " + ForkPct(Balance.ForkStormYieldMul),
                            "대가 · 재해로 잃는 화물 " + ForkPct(Balance.ForkStormLossMul)),
                        "재해 중 채굴량 " + ForkPct(Balance.ForkStormYieldMul)),
                };
            case Balance.ForkScan:
            {
                float cd = state.ScanCooldown, r = state.ScanRadius;
                // 크리스탈 규칙(스캔한 광물이 다시 숨는다)은 2회차부터라 1회차 카드에는 적지 않는다
                string crystal = run >= Balance.CrystalHideFromRun
                    ? "\n· 크리스탈 광물 " + Balance.ForkFocusCrystalMul.ToString("0.#") + "배 오래 보임" : "";
                return new[] {
                    new HbChoiceCard("집중 스캔",
                        ForkBody("스캔을 두 배 자주 써요.",
                            "· 스캔 대기시간 " + ForkPct(Balance.ForkFocusCooldownMul) + "\n  지금 " + ForkSec(cd) + " → " + ForkSec(cd * Balance.ForkFocusCooldownMul) + crystal,
                            "대가 · 스캔 범위 " + ForkPct(Balance.ForkFocusRadiusMul)),
                        "스캔 대기 " + ForkPct(Balance.ForkFocusCooldownMul)),
                    new HbChoiceCard("넓은 스캔",
                        ForkBody("한 번 스캔으로 넓게 찾아 둬요.",
                            "· 스캔 범위 " + ForkPct(Balance.ForkWideRadiusMul) + "\n  지금 " + r.ToString("0") + "m → " + (r * Balance.ForkWideRadiusMul).ToString("0") + "m",
                            "대기시간은 그대로"),
                        "스캔 범위 " + ForkPct(Balance.ForkWideRadiusMul)),
                    new HbChoiceCard("메아리 스캔",
                        ForkBody("스캔할 때마다 먼 광맥도 짚어 줘요.",
                            "· 범위 밖에서 가장 가까운 매장지 " + Balance.ForkEchoCount + "곳 추가 표시",
                            "범위·대기시간은 그대로"),
                        "먼 매장지 " + Balance.ForkEchoCount + "곳 더 표시") };
            }
            default:
            {
                double refine = state.RefineMultiplier;
                return new[]
                {
                    new HbChoiceCard("현장 정제",
                        ForkBody("기지에서 " + KeyWith(KeyInteract, "F", "로", "로") + " 직접 내리면 더 많이 들어가요.",
                            "· 직접 제출 " + ForkPct(Balance.ForkSubmitMul) + "\n  정제 " + ForkMul(refine) + " → " + ForkMul(refine * Balance.ForkSubmitMul),
                            "조건 · 드론·시추에는 안 붙음"),
                        "직접 제출 " + ForkPct(Balance.ForkSubmitMul)),
                    new HbChoiceCard("무인 기지",
                        ForkBody("멀리 있어도 기지가 더 벌어요.",
                            "· 시추 설비 생산량 " + ForkPct(Balance.ForkAutoMul) + "\n· 드론 운반량 " + ForkPct(Balance.ForkAutoMul),
                            "조건 · 시추·드론이 있어야 효과"),
                        "시추·드론 " + ForkPct(Balance.ForkAutoMul)),
                    new HbChoiceCard("만선 정제",
                        ForkBody("화물칸을 " + ForkFullPct + " 넘게 채워 돌아오면 크게 벌어요.",
                            "· " + ForkFullPct + " 이상 찬 채로 직접 제출 " + ForkPct(Balance.ForkFullSubmitMul),
                            "대가 · 덜 찼으면 정제만 받음"),
                        ForkFullPct + " 이상 차면 제출 " + ForkMul(Balance.ForkFullSubmitMul)),
                };
            }
        }
    }

    // 고른 카드에 대한 노바 반응 (해요체, 두 문장 이하, 무엇이 바뀌었는지 숫자로)
    static readonly Dictionary<string, string> ForkNovaLines = new Dictionary<string, string>
    {
        { "큰 화물칸", "화물 한도를 " + ForkPct(Balance.ForkCargoMul) + " 넓혔어요. 한 번 나가면 꽉 채워서 돌아와요." },
        { "궤도 수송", "이제 떠날 때 실은 화물도 정제해서 창고에 넣을게요. 기지에 안 들러도 돼요." },
        { "자동 전송", "가득 차면 " + Mathf.RoundToInt((float)(Balance.ForkAutoSendShare * 100)) + "%는 제가 기지로 쏴 둘게요. 그 몫은 정제가 절반만 붙어요." },
        { "깊은 채굴", "매장지 한 곳에서 " + ForkPct(Balance.ForkDepositMul) + " 더 뽑아낼게요. 큰 덩어리부터 노려요." },
        { "빠른 채굴", "채굴 시간을 " + ForkPct(Balance.ForkFastMineMul) + " 줄였어요. 작게 자주 캐며 돌아다녀요." },
        { "재생 채굴", "캔 자리가 " + ForkSec(Balance.DepositRegrowSeconds * Balance.ForkRegrowMul) + " 만에 다시 자라요. 가까운 광맥을 돌며 캐요." },
        { "현장 정제", "기지에 직접 내리면 " + ForkPct(Balance.ForkSubmitMul) + " 더 들어가요. 자주 들러 주세요." },
        { "무인 기지", "시추와 드론이 " + ForkPct(Balance.ForkAutoMul) + " 더 벌게 해 뒀어요. 멀리 나가도 괜찮아요." },
        { "회피 반응", "붉은 원을 " + Balance.ForkDodgeWarnMul.ToString("0.#") + "배 길게 보여 줄게요. 원 바로 바깥에서 피하면 화물이 조금 늘어요." },
        { "방호막 전개", "방호막을 켰어요. 맞아도 잃는 화물이 절반이에요." },
        { "집중 스캔", "스캔을 두 배 자주 쓸 수 있어요. 대신 범위가 조금 좁아요." },
        { "넓은 스캔", "스캔 범위를 " + ForkPct(Balance.ForkWideRadiusMul) + " 넓혔어요. 한 번에 멀리 보고 움직여요." },
        { "폭풍 채굴", "재해 중에는 " + ForkPct(Balance.ForkStormYieldMul) + " 더 캘 수 있게 맞췄어요. 대신 맞으면 더 많이 잃어요." },
        { "만선 정제", "화물칸을 " + ForkFullPct + " 넘게 채워 오면 제출량이 " + ForkMul(Balance.ForkFullSubmitMul) + "가 돼요. 덜 찬 채로 돌아오면 아까워요." },
        { "메아리 스캔", "스캔이 끝나면 먼 광맥 " + Balance.ForkEchoCount + "곳도 짚어 줄게요. 그쪽으로 길을 잡아요." },
    };

    // 갈림길 안내 한 줄: 왜 지금 뜨는지 ("기지·탐사선 4단계 완성 · 나르는 방식을 고르세요 (1/2)")
    string ForkCaption(int k)
    {
        // 유물 '두 갈래': 같은 갈림길의 두 번째 카드 (첫 카드와 구분되게 안내한다, UI 담당 2026-12-15)
        if (state.ForkTwinPending(k)) return "유물 '" + Balance.RelicNames[Balance.RelicTwinPath] + "' · " + ForkTitles[k] + " 두 번째 카드를 고르세요 · 먼저 고른 카드와 함께 붙어요";
        int step = GameState.ForkStep(k), n = 0, at = 0;
        foreach (int f in GameState.ForkOrder)
        {
            if (GameState.ForkStep(f) != step) continue;
            n++;
            if (f == k) at = n;
        }
        int lv = state.ForkEvolveLevel(k);
        string why = lv <= state.RunStartEvolveLevel ? "탐사 시작 (유물 '" + Balance.RelicNames[Balance.RelicEarlyFork] + "')" : "기지·탐사선 " + lv + "단계 완성";
        string head = why + " · " + ForkTitles[k] + "을 고르세요" + (n > 1 ? " (" + at + "/" + n + ")" : "");
        // 처음 보는 갈림길: 무엇인지 덧붙인다 (첫 탐사의 첫 갈림길)
        bool first = state.Data.expedition <= 1 && state.ForksChosen == 0;
        return head + (first ? " · 이번 탐사 동안 유지되고, 다음 탐사에서 다시 골라요" : " · 이번 탐사 동안 유지돼요");
    }

    // 고를 갈림길이 있으면 띄운다 (Update에서 매 프레임 본다: 보상 창·다른 화면이 닫힌 뒤에 뜬다. 이어하기 뒤 미선택 갈림길도 여기서 다시 뜬다)
    void TryOfferFork()
    {
        ForkAutoSendTick();
        UpdateLandingReveal();   // 연구 '정밀 착륙' (Prestige.cs). 플레이 중 매 프레임 여기를 지난다
        // 오프라인 보상·회차 끝·도전 과제 화면이 떠 있거나 막 닫혔으면 기다린다 (두 화면이 겹치거나 닫는 Enter가 카드를 고르지 않게)
        if (KitModalUp || runEndResuming) { forkHoldUntil = Time.unscaledTime + 0.6f; return; }
        if (Time.unscaledTime < forkHoldUntil) return;
        // 비행 중·일시정지 중에는 띄우지 않는다 (도착한 뒤에 나온다)
        if (forkOpen || expeditionOpen || traveling || paused || state.Data.rewardPending > 0) return;
        int k = state.ForkDue;
        if (k < 0) return;
        forkOpen = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var cards = ForkCards(k, out var ids);
        string caption = ForkCaption(k);
        GameLog.Write("갈림길 제시: " + ForkTitles[k] + " (" + cards.Length + "장) · " + caption);
        HbChoice.Show(caption, ForkTitles[k], cards, pick =>
            {
                state.ChooseFork(k, ids[pick]);
                HbAchievements.Report(AchForkCards, state.ForkCardsSeenCount);   // 모든 길: 골라 본 카드 수
                state.Save();
                forkOpen = false;
                uiConsumedFrame = Time.frameCount;   // 고른 Enter가 같은 프레임에 강화 구매로 이어지지 않게
                forkHoldUntil = Time.unscaledTime + 0.6f;   // 같은 강화에 갈림길이 둘이면 다음 카드가 닫힘 애니메이션과 겹치지 않게
                Sfx.Play("upgrade");
                ShowFeedback("갈림길: " + cards[pick].title + " — 이번 탐사 동안 유지돼요");
                GameLog.Write("갈림길 선택: " + ForkTitles[k] + " → " + cards[pick].title);
                NovaSayFirst(ForkNovaLines.TryGetValue(cards[pick].title, out var line) ? line : "기록해 둘게요. 이번 탐사는 이 방식으로 가요.", 3.5f);   // 줄을 비우지 않는다 (강화 직후 '다음 행성' 대사가 지워지지 않게)
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            });
    }

    // 갈림길 '자동 전송'이 화물을 보냈으면 알린다 (GameState.AddCargo가 센다)
    void ForkAutoSendTick()
    {
        int n = state.AutoSendCount;
        if (n == autoSendShown) return;
        autoSendShown = n;
        string amount = Balance.Format(state.AutoSentLast);
        HbToast.Show("자동 전송", "+" + amount + " 광물을 기지 창고로 보냈습니다 (정제 없음)", HbToastKind.Info);
        Sfx.Play("collect");
        HbAchievements.Add(AchFullCargo);   // 가득 찬 순간이 자동 전송으로 바로 비워져도 '만선'은 센다
    }

    // 갈림길 '메아리 스캔': 스캔이 끝나면 범위 밖에서 가장 가까운 매장지 몇 곳을 더 드러낸다 (GameManager.Scan.cs 스캔이 끝날 때 부른다)
    int ForkScanEcho()
    {
        if (!state.ForkIs(Balance.ForkScan, 3) || probe == null) return 0;
        int n = RevealNearest(scanOrigin, Balance.ForkEchoCount);
        if (n == 0) return 0;
        HbToast.Show("메아리 스캔", "먼 광맥 " + n + "곳을 더 찾았습니다. 빛 기둥을 따라가 보세요", HbToastKind.Info);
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
        foreach (int k in GameState.ForkOrder)   // 뜨는 순서대로
        {
            int c = picks != null && k < picks.Length ? picks[k] : 0;
            var cards = ForkAllCards(k, run);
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
