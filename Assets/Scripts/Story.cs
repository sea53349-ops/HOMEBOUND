using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 스토리 연출 (STORY_DIRECTION.md):
//  - 연료 게이지: 회차 목표의 진행률(state.FuelProgress)을 % 로 보여 준다. 귀환 조건을 모두 채우면 100% → 탐사선 앞 목록에서 5로 출발
//  - 탐사선 AI 노바(NOVA)의 대사: 화면 아래 대화창, 한 글자씩 찍힌다. 주요 순간에 한 번씩만. 한 번에 두 문장까지
//    (더 길면 NovaNext로 나눠 차례로 말한다). 하모니 호 기록처럼 노바가 아닌 화자는 NovaSayNowAs/NovaEnqueueAs
//  - 오프닝: 연료가 떨어져 암석 행성에 불시착하는 약 19초 컷신 ('처음부터'에서만, 아무 키로 건너뛰기)
//  - 엔딩: 기지 옆 탐사선이 이륙하는 장면 + 노바의 마지막 대사 → 지구 귀환 비행 → 크레딧
public partial class GameManager
{

    // 지금 연료 (%): 회차 목표 진행률. 귀환 조건을 모두 채워야 100%
    int FuelPercent() => EndingReady() ? 100 : Mathf.Min(99, Mathf.FloorToInt((float)(state.FuelProgress * 100.0)));

    // ---------- 연료 10%마다 노바 대사 (회차마다 다르다) ----------
    static readonly string[][] FuelLines =
    {
        new[] {   // 1회차: 불시착, 지구로 돌아갈 연료
            "연료 10%, 엔진에서 기침 소리가 나요. 좋은 신호예요, 아마도.",
            "연료 20%, 청색 결정 냉각재 덕분에 엔진이 덜 뜨거워요. 저도요.",
            "연료 30%… 아뇨, 남은 시간은 계산 안 할래요. 사기가 떨어져요.",
            "연료 40%, 금빛 광석이 촉매로 잘 먹혀요. 맛은 모르겠지만요.",
            "절반 왔어요! 지구에 가면 축하 케이크는 제 몫까지 드세요.",
            "연료 60%, 이쯤 되면 제가 연료 얘기 그만할 것 같죠? 아니에요.",
            "연료 70%, 보라 성운 결정으로 채운 에너지 코어가 반짝여요. 저보다 예쁘진 않아요.",
            "연료 80%, 지구 좌표를 다시 계산해 봤어요. 다행히 아직 거기 있어요.",
            "연료 90%, 거의 다 왔어요. 이번엔 연료 경고등을 제가 직접 지켜볼게요.",
            "연료 100%, 이번엔 진짜예요! {GO} 지구로 출발해요.",
        },
        new[] {   // 2회차: 지구에 보낼 에너지
            "에너지 10%, 지구에서 응원 메시지가 왔어요. 스팸일 수도 있어요.",
            "에너지 20%, 가로등 하나는 켤 수 있겠네요. 작은 가로등이요.",
            "에너지 30%, 지구 기상청이 고맙대요. 날씨는 여전히 별로래요.",
            "에너지 40%, 이번엔 손이 빨라졌어요. 연구 덕분인지 습관인지 모르겠어요.",
            "절반! 지구 병원 한 곳이 비상 전력에서 벗어났대요.",
            "에너지 60%, 이 성계 지도는 이제 눈 감고도 그려요. 저 눈 없지만요.",
            "에너지 70%, 지하철이 다시 달린대요. 출근하는 사람들은 별로 안 기뻐한대요.",
            "에너지 80%, 화물칸 냄새가 익숙해지는 게 무서워요.",
            "에너지 90%, 지구에서 퍼레이드를 준비한대요. 아마도요.",
            "에너지 가득! {GO} 지구로 배달 가요.",
        },
        new[] {   // 3회차 (마지막 회차): 수상한 신호가 점점 또렷해지고, 다 모으면 지구 대신 신호 좌표로 간다
            "에너지 10%, 그런데 이상한 신호가 잡혀요. 잡음이겠죠, 아마도.",
            "에너지 20%, 그 신호가 또 잡혔어요. 같은 규칙으로 반복돼요.",
            "에너지 30%, 자연 현상은 아닌 것 같아요. 누가 보내는 거예요.",
            "에너지 40%, 신호 방향을 계산했어요. 이 성계 바깥, 지도에 없는 곳이에요.",
            "절반 왔어요. 그 좌표에 어떤 기록에도 없는 행성이 하나 있어요.",
            "에너지 60%, 신호 안에 좌표 같은 숫자가 빽빽하게 섞여 있어요. 어디서 본 것 같은데, 기억이 잘 안 나요.",   // 지도라고 짚지 않는다 (반전은 엔딩 UnknownPlanet.cs에서)
            "에너지 70%, 그 행성 표면에서 빛이 깜박였어요. 꼭 누가 손전등을 흔드는 것 같아요.",
            "에너지 80%, 지구에 보고했어요. 신호부터 확인하고 오래요.",
            "에너지 90%, 신호가 점점 약해져요. 서둘러요.",
            "에너지 가득! {GO} 그 신호가 오는 곳으로 가 봐요." + NovaNext + "모은 에너지는 확인하고 나서 지구에 꼭 전해요.",
        },
        new[] {   // 엔딩 뒤 자유 탐사
            "에너지 10%, 하모니 호 이야기가 지구 뉴스에 나왔대요. 우리도 잠깐 나왔어요.",
            "에너지 20%, 같은 길에 같은 바위, 같은 광물이에요. 안정감이라고 부를게요.",
            "에너지 30%, 얼음 행성은 여전히 춥네요. 저는 여전히 안 춥고요.",
            "에너지 40%, 지구 아이들이 우리 탐사선을 그렸대요. 저는 좀 뚱뚱하게 그려졌어요.",
            "절반! 이쯤에서 제 성능 평가 좋게 써 주세요.",
            "에너지 60%, 용암 행성 발밑 조심은 이제 말 안 해도 되죠? …발밑 조심하세요.",
            "에너지 70%, 귀향 행성의 신호탑은 아직 잘 켜져 있대요.",
            "에너지 80%, 기지 불빛이 멀리서도 보여요. 이제 여기도 동네 같아요.",
            "에너지 90%, 조금만 더요. 이번 배달도 정시예요.",
            "에너지 가득! {GO} 단골 손님한테 또 배달 가요.",
        },
    };

    static string[] FuelLinesFor(int expedition) => FuelLines[Mathf.Clamp(expedition - 1, 0, FuelLines.Length - 1)];

    // 회차 시작 대사 (2~3회차). 4회차부터는 엔딩 뒤 자유 탐사라 FreeRunLine을 쓴다
    static readonly string[] RunStartLines =
    {
        "",
        "",
        "다시 출발이에요. 이번엔 지구에 보낼 에너지를 모아요." + NovaNext + "기지는 그대로 남아 있어요. 강화도 더 높이 올릴 수 있대요!",
        "마지막 수송이에요. 지구에서 최종 설계도가 왔어요." + NovaNext + "이번엔 기지가 마지막 모습까지 클 수 있대요. 끝나면 휴가… 갈 수 있겠죠?"
            + NovaNext + "참, 새 장비도 하나 왔어요. 상자에 '한꺼번에'라고 크게 적혀 있어요.",   // 쓰는 법은 같은 순간 뜨는 큰 안내 카드가 말한다
    };

    // 엔딩 뒤 자유 탐사 시작 대사
    static string FreeRunLine(int expedition) => expedition == Balance.FinalExpedition + 1
        ? "무한 모드예요! 목표도 비용도 끝없이 커지고, 강화도 그만큼 더 올라가요." + NovaNext + "어디까지 가나 봐요. 하모니 호 사람들도 응원할 거예요."
        : "무한 모드, 다시 출발이에요. 목표가 커진 만큼 우리도 커졌어요.";

    // 지구에 도착했을 때 (1~2회차 끝): 지구에 에너지가 더 필요하다. 3회차는 미지의 행성을 거쳐 엔딩으로 간다
    static readonly string[] EarthLines =
    {
        "",
        "지구 도착! …인데 환영 인사 대신 경보가 울려요." + NovaNext + "지구 에너지망이 바닥났대요. 그 성계 광물밖에 답이 없대요." + NovaNext + "네, 다시 가요.",
        "에너지 배달 성공! 도시 절반에 불이 들어왔어요." + NovaNext + "그런데 겨울이 온대요. 이번이 진짜 마지막이니 한 번만 더 가요.",
    };

    // 이륙 대사 (회차별)
    string LiftoffLine()
    {
        int e = state.Data.expedition;
        if (state.IsFreeRun) return "또 지구로 출발해요! 이 항로도 이제 집 앞 골목 같아요.";
        if (state.IsFinalExpedition) return "이륙해요! 우리를 부르던 그 신호를 만나러 가요.";
        if (e == 1) return NovaLines[NovaFinalLine];
        return "지구로 배달 출발! 이번에도 무사히 가요.";
    }

    // 연료 10% 단계마다 한 번씩, 순서대로 말한다 (여러 단계를 한꺼번에 넘어도 하나씩 차례로 모두 말한다)
    bool CheckFuelLine()
    {
        int reached = FuelPercent() / 10;
        if (reached <= state.Data.fuelLine) return false;
        int step = state.Data.fuelLine + 1;
        state.Data.fuelLine = step;
        NovaEnqueue(FuelLinesFor(state.Data.expedition)[Mathf.Clamp(step - 1, 0, 9)]);   // {GO}는 NovaEnqueue가 키 이름으로 바꾼다
        GameLog.Write("노바 연료 대사 " + (step * 10) + "% (" + state.Data.expedition + "회차)");
        return true;
    }

    // 3회차 목적지: 지도에 없는 행성 (planet_unknown.glb가 없을 때) (크리스탈 행성 모델을 청록빛으로 물들여 쓴다)
    GameObject MakeUnknownPlanet()
    {
        var tpl = planetTemplates[2] != null ? planetTemplates[2] : planetTemplates[0];
        if (tpl == null) return null;
        var go = Instantiate(tpl);
        go.SetActive(false);
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.materials;   // 복제본: 비행이 끝나면 ReleaseTravelMats가 지운다
            foreach (var m in mats)
            {
                if (m.HasProperty("_Color")) m.color = m.color * new Color(0.45f, 1f, 0.95f);
                if (m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.05f, 0.35f, 0.4f)); }
                travelMats.Add(m);
            }
        }
        return go;
    }




    // ---------- 노바 (탐사선 AI) 대화창 ----------
    // 0번(불시착 직후 첫 대사)은 엔딩의 복선이다. 엔딩에서 노바는 하모니 호의 광물 지도를
    // "우리가 처음 불시착했을 때 받은 그 데이터"라고 짚는다(UnknownPlanet.cs).
    // 그래서 추락 직전에 잡힌 신호(OpeningInner)가 '누가 보내 준 이 성계 광물 지도'였다고 여기서 알리고(3회차 60% 대사의
    // "어디서 본 것 같은" 숫자가 이것이다), 귀환 목표(지구까지 갈 연료)도 함께 말한다. 바로 앞 대사가 "…살았네요"라서
    // '살았다'는 말은 빼고 나쁜 소식부터 한다. 이 배열은 세이브의 novaSaid 번호와 맞물려 있어 글만 바꾸고 줄 수는 그대로 둔다
    static readonly string[] NovaLines =
    {
        "나쁜 소식, 연료가 없어요. 좋은 소식, 누가 이 성계 광물 지도를 보내 줬어요." + NovaNext + "지도에 있는 행성 네 곳 광물이면 지구까지 갈 연료가 돼요.",
        "기지 완성. 집이라고 부르기엔 좀 초라하지만, 돌아갈 집보단 가깝네요.",
        "청색 결정은 냉각재로 딱이에요. 연료 20%면 아직 멀었다는 뜻이고요.",
        "춥네요, 저는 안 춥지만요. 금빛 광석이 촉매가 될 거예요.",
        "여기까지 오니 기지가 꽤 멀게 느껴져요. 화물칸이 차면 돌아가는 길은 제가 화살표로 짚어 드릴게요.",   // 4: 1회차 안내 공백 메우기 (예전 '연료 40%' 자리)
        "와, 보라 성운 결정이 에너지 코어예요. 구경은 캐면서 하세요.",
        "크리스탈 행성 항로가 열려 있어요. 저 보라 빛, 여기서도 보이는 것 같지 않아요?",   // 6: 1회차 안내 공백 메우기 (예전 '연료 60%' 자리)
        "용암 결정이 마지막 재료, 추진제예요. 수리비는 없으니 발밑 조심하세요.",
        "기지 네 곳 완성, 연료 80%예요. 남은 건 엔진 정비뿐이니 강화를 끝까지 올려 주세요.",
        "화물칸이 가득 찼어요. 제가 들고 갈 순 없으니 기지에 내려 주세요.",   // 드론이 있으면 HbNovaLine(HbInput.cs)이 드론도 말한다
        "드론이 생겼어요. 저보다 성실한 동료라니, 조금 긴장돼요.",   // 드론 구매 큰 카드와 함께 (Tutorial.cs UpdateHopHint). 쓰는 법은 카드가 알린다
        "",   // (쓰지 않음: 예전 '연료 100%' 대사. 세이브의 novaSaid 번호를 지키려고 자리만 남긴다. 지금은 FuelLines가 맡는다)
        "다음 탐사 땐 연료 확인 좀 해 주세요. …그래도 재밌었어요.",
    };
    const int NovaFinalLine = 12;   // 엔딩 이륙 대사 (조건 검사 없이 직접 부른다)
    const int NovaDroneLine = 10;   // 드론 구매 반응 (조건 검사 없이 드론 큰 카드와 함께 부른다)

    GameObject novaRoot;
    Text novaText;
    Text novaNameText;        // 이름표 (NOVA 또는 기록 화자)
    GameObject novaIconRoot;  // 노바 아이콘 묶음
    RectTransform novaBoxRt;
    // 노바 대화창 치수 (1920x1080 기준): 대사 길이에 맞춰 폭을 줄이고, 두 줄이면 높이를 늘린다
    const float NovaTextX = 100f, NovaPadR = 36f, NovaMinW = 560f, NovaMaxW = 900f;
    const float NovaH1 = 88f, NovaH2 = 116f;
    readonly Queue<string> novaQueue = new Queue<string>();
    string novaCur;
    float novaT, novaHold;
    const float NovaCharsPerSec = 32f;

    // 대사가 나올 조건 (번호는 NovaLines와 같다)
    bool NovaCondition(int i)
    {
        switch (i)
        {
            case 0: return true;                                   // 불시착 직후 첫 조작
            case 1: return state.BasesBuilt >= 1;                  // 첫 기지 건설
            case 2: return false;                                  // 단계 대사는 연료 10% 대사(FuelLines)로 옮겼다
            case 3: return planetIndex == 1;                       // 얼음 행성 첫 도착
            case 4: return state.Data.expedition == 1 && planetIndex >= 1 && novaQuietT >= NovaFillQuiet;   // 다른 행성에서 한동안 조용하면
            case 5: return planetIndex == 2;                       // 크리스탈 행성 첫 도착
            case 6: return state.Data.expedition == 1 && planetIndex != 2 && state.IsPlanetUnlocked(2) && novaQuietT >= NovaFillQuiet;   // 크리스탈 항로가 열린 뒤 조용하면
            case 7: return planetIndex == 3;                       // 용암 행성 첫 도착
            case 8: return false;
            case 9: return state.CargoTotal >= state.CargoCap;     // 화물칸 처음 가득 참
            case 10: return false;                                 // 드론 구매 반응은 큰 카드와 함께 직접 부른다 (Tutorial.cs UpdateHopHint)
            case 11: return false;
            default: return false;
        }
    }

    // 조작 중에만 부른다. 지금 말하는 대사가 없을 때 조건을 채운 첫 대사를 하나 꺼낸다.
    void CheckStoryTriggers()
    {
        if (novaCur != null || novaQueue.Count > 0) return;
        if (TutorialNovaWaiting) return;   // 튜토리얼 대사가 퍼센트 대사보다 먼저 나간다 (Tutorial.cs)
        if (EvolveMomentHolding) return;   // 강화 순간의 차례(갈림길 반응 → 강화 대사 → 다음 행성)가 끝날 때까지 퍼센트 대사를 미룬다 (Reward.cs)
        if (CheckFuelLine()) return;
        var said = state.Data.novaSaid;
        if (said == null) return;
        for (int i = 0; i < NovaLines.Length && i < said.Length; i++)
        {
            if (said[i] || i == NovaFinalLine || !NovaCondition(i)) continue;
            said[i] = true;
            NovaEnqueue(HbNovaLine(i));   // 새 UI: 키 이름이 든 대사는 바꾼 키로 적는다 (HbInput.cs)
            GameLog.Write("노바 대사 " + (i + 1));
            return;
        }
    }

    // 스토리를 넣기 전 세이브를 이어할 때: 이미 지난 순간의 대사는 한꺼번에 쏟아지지 않게 건너뛴다
    void MigrateStoryFlags()
    {
        if (state.Data.storyVer >= 1) return;
        var said = state.Data.novaSaid;
        for (int i = 0; i < said.Length && i < NovaLines.Length; i++)
            if (i != NovaFinalLine && NovaCondition(i)) said[i] = true;
        state.Data.storyVer = 1;
        state.Data.fuelLine = FuelPercent() / 10;   // 이미 지난 연료 단계 대사도 건너뛴다
    }

    // ---------- 대사 나누기 · 키 이름 · 화자 ----------
    // 노바 대사는 한 번에 두 문장까지. 더 긴 대사는 NovaNext로 이어 붙여 두면 NovaEnqueue/NovaSayNow가 나눠 차례로 말한다
    internal const string NovaNext = "\u2029";
    // 화자 표시: 큐에 넣을 때 "\u0001화자\u0002대사"로 싸 두고, 띄울 때 풀어서 이름표만 바꾼다 (큐는 그대로 문자열이다)
    const char SpeakerOpen = '\u0001', SpeakerClose = '\u0002';
    internal const string HarmonyLogSpeaker = "HARMONY LOG";
    string novaSpeaker;   // 지금 대사의 화자 (null이면 NOVA)

    // 대사 속 자리표시를 지금 키 이름으로 바꾼다 (바꾼 키도 맞게 적힌다. 한 글자씩 찍히므로 굵은 글씨 태그는 쓰지 않는다)
    //  {GO}: 출발하는 실제 방법 "탐사선 앞에서 F로 목록을 열고 5를 누르면"   {R}: 광역 채굴 키 "R로"
    string NovaFormat(string line)
    {
        if (string.IsNullOrEmpty(line) || line.IndexOf('{') < 0) return line;
        if (line.Contains("{GO}"))
            line = line.Replace("{GO}", "탐사선 앞에서 " + KeyWith(KeyInteract, "F", "로", "로") + " 목록을 열고 " + EndingKeyNumber + "를 누르면");
        if (line.Contains("{R}")) line = line.Replace("{R}", KeyWith(KeyArea, "R", "로", "로"));
        return line;
    }

    void NovaEnqueue(string line) => NovaEnqueueAs(null, line);

    // 화자를 정해 줄에 넣는다 (speaker가 null이면 NOVA). 예: NovaEnqueueAs(HarmonyLogSpeaker, "…")
    void NovaEnqueueAs(string speaker, string line)
    {
        if (line == null) return;
        foreach (var part in NovaFormat(line).Split(NovaNext[0]))
        {
            if (string.IsNullOrWhiteSpace(part)) continue;
            novaQueue.Enqueue(speaker != null ? SpeakerOpen + speaker + SpeakerClose + part.Trim() : part.Trim());
        }
    }

    // 컷신용: 줄을 비우고 바로 말한다 (나눈 대사의 나머지는 줄에 넣는다)
    void NovaSayNow(string line, float hold = 2.6f) => NovaSayNowAs(null, line, hold);

    // 줄을 비우지 않고 다음 차례로 말한다: 말하는 중이 아니면 바로, 말하는 중이면 지금 대사 다음 (기다리던 대사는 그 뒤로 미룬다)
    // 줄로 들어간 경우에도 hold를 지킨다: 맨 앞 조각을 기억해 두면, 그 조각이 화면에 오를 때 NovaFirstHoldTick이 머무는 시간을 hold로 바꾼다
    // (UpdateNova는 줄에서 꺼낸 대사에 3.4초를 준다. 나눈 대사의 나머지 조각은 NovaSayNow와 같이 3.4초)
    void NovaSayFirst(string line, float hold = 2.6f)
    {
        if (novaCur == null && novaQueue.Count == 0) { NovaSayNow(line, hold); return; }
        var rest = novaQueue.ToArray();
        novaQueue.Clear();
        NovaEnqueue(line);
        novaFirstRef = novaQueue.Count > 0 ? novaQueue.Peek() : null;
        novaFirstHold = hold;
        foreach (var s in rest) novaQueue.Enqueue(s);
    }

    void NovaSayNowAs(string speaker, string line, float hold = 2.6f)
    {
        novaQueue.Clear();
        if (line == null) return;
        NovaEnqueueAs(speaker, line);
        if (novaQueue.Count == 0) return;
        ShowNovaLine(novaQueue.Dequeue(), hold);
    }

    void ClearNova()
    {
        novaQueue.Clear();
        novaCur = null;
        HideNova();
    }

    void HideNova()
    {
        if (novaRoot != null && novaRoot.activeSelf) novaRoot.SetActive(false);
        if (hbNovaLine != null) { hbNovaLine = null; HbUiKit.HbDialogue.Clear(); }   // 새 UI: 키트 말풍선도 함께 닫는다
    }

    void ShowNovaLine(string line, float hold)
    {
        EnsureNovaUI();
        // 화자 표시를 푼다 (NovaEnqueueAs). 이름표와 아이콘을 화자에 맞춘다
        string speaker = null;
        if (line.Length > 0 && line[0] == SpeakerOpen)
        {
            int close = line.IndexOf(SpeakerClose);
            if (close > 0) { speaker = line.Substring(1, close - 1); line = line.Substring(close + 1); }
        }
        novaSpeaker = speaker;
        bool log = speaker != null;
        if (novaNameText != null)
        {
            novaNameText.text = log ? speaker : "NOVA";
            novaNameText.color = log ? new Color(1f, 0.8f, 0.45f) : new Color(0.45f, 0.95f, 1f);   // 기록은 호박색, 노바는 청록
        }
        if (novaIconRoot != null) novaIconRoot.SetActive(!log);
        novaCur = line;
        novaT = 0f;
        novaHold = hold;
        FitNovaBox(line);   // 글자가 한 자씩 나오는 동안 창 크기가 흔들리지 않게 전체 대사로 미리 맞춘다
        novaText.text = "";
        // 새 UI: 탐사 화면에서는 키트 말풍선에, 컷신·검은 화면·보상 창 위에서는 원본 상자에 그린다 (HbBridgeAccess.cs).
        // 큐·글자 속도·머무는 시간은 아래 원본 코드가 그대로 맡는다 (대사를 기다리는 컷신 코드가 그 값을 본다)
        bool onKit = HbNovaOnKit();
        HbNovaPlace();
        novaRoot.SetActive(!onKit);
        HbNovaSync(onKit);
        novaRoot.transform.SetAsLastSibling();   // 컷신 띠·페이드보다 위에
        // NOVA의 목소리 대신 짧은 기계음 (VARCO Sound, nova_0~4.wav). 직전과 다른 소리를 골라 대사마다 말투가 달라 보이게 한다
        int blip = Random.Range(0, NovaBlipCount - 1);
        if (blip >= novaLastBlip) blip++;
        novaLastBlip = blip;
        if (log) Sfx.PlayPitched("nova_" + blip, 0.72f, 0.45f);   // 옛 기록 장치: 노바보다 낮고 작은 기계음
        else Sfx.Play("nova_" + blip, 0.55f, 0.08f);
    }

    const int NovaBlipCount = 5;
    int novaLastBlip = -1;
    int novaShownN = -1;
    string novaShownLine;

    // 노바가 말없이 지난 시간 (초). 1회차 중반 안내 공백을 메우는 4·6번 대사의 조건 (NovaCondition)
    float novaQuietT;
    const float NovaFillQuiet = 100f;

    void UpdateNova(float dt)
    {
        novaQuietT = novaCur == null && novaQueue.Count == 0 ? novaQuietT + dt : 0f;
        if (novaCur == null)
        {
            if (novaQueue.Count == 0) { HideNova(); return; }
            // 강화·연구 창이 열려 있으면 키트 말풍선이 창 왼쪽 바깥에 뜬다 (HbHud.SetCenterWindow).
            // 바깥 자리가 모자랄 때(16:10 강화 창 등)만 새 대사를 창이 닫힐 때까지 미룬다 (말풍선이 목록을 가리지 않게).
            // 예전에는 강화 창이 열리면 화면비와 상관없이 미뤄, 자리가 넉넉한 16:9 크게·21:9에서도 말풍선이 뜨지 않았다
            if (HbNovaHeld()) { HideNova(); return; }
            ShowNovaLine(novaQueue.Dequeue(), 3.4f);
        }
        bool onKit = HbNovaOnKit();
        HbNovaPlace();
        if (novaRoot.activeSelf == onKit) novaRoot.SetActive(!onKit);
        HbNovaSync(onKit);
        if (onKit && HbUiKit.HbDialogue.HeldByWindow) return;   // 창 때문에 말풍선을 숨긴 동안은 대사 시간을 멈춘다 (닫히면 이어서)
        novaT += dt;
        int n = Mathf.Min(novaCur.Length, Mathf.FloorToInt(novaT * NovaCharsPerSec));
        // 글자 수가 바뀐 프레임에만 잘라 넣는다 (다 찍힌 뒤에 매 프레임 새 문자열을 만들지 않게)
        if (n != novaShownN || !ReferenceEquals(novaCur, novaShownLine))
        {
            novaShownN = n;
            novaShownLine = novaCur;
            novaText.text = novaCur.Substring(0, n);
        }
        float typeTime = novaCur.Length / NovaCharsPerSec;
        if (novaT >= typeTime + novaHold) { novaCur = null; HideNova(); }
    }

    void EnsureNovaUI()
    {
        if (novaRoot != null) return;
        var canvas = uiCanvas.transform;
        var bg = MakePanel(canvas, new Vector2(0, 138), new Vector2(NovaMaxW, NovaH2), new Vector2(0.5f, 0));
        bg.color = new Color(0.02f, 0.04f, 0.08f, 0.82f);
        ApplyUiFrame(bg, "Art/UI/ui_hud_frame_fit.png", UiFrameBorder);
        novaRoot = bg.gameObject;
        novaRoot.name = "NovaBox";
        novaBoxRt = bg.rectTransform;
        var T = novaRoot.transform;
        var iconRoot = new GameObject("NovaIconRoot", typeof(RectTransform));   // 아이콘을 한 묶음으로 (기록 화자일 때 숨긴다)
        iconRoot.transform.SetParent(T, false);
        var irt = (RectTransform)iconRoot.transform;
        irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one; irt.offsetMin = irt.offsetMax = Vector2.zero;
        novaIconRoot = iconRoot;

        // 노바 아이콘: Flow(Nano Banana 3)로 만든 청록 렌즈 눈 (없으면 코드로 그린 고리 + 가운데 점)
        var iconSp = LoadSpriteCached("Art/UI/nova_icon.png");
        if (iconSp != null)
        {
            var ic = new GameObject("NovaIcon", typeof(RectTransform), typeof(Image));
            ic.transform.SetParent(iconRoot.transform, false);
            var ii = ic.GetComponent<Image>();
            ii.sprite = iconSp;
            ii.preserveAspect = true;
            ii.raycastTarget = false;
            PlaceIn(ic.GetComponent<RectTransform>(), new Vector2(54, 0), new Vector2(60, 60));
        }
        else
        {
            var ring = new GameObject("NovaRing", typeof(RectTransform), typeof(Image));
            ring.transform.SetParent(iconRoot.transform, false);
            var ri = ring.GetComponent<Image>();
            ri.sprite = MakeRingSprite(64, 0.72f);
            ri.color = new Color(0.4f, 0.95f, 1f);
            ri.raycastTarget = false;
            PlaceIn(ring.GetComponent<RectTransform>(), new Vector2(54, 0), new Vector2(56, 56));
            var dot = new GameObject("NovaEye", typeof(RectTransform), typeof(Image));
            dot.transform.SetParent(iconRoot.transform, false);
            var di = dot.GetComponent<Image>();
            di.sprite = MakeRingSprite(64, 0f);
            di.color = new Color(0.75f, 1f, 1f);
            di.raycastTarget = false;
            PlaceIn(dot.GetComponent<RectTransform>(), new Vector2(54, 0), new Vector2(24, 24));
        }

        var name = MakeText(T, 22, TextAnchor.UpperLeft);
        UseHeadFont(name);
        name.text = "NOVA";
        name.color = new Color(0.45f, 0.95f, 1f);
        novaNameText = name;
        var nr = name.rectTransform;
        nr.anchorMin = nr.anchorMax = nr.pivot = new Vector2(0f, 1f);
        nr.anchoredPosition = new Vector2(100, -14);
        nr.sizeDelta = new Vector2(200, 28);

        // 대사: 이름 아래부터 창 오른쪽 여백까지 (창 크기를 따라 늘어난다)
        novaText = MakeText(T, 19, TextAnchor.UpperLeft);
        novaText.color = new Color(0.92f, 0.96f, 1f);
        var tr = novaText.rectTransform;
        tr.anchorMin = new Vector2(0f, 0f); tr.anchorMax = new Vector2(1f, 1f);
        tr.offsetMin = new Vector2(NovaTextX, 10f); tr.offsetMax = new Vector2(-NovaPadR, -42f);
        FitText(novaText, 14);
        novaRoot.SetActive(false);
    }

    // 대사 한 줄에 맞춰 창 크기를 정한다: 한 줄이면 글자 길이만큼(최소 폭 이상), 길면 최대 폭에 두 줄
    void FitNovaBox(string line)
    {
        if (novaBoxRt == null) return;
        var st = novaText.GetGenerationSettings(Vector2.zero);
        st.resizeTextForBestFit = false;
        st.fontSize = novaText.fontSize;
        float w = novaText.cachedTextGeneratorForLayout.GetPreferredWidth(line ?? "", st) / Mathf.Max(0.01f, novaText.pixelsPerUnit);
        float maxText = NovaMaxW - NovaTextX - NovaPadR;
        bool twoLines = w > maxText;
        float boxW = twoLines ? NovaMaxW : Mathf.Clamp(w + NovaTextX + NovaPadR + 8f, NovaMinW, NovaMaxW);
        novaBoxRt.sizeDelta = new Vector2(boxW, twoLines ? NovaH2 : NovaH1);
    }

    // 왼쪽 가운데 기준 배치 (아이콘용). pos는 아이콘 중심
    static void PlaceIn(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    // ---------- 컷신 화면 요소 ----------
    GameObject cutTop, cutBottom, cutHint;
    Image alarmImg;

    void SetCutsceneUI(bool on)
    {
        if (on && cutTop == null)
        {
            var canvas = uiCanvas.transform;
            var al = new GameObject("CutAlarm", typeof(RectTransform), typeof(Image));
            al.transform.SetParent(canvas, false);
            alarmImg = al.GetComponent<Image>();
            alarmImg.raycastTarget = false;
            alarmImg.color = new Color(1f, 0.1f, 0.05f, 0f);
            Stretch(alarmImg.rectTransform);
            cutTop = MakeBar(canvas, new Vector2(0f, 0.9f), new Vector2(1f, 1f));
            cutBottom = MakeBar(canvas, new Vector2(0f, 0f), new Vector2(1f, 0.1f));
            var hint = MakeText(canvas, 16, TextAnchor.LowerRight);
            hint.text = "아무 키나 눌러 건너뛰기";
            hint.color = new Color(0.75f, 0.8f, 0.88f, 0.8f);
            var hr = hint.rectTransform;
            hr.anchorMin = hr.anchorMax = hr.pivot = new Vector2(1f, 0f);
            hr.anchoredPosition = new Vector2(-28, 28);   // 오른쪽 맨 아래 구석(개발 빌드 표시)과 겹치지 않게 조금 올린다
            hr.sizeDelta = new Vector2(400, 30);
            cutHint = hint.gameObject;
            if (fadeImage != null) fadeImage.transform.SetAsLastSibling();   // 페이드는 띠 위에 덮인다
        }
        if (cutTop == null) return;
        cutTop.SetActive(on);
        cutBottom.SetActive(on);
        cutHint.SetActive(false);
        alarmImg.gameObject.SetActive(on);
        alarmImg.color = new Color(1f, 0.1f, 0.05f, 0f);
    }

    static GameObject MakeBar(Transform canvas, Vector2 min, Vector2 max)
    {
        var go = new GameObject("CutBar", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(canvas, false);
        var img = go.GetComponent<Image>();
        img.color = Color.black;
        img.raycastTarget = false;
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return go;
    }

    // ---------- 오프닝: 연료가 떨어져 암석 행성에 불시착 (약 19초) ----------
    // 0~12초 추락 → 12초 충돌 → OpeningAfterImpact초 검은 화면 정적 → 첫 시야가 OpeningEyesTime초에 걸쳐 열린다(눈을 뜨듯 한 번 깜박).
    // 시야가 열리는 동안은 아직 컷신이다(조작·튜토리얼 카드 대기 시간이 흐르지 않는다). 건너뛰었으면 예전처럼 1초 페이드
    public static float OpeningAfterImpact = 4.2f;   // 충돌 뒤 검은 화면 정적 (예전 2초)
    public static float OpeningEyesTime = 3.4f;      // 첫 시야가 열리는 시간 (예전 1초)
    bool openingPlaying;

    IEnumerator OpeningSequence()
    {
        if (openingPlaying) yield break;
        openingPlaying = true;
        traveling = true;
        hbOpeningImpact = false;
        GameLog.Write("오프닝 컷신 시작");
        var inner = OpeningInner();
        while (true)
        {
            object cur;
            try
            {
                if (!inner.MoveNext()) break;
                cur = inner.Current;
            }
            catch (System.Exception e)
            {
                Debug.LogError("오프닝 연출 오류: " + e);
                break;
            }
            yield return cur;
        }

        // 정리: 어떤 경로로 끝나도 행성 화면으로 돌아온다
        if (travelRoot != null) Destroy(travelRoot.gameObject);
        travelRoot = null;
        ReleaseTravelMats();
        Sfx.TravelLoop(false);
        SetCutsceneUI(false);
        RenderSettings.fog = true;
        cam.farClipPlane = 900f;
        if (fadeImage != null) fadeImage.color = Color.black;
        EnterPlanet(0);   // 하늘·조명·땅을 첫 행성 것으로 되돌린다
        ResetLook();      // 깨어난 첫 화면은 정해진 시선으로 (GameManager.Input.cs)
        UpdateCamera();
        bool sawCrash = hbOpeningImpact;   // 충돌 장면까지 봤는가 (HbOpeningWake가 지운다)
        NovaSayNow("…살았네요. 일단은요.", 1.6f);
        HbOpeningWake();   // 새 UI: 충돌까지 봤다면 화면이 밝아질 즈음 약한 여진 (건너뛰었으면 없음)
        if (fadeImage != null)
        {
            if (sawCrash) yield return OpeningEyesOpen();
            else yield return Fade(1f, 0f, 1f);
        }
        if (!inTitle && !paused) hud.SetActive(true);
        traveling = false;
        openingPlaying = false;
        GameLog.Write("오프닝 컷신 끝");
        // 엔딩의 복선. 화면이 밝아지면 추락 직전에 잡힌 신호가 '이 성계 광물 지도'로 수신된다
        // (새 UI: '수신' 알림 카드, HomeboundUiBridge.cs). 바로 뒤 노바 첫 대사(NovaLines 0번)가 이 지도를 설명하고,
        // 엔딩에서 노바가 "우리가 처음 불시착했을 때 받은 그 데이터"라고 짚는 것이 이 알림이다.
        // 컷신을 건너뛰어도 이 정리 구간은 지나므로 새 게임마다 한 번 뜬다
        ShowFeedback("수신: 발신지 불명 신호 · 이 성계 광물 지도");
    }

    // 불시착 뒤 첫 시야: 반쯤 밝아졌다 한 번 감기듯 어두워지고 천천히 다 열린다. 아무 키나 누르면 0.3초에 연다
    IEnumerator OpeningEyesOpen()
    {
        float T = Mathf.Max(0.5f, OpeningEyesTime);
        for (float t = 0f; t < T; t += Time.unscaledDeltaTime)
        {
            if (fadeImage == null) yield break;
            if (t > 0.4f && Input.anyKeyDown) { yield return Fade(fadeImage.color.a, 0f, 0.3f); yield break; }
            float k = t / T;
            float a = k < 0.32f ? Mathf.Lerp(1f, 0.5f, Mathf.SmoothStep(0f, 1f, k / 0.32f))
                    : k < 0.45f ? Mathf.Lerp(0.5f, 0.82f, Mathf.SmoothStep(0f, 1f, (k - 0.32f) / 0.13f))
                    : Mathf.Lerp(0.82f, 0f, Mathf.SmoothStep(0f, 1f, (k - 0.45f) / 0.55f));
            fadeImage.color = new Color(0f, 0f, 0f, a);
            yield return null;
        }
        if (fadeImage != null) fadeImage.color = new Color(0f, 0f, 0f, 0f);
    }

    IEnumerator OpeningInner()
    {
        EnsureTravelUI();
        fadeImage.color = Color.black;   // 첫 장면은 검은 화면에서 시작한다
        hud.SetActive(false);
        if (pickaxeInstance != null) pickaxeInstance.SetActive(false);
        Sfx.StopAmbience();
        SetCutsceneUI(true);

        var root = new GameObject("OpeningScene").transform;
        travelRoot = root;
        root.position = TravelOrigin;
        RenderSettings.fog = false;
        ApplySky(Balance.Planets[0], true);
        ApplySpaceLighting(false);
        cam.farClipPlane = 2000f;

        // 우주선 (날 수 있는 2단계 모습)
        const int shipIdx = 1;
        int tier = Mathf.Min(1, probeTemplates.Length - 1);
        Transform ship = null;
        if (probeTemplates[tier] != null)
        {
            var s = Instantiate(probeTemplates[tier], root);
            s.SetActive(true);
            var rs = s.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                Bounds b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                float size = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (size > 0.01f) s.transform.localScale *= FlightShipSize[shipIdx] / size;
            }
            ship = s.transform;
        }

        // 떨어질 암석 행성
        Transform planet = null;
        Vector3 planetBase = Vector3.one;
        if (planetTemplates[0] != null)
        {
            var pg = Instantiate(planetTemplates[0], root);
            pg.SetActive(true);
            planet = pg.transform;
            planetBase = planet.localScale;
        }

        // 별 줄기
        var streaks = new List<LineRenderer>();
        var rng = new System.Random(4127);
        var streakMat = StarStreakMat;
        for (int i = 0; i < 160; i++)
        {
            var lgo = new GameObject("Streak");
            lgo.transform.SetParent(root, false);
            var lr = lgo.AddComponent<LineRenderer>();
            lr.sharedMaterial = streakMat;
            lr.useWorldSpace = false;
            lr.positionCount = 2;
            lr.widthMultiplier = (0.06f + (float)rng.NextDouble() * 0.08f) * (streakMat != LineMat ? 2.2f : 1f);
            float tint = (float)rng.NextDouble();
            Color c = tint < 0.3f ? new Color(0.7f, 0.85f, 1f) : tint < 0.4f ? new Color(1f, 0.85f, 0.7f) : Color.white;
            lr.startColor = new Color(c.r, c.g, c.b, 0f);
            lr.endColor = new Color(c.r, c.g, c.b, 0.9f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lgo.transform.localPosition = RandomStreakPos(rng, (float)rng.NextDouble() * 400f);
            streaks.Add(lr);
        }

        Sfx.TravelLoop(true);
        float Total = 12f + Mathf.Max(0.5f, OpeningAfterImpact);   // 12초 충돌 뒤 검은 화면 정적
        int said = -1;
        float nextAlarm = 3f;
        bool engineOff = false, flashed = false;
        var fadeIn = StartCoroutine(Fade(1f, 0f, 0.8f));
        for (float t = 0f; t < Total; t += Time.deltaTime)
        {
            float dt = Time.deltaTime;
            if (cutHint != null) cutHint.SetActive(t > 0.6f && t < 12f);
            // 건너뛰기 (시작 직후 슬롯을 고른 키가 눌린 것으로 잡히지 않게 0.6초 뒤부터)
            if (t > 0.6f && Input.anyKeyDown)
            {
                GameLog.Write("오프닝 건너뜀");
                StopCoroutine(fadeIn);
                ClearNova();
                fadeImage.color = Color.black;
                yield break;
            }

            // 노바 대사 (컷신 시간표)
            // 첫 줄에 '지구에 보낼 에너지원'을 찾던 탐사였다는 것을 넣는다. 1회차 끝의 지구 장면
            // ("지구 에너지망이 바닥났대요")과 마지막 "412일 동안 아무것도 못 찾던 탐사였는데, 집을 찾았네요"가 이 줄을 받는다.
            // 글이 길어진 만큼(1.5초 동안 찍힌다) 머무는 시간을 0.8초에서 1.5초로 늘려, 창이 닫히지 않은 채 3초에 다음 줄로 바로 넘어간다
            if (said < 0) { said = 0; NovaSayNow("탐사 일지 412일째, 지구에 보낼 에너지원은 오늘도 아무것도 못 찾았어요. 축하드려요.", 1.5f); }
            else if (said < 1 && t >= 3f) { said = 1; NovaSayNow("그리고 하나 더. 연료 경고등, 세 번째로 말씀드리는 거예요.", 0.6f); }
            else if (said < 2 && t >= 6f) { said = 2; NovaSayNow("연료 0%. 네, 그 0% 맞아요.", 1.6f); }
            else if (said < 3 && t >= 9f) { said = 3; NovaSayNow("가장 가까운 행성으로 비상 착륙할게요. 꽉 잡으세요… 아, 잡을 데가 없네요.", 0.4f); }
            // 엔딩의 복선. 앞 줄이 끝난 직후(약 10.7초) 어디선가 신호가 잡히고, 말이 끝나기 전에
            // 12초 충돌(ClearNova)로 끊긴다. 이 신호가 불시착 뒤 받는 광물 지도이고, 엔딩에서 하모니 호의 신호탑이 보낸 것으로 밝혀진다.
            // 소리는 스캔이 광물을 찾을 때의 핑을 낮게 깔아, 신호와 광물을 한 소리로 잇는다
            else if (said < 4 && t >= 10.7f) { said = 4; NovaSayNow("…잠깐, 어디서 신호가…", 1f); Sfx.PlayPitched("scan_find", 0.75f, 0.7f); }

            // 경고: 3초부터 붉게 깜박이고 경고음이 반복된다
            bool alarm = t >= 3f && t < 12f;
            if (alarm && t >= nextAlarm) { Sfx.Play("fail", 0.5f); nextAlarm = t + 0.75f; }
            alarmImg.color = new Color(1f, 0.1f, 0.05f, alarm ? 0.12f + 0.12f * Mathf.Sin(t * 9f) : 0f);

            // 6초: 엔진이 꺼진다
            if (!engineOff && t >= 6f) { engineOff = true; Sfx.TravelLoop(false); Sfx.Play("scan_cooldown", 0.9f); }

            // 속도: 평온 → 경고 → 엔진 정지로 느려짐 → 추락으로 다시 빨라짐
            float speed = t < 6f ? 120f : t < 9f ? Mathf.Lerp(120f, 15f, (t - 6f) / 3f) : Mathf.Lerp(15f, 320f, Mathf.Clamp01((t - 9f) / 3f));
            float fallK = Mathf.Clamp01((t - 6f) / 6f);   // 6~12초: 기울며 떨어진다
            float dropK = Mathf.Clamp01((t - 9f) / 3f);   // 9~12초: 행성으로 빠르게 다가간다

            // 흔들림: 경고부터 점점 세진다
            float shakeAmp = t < 3f ? 0f : t < 9f ? 0.06f : 0.06f + dropK * 0.35f;
            Vector3 shake = new Vector3(Mathf.PerlinNoise(t * 13f, 0f) - 0.5f, Mathf.PerlinNoise(0f, t * 13f) - 0.5f, 0f) * 2f * shakeAmp;

            if (ship != null)
            {
                ship.localPosition = new Vector3(Mathf.Sin(t * 1.3f) * 0.6f, Mathf.Sin(t * 2.1f) * 0.25f - fallK * fallK * 1.2f, 0f) + shake * 0.5f;
                ship.localRotation = Quaternion.Euler(Mathf.Sin(t * 2.1f) * 3f + fallK * 28f, ShipYawOffset + ProbeYawFix[tier],
                    ProbeRollFix[tier] + Mathf.Sin(t * 1.3f) * -12f + fallK * 35f * Mathf.Sin(t * 0.9f + 1f));
            }

            Vector3 camLocal = new Vector3(3.2f, 1.6f + fallK * 1.5f, -7.5f) + shake * HbShakeMul;   // 새 UI 설정의 '화면 흔들림: 끔'이면 카메라는 흔들지 않는다 (우주선의 떨림은 그대로)
            cam.transform.position = TravelOrigin + camLocal;
            cam.transform.LookAt(TravelOrigin + new Vector3(0f, 0.3f - fallK * 3f, 12f));

            if (planet != null)
            {
                float far = Mathf.Lerp(900f, 700f, Mathf.Clamp01(t / 9f));
                float ease = dropK * dropK;
                planet.localPosition = Vector3.Lerp(new Vector3(-18f, 2f - fallK * 10f, far), new Vector3(0f, -34f, 60f), ease);
                planet.localScale = planetBase * Mathf.Lerp(1.4f, 4.2f, ease);
                planet.Rotate(0f, 6f * dt, 0f, Space.Self);
            }

            foreach (var lr in streaks)
            {
                var tr = lr.transform;
                var pos = tr.localPosition;
                pos.z -= speed * dt;
                if (pos.z < -20f) pos = RandomStreakPos(rng, 400f);
                tr.localPosition = pos;
                lr.SetPosition(0, new Vector3(0, 0, speed * 0.06f));
                lr.SetPosition(1, Vector3.zero);
            }

            // 12초: 흰 섬광 → 검은 화면 (충돌)
            if (t >= 12f)
            {
                if (!flashed) { flashed = true; StopCoroutine(fadeIn); Sfx.Play("land", 1f); Sfx.Play("build", 0.6f); ClearNova(); }
                // 흰색→회색→검정으로 천천히 바뀌던 화면("회색 화면이 한 번 스친다") 대신,
                // 짧은 흰 번쩍임과 센 흔들림 위로 검은 막이 빠르게 닫힌다. 암전은 이 페이드 하나뿐이다 (HbStaging.cs)
                if (!hbOpeningImpact) HbOpeningImpact();
                fadeImage.color = HbOpeningFade(t - 12f);
            }
            yield return null;
        }
        fadeImage.color = Color.black;
    }

    // ---------- 엔딩: 기지 옆 탐사선 이륙 ----------
    IEnumerator LiftoffSequence()
    {
        if (parkedProbe == null)
        {
            NovaSayNow(LiftoffLine(), 1.5f);
            yield return new WaitForSeconds(3f);
            yield break;
        }
        traveling = true;
        hud.SetActive(false);
        TravelHidePlanetUi();   // 키트 HUD·알림·안내 카드·빛 기둥·화살표도 걷는다 (Travel.cs. 빛 기둥은 뒤이은 TravelTo 정리가 되돌린다)
        if (pickaxeInstance != null) pickaxeInstance.SetActive(false);
        SetCutsceneUI(true);
        if (cutHint != null) cutHint.SetActive(false);

        var pt = parkedProbe.transform;
        var rs = parkedProbe.GetComponentsInChildren<Renderer>();
        Bounds b = new Bounds(pt.position, Vector3.one * 3f);
        if (rs.Length > 0) { b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); }
        float size = Mathf.Max(2f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
        Vector3 center = b.center;
        Vector3 p0 = pt.position;

        // 카메라가 지금 위치에서 탐사선 옆 낮은 곳으로 천천히 돈다 (약 2초)
        Vector3 dir = cam.transform.position - center;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.back;
        dir.Normalize();
        // 카메라 자리: 35도 옆을 먼저, 막혔으면 다른 각도. 자리와 탐사선 사이(시선)에 기지 몸체·바위가 없어야 한다
        //   예전: 탐사선이 기지 곁에 서 있으면 35도 자리가 기지 모델 속이라 이륙 첫 장면이 기지 벽으로 가득 찼다 (7차 아트 점검, 2회차 이륙)
        float camDist = size * 1.6f + 5f;
        Vector3 low = center + Quaternion.Euler(0f, 35f, 0f) * dir * camDist;
        foreach (float ang in new[] { 35f, -35f, 70f, -70f, 110f, -110f, 150f, -150f, 0f, 180f })
        {
            Vector3 cand = center + Quaternion.Euler(0f, ang, 0f) * dir * camDist;
            bool clear = true;
            for (int k = 0; k <= 8 && clear; k++)
            {
                Vector3 q = Vector3.Lerp(cand, center, k / 8f * 0.75f);   // 탐사선 자기 상자 앞까지만
                if (BaseBodyBlocks(q.x, q.z, 1f)) clear = false;
                else for (int oi = 0; oi < obstacles.Count; oi++)
                {
                    if (oi == parkedObstacle) continue;   // 탐사선 자신
                    var ob = obstacles[oi];
                    if (Mathf.Abs(q.x - ob.center.x) < ob.extents.x + 0.5f && Mathf.Abs(q.z - ob.center.z) < ob.extents.z + 0.5f && ob.max.y > SurfaceY(q.x, q.z) + 1f)
                    { clear = false; break; }
                }
            }
            if (clear) { low = cand; break; }
        }
        low.y = SurfaceY(low.x, low.z) + 1.2f;
        Vector3 camFrom = cam.transform.position;
        Quaternion rotFrom = cam.transform.rotation;
        for (float t = 0f; t < 2f; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / 2f);
            cam.transform.position = Vector3.Lerp(camFrom, low, k);
            cam.transform.rotation = Quaternion.Slerp(rotFrom, Quaternion.LookRotation(center - low), k);
            yield return null;
        }

        // 엔진 점화: 탐사선 밑에서 추진 화염(EnginePlume)이 아래로 뿜어지고 수직으로 떠오른다 (약 3.2초).
        // 화염이 선체를 푸르게 비추는 빛을 갖고 있으므로, 땅에 번지는 주황 반사광(LiftoffGlow)은 약하게 깔고 끝나면 지운다
        NovaSayNow(LiftoffLine(), 2.2f);
        Vector3 nozzleOff = new Vector3(center.x, b.min.y + 0.15f, center.z) - p0;   // 탐사선 밑면 가운데 (발 위치 기준)
        var plume = MakeLiftPlume(pt.parent, size);
        LiftBlobShadow(parkedProbe, true);
        var glowGo = new GameObject("LiftoffGlow");
        glowGo.transform.position = new Vector3(center.x, SurfaceY(center.x, center.z) + 0.4f, center.z);   // 땅에 붙어 있는다 (탐사선과 함께 올라가지 않는다)
        var glow = glowGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.62f, 0.3f);
        glow.range = size * 2.5f + 5f;
        glow.shadows = LightShadows.None;
        Sfx.Play("takeoff", 1f);
        try
        {
            for (float t = 0f; t < LiftoffTime; t += Time.deltaTime)
            {
                float rise = t < 0.6f ? 0f : (t - 0.6f) * 1.5f + (t - 0.6f) * (t - 0.6f) * 5f;
                float jitter = t < 0.6f ? 0.05f : 0.02f;
                pt.position = p0 + new Vector3(Random.Range(-jitter, jitter), rise, Random.Range(-jitter, jitter));
                float ign = Mathf.Clamp01(t / 0.6f);
                if (plume != null)
                {
                    plume.transform.position = pt.position + nozzleOff;
                    plume.power = Mathf.Lerp(0.15f, 1f, ign * ign);
                }
                // 반사광: 점화 때 가장 밝고, 탐사선이 멀어지면 잦아든다
                float away = Mathf.Clamp01(rise / (size * 3f + 6f));
                glow.intensity = (LiftoffGlowPeak * (0.6f + 0.4f * Mathf.PerlinNoise(t * 20f, 0f))) * ign * (1f - away);
                Vector3 shake = Random.insideUnitSphere * (t < 1.2f ? 0.06f : 0.02f) * HbShakeMul;   // 새 UI 설정의 '화면 흔들림: 끔'이면 0
                cam.transform.position = low + shake;
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(center + Vector3.up * rise - low), 8f * Time.deltaTime);
                yield return null;
            }
        }
        finally
        {
            // 어떤 경로로 끝나도 빛과 화염을 남기지 않는다 (예전에는 빛이 탐사선에 붙은 채 남았다)
            if (glowGo != null) Destroy(glowGo);
            if (plume != null) Destroy(plume.gameObject);
            LiftBlobShadow(parkedProbe, false);
            SetCutsceneUI(false);
        }
    }

    const float LiftoffTime = 3.2f;        // 엔딩 이륙 장면 길이 (초)
    const float LiftoffGlowPeak = 2.4f;    // 땅에 번지는 주황 반사광의 최대 세기 (예전 3~6에서 낮췄다: 화염 빛과 겹쳐 화면이 하얗게 떴다)

    // 아래로 뿜는 추진 화염 (엔딩 이륙·일반 이동의 짧은 이륙이 함께 쓴다). 화염은 -Z로 뻗으므로 +Z가 위를 보게 세운다
    // 이륙 장면의 평면 효과 끄기 (12-15 사용자: "이륙할 때 평면 이펙트는 없애 줘"). 코드는 남기고 플래그로만 끈다
    public static bool LiftNozzleFlare = false;    // 노즐 섬광: 카메라를 향하는 큰 별빛 판(fx 워프 그림 쿼드). 판으로 보여 끈다
    public static bool LiftHideBlobShadow = true;  // 탐사선 밑 접지 그림자 판(BlobShadow): 탐사선과 함께 떠올라 공중에 뜬 검은 원판으로 보여 이륙 동안 숨긴다

    // 이륙 동안 접지 그림자 판을 숨기고(true) 되돌린다(false)
    static void LiftBlobShadow(GameObject ship, bool hide)
    {
        if (ship == null || !LiftHideBlobShadow) return;
        foreach (var t in ship.GetComponentsInChildren<Transform>(true))
            if (t.name == "BlobShadow") t.gameObject.SetActive(!hide);
    }

    EnginePlume MakeLiftPlume(Transform parent, float shipSize)
    {
        var plume = EnginePlume.Create(parent, cam, Mathf.Clamp(shipSize * 0.22f, 0.5f, 1.6f), Mathf.Clamp(shipSize * 0.9f, 2.5f, 6f),
                                       VfxAdditiveMat("Art/VFX/fx_spark.png", null), LiftNozzleFlare ? VfxAdditiveMat(VfxWarpTex, null) : null);
        plume.transform.rotation = Quaternion.LookRotation(Vector3.up);
        plume.power = 0.15f;
        return plume;
    }
}
