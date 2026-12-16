using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using HbUiKit;

// 행성별 환경 재해.
// 공통 규칙: 60~100초마다 한 번(HazardMinGap~MaxGap × 회차 배율), 10초 전에 경고, 기지·탐사선 근처는 안전.
// 경고가 뜬 순간부터 끝날 때까지 드론이 뜨지 못한다. 그때 날고 있던 드론은 기지에 내린 뒤 재해가 끝날 때까지 머문다 (Drone.cs).
// 경고 원이 시야 밖에 생기면 화면 가장자리에 방향 화살표가 뜨고, 원 자리에서 3D 위치 소리가 난다.
// 2회차부터 확률로 다른 재해의 원(유성 또는 번개)이 함께 온다(겹침: 2회차 가끔, 3회차 자주, 연달아 안 겹치면 보장). 그 경고·원은 2초 늦게 시작한다.
// 2회차부터 원이 터진 직후 그 옆(탐사선 쪽)에 연쇄 원이 하나 더 생길 수 있다: 피한 뒤에도 멈추면 맞는다.
//   암석 = 유성우 (붉은 원이 뜬 뒤 충돌, 맞으면 화물 10% 손실)
//   얼음 = 눈보라 (맵 전체 안개로 가시거리 약 25m, 이동·채굴 속도 -40%. 안개를 뚫는 푸른 빛 기둥 = 서리 매장지, 채굴량 ×2)
//   크리스탈 = 방전 폭풍 (스캔 불가, 빛 기둥이 꺼진다, 크리스탈 숨김 시계가 멈춘다. 푸른 원에 번개, 맞으면 화물 5%)
//   용암 = 분출 지대 (균열이 달아오른 뒤 분출, 밟으면 화물 20% 손실 + 밀려남)
// 회차 변주(Balance.HazardRun*, Balance.Hazard.cs): 2회차부터 원이 잦고 커지고 연쇄·겹침이 생긴다. 3회차 이상은 재해 중에만 금빛 희귀 매장지(×3)가 드러난다.
// 수치는 Balance.cs의 Hazard*·Meteor*·Erupt*·Blizzard*·Bolt* 값. 화물 손실 계산은 GameState.LoseCargo.
public partial class GameManager
{
    // Grace: 재해는 끝났지만 재해 매장지 빛 기둥이 유예 시간(HazardBonusGrace) 동안 남아 있다.
    // Idle이 아니므로 이륙·비행 경로(GameManager·Travel의 hazardPhase != Idle → ResetHazard)가 빛 기둥까지 함께 치운다
    enum HazardPhase { Idle, Warning, Active, Grace }
    HazardPhase hazardPhase = HazardPhase.Idle;
    float hazardWait = -1f;      // 다음 재해까지 남은 시간 (-1: 아직 정하지 않음)
    float hazardT;               // 경고·진행 단계의 남은 시간
    float hazardSpawnT;          // 다음 낙하·분출 지점까지
    float hazardHitCooldown;     // 맞은 직후 잠깐은 다시 맞지 않는다
    bool hazardFogSaved;
    float hazardFogDensity;
    Color hazardFogColor;
    bool hazardBeamsHidden;

    Text hazardText;
    Image hazardBg;

    // 낙하 지점·분출 균열 하나
    class HazardStrike
    {
        public GameObject go;
        public MeshRenderer ring;
        public MeshRenderer fill;   // 안쪽에서 차오르는 원 (떨어지기까지 남은 시간)
        public MeshRenderer edge;   // 갈림길 '회피 반응': 가장자리 보너스 원 (반지름 × ForkDodgeEdgeMul, 옅게)
        public MaterialPropertyBlock mpb;
        public LineRenderer line;
        public Vector3 pos;
        public float age, warn, radius;
        public bool erupt;      // false: 유성, true: 분출
        public bool bolt;       // 방전 폭풍의 번개 (erupt는 false)
        public bool done;       // 충돌·분출이 끝나고 잔상만 남은 상태
        public bool meteorSent; // 이 낙하 지점으로 운석을 떨어뜨렸는지 (HazardFx.cs)
        public bool chained;    // 연쇄로 생긴 원 (다시 연쇄하지 않는다)
        public int type;        // 0 유성, 1 분출, 2 번개
        public bool fogFree;    // 눈보라 안개를 받지 않는 재질로 그리는 중
        public Material baseMat;
    }
    readonly List<HazardStrike> hazardStrikes = new List<HazardStrike>();
    readonly Stack<HazardStrike> hazardPool = new Stack<HazardStrike>();
    Transform hazardRoot;
    const float HazardAfterglow = 0.6f;   // 충돌·분출 뒤 잔상이 남는 시간

    int HazardKind => Mathf.Clamp(Balance.Planets[planetIndex].ore, 0, Balance.HazardNames.Length - 1);
    bool HazardActive => hazardPhase == HazardPhase.Active;
    bool BlizzardActive => HazardActive && HazardKind == 1;
    bool DischargeActive => HazardActive && HazardKind == 2;
    // 경고부터 끝까지: 드론이 뜨지 못한다 (Drone.cs). 끝난 뒤 유예(Grace)는 묶지 않는다
    bool DroneGrounded => hazardPhase == HazardPhase.Warning || hazardPhase == HazardPhase.Active;
    // 드론이 다시 뜰 수 있을 때까지 남은 시간 (경고 중이면 경고 남은 시간 + 진행 시간)
    float HazardLeftTotal => hazardPhase == HazardPhase.Warning ? hazardT + HazardDurationNow(HazardKind)
                           : hazardPhase == HazardPhase.Active ? Mathf.Max(0f, hazardT) : 0f;
    int HazardRunIdx => Balance.HazardRunIndex(state.Data.expedition);
    float HazardDurationNow(int kind) => Balance.HazardDuration[kind] * Balance.HazardRunDurationMul[HazardRunIdx];   // 회차 변주
    float hazardDurTotal;   // 이번 재해의 진행 시간 (눈보라 안개 오르내림에 쓴다)

    // 겹침 (3회차부터): 주 재해와 함께 다른 재해의 원이 온다. -1이면 없음. 원 종류 번호(0 유성, 2 번개)
    int overlapType = -1;
    float overlapDelay;        // 겹친 재해의 경고·원이 시작될 때까지 (주 재해보다 HazardOverlapStagger초 늦게)
    bool overlapWarned;
    float overlapSpawnT;
    int hazardNoOverlap;       // 지난 겹침 뒤 겹치지 않고 지나간 재해 수 (Balance.HazardRunOverlapPity: 연달아 안 겹치면 보장)
    bool chainExplained;       // 연쇄 원을 처음 본 순간 한 번만 알린다
    static string StrikeTypeName(int type) => type == 1 ? Balance.HazardNames[3] : type == 2 ? "번개" : Balance.HazardNames[0];

    // 재해 한 번 동안의 안내 문구 (서리 매장지가 없을 때처럼 상황에 따라 바뀐다)
    string hazardTipNow, hazardEffectNow, hazardAvoidNow;
    string hazardTipBase;      // 재해 매장지 남은 개수를 붙이기 전 안내 (UpdateBonusTip)
    int bonusTipLeft = -1;     // 마지막으로 줄에 적은 남은 개수
    readonly bool[] hazardBonusNovaSaid = new bool[4];   // 재해 매장지 노바 한마디: 이번 실행에서 종류마다 한 번
    // 큰 경고 띠 문자열: 초·안전 여부·겹침이 바뀔 때만 다시 만든다
    int bannerKey = int.MinValue;

    // '회피 반응' 보너스: 이번 재해에서 받은 횟수와 비율 합
    int dodgeCount;
    double dodgeFracSum;
    float dischargeAmbT;   // 방전 폭풍: 피해 없는 먼 번개·방전 고리 간격

    // 기지(행성 중앙)나 세워 둔 탐사선 근처는 안전하다
    bool InHazardSafeZone()
    {
        float margin = HazardSafeMargin;
        if (Dist(probe.position, BaseOrigin) <= BaseReach + margin) return true;
        return parkedProbe != null && Dist(probe.position, parkedProbe.transform.position) <= margin + 4f;
    }

    // 눈보라 속 이동 속도 배율 (MoveProbe에서 곱한다)
    // 갈림길 '방호막': 안전 구역 2배
    float HazardSafeMargin => Balance.HazardSafeMargin * (state.ForkIs(Balance.ForkHazard, 2) ? Balance.ForkShieldSafeMul : 1f);
    // 갈림길 '회피 반응': 눈보라 속 감속이 절반
    float HazardSpeedMul => BlizzardActive && !InHazardSafeZone()
        ? (state.ForkIs(Balance.ForkHazard, 1) ? Mathf.Lerp(Balance.BlizzardSpeedMul, 1f, 0.5f) : Balance.BlizzardSpeedMul) : 1f;
    float dodgeCd;   // '회피 반응' 화물 보너스 사이 간격
    // 눈보라 속 채굴 속도 배율 (MineStep 채굴 진행·UpdatePickaxe 타격 간격에서 곱한다). 이동 감속과 같은 규칙: 안전 구역 밖, '회피 반응'은 절반
    float HazardMineMul => BlizzardActive ? Balance.BlizzardMineMulFor(true, InHazardSafeZone(), state.ForkIs(Balance.ForkHazard, 1)) : 1f;
    // 작은 줄 안내: "이동·채굴 -40%" (갈림길 '회피 반응'이면 절반 값)
    string BlizzardSlowTip() => Balance.BlizzardSlowShort(state.ForkIs(Balance.ForkHazard, 1));

    // 1회차 암석 행성의 튜토리얼이 끝나기 전에는 재해가 오지 않는다
    bool HazardAllowed => !(state.Data.expedition == 1 && planetIndex == 0 && state.Data.tutorialStep < TutorialDone);

    void BuildHazardBanner(Transform H)
    {
        // 두 줄: 이름·남은 시간·피하는 법 / 무슨 일이 일어나는지
        // 자리·폭·높이는 띠를 켤 때 LayoutHazardBanner가 키트 HUD 패널 아래 끝과 글자 크기에 맞춰 정한다 (여기 값은 첫 자리)
        hazardBg = MakePanel(H, new Vector2(0, 322), new Vector2(960, 104), new Vector2(0.5f, 0.5f));
        HbHolo.Sliced(hazardBg, HbHolo.Warn()); hazardBg.pixelsPerUnitMultiplier = 1.2f;   // 홀로그램 경고 틀
        hazardBg.raycastTarget = false;
        hazardBg.gameObject.SetActive(false);
        hazardText = MakeText(H, 26, TextAnchor.MiddleCenter);
        hazardText.supportRichText = true;
        hazardText.verticalOverflow = VerticalWrapMode.Overflow;
        hazardText.lineSpacing = 0.95f;
        Place(hazardText.rectTransform, new Vector2(0, 322), new Vector2(1040, 104), new Vector2(0.5f, 0.5f));
        hazardLayoutText = null;
        hazardText.gameObject.SetActive(false);
        hazardBannerOn = false;
        hazardArrowParent = H;   // 화면 밖 경고 원 화살표도 같은 캔버스에 (비행 중 HUD와 함께 숨는다)
    }

    // 행성을 떠나거나 새 판을 시작할 때: 진행 중이던 재해를 끝내고 화면을 되돌린다 (ClearPlanet에서 부른다)
    void ResetHazard()
    {
        EndHazardEffects();
        ClearMeteors();   // 박혀 있던 운석도 치운다 (HazardFx.cs)
        DismissHazardIntroCard();   // 첫 재해 카드가 다음 행성까지 따라가지 않게 (HazardFx.cs)
        hazardPhase = HazardPhase.Idle;
        hazardWait = -1f;
        hazardT = 0f;
        hazardHitCooldown = 0f;
        overlapType = -1;
        hazardNameNow = null;
        if (state != null) state.HazardActive = false;
        ShowHazardBanner(null);
        HbHud.HideHazard();
        ClearHazardBonuses();   // 재해 매장지 표시를 바로 치운다 (행성을 떠남)
        HideHazardArrows();
    }

    void EndHazardEffects()
    {
        hazardBonusUntil = Time.time + Balance.HazardBonusGrace;   // 재해 매장지는 끝난 뒤 조금 더 보너스를 준다
        Sfx.SetLoop("blizzard_wind", false);   // 눈보라 바람 반복 재생을 끈다 (다른 소리가 돌고 있으면 건드리지 않는다)
        HideHazardArrows();
        if (hazardFogSaved)
        {
            RenderSettings.fogDensity = hazardFogDensity;
            RenderSettings.fogColor = hazardFogColor;
            hazardFogSaved = false;
        }
        if (hazardBeamsHidden) SetBeamsVisible(true);
        HideBlizzardFx();
        for (int i = hazardStrikes.Count - 1; i >= 0; i--) RetireStrike(i);
    }

    void SetBeamsVisible(bool on)
    {
        foreach (var d in deposits)
        {
            if (d.beam != null) d.beam.enabled = on;
            if (d.core != null) d.core.enabled = on;
        }
        hazardBeamsHidden = !on;
    }

    // 재해를 처음 만나 안내 카드가 떠 있는 동안에는 위쪽 띠를 숨긴다 (카드가 띠 자리에 뜬다)
    float hazardIntroUntil = -1f;
    bool hazardBannerOn;

    void ShowHazardBanner(string text)
    {
        if (hazardText == null) return;
        bool on = !string.IsNullOrEmpty(text) && Time.time >= hazardIntroUntil
                  && !(hazardIntroCard != null && bigCur == hazardIntroCard && !bigHidden);   // 카드가 띠 자리에 떠 있다
        if (on)
        {
            if (!ReferenceEquals(text, hazardText.text)) hazardText.text = text;
            LayoutHazardBanner();
            if (HazardBannerHitsCard()) on = false;   // 다른 큰 안내 카드와 겹치면 카드가 내려갈 때까지 띠를 쉰다
        }
        if (!on) HbUiKit.HbWorldFx.TopReserve = 0f;
        if (on == hazardBannerOn) return;
        hazardBannerOn = on;
        // 바로 끄지 않고 서서히 (키트 공통 도우미)
        HbUI.SetShown(hazardBg.gameObject, on, HbUI.FadeOutTime, HbUI.FadeInTime);
        HbUI.SetShown(hazardText.gameObject, on, HbUI.FadeOutTime, HbUI.FadeInTime);
    }

    // ── 경고 띠 자리 ─────────────────────────────────────────
    // 키트 HUD의 목표(왼쪽 위)·연료(위 가운데)·광석(오른쪽 위) 패널 실제 끝을 화면 좌표로 읽어 그 아래로 12px 띄운다.
    // 띠 폭은 글 길이에 맞추고, 좌우 패널 사이에 들어가지 않으면(글자 '크게'·좁은 화면) 그 패널들 아래로 내린다.
    const float HazardBannerGap = 12f, HazardBannerPadX = 36f, HazardBannerPadY = 14f;
    const float HazardBannerMinW = 640f, HazardBannerMaxW = 1120f, HazardBannerMinH = 88f;
    static readonly Vector3[] hazardCorners = new Vector3[4];
    string hazardLayoutText;   // 폭을 잰 글 (같은 글이면 다시 재지 않는다)
    int hazardLayoutFont;
    float hazardNeedW, hazardTextH = -1f;

    // 키트 HUD 패널 하나의 사각형을 space 좌표로. 없거나 꺼져 있으면 false
    // 찾은 패널은 기억한다 (HbHud.Rebuild로 새로 만들어지면 null이 되어 다시 찾는다)
    readonly RectTransform[] hazardHudRts = new RectTransform[3];

    bool HudRectIn(RectTransform space, int slot, string path, out Rect r)
    {
        r = default;
        if (!HbHud.IsBuilt) return false;
        var t = hazardHudRts[slot];
        if (t == null) t = hazardHudRts[slot] = HbHud.Canvas.transform.Find(path) as RectTransform;
        if (t == null || !t.gameObject.activeInHierarchy) return false;
        t.GetWorldCorners(hazardCorners);
        Vector3 a = space.InverseTransformPoint(hazardCorners[0]), b = space.InverseTransformPoint(hazardCorners[2]);
        r = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        return true;
    }

    void LayoutHazardBanner()
    {
        var hRt = hazardText.rectTransform.parent as RectTransform;
        if (hRt == null) return;
        Rect area = hRt.rect;
        float M = HbTheme.Margin, gap = HazardBannerGap;

        // 글 폭 (초 숫자가 바뀌어도 띠가 흔들리지 않게 40 단위로 올린다)
        if (!ReferenceEquals(hazardLayoutText, hazardText.text) || hazardLayoutFont != hazardText.fontSize)
        {
            hazardLayoutText = hazardText.text;
            hazardLayoutFont = hazardText.fontSize;
            hazardText.horizontalOverflow = HorizontalWrapMode.Overflow;
            hazardNeedW = Mathf.Ceil((Mathf.Ceil(hazardText.preferredWidth) + 2f * HazardBannerPadX) / 40f) * 40f;
            hazardText.horizontalOverflow = HorizontalWrapMode.Wrap;
            hazardTextH = -1f;
        }
        float w = Mathf.Clamp(hazardNeedW, HazardBannerMinW, Mathf.Max(HazardBannerMinW, Mathf.Min(HazardBannerMaxW, area.width - 2f * M)));
        // 오른쪽 알림 칸(HbToast)에 닿지 않게: 띠는 가운데에 놓이므로 양쪽에서 알림 칸 폭만큼 비운다.
        // 예전: 긴 경고 띠가 알림 카드 왼쪽을 덮어 '드론 출발'이 '론 출발'로 잘려 보였다. 글이 길면 두 줄로 내려 쓴다(높이는 아래에서 맞춘다)
        float sideW = 2f * (area.width * 0.5f - M - HbToast.ColumnWidth - gap);
        w = Mathf.Min(w, Mathf.Max(HazardBannerMinW, sideW));

        // 연료 패널 아래 (키트가 없으면 키트 배치값: 위 여백 32 + 높이 66)
        float top = area.yMax - M - 66f - gap;
        Rect r;
        if (HudRectIn(hRt, 0, "hud/fuel", out r)) top = r.yMin - gap;
        // 목표·광석 패널: 띠 가로 범위와 겹치고 띠 윗변보다 아래까지 내려오면 그 아래로 내린다
        float half = w * 0.5f, cx = area.center.x;
        for (int i = 0; i < 2; i++)
        {
            bool got = HudRectIn(hRt, 1 + i, i == 0 ? "hud/objective" : "hud/ore", out r);
            if (!got) continue;
            bool xHit = r.xMax + gap > cx - half && r.xMin - gap < cx + half;
            if (xHit && r.yMin < top + gap) top = Mathf.Min(top, r.yMin - gap);
        }

        // 높이: 줄바꿈한 글 실제 높이 + 위아래 여백
        float tw = w - 2f * HazardBannerPadX;
        var trt = hazardText.rectTransform;
        if (!Mathf.Approximately(trt.sizeDelta.x, tw)) { trt.sizeDelta = new Vector2(tw, trt.sizeDelta.y); hazardTextH = -1f; }
        if (hazardTextH < 0f) hazardTextH = Mathf.Ceil(hazardText.preferredHeight);   // 글·폭이 바뀔 때만 잰다
        float h = Mathf.Max(HazardBannerMinH, hazardTextH + 2f * HazardBannerPadY);

        Vector2 pos = new Vector2(0f, top - area.center.y - h * 0.5f);   // 띠 가운데 (부모 가운데 기준)
        SetHazardRect(hazardBg.rectTransform, pos, new Vector2(w, h));
        SetHazardRect(trt, pos, new Vector2(tw, h));
        HbUiKit.HbWorldFx.TopReserve = area.yMax - (top - h) + gap;   // 떠오르는 강화 글자가 띠 뒤에 겹치지 않게
    }

    static void SetHazardRect(RectTransform rt, Vector2 pos, Vector2 size)
    {
        if ((rt.anchoredPosition - pos).sqrMagnitude > 0.01f) rt.anchoredPosition = pos;
        if ((rt.sizeDelta - size).sqrMagnitude > 0.01f) rt.sizeDelta = size;
    }

    // 큰 안내 카드(Tutorial.cs hbNotice)가 떠 있고 띠와 겹치는가
    bool HazardBannerHitsCard()
    {
        if (hbNotice == null || hbNotice.rt == null || !hbNotice.rt.gameObject.activeInHierarchy) return false;
        var hRt = hazardBg.rectTransform.parent as RectTransform;
        if (hRt == null) return false;
        hbNotice.rt.GetWorldCorners(hazardCorners);
        float cardTop = Mathf.Max(hRt.InverseTransformPoint(hazardCorners[1]).y, hRt.InverseTransformPoint(hazardCorners[0]).y);
        var b = hazardBg.rectTransform;
        float bannerBottom = b.anchoredPosition.y + hRt.rect.center.y - b.sizeDelta.y * 0.5f;
        return cardTop > bannerBottom - HazardBannerGap;
    }

    // 크게 안내하는 재해인가: 그 종류를 처음 만났을 때만 (세이브 hazardSeen). 그 뒤로는 목표 패널 아래 작은 줄 하나
    bool hazardBig = true;
    bool[] hazardSeenMemo;     // 이번 실행에서 본 재해 (다음 회차의 새 세이브로 옮겨 적는다)
    bool[] hazardSeenSynced;   // 마지막으로 맞춘 세이브 배열
    int hazardSecShown = -1;
    bool hazardSecWarn;
    string hazardSecText;

    void SyncHazardSeen()
    {
        var d = state.Data;
        int n = Balance.HazardNames.Length;
        if (d.hazardSeen == null || d.hazardSeen.Length != n)
        {
            var a = new bool[n];
            if (d.hazardSeen != null) System.Array.Copy(d.hazardSeen, a, Mathf.Min(n, d.hazardSeen.Length));
            d.hazardSeen = a;
        }
        if (hazardSeenMemo == null) hazardSeenMemo = new bool[n];
        if (ReferenceEquals(d.hazardSeen, hazardSeenSynced)) return;
        hazardSeenSynced = d.hazardSeen;
        // 귀환(다음 회차)으로 세이브가 새로 만들어지면 본 기록이 빠지므로 채워 넣는다. 1회차 새 게임에는 옮기지 않는다
        bool carry = d.expedition > 1;
        for (int i = 0; i < n; i++)
        {
            if (d.hazardSeen[i]) hazardSeenMemo[i] = true;
            else if (carry && hazardSeenMemo[i]) d.hazardSeen[i] = true;
        }
    }

    string HazardTimeText(bool warn, float t)
    {
        int sec = Mathf.CeilToInt(Mathf.Max(0f, t));
        if (sec != hazardSecShown || warn != hazardSecWarn || hazardSecText == null)
        {
            hazardSecShown = sec;
            hazardSecWarn = warn;
            hazardSecText = (warn ? "곧 시작 " : "남은 ") + sec + "초";
        }
        return hazardSecText;
    }

    void UpdateHazard(float dt)
    {
        if (hazardHitCooldown > 0f) hazardHitCooldown -= dt;
        SyncHazardSeen();
        UpdateHazardIntroCard();   // 첫 재해 카드: 위쪽에 짧게, 키·이동·재해 시작이면 접는다 (HazardFx.cs)
        UpdateMeteors(dt);   // 떨어진 운석은 재해가 끝난 뒤에도 식고 가라앉을 때까지 남는다 (HazardFx.cs)
        UpdateHazardBonuses();   // 서리·희귀 매장지 빛 기둥과 보너스 (재해가 끝난 뒤 잠깐 더)
        int kind = HazardKind;

        // 유예: 재해 매장지 빛 기둥이 다 걷히면 평소로 돌아간다
        if (hazardPhase == HazardPhase.Grace && hazardBonuses.Count == 0) hazardPhase = HazardPhase.Idle;

        if (hazardPhase == HazardPhase.Idle || hazardPhase == HazardPhase.Grace)
        {
            if (!HazardAllowed) return;
            if (hazardWait < 0f) hazardWait = Random.Range(Balance.HazardMinGap, Balance.HazardMaxGap) * Balance.HazardRunGapMul[HazardRunIdx];   // 회차가 오를수록 잦다
            hazardWait -= dt;
            if (hazardWait > 0f) return;
            if (hazardPhase == HazardPhase.Grace) ClearHazardBonuses();
            hazardPhase = HazardPhase.Warning;
            hazardT = Balance.HazardWarnSeconds;
            // 사이렌은 HazardWarnSirenGap초 안에 다시 울리지 않는다 (경고가 잘못 다시 들어와도 알람이 연달아 울리지 않게)
            HazardSfx("hazard_warn", "scan_cooldown", 1f, Balance.HazardWarnSirenGap);
            // 이번 재해의 안내 문구 (서리 매장지가 없으면 진행 시작 때 바뀐다)
            hazardTipNow = kind == 1 ? BlizzardSlowTip() + " · " + Balance.HazardTips[kind] : Balance.HazardTips[kind];
            hazardEffectNow = Balance.HazardEffectLine(kind, state.ForkIs(Balance.ForkHazard, 1));
            hazardAvoidNow = Balance.HazardAvoid[kind];
            hazardNameNow = Balance.HazardNames[kind];
            bannerKey = int.MinValue;
            // 겹침 (3회차부터 낮은 확률): 유성우에는 번개, 나머지에는 유성이 함께 온다. 경고는 2초 늦게
            overlapType = -1;
            overlapWarned = false;
            bool firstTime = !state.Data.hazardSeen[kind];
            // 처음 만난 재해는 겹치지 않는다 (한 가지 규칙부터 익히게). 연달아 안 겹치면 보장 (Balance.HazardOverlapRoll)
            if (!firstTime && Balance.HazardOverlapRoll(HazardRunIdx, hazardNoOverlap, Random.value))
            {
                overlapType = kind == 0 ? 2 : 0;
                overlapDelay = Balance.HazardOverlapStagger;
                hazardNoOverlap = 0;
            }
            else if (!firstTime) hazardNoOverlap++;
            hazardBig = firstTime;
            if (hazardBig)
            {
                // 처음 만난 재해: 노바 대사(어떻게 피하나) + 위쪽 짧은 카드(무슨 일이 일어나나). 카드가 접히면 같은 자리의 경고 띠가 이어받는다
                if (novaCur == null && novaQueue.Count == 0) NovaSayNow(Balance.HazardWarnLines[kind], 4f);   // 다른 대사 중이면 끼어들지 않는다
                HazardIntro(kind);   // 처음 만나면 무엇이 일어나고 어떻게 피하는지 크게 알린다 (HazardFx.cs)
            }
            else
            {
                DroneHazardWarn();   // 이미 겪은 재해: 드론이 묶였음을 짧게 알린다 (Drone.cs)
                HazardLinePulse(3);  // 사이렌과 함께 왼쪽 재해 줄이 느리게 세 번 반짝인다
            }
            if (firstTime)
            {
                state.Data.hazardSeen[kind] = true;
                hazardSeenMemo[kind] = true;
                state.Save();
            }
            GameLog.Write(HazardLogLine("재해 경고: " + Balance.HazardNames[kind], Balance.Planets[planetIndex].name, HazardCaptureRun));
        }

        if (hazardPhase == HazardPhase.Warning)
        {
            hazardT -= dt;
            UpdateOverlapWarn(dt);
            if (hazardBig) ShowHazardBanner(HazardBannerText(false, hazardT, false));
            else HbHud.SetHazard(hazardNameNow, HazardTimeText(true, hazardT), hazardTipNow, false);
            if (hazardT > 0f) return;
            hazardPhase = HazardPhase.Active;
            state.HazardActive = true;   // 갈림길 '폭풍 채굴': 재해 중 채굴량·손실 배율 (GameState)
            hazardDurTotal = HazardDurationNow(kind);   // 회차 변주
            hazardT = hazardDurTotal;
            hazardSpawnT = 0f;
            overlapSpawnT = 0f;
            if (overlapType >= 0) overlapDelay = Balance.HazardOverlapStagger;   // 겹친 재해의 원도 2초 늦게
            dodgeCount = 0;
            dodgeFracSum = 0;
            if (kind == 1)
            {
                hazardFogDensity = RenderSettings.fogDensity;
                hazardFogColor = RenderSettings.fogColor;
                hazardFogSaved = true;
            }
            if (kind == 2)
            {
                SetBeamsVisible(false);
                if (CrystalRuleOn) ShowFeedback("방전 폭풍 동안에는 드러난 광물이 숨지 않습니다");   // 크리스탈 숨김 시계가 멈춘다 (CrystalRule.cs)
            }
            HazardSfx("hazard_start", "fail");
            if (!hazardBig) HazardLinePulse(2);   // 호출 배율 1: 기본 믹스(Sfx.BaseVol 0.8) 그대로 실효 약 -20dB (예전 0.6 호출로 -24.4dB였다)
            if (kind == 1) Sfx.SetLoop("blizzard_wind", true, 0.8f);   // 눈보라 바람: 끝날 때(EndHazardEffects)·리셋 때 끈다
            // 재해 매장지 (모든 재해 같은 규칙): 행성 색 빛 기둥 2곳 ×2. 3회차 이상은 금빛 희귀 매장지(×3)가 따로 더해진다
            ClearHazardBonuses();
            frostTaken = 0;
            frostSpawned = SpawnHazardBonuses(Balance.HazardBonusCount, false, Balance.HazardBonusMaxDist);   // 도전 과제 '재해 매장지 사냥꾼'용으로 센다
            if (frostSpawned < Balance.HazardBonusCount)   // 가까이 모자라면 넓혀 다시 찾는다
                frostSpawned += SpawnHazardBonuses(Balance.HazardBonusCount - frostSpawned, false, Balance.HazardFrostWideDist);
            hazardTipBase = hazardTipNow;
            bonusTipLeft = -1;
            if (frostSpawned == 0)
            {
                // 그래도 없다 (다 캤거나 기지 근처뿐): 없는 빛 기둥을 찾게 하지 않는다
                if (kind == 1)
                {
                    hazardTipNow = hazardTipBase = BlizzardSlowTip() + " · 기지 근처에서는 느려지지 않습니다";
                    hazardAvoidNow = "기지 근처에서는 느려지지 않습니다 · 화물 피해는 없습니다";
                }
                hazardEffectNow = Balance.HazardEffectLine(kind, state.ForkIs(Balance.ForkHazard, 1)) + ". 이번에는 근처에 " + Balance.HazardBonusNames[kind] + "가 없습니다";
                bannerKey = int.MinValue;
                ShowFeedback("근처에 " + Balance.HazardBonusNames[kind] + "가 생길 광물이 없습니다. 찾아 둔 광물을 캐거나 기지 근처에서 기다리세요");
            }
            else
            {
                ShowFeedback(Balance.HazardBonusAppear(kind, frostSpawned));
                if (!hazardBonusNovaSaid[kind])
                {
                    // 기둥을 처음 본 재해: 노바가 무엇인지 한마디 (다른 대사 뒤에 줄 선다)
                    hazardBonusNovaSaid[kind] = true;
                    NovaEnqueue(Balance.HazardBonusNova(kind));
                }
            }
            int rare = Balance.HazardRunRareDeposits[HazardRunIdx];
            if (rare > 0 && SpawnHazardBonuses(rare, true, Balance.HazardBonusMaxDist) > 0)
                ShowFeedback("금빛 기둥: 재해 중에만 드러난 희귀 매장지 (채굴량 ×" + Balance.HazardRareYieldMul.ToString("0") + ")");
        }

        // 진행 중
        if (hazardNameNow == null)
        {
            // 경고 단계를 거치지 않고 진행된 경우 (연출 캡처 FxClip 등)
            hazardNameNow = Balance.HazardNames[kind];
            hazardTipNow = Balance.HazardTips[kind];
            hazardEffectNow = Balance.HazardEffectLine(kind, state.ForkIs(Balance.ForkHazard, 1));
            hazardAvoidNow = Balance.HazardAvoid[kind];
        }
        hazardT -= dt;
        bool safe = InHazardSafeZone();
        float left = Mathf.Max(0f, hazardT);
        UpdateOverlapWarn(dt);
        UpdateBonusTip(kind);   // 왼쪽 재해 줄에 '서리 매장지 1/2 남음'
        if (hazardBig) ShowHazardBanner(HazardBannerText(true, left, safe));
        else HbHud.SetHazard(hazardNameNow, HazardTimeText(false, left), safe ? "안전 구역" : hazardTipNow, true, safe);

        if (kind == 0) { UpdateStrikeSpawns(dt, 0, safe); if (hazardT > 0f) UpdateSkyMeteors(dt); }
        else if (kind == 1) UpdateBlizzard(dt, left);
        else if (kind == 2) { UpdateDischarge(dt); UpdateStrikeSpawns(dt, 2, safe); }
        else UpdateStrikeSpawns(dt, 1, safe);
        // 겹친 재해의 원: 주 재해보다 2초 늦게, 더 드물게
        if (overlapType >= 0 && overlapWarned && overlapDelay <= 0f)
            UpdateStrikeSpawns(dt, overlapType, safe, ref overlapSpawnT, Balance.HazardOverlapIntervalMul);
        UpdateStrikes(dt, safe);
        UpdateHazardArrows();   // 시야 밖 경고 원 → 화면 가장자리 화살표

        if (hazardT <= 0f && hazardStrikes.Count == 0)
        {
            EndHazardEffects();
            state.HazardActive = false;
            // 서리·희귀 매장지 빛 기둥이 남아 있으면 유예 단계 (이륙하면 ResetHazard가 함께 치운다)
            hazardPhase = hazardBonuses.Count > 0 ? HazardPhase.Grace : HazardPhase.Idle;
            state.Data.runHazards++;   // 이번 회차에 겪은 재해 수 (기록용. '재해 대응' 갈림길은 강화 2번째 단계에서 열린다, Forks.cs)
            hazardWait = -1f;
            overlapType = -1;
            ShowHazardBanner(null);
            HbHud.HideHazard();
            if (hazardBig) ShowFeedback(Balance.HazardNames[kind] + " 종료. 이제 안전합니다");   // 작은 줄로 안내한 재해는 줄이 사라지는 것으로 끝을 알린다
        }
    }

    string hazardNameNow;
    string hazardBannerStr;
    int hazardLine2Px = 24;   // 경고 띠 둘째 줄 글자 크기 (HazardBannerFontSync가 정한다)

    // 띠 글자 크기: 설정의 글자 배율(HbTheme.Px)을 따르고, 캔버스가 줄어드는 화면비(21:9 등)에서도 화면에서 첫 줄 24px·둘째 줄 22px 아래로 내려가지 않게.
    // 본문 24px 규칙에 맞춰 첫 줄 26 / 둘째 줄 24 (1920×1080 기준). 크기가 바뀌면 캐시한 띠 글을 새로 만든다
    void HazardBannerFontSync()
    {
        float sf = uiCanvas != null && uiCanvas.scaleFactor > 0.01f ? uiCanvas.scaleFactor : 1f;
        int l1 = Mathf.Max(HbTheme.Px(26), Mathf.CeilToInt(24f / sf));
        int l2 = Mathf.Max(HbTheme.Px(24), Mathf.CeilToInt(22f / sf));
        if (hazardText != null && hazardText.fontSize != l1) { hazardText.fontSize = l1; hazardBannerStr = null; }
        if (l2 != hazardLine2Px) { hazardLine2Px = l2; hazardBannerStr = null; }
    }

    // 겹친 재해의 경고: 주 경고보다 2초 늦게 따로 알린다 (경고·진행 단계 모두에서 시계를 돌린다)
    void UpdateOverlapWarn(float dt)
    {
        if (overlapType < 0) return;
        if (overlapDelay > 0f) { overlapDelay -= dt; return; }
        if (overlapWarned) return;
        overlapWarned = true;
        string other = StrikeTypeName(overlapType);
        hazardNameNow = Balance.HazardNames[HazardKind] + " + " + other;
        bannerKey = int.MinValue;
        HazardSfx("hazard_warn", "scan_cooldown", 0.7f);
        if (!hazardBig) HazardLinePulse(2);
        ShowFeedback(other + "도 함께 옵니다  ·  " + (overlapType == 2 ? "푸른 원" : "붉은 원") + "도 피하세요");
        GameLog.Write(HazardLogLine("재해 겹침: " + hazardNameNow, Balance.Planets[planetIndex].name, HazardCaptureRun));
    }

    // 큰 경고 띠 (처음 만난 재해·예전 UI): 초·안전 여부·겹침이 바뀔 때만 문자열을 새로 만든다
    // 띠 첫 줄에 쓰는 짧은 안내: 남은 재해 매장지 수가 있으면 그것만, 아니면 안내의 첫 마디. 나머지는 둘째 줄(무슨 일이 일어나는지)이 말한다.
    //   예전: '서리 매장지 2/2 남음 · 이동·채굴 -40% · 푸른 빛 기둥(서리 매장지)을 캐세요'가 한 줄에 다 들어가 두 줄로 넘쳤다
    static string BannerTipShort(string tip)
    {
        if (string.IsNullOrEmpty(tip)) return tip;
        int i = tip.IndexOf(" · ");
        return i > 0 ? tip.Substring(0, i) : tip;
    }

    string HazardBannerText(bool active, float t, bool safe)
    {
        int sec = Mathf.CeilToInt(Mathf.Max(0f, t));
        HazardBannerFontSync();
        int key = sec * 8 + (active ? 4 : 0) + (safe ? 2 : 0) + (overlapWarned ? 1 : 0);
        if (key == bannerKey && hazardBannerStr != null) return hazardBannerStr;
        bannerKey = key;
        if (!active)
            hazardBannerStr = "<color=#ffd76a><b>" + hazardNameNow + " 접근</b></color>  " + sec + "초  ·  "
                              + BannerTipShort(hazardTipNow) + "\n<size=" + hazardLine2Px + "><color=#ffd2c8>" + hazardEffectNow + "</color></size>";
        else
            hazardBannerStr = "<color=#ff8a70><b>" + hazardNameNow + "</b></color>  " + sec + "초  ·  "
                              + (safe ? "<color=#9be29b>안전 구역</color>" : BannerTipShort(hazardTipNow))
                              + "\n<size=" + hazardLine2Px + "><color=#ffd2c8>" + (safe ? hazardAvoidNow : hazardEffectNow) + "</color></size>";
        return hazardBannerStr;
    }

    // 눈보라: 안개가 짙어졌다가 끝날 때 걷힌다. 바람 소리는 시작할 때 켠 반복 재생(Sfx.SetLoop)이 이어진다
    void UpdateBlizzard(float dt, float left)
    {
        float total = hazardDurTotal > 0f ? hazardDurTotal : Balance.HazardDuration[1];
        // 맵 전체 안개: 몇 초에 걸쳐 가시거리 약 25m까지 짙어지고, 끝날 때 천천히 걷힌다 (Balance.Hazard.cs BlizzardFog*)
        float k = Mathf.Clamp01(Mathf.Min((total - left) / Balance.BlizzardFogInSec, left / Balance.BlizzardFogOutSec));
        float ke = k * k * (3f - 2f * k);
        // 지수제곱 안개라 농도를 그대로 섞으면 앞부분이 너무 빨리 막힌다: 가시거리(1/농도)를 섞는다
        float far0 = 1f / Mathf.Max(0.0005f, hazardFogDensity), far1 = 1f / Balance.BlizzardRenderFogDensity;   // 25m 시야는 안개 껍질이 만든다 (HazardFx)
        RenderSettings.fogDensity = 1f / Mathf.Lerp(far0, far1, ke);
        RenderSettings.fogColor = Color.Lerp(hazardFogColor, Balance.BlizzardFogColor, ke);
        UpdateBlizzardFx(k);   // 날리는 눈발 + 눈바람 판 (HazardFx.cs)
    }

    // 방전 폭풍: 멀리(14~30m) 방전 고리와 피해 없는 번개가 번쩍인다 (스캔과 빛 기둥은 꺼져 있다).
    // 피해를 주는 번개는 푸른 원으로 미리 알리는 것뿐이다 (UpdateStrikeSpawns 종류 2): 가까운 번개는 늘 경고가 있다
    void UpdateDischarge(float dt)
    {
        dischargeAmbT -= dt;
        if (dischargeAmbT > 0f) return;
        dischargeAmbT = Random.Range(0.3f, 0.7f);
        float ang = Random.value * Mathf.PI * 2f, r = Random.Range(14f, 30f);
        float x = probe.position.x + Mathf.Cos(ang) * r, z = probe.position.z + Mathf.Sin(ang) * r;
        var at = new Vector3(x, SurfaceY(x, z), z);
        SpawnPing(at, Random.Range(1.5f, 4f), true);
        // 셋 중 하나꼴로 하늘에서 번개가 내리친다 (피해 없음)
        if (Random.value < 0.35f)
        {
            SpawnLightning(at);
            float d = Dist(probe.position, at);
            HazardSfx("thunder", null, Mathf.Lerp(0.55f, 0.2f, Mathf.InverseLerp(14f, 30f, d)), 1.5f);
            if (d < 20f) shakeT = Mathf.Max(shakeT, 0.1f);
        }
    }

    // 원 종류별 수치. type: 0 유성, 1 분출, 2 번개
    static float StrikeInterval(int type) => type == 1 ? Balance.EruptInterval : type == 2 ? Balance.BoltInterval : Balance.MeteorInterval;
    static float StrikeWarn(int type) => type == 1 ? Balance.EruptWarnSeconds : type == 2 ? Balance.BoltWarnSeconds : Balance.MeteorWarnSeconds;
    static float StrikeRadius(int type) => type == 1 ? Balance.EruptRadius : type == 2 ? Balance.BoltRadius : Balance.MeteorRadius;
    float StrikeWarnNow(int type) => StrikeWarn(type) * (state.ForkIs(Balance.ForkHazard, 1) ? Balance.ForkDodgeWarnMul : 1f);   // 갈림길 '회피 반응'
    float StrikeRadiusNow(int type) => StrikeRadius(type) * Balance.HazardRunRadiusMul[HazardRunIdx];          // 회차 변주

    // 유성 낙하 지점·분출 균열·번개 자리를 플레이어 근처에 만든다 (안전 구역 안에 있으면 만들지 않는다)
    void UpdateStrikeSpawns(float dt, int type, bool safe) => UpdateStrikeSpawns(dt, type, safe, ref hazardSpawnT, 1f);

    // timer: 종류별 다음 원까지 남은 시간 (겹친 재해는 따로 센다), intervalMul: 간격 배율 (겹친 재해는 더 드물게)
    void UpdateStrikeSpawns(float dt, int type, bool safe, ref float timer, float intervalMul)
    {
        if (hazardT <= 0f || safe) return;
        timer -= dt;
        if (timer > 0f) return;
        timer = StrikeInterval(type) * Balance.HazardRunIntervalMul[HazardRunIdx] * intervalMul;   // 2회차부터 잦아진다

        // 셋 중 하나는 가는 길 앞, 나머지는 주변 아무 데나: 가만히 서 있으면 맞고, 원을 보고 움직이면 피한다
        Vector2 off = Random.insideUnitCircle * (type == 1 ? 9f : 11f);
        Vector3 at = probe.position + new Vector3(off.x, 0f, off.y);
        if (Random.value < 0.34f)
        {
            // 걷는 길 앞: 지금 속도로 계속 가면 경고가 끝나는 순간 닿는 자리 (속도 × 경고 시간, 25m까지)
            Vector3 v = new Vector3(probeVel.x, 0f, probeVel.z) * StrikeWarnNow(type);
            at = probe.position + Vector3.ClampMagnitude(v, 25f);
        }
        float half = Balance.Planets[planetIndex].half - 1f;
        Vector2 flat = new Vector2(at.x, at.z);
        if (flat.magnitude > half) flat = flat.normalized * half;
        at = new Vector3(flat.x, SurfaceY(flat.x, flat.y), flat.y);
        if (Dist(at, BaseOrigin) <= BaseReach + HazardSafeMargin) return;   // 안전 구역에는 떨어지지 않는다

        SpawnStrike(at, type);
    }

    // 연쇄 (2회차부터): 터진 원 바로 옆, 탐사선 쪽으로 원이 하나 더 생긴다. 원 밖으로 피한 자리에 떨어질 수 있어
    // '피했으면 끝'이 아니라 한 걸음 더 판단하게 만든다. 경고 시간은 같고(읽을 시간은 그대로), 연쇄 원은 다시 연쇄하지 않는다
    void SpawnChainStrike(HazardStrike from)
    {
        Vector3 d = probe.position - from.pos; d.y = 0f;
        if (d.sqrMagnitude < 0.25f || d.sqrMagnitude > 14f * 14f)
        {
            Vector2 r = Random.insideUnitCircle.normalized;   // 탐사선이 멀거나 한가운데면 아무 쪽으로
            d = new Vector3(r.x, 0f, r.y);
        }
        Vector3 at = from.pos + d.normalized * from.radius * Balance.HazardChainDistMul;
        float half = Balance.Planets[planetIndex].half - 1f;
        Vector2 flat = new Vector2(at.x, at.z);
        if (flat.magnitude > half) flat = flat.normalized * half;
        at = new Vector3(flat.x, SurfaceY(flat.x, flat.y), flat.y);
        if (Dist(at, BaseOrigin) <= BaseReach + HazardSafeMargin) return;   // 안전 구역에는 떨어지지 않는다
        SpawnStrike(at, from.type);
        hazardStrikes[hazardStrikes.Count - 1].chained = true;
        SpawnPing(at, from.radius * 1.2f);   // 터진 자리에서 옆으로 번지는 고리: 연쇄라는 신호
        if (!chainExplained)
        {
            chainExplained = true;
            ShowFeedback("연쇄: 터진 자리 옆에 원이 하나 더 생깁니다  ·  피한 뒤에도 원을 보세요");
        }
    }

    // 예전 호출(FxClip.cs 등)용: false 유성, true 분출
    void SpawnStrike(Vector3 at, bool erupt) => SpawnStrike(at, erupt ? 1 : 0);

    void SpawnStrike(Vector3 at, int type)
    {
        if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
        HazardStrike s;
        if (hazardPool.Count > 0) s = hazardPool.Pop();
        else
        {
            s = new HazardStrike { go = new GameObject("Strike"), mpb = new MaterialPropertyBlock() };
            s.go.transform.SetParent(hazardRoot, false);
            var ringGo = new GameObject("Ring");
            ringGo.transform.SetParent(s.go.transform, false);
            ringGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // 땅에 눕힌다
            ringGo.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            s.ring = ringGo.AddComponent<MeshRenderer>();
            s.ring.sharedMaterial = VfxAdditiveMat(VfxHazardTex, PingMat("Art/VFX/fx_mine_ring_v2.png"));   // 경고 홀로그램 링 (없으면 예전 고리)
            s.baseMat = s.ring.sharedMaterial;
            s.ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s.ring.receiveShadows = false;
            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(s.go.transform, false);
            fillGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            fillGo.transform.localPosition = Vector3.up * 0.02f;
            fillGo.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            s.fill = fillGo.AddComponent<MeshRenderer>();
            s.fill.sharedMaterial = s.ring.sharedMaterial;
            s.fill.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s.fill.receiveShadows = false;
            var edgeGo = new GameObject("Edge");
            edgeGo.transform.SetParent(s.go.transform, false);
            edgeGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            edgeGo.transform.localPosition = Vector3.up * 0.01f;
            edgeGo.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            s.edge = edgeGo.AddComponent<MeshRenderer>();
            s.edge.sharedMaterial = s.ring.sharedMaterial;
            s.edge.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s.edge.receiveShadows = false;
            s.edge.enabled = false;
            var lineGo = new GameObject("Line");
            lineGo.transform.SetParent(s.go.transform, false);
            s.line = lineGo.AddComponent<LineRenderer>();
            s.line.sharedMaterial = LineMat;
            s.line.positionCount = 2;
            s.line.useWorldSpace = true;
            s.line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s.line.receiveShadows = false;
        }
        s.pos = at;
        s.age = 0f;
        s.erupt = type == 1;
        s.bolt = type == 2;
        s.done = false;
        s.meteorSent = false;
        s.chained = false;
        s.type = type;
        // 눈보라 안개 속(겹친 유성 원): 안개를 받지 않는 재질로 바꿔 짙은 안개·눈발 너머에서도 원이 보이게 (HazardFx.cs)
        bool fogFree = BlizzardActive;
        if (fogFree != s.fogFree || s.ring.sharedMaterial == null)
        {
            Material m = fogFree ? HazardRingFogFreeMat(s.baseMat) : null;
            if (m == null) { m = s.baseMat; fogFree = false; }
            s.ring.sharedMaterial = m;
            s.fill.sharedMaterial = m;
            s.edge.sharedMaterial = m;
            s.fogFree = fogFree;
        }
        s.warn = StrikeWarnNow(type);
        s.radius = StrikeRadiusNow(type);
        if (s.edge != null) s.edge.enabled = false;
        s.go.transform.position = at + Vector3.up * 0.08f;
        s.line.enabled = false;
        s.go.SetActive(true);
        hazardStrikes.Add(s);
        // 원이 생기는 순간 그 자리에서 3D 위치 소리: 시야 밖 원도 어느 쪽인지 귀로 안다.
        // 유성은 낙하음(meteor_whistle)을 이때 낸다 (예전에는 떨어지기 1.1초 전이라 원을 보고 피할 시간과 어긋났다)
        if (type == 0) HazardSfx3D("meteor_whistle", at, 1f);
        else if (type == 2) HazardSfx3D("scan_cooldown", at, 0.8f);
        else HazardSfx3D(CrackWarnId, at, 0.75f, 0.82f);   // 균열: 낮게 깐 짧은 경고음 (예전 rock_impact_b 충돌음은 '이미 터진' 소리로 들렸다)
    }

    void RetireStrike(int i)
    {
        var s = hazardStrikes[i];
        hazardStrikes.RemoveAt(i);
        if (s.go == null) return;
        s.go.SetActive(false);
        hazardPool.Push(s);
    }

    void UpdateStrikes(float dt, bool safe)
    {
        for (int i = hazardStrikes.Count - 1; i >= 0; i--)
        {
            var s = hazardStrikes[i];
            s.age += dt;
            Color hot = s.erupt ? new Color(1f, 0.45f, 0.1f) : s.bolt ? new Color(0.4f, 0.7f, 1f) : new Color(1f, 0.15f, 0.1f);
            if (s.fogFree) hot *= HazardFogFreeBoost;   // 안개를 받지 않는 재질은 2배 밝기 셰이더가 아니라 더 밝게 준다

            if (!s.done)
            {
                // 경고 단계: 바깥 고리는 처음부터 실제 판정 크기, 안쪽 원이 0.15 → 1.0으로 고르게 차올라 남은 시간을 보여 준다.
                // 고리는 깜빡이며 밝아지고(1.2 → 2.8), 마지막 0.3초는 12Hz로 빠르게 점멸
                float k = Mathf.Clamp01(s.age / s.warn);
                float left = s.warn - s.age;
                float blink = left < 0.3f ? (Mathf.Repeat(s.age * 12f, 1f) < 0.5f ? 1f : 0.35f) : 0.7f + 0.3f * Mathf.Sin(s.age * (6f + 10f * k));
                float bright = (1.2f + 1.6f * k * k) * blink;
                SetStrikeRing(s, s.radius, hot * bright, 1f);
                SetStrikeFill(s, s.radius * (0.15f + 0.85f * k), hot * (0.8f + 1.2f * k), 0.35f + 0.4f * k);
                // 갈림길 '회피 반응': 이 옅은 바깥 원 안(판정 원 밖)에서 피하면 화물 보너스
                bool edgeOn = state.ForkIs(Balance.ForkHazard, 1);
                if (edgeOn) SetStrikeEdge(s, s.radius * Balance.ForkDodgeEdgeMul, new Color(0.6f, 1f, 0.85f) * 0.9f, 0.28f + 0.1f * k);
                else if (s.edge != null && s.edge.enabled) s.edge.enabled = false;

                // 유성: 실제 바위에 불덩이를 입힌 운석이 하늘에서 떨어져 경고 원이 끝나는 순간 닿는다 (HazardFx.cs)
                if (!s.erupt && !s.bolt && !s.meteorSent && s.age >= s.warn - MeteorFallTime)
                {
                    s.meteorSent = true;
                    SpawnMeteor(s.pos, s.warn - s.age);
                }
                if (s.erupt) EruptWarnEmbers(s.pos, k, s.radius);   // 분출 직전 균열에서 열기 불티

                if (s.age < s.warn) continue;
                s.done = true;
                s.age = 0f;
                if (s.edge != null) s.edge.enabled = false;
                if (s.bolt) SpawnLightning(s.pos);   // 경고 원에 번개가 떨어진다 (HazardFx.cs)
                StrikeImpact(s, safe);
                if (s.erupt) SpawnLavaFountain(s.pos, s.radius);   // 용암 분수 + 튀는 용암 방울 (HazardFx.cs)
                if (!s.chained && !safe && hazardT > 0f && Random.value < Balance.HazardRunChainChance[HazardRunIdx]) SpawnChainStrike(s);
                continue;
            }

            // 잔상: 원이 퍼지며 사라지고, 분출은 불기둥이 솟았다 꺼진다 (용암 분수 그림이 없을 때만 예전 선 기둥)
            float t = Mathf.Clamp01(s.age / HazardAfterglow);
            // 분출은 원이 퍼지지 않고 그 자리에서 식으며 꺼진다 (퍼지는 고리가 용암 위에 겹쳐 보였다)
            if (s.erupt) SetStrikeRing(s, s.radius, hot * 1.3f, (1f - t) * (1f - t));
            else SetStrikeRing(s, s.radius * (1f + 0.5f * t), hot * 2.2f, 1f - t);
            SetStrikeFill(s, 0f, hot, 0f);
            if (s.erupt && VfxAdditiveMat(FxLavaFountainTex, null) == null)
            {
                s.line.enabled = true;
                s.line.SetPosition(0, s.pos);
                s.line.SetPosition(1, s.pos + Vector3.up * (9f * Mathf.Sin(Mathf.Min(1f, t * 1.6f) * Mathf.PI * 0.5f)));
                s.line.startWidth = 1.8f * (1f - t);
                s.line.endWidth = 0.4f * (1f - t);
                s.line.startColor = new Color(1f, 0.55f, 0.12f, 1f - t);
                s.line.endColor = new Color(1f, 0.85f, 0.3f, 0f);
            }
            else s.line.enabled = false;
            if (t >= 1f) RetireStrike(i);
        }
    }

    MaterialPropertyBlock strikeFillMpb;   // 처음 쓸 때 만든다 (MonoBehaviour 필드 초기화에서 만들면 유니티가 막는다)
    void SetStrikeFill(HazardStrike s, float r, Color c, float alpha)
    {
        if (s.fill == null) return;
        s.fill.enabled = alpha > 0.001f && r > 0.01f;
        if (!s.fill.enabled) return;
        s.fill.transform.localScale = new Vector3(2f * r, 2f * r, 1f);
        if (strikeFillMpb == null) strikeFillMpb = new MaterialPropertyBlock();
        var tint = new Color(c.r, c.g, c.b, alpha);
        strikeFillMpb.SetColor("_TintColor", tint);
        strikeFillMpb.SetColor("_Color", tint);
        s.fill.SetPropertyBlock(strikeFillMpb);
    }

    void SetStrikeEdge(HazardStrike s, float r, Color c, float alpha)
    {
        if (s.edge == null) return;
        if (!s.edge.enabled) s.edge.enabled = true;
        s.edge.transform.localScale = new Vector3(2f * r, 2f * r, 1f);
        if (strikeFillMpb == null) strikeFillMpb = new MaterialPropertyBlock();
        var tint = new Color(c.r, c.g, c.b, alpha);
        strikeFillMpb.SetColor("_TintColor", tint);
        strikeFillMpb.SetColor("_Color", tint);
        s.edge.SetPropertyBlock(strikeFillMpb);
    }

    void SetStrikeRing(HazardStrike s, float r, Color c, float alpha)
    {
        s.ring.transform.localScale = new Vector3(2f * r, 2f * r, 1f);
        var tint = new Color(c.r, c.g, c.b, alpha);
        s.mpb.SetColor("_TintColor", tint);
        s.mpb.SetColor("_Color", tint);
        s.ring.SetPropertyBlock(s.mpb);
    }

    // 충돌·분출 순간: 범위 안에 있으면 화물을 잃는다
    void StrikeImpact(HazardStrike s, bool safe)
    {
        float d = Dist(probe.position, s.pos);
        if (!s.erupt) SpawnPing(s.pos, s.radius * 1.6f);   // 분출은 하늘색 스캔 고리 대신 용암 분수·연기가 터짐을 보여 준다 (LavaFx3D)
        if (d < 30f)
        {
            float vol = Mathf.Lerp(0.8f, 0.15f, d / 30f);
            if (s.erupt) HazardSfx("erupt_roar", "land", vol, 0.8f);
            else if (s.bolt) HazardSfx("thunder", "land", vol, 0.5f);
            else HazardSfx("meteor_boom", "land", vol, 0.5f);
        }
        if (d < 12f) shakeT = Mathf.Max(shakeT, Mathf.Lerp(0.3f, 0.1f, d / 12f));

        // 갈림길 '회피 반응': 원 가장자리 바로 밖에서 피하면 화물을 조금 더 얻는다.
        // 재해 한 번에 ForkDodgeMaxPerHazard번까지, 비율 합이 그 원에 맞았을 때 잃는 비율을 넘지 않는다 (피하기만 해서 버는 재해가 되지 않게)
        double hitFrac = s.erupt ? Balance.EruptCargoLoss : s.bolt ? Balance.BoltCargoLoss : Balance.MeteorCargoLoss;
        double dodgeFrac = System.Math.Min(Balance.ForkDodgeGain, hitFrac - dodgeFracSum);
        if (!safe && d > s.radius && d <= s.radius * Balance.ForkDodgeEdgeMul && state.ForkIs(Balance.ForkHazard, 1) && Time.time >= dodgeCd
            && dodgeCount < Balance.ForkDodgeMaxPerHazard && dodgeFrac > 0.004)
        {
            dodgeCd = Time.time + Balance.ForkDodgeCooldown;
            dodgeCount++;
            dodgeFracSum += dodgeFrac;
            double got = state.GainCargo(dodgeFrac);
            if (got > 0)
            {
                Sfx.Play("collect", 0.7f);
                HbUiKit.HbWorldFx.FloatText(probe.position + Vector3.up * 1.6f, "회피 +" + Balance.Format(got), new Color(0.6f, 1f, 0.85f), 30);
            }
        }
        if (safe || d > s.radius || hazardHitCooldown > 0f) return;
        hazardHitCooldown = Balance.HazardHitCooldown;
        double loss = (s.erupt ? Balance.EruptCargoLoss : s.bolt ? Balance.BoltCargoLoss : Balance.MeteorCargoLoss)
                      * (state.ForkIs(Balance.ForkHazard, 2) ? Balance.ForkShieldLossMul : 1);   // 갈림길 '방호막'
        double lost = state.LoseCargo(loss);
        if (s.erupt)
        {
            // 분출에 밀려난다: 균열 바깥쪽으로 튕기며 살짝 뜬다
            Vector3 away = probe.position - s.pos;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -Forward;
            probeVel = away.normalized * Balance.EruptKnockback;
            if (probeJumpY <= 0f) probeJumpVel = ProbeJumpSpeed * 0.8f;
        }
        HazardHitFx(s.erupt);   // 맞았다는 느낌: 짧은 흔들림 + 화면 테두리가 붉게 번쩍임
        Sfx.Play("fail");
        string what = s.erupt ? "분출에 휩쓸렸습니다" : s.bolt ? "번개에 맞았습니다" : "유성에 맞았습니다";
        ShowFeedback(lost > 0 ? what + ": 화물 -" + Balance.Format(lost)
            : state.LastLossShielded ? what + " (유물 '" + Balance.RelicNames[Balance.RelicAegis] + "'가 화물을 지켰어요 · 남은 " + Mathf.Max(0, Balance.RelicAegisHits - state.Data.relicUses) + "번)"   // 메타: 유물 방호 부표
            : what + " (화물이 없어 잃은 것은 없습니다)");
        if (lost > 0 || state.LastLossShielded) state.Save();
    }

    // 재해에 맞은 순간의 화면 반응: 작은 흔들림, 테두리가 붉게 번쩍였다가 0.7초에 걸쳐 빠진다, 아주 옅은 붉은 섬광.
    // 분출(밀려남)은 유성보다 조금 세게
    static readonly Color HazardHitRed = new Color(0.85f, 0.05f, 0.03f, 1f);

    void HazardHitFx(bool strong)
    {
        shakeT = Mathf.Max(shakeT, strong ? 0.22f : 0.16f);   // 1인칭 카메라 흔들림 (UpdateCamera)
        // (제미나이 검수: 피격 테두리·흔들림이 거의 느껴지지 않았다 → 테두리 0.65까지, 0.4초에 빠지고, 흔들림 0.25초·진폭 0.18)
        HbUiKit.HbScreenFx.Shake(strong ? 0.18f : 0.13f, 0.25f);
        HbUiKit.HbScreenFx.Vignette(strong ? 0.65f : 0.5f, 0.05f, HazardHitRed);
        HbUiKit.HbTween.Delay(0.12f, () => HbUiKit.HbScreenFx.Vignette(0f, 0.4f, HazardHitRed));
        HbUiKit.HbScreenFx.Flash(HazardHitRed, 0.15f, strong ? 0.07f : 0.05f);   // 아주 옅게: 가운데 시야는 그대로
    }

    // ---------- 재해 전용 소리 ----------
    // 연출·사운드 담당이 만든 파일(Audio/sfx/<id>.wav)이 있으면 그것을, 없으면 예전에 빌려 쓰던 소리(fallback, null이면 조용히)를 낸다.
    // Sfx.Play는 파일도 합성음도 없는 이름이면 조용히 넘어가므로, 파일이 있는지 한 번만 보고 기억해 둔다
    static readonly Dictionary<string, bool> hazardSfxHas = new Dictionary<string, bool>();
    static readonly Dictionary<string, float> hazardSfxLast = new Dictionary<string, float>();

    // 화면 검수 캡처(-uishots, 개발 빌드)는 재해를 25초마다 억지로 일으킨다. 그 창이 플레이 중인 게임 옆에서 함께 돌면
    // 사이렌이 계속 들려 '얼음 행성에서 알람이 계속 온다'로 보였다 (2026-12-15 game_log: 두 프로세스가 같은 로그에 섞여 적힘).
    // 로그에는 행성 이름과 [캡처] 표시를 붙여 두 실행의 기록을 구분한다 (캡처도 소리는 낸다: 사용자 결정 2026-12-15)
    static int hazardCaptureRun = -1;
    static bool HazardCaptureRun
    {
        get { if (hazardCaptureRun < 0) hazardCaptureRun = UiShotsRequested() ? 1 : 0; return hazardCaptureRun == 1; }
    }
    public static string HazardLogLine(string what, string planet, bool capture)
        => (capture ? "[캡처] " : "") + what + " (" + (planet ?? "?") + ")";

    // 작은 경고(사이렌·시작음)가 날 때 왼쪽 재해 줄을 느리게 반짝인다. 흔들림·번쩍임을 끈 설정이면 반짝임 없이 색만 바꾼다
    void HazardLinePulse(int times)
    {
        HbHud.PulseHazard(times, Balance.HazardLinePulsePeriod, HbShakeOff);
    }

    // minGap: 같은 소리를 이 간격(초) 안에 다시 내지 않는다 (3~4초짜리 파일이 겹쳐 소리 풀을 다 차지하지 않게)
    static void HazardSfx(string id, string fallback, float vol = 1f, float minGap = 0f)
    {
        if (minGap > 0f)
        {
            float now = Time.unscaledTime;
            if (hazardSfxLast.TryGetValue(id, out float last) && now - last < minGap && now >= last) return;
            hazardSfxLast[id] = now;
        }
        if (!hazardSfxHas.TryGetValue(id, out bool has))
        {
            has = SfxFile.TryLoad(id, out _);
            hazardSfxHas[id] = has;
        }
        if (has) Sfx.Play(id, vol);
        else if (fallback != null) Sfx.Play(fallback, vol);
    }

    // ---------- 재해 매장지 (서리 매장지·희귀 매장지) ----------
    // 재해가 시작될 때 탐사선에서 10~35m(기지 안전 구역 밖)의 광물을 골라 드러내고, 안개를 무시하는 빛 기둥을 세운다.
    // 재해 동안(+끝난 뒤 HazardBonusGrace초) 그 광물을 다 캐면 채굴량에 배율만큼 보너스가 붙는다 (화물칸 한도까지).
    // Harvest(GameManager.cs)를 건드리지 않고, 광물이 매장지 목록에서 빠지는 순간(다 캠)을 보고 보너스를 더한다
    class HazardBonus
    {
        public Deposit d;
        public LineRenderer pillar;
        public bool rare;
        public double lastAmount;   // 지난 프레임에 이 광물을 다 캤다면 나왔을 양
        public Text label;          // 기둥 위 이름표 (화면 글, UpdateHazardBonusLabels)
        public int labelKey = int.MinValue;
    }
    readonly List<HazardBonus> hazardBonuses = new List<HazardBonus>();
    float hazardBonusUntil = -1f;
    int frostSpawned, frostTaken;   // 이번 재해의 재해 매장지 수와 다 캔 수 (도전 과제 '재해 매장지 사냥꾼', 예전 '서리 사냥꾼', Achievements.cs)
    Color FrostPillar => Balance.HazardBonusColors[HazardKind];   // 재해 매장지 기둥 색 (행성 테마: 운석 주황·서리 푸른·충전 보라·분출 붉은)
    static readonly Color RarePillar = new Color(1f, 0.8f, 0.3f);

    bool HazardBonusHas(Deposit d)
    {
        for (int i = 0; i < hazardBonuses.Count; i++) if (hazardBonuses[i].d == d) return true;
        return false;
    }

    // 만든 수를 돌려준다
    int SpawnHazardBonuses(int count, bool rare, float maxDist)
    {
        if (count <= 0 || probe == null) return 0;
        int made = 0;
        for (int n = 0; n < count; n++)
        {
            Deposit pick = null;
            int seen = 0;
            foreach (var d in deposits)
            {
                if (d == null || d.t == null || d.remain > 0 || HazardBonusHas(d)) continue;
                float dd = Dist(probe.position, d.pos);
                if (dd < Balance.HazardBonusMinDist || dd > maxDist) continue;
                if (Dist(d.pos, BaseOrigin) <= BaseReach + HazardSafeMargin) continue;
                if (InStrikeCircle(d.pos)) continue;   // 지금 떠 있는 재해 원(위험 구역) 안의 광물은 고르지 않는다
                seen++;
                if (Random.Range(0, seen) == 0) pick = d;   // 고르게 하나
            }
            if (pick == null) break;
            AddHazardBonus(pick, rare);
            made++;
        }
        return made;
    }

    void AddHazardBonus(Deposit d, bool rare)
    {
        if (!d.scanned)
        {
            // 스캔하지 않은 광물이면 스캔으로 찾은 것처럼 드러낸다 (방전 폭풍 중 스캐너가 먹통이어도)
            d.scanned = true;
            d.revealT = 0f;
            d.shownAt = Time.time;
            state.MarkScanned(d.index);
            d.beamAge = 0f;
            d.beamSettled = false;
            ShowDeposit(d, true);
            if (hazardBeamsHidden)
            {
                if (d.beam != null) d.beam.enabled = false;
                if (d.core != null) d.core.enabled = false;
            }
        }
        SpawnPing(d.pos, 2.2f);
        if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
        var go = new GameObject(rare ? "RarePillar" : "FrostPillar");
        go.transform.SetParent(hazardRoot, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.sharedMaterial = SkyFxMat(true) ?? BeamMat;   // 안개를 받지 않는 재질: 눈보라 안개를 뚫고 보인다
        lr.textureMode = LineTextureMode.Stretch;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        // 부드러운 점 그림을 길게 늘인 줄: 가운데(가장 밝은 곳)가 광물 자리에 오도록 땅 아래까지 늘인다 (땅 아래는 지형에 가려진다)
        lr.SetPosition(0, d.pos + Vector3.down * 28f);
        lr.SetPosition(1, d.pos + Vector3.up * 28f);
        hazardBonuses.Add(new HazardBonus { d = d, pillar = lr, rare = rare, lastAmount = d.remain > 0 ? d.remain : state.DepositAmount });
        hazardBonusUntil = -1f;
    }

    // 왼쪽 재해 줄(작은 줄)·경고 띠 첫 줄에 남은 재해 매장지 수를 붙인다. 바뀔 때만 글을 새로 만든다
    void UpdateBonusTip(int kind)
    {
        if (frostSpawned <= 0) return;
        int left = 0;
        foreach (var b in hazardBonuses) if (!b.rare) left++;
        if (left == bonusTipLeft) return;
        bonusTipLeft = left;
        string count = Balance.HazardBonusCountText(kind, left, frostSpawned);
        hazardTipNow = string.IsNullOrEmpty(hazardTipBase) ? count : count + " · " + hazardTipBase;
        bannerKey = int.MinValue;
    }

    // 기둥 위 이름표: 화면 글 (안개·시야 밖과 상관없이 읽힌다). 멀면 '서리 매장지 24m', 가까우면 '서리 매장지 · 채굴량 ×2 · 재해가 끝나면 사라짐'
    readonly Vector3[] labelCorners = new Vector3[4];
    void UpdateHazardBonusLabels(int kind)
    {
        if (cam == null || hazardArrowParent == null) return;
        var parent = hazardArrowParent as RectTransform;
        if (parent == null) return;
        var canvas = parent.GetComponentInParent<Canvas>();
        Camera uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        bool showAll = hazardArrowParent.gameObject.activeInHierarchy;
        for (int i = 0; i < hazardBonuses.Count; i++)
        {
            var b = hazardBonuses[i];
            if (b.d == null) continue;
            if (b.label == null)
            {
                b.label = MakeText(hazardArrowParent, HbUiKit.HbTheme.Px(24), TextAnchor.MiddleCenter);
                b.label.raycastTarget = false;
                b.label.horizontalOverflow = HorizontalWrapMode.Overflow;
                b.label.verticalOverflow = VerticalWrapMode.Overflow;
                b.label.rectTransform.sizeDelta = new Vector2(600f, 40f);
                b.label.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
                b.label.color = b.rare ? RarePillar : FrostPillar;
            }
            Vector3 at = b.d.pos + Vector3.up * 3.2f;
            Vector3 sp = cam.WorldToScreenPoint(at);
            bool vis = showAll && sp.z > 0.5f;
            if (b.label.gameObject.activeSelf != vis) b.label.gameObject.SetActive(vis);
            if (!vis) continue;
            int m = Mathf.RoundToInt(Dist(probe.position, b.d.pos));
            bool near = m <= Balance.HazardBonusLabelNear;
            int key = near ? -1 : m;
            if (b.labelKey != key || b.label.text.Length == 0)
            {
                b.labelKey = key;
                b.label.text = Balance.HazardBonusLabel(kind, b.rare, near, m);
            }
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, sp, uiCam, out var lp))
                b.label.rectTransform.anchoredPosition = lp - parent.rect.center;
        }
    }

    bool InStrikeCircle(Vector3 p)
    {
        for (int i = 0; i < hazardStrikes.Count; i++)
        {
            var st = hazardStrikes[i];
            if (!st.done && Dist(p, st.pos) <= st.radius + 0.5f) return true;
        }
        return false;
    }

    void ClearHazardBonuses()
    {
        foreach (var b in hazardBonuses)
        {
            if (b.pillar != null) Destroy(b.pillar.gameObject);
            if (b.label != null) Destroy(b.label.gameObject);
        }
        hazardBonuses.Clear();
        hazardBonusUntil = -1f;
    }

    void UpdateHazardBonuses()
    {
        if (hazardBonuses.Count == 0) return;
        // 재해가 끝나고 유예 시간이 지나면 거둔다
        bool ending = hazardPhase == HazardPhase.Idle || hazardPhase == HazardPhase.Grace;
        if (ending && (hazardBonusUntil < 0f || Time.time >= hazardBonusUntil))
        {
            // 캐지 못한 재해 매장지가 시간이 다 되어 사라진다: 왜 없어졌는지 알린다 (이륙·행성 이동은 ResetHazard가 조용히 치운다)
            bool left = false;
            foreach (var b in hazardBonuses) if (!b.rare && deposits.Contains(b.d)) left = true;
            if (left) ShowFeedback(Balance.HazardBonusGone(HazardKind));
            ClearHazardBonuses();
            return;
        }
        float fade = ending ? Mathf.Clamp01((hazardBonusUntil - Time.time) / Balance.HazardBonusGrace) : 1f;
        UpdateHazardBonusLabels(HazardKind);   // 기둥 위 이름표 (재해가 끝난 뒤 유예 동안에도 따라간다)
        Vector3 cp = cam != null ? cam.transform.position : (probe != null ? probe.position : Vector3.zero);

        for (int i = hazardBonuses.Count - 1; i >= 0; i--)
        {
            var b = hazardBonuses[i];
            if (!deposits.Contains(b.d))
            {
                // 다 캤다: 채굴량에 보너스를 더한다
                double mul = b.rare ? Balance.HazardRareYieldMul : Balance.HazardBonusYieldMul;
                double room = System.Math.Floor(state.CargoCap - state.CargoTotal);
                double add = System.Math.Min(System.Math.Max(0, room), System.Math.Round(b.lastAmount * (mul - 1)));
                string label = b.rare ? Balance.HazardRareName : Balance.HazardBonusNames[HazardKind];
                if (add >= 1)
                {
                    state.AddCargo(Mathf.Clamp(b.d.ore, 0, Balance.OreName.Length - 1), add);
                    SaveSoon();
                    Sfx.Play("collect", 0.8f);
                    HbUiKit.HbWorldFx.FloatText(b.d.pos + Vector3.up * 2.2f, label + " +" + Balance.Format(add), b.rare ? RarePillar : FrostPillar, 30);
                }
                else ShowFeedback("화물칸이 가득 차 " + label + " 보너스를 받지 못했습니다");
                // 도전 과제 '재해 매장지 사냥꾼'(id frost_hunter 그대로): 재해 매장지가 2개 이상일 때, 재해가 끝나기 전에(유예 제외) 모두 캐고 보너스를 실제로 받았다
                if (!b.rare && add >= 1 && hazardPhase == HazardPhase.Active && hazardT > 0f && frostSpawned >= 2 && ++frostTaken >= frostSpawned)
                    HbUiKit.HbAchievements.Unlock(AchFrost);
                if (b.pillar != null) Destroy(b.pillar.gameObject);
                if (b.label != null) Destroy(b.label.gameObject);
                hazardBonuses.RemoveAt(i);
                continue;
            }
            b.lastAmount = b.d.remain > 0 ? b.d.remain : state.DepositAmount;
            if (b.pillar == null) continue;
            // 숨 쉬듯 밝아졌다 어두워진다. 바로 곁에서는 화면을 하얗게 덮지 않게 옅게
            float near = Mathf.InverseLerp(2f, 9f, Vector3.Distance(cp, b.d.pos));
            float a = (0.55f + 0.25f * Mathf.Sin(Time.time * 3f + i)) * fade * Mathf.Lerp(0.15f, 1f, near);
            Color c = b.rare ? RarePillar : FrostPillar;
            var col = new Color(c.r, c.g, c.b, a);
            b.pillar.startColor = col;
            b.pillar.endColor = col;
            b.pillar.widthMultiplier = b.rare ? 2.2f : 1.8f;
        }
    }

    // ---------- 경고 원 자리의 3D 위치 소리 ----------
    // Sfx에는 3D 재생 함수가 없어 재해 쪽에 작은 소리 풀을 둔다. 파일은 Sfx와 같은 Audio/sfx/<id>.wav (SfxFile).
    // 전체 소리 크기 설정은 AudioListener.volume이라 여기에도 그대로 걸린다
    const int HazardAudioPoolSize = 4;
    AudioSource[] hazardAudio;
    int hazardAudioNext;
    static readonly Dictionary<string, AudioClip> hazardClip3D = new Dictionary<string, AudioClip>();

    // 용암 균열 경고음: 재해 경고 사이렌(hazard_warn, 2.2초)의 앞 0.7초만 잘라 끝을 줄인 것. 1~1.5초마다 생기는 균열마다 2초짜리가 겹치지 않게
    const string CrackWarnId = "hazard_warn#crack";
    const float CrackWarnLen = 0.7f;

    void HazardSfx3D(string id, Vector3 at, float vol, float pitch = 1f)
    {
        if (Application.isBatchMode) return;
        if (!hazardClip3D.TryGetValue(id, out var clip))
        {
            int cut = id.IndexOf('#');
            SfxFile.TryLoad(cut >= 0 ? id.Substring(0, cut) : id, out clip);
            if (clip != null && id == CrackWarnId) clip = TrimClip(clip, CrackWarnLen, id);
            hazardClip3D[id] = clip;
        }
        if (clip == null) return;
        if (hazardAudio == null)
        {
            if (hazardRoot == null) hazardRoot = new GameObject("HazardFx").transform;
            hazardAudio = new AudioSource[HazardAudioPoolSize];
            for (int i = 0; i < HazardAudioPoolSize; i++)
            {
                var go = new GameObject("HazardAudio3D");
                go.transform.SetParent(hazardRoot, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1f;              // 완전 3D: 좌우·앞뒤가 들린다
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 4f;
                src.maxDistance = 45f;
                src.dopplerLevel = 0f;
                src.spread = 40f;
                hazardAudio[i] = src;
            }
        }
        var s = hazardAudio[hazardAudioNext];
        hazardAudioNext = (hazardAudioNext + 1) % HazardAudioPoolSize;
        if (s == null) return;
        s.transform.position = at + Vector3.up;
        s.clip = clip;
        s.volume = Mathf.Clamp01(vol * 0.55f * Sfx.Master);
        s.pitch = pitch * Random.Range(0.96f, 1.04f);
        s.Play();
    }

    // 소리 앞부분만 잘라 끝을 0.15초 동안 줄인다 (SfxFile이 PCM으로 만든 클립이라 GetData가 된다. 실패하면 원본 그대로)
    static AudioClip TrimClip(AudioClip src, float seconds, string name)
    {
        int ch = Mathf.Max(1, src.channels);
        int frames = Mathf.Min(src.samples, Mathf.RoundToInt(seconds * src.frequency));
        if (frames <= 0 || frames >= src.samples) return src;
        var data = new float[frames * ch];
        if (!src.GetData(data, 0)) return src;
        int fade = Mathf.Min(frames, Mathf.RoundToInt(0.15f * src.frequency));
        for (int f = frames - fade; f < frames; f++)
        {
            float g = (float)(frames - f) / fade;
            for (int c = 0; c < ch; c++) data[f * ch + c] *= g;
        }
        var clip = AudioClip.Create(name, frames, ch, src.frequency, false);
        clip.SetData(data, 0);
        return clip;
    }

    // ---------- 시야 밖 경고 원 → 화면 가장자리 화살표 ----------
    // 원이 화면 밖(뒤·옆·발밑)에 생기면 화면 가운데를 둘러싼 타원 위에 원 쪽을 가리키는 화살표를 띄운다.
    // 원 색(유성 붉은색·분출 주황·번개 푸른색)을 따르고, 떨어질 때가 가까울수록 커지고 빠르게 깜빡인다
    const int HazardArrowMax = 4;
    // 화면 가운데에서 화살표 타원까지 (캔버스 단위, 1920×1080). 세로 330이면 아래 화살표가 노바 패널·스캔 안내(화면 위에서 870~920)에 닿아
    // 250으로 줄였다: 아래 화살표 끝이 위에서 약 805까지, 위 화살표는 경고 띠(위에서 166~270) 바로 아래
    public static float HazardArrowRx = 600f, HazardArrowRy = 250f;
    public static float HazardArrowSize = 68f;
    Transform hazardArrowParent;
    readonly List<Image> hazardArrows = new List<Image>();

    void UpdateHazardArrows()
    {
        int used = 0;
        if (cam != null && hazardArrowParent != null && hazardArrowParent.gameObject.activeInHierarchy)
        {
            Vector3 f = cam.transform.forward; f.y = 0f;
            for (int i = hazardStrikes.Count - 1; i >= 0 && used < HazardArrowMax; i--)   // 새 원부터
            {
                var s = hazardStrikes[i];
                if (s.done) continue;
                Vector3 vp = cam.WorldToViewportPoint(s.pos);
                if (vp.z > 0f && vp.x > 0.04f && vp.x < 0.96f && vp.y > 0.04f && vp.y < 0.96f) continue;   // 보인다
                Vector2 dir;
                if (vp.z > 0f) dir = new Vector2(vp.x - 0.5f, vp.y - 0.5f);   // 앞쪽인데 화면 밖 (옆·발밑)
                else
                {
                    // 등 뒤: 수평 방향으로 (오른쪽 뒤 → 오른쪽 아래)
                    Vector3 d = s.pos - cam.transform.position; d.y = 0f;
                    float rel = Vector3.SignedAngle(f, d, Vector3.up) * Mathf.Deg2Rad;
                    dir = new Vector2(Mathf.Sin(rel), Mathf.Min(-0.35f, Mathf.Cos(rel)));
                }
                if (dir.sqrMagnitude < 1e-6f) dir = Vector2.down;
                float th = Mathf.Atan2(dir.y, dir.x);
                var img = HazardArrowAt(used++);
                if (img == null) break;
                float k = Mathf.Clamp01(s.age / Mathf.Max(0.01f, s.warn));
                float blink = 0.65f + 0.35f * Mathf.Sin(s.age * (8f + 14f * k));
                Color hot = s.erupt ? new Color(1f, 0.55f, 0.15f) : s.bolt ? new Color(0.45f, 0.75f, 1f) : new Color(1f, 0.25f, 0.18f);
                img.color = new Color(hot.r, hot.g, hot.b, Mathf.Clamp01(0.55f + 0.45f * blink));
                var rt = img.rectTransform;
                rt.anchoredPosition = new Vector2(Mathf.Cos(th) * HazardArrowRx, Mathf.Sin(th) * HazardArrowRy);
                rt.localEulerAngles = new Vector3(0f, 0f, th * Mathf.Rad2Deg);   // 그림의 +X(화살촉)가 바깥(원 쪽)을 향한다
                rt.localScale = Vector3.one * (1f + 0.3f * k);
            }
        }
        for (int i = used; i < hazardArrows.Count; i++)
            if (hazardArrows[i] != null && hazardArrows[i].gameObject.activeSelf) hazardArrows[i].gameObject.SetActive(false);
    }

    Image HazardArrowAt(int i)
    {
        while (hazardArrows.Count <= i)
        {
            var go = new GameObject("HazardArrow", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(hazardArrowParent, false);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            var sp = LoadSpriteCached("Art/VFX/fx_arrow_v3.png");
            img.sprite = sp;
            float aspect = sp != null && sp.rect.width > 0f ? sp.rect.height / sp.rect.width : 0.3f;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(HazardArrowSize, HazardArrowSize * aspect);
            go.SetActive(false);
            hazardArrows.Add(img);
        }
        var a = hazardArrows[i];
        if (a != null && !a.gameObject.activeSelf) a.gameObject.SetActive(true);
        return a;
    }

    void HideHazardArrows()
    {
        for (int i = 0; i < hazardArrows.Count; i++)
            if (hazardArrows[i] != null && hazardArrows[i].gameObject.activeSelf) hazardArrows[i].gameObject.SetActive(false);
    }
}
