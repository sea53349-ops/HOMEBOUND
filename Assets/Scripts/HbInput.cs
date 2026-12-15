using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using HbUiKit;

// 새 UI 4단계: 조작 키 바꾸기(HbKeys).
//  - 게임이 키를 읽는 곳은 아래의 KeyDown / KeyHeld / MoveKeys 를 거친다.
//    UseNewUi가 false면 예전 키(고정)를 예전 방식 그대로 읽고, HbKeys 는 건드리지 않는다.
//  - 바꿀 수 있는 조작: 이동 4방향, 점프, 채굴, 스캔, 광역 채굴, 상호작용(F), 기지 건설, 인벤토리.
//    원본은 F 하나가 상황에 따라 제출·강화 창 / 행성 이동 목록 / 드론을 맡으므로 '상호작용' 하나로 등록한다.
//  - 고정: 방향키(←→ 시점, ↑↓ 강화 고르기), Enter, Esc, 숫자 1~5, T(튜토리얼 건너뛰기).
//  - 화면의 키 이름(상황별 안내, 조작 요약, 일시정지 조작법 표, 튜토리얼 카드, 상호작용 안내, 알림 문구)은 바꾼 키를 따라간다.
public partial class GameManager
{
    internal const string KeyMine = HbKeys.Mine, KeyScan = HbKeys.Scan, KeyBuild = HbKeys.Build;
    internal const string KeyInteract = "interact", KeyJump = "jump", KeyArea = "area", KeyInv = "inventory", KeyResearch = "research";

    // ---------- 키 읽기 ----------

    // 이번 프레임에 눌렸는가. legacy = 예전 UI에서 쓰는 고정 키
    static bool KeyDown(string id, KeyCode legacy) => UseNewUi ? HbKeys.Down(id) : Input.GetKeyDown(legacy);

    static bool KeyHeld(string id, KeyCode legacy) => UseNewUi ? HbKeys.Held(id) : Input.GetKey(legacy);

    // 이동 입력: x 좌우, y 앞뒤
    static Vector2 MoveKeys()
    {
        if (UseNewUi) return HbKeys.MoveAxis();
        Vector2 input = Vector2.zero;
        if (Input.GetKey(KeyCode.W)) input.y += 1;
        if (Input.GetKey(KeyCode.S)) input.y -= 1;
        if (Input.GetKey(KeyCode.A)) input.x -= 1;
        if (Input.GetKey(KeyCode.D)) input.x += 1;
        return input;
    }

    bool hbMineWait;   // 메뉴를 닫은 마우스 버튼을 뗄 때까지 채굴 입력을 받지 않는다 (새 UI에서만 켜진다)

    // 채굴 키를 누르고 있는가 (기본은 좌클릭)
    bool HbMineKeyHeld()
    {
        bool held = UseNewUi ? HbKeys.Held(KeyMine) : Input.GetMouseButton(0);
        if (hbMineWait)
        {
            if (!held) hbMineWait = false;
            return false;
        }
        return held;
    }

    // ---------- 키 목록 ----------

    // HbMenusInit이 부른다 (UseNewUi일 때만). HbKeys.Load() 전에 원본 조작에 맞는 목록을 등록한다
    void HbKeysInit()
    {
        HbKeys.SyncPauseTable = false;   // 조작법 표는 아래 HbControlsTable이 원본 조작에 맞춰 만든다
        HbKeys.Define(HbKeys.Forward, "앞으로", KeyCode.W);
        HbKeys.Define(HbKeys.Back, "뒤로", KeyCode.S);
        HbKeys.Define(HbKeys.Left, "왼쪽", KeyCode.A);
        HbKeys.Define(HbKeys.Right, "오른쪽", KeyCode.D);
        HbKeys.Define(KeyJump, "점프", KeyCode.Space);
        HbKeys.Define(KeyMine, "채굴 (길게)", KeyCode.Mouse0);
        HbKeys.Define(KeyScan, "스캔", KeyCode.E);
        HbKeys.Define(KeyArea, "광역 채굴", KeyCode.R);
        HbKeys.Define(KeyInteract, "상호작용 (기지·탐사선·드론)", KeyCode.F);
        HbKeys.Define(KeyBuild, "기지 건설", KeyCode.B);
        HbKeys.Define(KeyInv, "인벤토리", KeyCode.I);
        HbKeys.Define(KeyResearch, "연구 창 (강화 창에서)", KeyCode.Q);

        // 고를 수 없는 키에 원본의 고정 키를 더한다 (키트 기본: Esc, Enter, ↑↓, 1~5)
        KeyCode[] fixedKeys =
        {
            KeyCode.LeftArrow, KeyCode.RightArrow, KeyCode.T,
            KeyCode.Keypad1, KeyCode.Keypad2, KeyCode.Keypad3, KeyCode.Keypad4, KeyCode.Keypad5,
        };
        foreach (KeyCode k in fixedKeys) if (!HbKeys.Reserved.Contains(k)) HbKeys.Reserved.Add(k);

        HbKeys.Load();
        HbKeys.Changed += HbKeysChanged;
        hbKeysReady = true;
        HbKeysChanged();
    }

    bool hbKeysReady;   // 조작 키 목록을 등록하고 저장값을 읽었다 (그 전에는 기본 키 이름을 쓴다: 로딩 화면이 먼저 만들어진다)

    bool hbPauseTableDirty;   // 일시정지 화면이 떠 있는 동안 키가 바뀌었다: 설정을 닫고 돌아오면 조작법 표를 다시 그린다
    bool hbTutTextDirty;      // 튜토리얼 카드 글을 다시 써야 한다

    // 키가 하나라도 바뀌면 (시작할 때도 한 번): 키 이름이 들어간 화면 글자를 모두 새로 만든다
    void HbKeysChanged()
    {
        HbPause.Controls = HbControlsTable();
        hbPauseTableDirty = HbPause.IsVisible;
        hbTutTextDirty = true;
        hbCargoFullMsg[0] = hbCargoFullMsg[1] = null;
        hbUpStamp = -1;   // 강화 설명에도 키 이름이 있다
        HbInteractKeycap();
        HomeboundUiBridge.OnKeysChanged();   // 상황별 안내와 오른쪽 아래 조작 요약
        // 로딩 화면의 팁: 처음 한 줄은 키 목록을 읽기 전에 적혔다. 바꾼 키 이름으로 다시 적는다
        if (loadingTip != null) loadingTip.text = LoadingTipLine(loadingTipIdx);
    }

    // 로딩 화면의 노바 팁 (TitleScreen.cs LoadingTips). 키 이름이 든 팁은 바꾼 키로 적고, 새 강화 창에 없는 '클릭'은 뺀다
    string HbLoadingTip(int i)
    {
        i = Mathf.Clamp(i, 0, LoadingTips.Length - 1);
        if (!UseNewUi || !hbKeysReady) return LoadingTips[i];
        switch (i)
        {
            // 크리스탈 행성(2회차부터)은 찾은 광물이 잠깐만 보이고(CrystalRule.cs), 다시 자란 매장지는 스캔해야 다시 보인다(Prestige.cs)
            case 0: return KeyLabel(KeyScan, "E") + " 스캔으로 숨은 광물을 찾아요. 찾은 광물은 계속 보이지만, 크리스탈 행성에선 잠깐만 보여요. 다시 자란 매장지는 다시 스캔해요.";
            case 1: return "'광역 채굴'을 강화하면 " + KeyWith(KeyArea, "R", "로", "로") + " 주변 광물을 한꺼번에 캘 수 있어요.";
            case 2: return "화물칸이 차면 기지로 돌아가 " + KeyWith(KeyInteract, "F", "로", "로") + " 제출해요. 드론이 있으면 밖에서도 돼요.";
            case 3: return "강화 창은 방향키나 마우스 휠로 고르고, Enter로 강화해요.";
            default: return LoadingTips[i];
        }
    }

    // 노바 대사 표(Story.cs NovaLines). 키 이름이 든 대사(10번: 드론)는 바꾼 키로 적는다
    string HbNovaLine(int i)
    {
        if (UseNewUi && i == 10)
            return "드론 준비 완료. 기지 밖에서 " + KeyWith(KeyInteract, "F", "를", "를") + " 누르면 화물을 대신 날라 줘요. 저보다 성실해요.";
        return NovaLines[i];
    }

    // ---------- 화면에 적는 키 이름 ----------

    // 키 이름. 예전 UI에서는 고정 키 이름 그대로
    internal static string KeyLabel(string id, string legacy) => UseNewUi ? HbKeys.Name(id) : legacy;

    // 키 이름 + 조사. 기본 키면 예전 문구 그대로("F로"), 바꾼 키면 "Q 키로"처럼 적어 조사가 어긋나지 않게 한다
    static string KeyWith(string id, string legacy, string particle, string particleAfterKi)
    {
        string name = KeyLabel(id, legacy);
        return name == legacy ? legacy + particle : name + " 키" + particleAfterKi;
    }

    // 굵은 글씨로 적는 키 이름 + 조사 (튜토리얼 카드, 큰 알림)
    static string KeyBold(string id, string legacy, string particle, string particleAfterKi, string open = "<b>", string close = "</b>")
    {
        string name = KeyLabel(id, legacy);
        return name == legacy ? open + legacy + close + particle : open + name + close + " 키" + particleAfterKi;
    }

    // 이동 키 네 개의 이름. 기본이면 "WASD"
    static string MoveKeysLabel()
    {
        if (!UseNewUi) return "WASD";
        KeyCode f = HbKeys.Get(HbKeys.Forward), l = HbKeys.Get(HbKeys.Left), b = HbKeys.Get(HbKeys.Back), r = HbKeys.Get(HbKeys.Right);
        if (f == KeyCode.W && l == KeyCode.A && b == KeyCode.S && r == KeyCode.D) return "WASD";
        return HbKeys.KeyName(f) + " " + HbKeys.KeyName(l) + " " + HbKeys.KeyName(b) + " " + HbKeys.KeyName(r);
    }

    // 일시정지 화면의 조작법 표: 원본의 실제 조작 그대로 (세 열, 다섯 줄씩)
    static HbKeyHint[] HbControlsTable()
    {
        string f = KeyLabel(KeyInteract, "F");
        return new[]
        {
            new HbKeyHint(MoveKeysLabel(), "이동"),
            new HbKeyHint("마우스 · ←→", "시점"),
            new HbKeyHint(KeyLabel(KeyJump, "Space"), "점프"),
            new HbKeyHint(KeyLabel(KeyMine, "좌클릭"), "채굴 (길게)"),
            new HbKeyHint(KeyLabel(KeyScan, "E"), "스캔"),

            new HbKeyHint(KeyLabel(KeyArea, "R"), "광역 채굴"),
            new HbKeyHint(f, "기지: 제출 · 강화 창"),
            new HbKeyHint(f, "탐사선 앞: 행성 목록"),
            new HbKeyHint(f, "기지 밖: 드론 호출"),
            new HbKeyHint("1~4 · 5", "행성 목록에서 행성 · 지구"),   // 숫자는 탐사선 앞에서 상호작용 키로 연 목록에서만 쓴다

            new HbKeyHint(KeyLabel(KeyBuild, "B"), "기지 건설"),
            new HbKeyHint(KeyLabel(KeyInv, "I"), "인벤토리"),
            new HbKeyHint("↑↓ · Enter", "강화 고르기 · 구매"),
            new HbKeyHint(KeyLabel(KeyResearch, "Q"), "강화 창에서 연구 창"),
            new HbKeyHint("T", UseNewUi ? "튜토리얼 건너뛰기 (길게)" : "튜토리얼 건너뛰기"),
            new HbKeyHint("Esc", "일시정지"),
        };
    }

    // 일시정지 중 매 프레임 (HbPauseSync): 설정을 닫고 돌아왔을 때 바뀐 키로 조작법 표를 다시 그린다
    void HbPauseTableRefresh()
    {
        if (!hbPauseTableDirty) return;
        if (!HbPause.IsVisible) { hbPauseTableDirty = false; return; }
        if (HbSettings.IsVisible || HbKeys.IsVisible) return;
        hbPauseTableDirty = false;
        HbPauseShow();
    }

    // 기지·탐사선 앞에서 커서 옆에 뜨는 상호작용 안내의 키 그림 (Tutorial.cs BuildInteractPrompt)
    Text interactKeyText;
    RectTransform interactKeyRt;

    void HbInteractKeycap()
    {
        if (interactKeyText == null || interactKeyRt == null) return;
        string name = KeyLabel(KeyInteract, "F");
        interactKeyText.text = name;
        float w = name.Length <= 1 ? 40f : 18f * name.Length + 26f;   // 긴 이름(좌클릭, Space)은 키 그림을 넓힌다
        interactKeyRt.sizeDelta = new Vector2(w, interactKeyRt.sizeDelta.y);
        if (interactLabel != null) interactLabel.rectTransform.anchoredPosition = new Vector2(w + 10f, 0f);
    }

    string HbBasePromptText()
    {
        // 새 UI의 강화 창은 마우스로 누르지 않는다 (↑↓·휠로 고르고 Enter)
        // 새 UI에서는 이 커서 옆 안내를 띄우지 않는다 (키트의 아래 가운데 행동 안내가 대신한다, Tutorial.cs UpdateInteractPrompt)
        return UseNewUi ? "<b>제출 · 강화 창 열기</b>\n<size=24><color=" + TcDim + ">화물을 창고에 넣고 Enter로 강화</color></size>" : BasePromptText;
    }

    // 튜토리얼 카드 글 (예전 UI: TutorialTexts 그대로)
    string HbTutorialText(int step)
    {
        if (!UseNewUi) return TutorialTexts[step];
        switch (step)
        {
            case 0:
                string move = MoveKeysLabel();
                return "<b>" + move + "</b>" + (move == "WASD" ? "로" : " 키로") + " 걸어 보고, " + KeyBold(KeyJump, "Space", "로", "로") + " 뛰어 보세요.";
            case 1: return KeyBold(KeyScan, "E", "를", "를") + " 누르면 주변의 광물 매장지가 드러납니다.";
            case 2: return "광물 가까이 가서 " + KeyBold(KeyMine, "좌클릭", "을", "를") + " 누르고 있으면 캐져요. 캔 광석은 화물칸에 쌓입니다.";
            case 3: return "행성 중앙(착륙 지점)에서 " + KeyBold(KeyBuild, "B", "를", "를") + " 누르세요. 같은 행성 광석 5개가 필요합니다.";
            case 4: return "기지 근처에서 " + KeyBold(KeyInteract, "F", "를", "를") + " 누르면 화물이 창고에 들어가고 강화 창이 열립니다.";
            case 5: return "강화 창에서 <b>↑↓</b>(또는 휠)로 고르고 <b>Enter</b>로 강화하세요.";
            default: return TutorialTexts[step];
        }
    }

    // 튜토리얼 단계의 노바 대사 (예전 UI: TutorialNova 그대로)
    // 1·2·5단계에 엔딩으로 이어지는 한 마디가 있다 (광물 지도와 그 지도를 보낸 은인, 집까지 먼 길).
    // 까닭은 Tutorial.cs TutorialNova 위 설명과 같고, 키 안내 부분은 원본과 같다
    string HbTutorialNova(int step)
    {
        if (!UseNewUi) return TutorialNova[step];
        switch (step)
        {
            case 0:
                string move = MoveKeysLabel();
                return "먼저 몸부터 풀어 볼까요? " + move + (move == "WASD" ? "로" : " 키로") + " 걸어 보세요. 방향은 당신이 정하는 거예요.";
            case 1: return "지도는 대충이에요. 정확한 자리는 스캔해야 보여요. " + KeyWith(KeyScan, "E", "를", "를") + " 누르면 펄스가 퍼지면서 매장지가 드러나요.";
            case 2: return "지도대로 있네요. 누가 보냈든 우리 은인이에요. 광물 가까이 가서 " + KeyWith(KeyMine, "좌클릭", "을", "를") + " 누르고 있으면 캐요. 캔 건 화물칸에 쌓여요.";
            case 3: return "화물칸에 광석 다섯 개가 모이면 행성 중앙, 착륙 지점에서 " + KeyWith(KeyBuild, "B", "", "") + ". 거기에 기지를 세워요.";
            case 4: return "기지 근처에서 " + KeyWith(KeyInteract, "F", "", "") + ". 화물이 창고에 들어가고 강화 창이 열려요.";
            case 5: return "강화 창에서 위아래로 고르고 Enter를 누르면 강화돼요. 엔진부터 올려 보죠. 집까지 먼 길이니까요.";
            default: return TutorialNova[step];
        }
    }

    // 화물칸이 가득 찼을 때의 알림 (채굴 키를 누르고 있는 동안 매 프레임 부르므로 한 번 만든 글을 다시 쓴다)
    readonly string[] hbCargoFullMsg = new string[2];

    string HbCargoFullMsg(bool hasBase)
    {
        int k = hasBase ? 0 : 1;
        if (hbCargoFullMsg[k] == null)
            hbCargoFullMsg[k] = hasBase
                ? "화물칸이 가득 찼습니다. 기지로 돌아가 " + KeyWith(KeyInteract, "F", "로", "로") + " 제출하세요"
                : "화물칸이 가득 찼습니다. 착륙 지점에서 " + KeyWith(KeyBuild, "B", "로", "로") + " 기지를 세운 뒤 " + KeyWith(KeyInteract, "F", "로", "로") + " 제출하세요";
        return hbCargoFullMsg[k];
    }

    // 강화 설명 글: 묶음 표시([기지] 등)를 떼고, 글 속의 키 이름(광역 채굴 R, 드론 F)을 바꾼 키로 적는다
    string HbUpDesc(int i, string desc)
    {
        string s = ShortDesc(desc);
        if (!UseNewUi || string.IsNullOrEmpty(s)) return s;
        if (i == (int)Balance.Up.Signal && s.StartsWith("R: ", System.StringComparison.Ordinal))
            s = KeyLabel(KeyArea, "R") + s.Substring(1);
        else if (i == (int)Balance.Up.Drone)
            s = s.Replace("기지 밖에서 F:", "기지 밖에서 " + KeyLabel(KeyInteract, "F") + ":");
        return s;
    }
}
