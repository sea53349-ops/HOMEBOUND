using UnityEngine;
using HbUiKit;

// 새 UI 2단계(연출 연결)와 5단계(튜토리얼 카드·오프닝 충돌).
//  - 게임에서 일이 일어난 자리(채굴·스캔·제출·강화·건설·도착)가 여기의 Hb... 함수를 한 줄씩 부르고,
//    여기서 다리(HomeboundUiBridge)의 On... 함수로 넘긴다. 수치·세이브는 건드리지 않는다 (보여 주기만 한다).
//  - 예전 UI 분기는 2026-12-15에 지웠다 (원문: Backup_Code/옛UI_2026-12-15/).
//  - 시간을 멈추는 연출(HbScreenFx.HitStop)은 쓰지 않는다: 원본은 Time.timeScale 을 쓰지 않고 Time.deltaTime 으로
//    채굴·재해·시추·이동·페이드를 모두 돌린다. 타격마다 시간을 늦추면 그만큼 게임 진행이 느려진다.
public partial class GameManager
{
    // ---------- 조정 값 (숫자만 바꿔 다듬는다) ----------

    public static float HbBuildLookTurn = 0.45f;     // 기지 건설: 카메라가 기지 쪽으로 도는 시간(초)
    public static float HbBuildLookHold = 0.75f;     // 돌아본 채 머무는 시간(초). 합쳐 1.2초 동안 시점·이동 입력을 받지 않는다
    public static float HbBuildLookMinAngle = 25f;   // 이미 이 각도 안으로 기지를 보고 있으면 돌아보지 않는다
    public static float HbSparkTowardCam = 0.15f;    // 타격 불꽃이 나오는 자리를 카메라 쪽으로 당기는 거리(m)
    public static float HbDebrisNear = 6f;           // 이 거리 안에서 캘 때만 파편 수를 줄인다(m)
    public static float HbDebrisKeep = 0.5f;         // 가까울 때 남기는 파편 비율
    public static float HbDebrisCone = 40f;          // 파편이 퍼지는 원뿔 각도(도)
    public static float HbDebrisTilt = 0.8f;         // 원뿔을 카메라 반대쪽으로 기울이는 정도 (0 = 똑바로 위)
    public static float HbOpenFlashPeak = 0.9f;      // 오프닝 충돌: 흰 번쩍임 세기 (한 번뿐인 장면)
    public static float HbOpenFlashTime = 0.45f;
    public static float HbOpenShake = 0.45f;         // 오프닝 충돌: 흔들림 세기와 시간
    public static float HbOpenShakeTime = 0.7f;
    public static float HbOpenBlackTime = 0.5f;      // 충돌 뒤 화면이 검게 닫히는 시간
    public static float HbOpenWakeShake = 0.12f;     // 불시착 뒤 화면이 열릴 때의 여진

    // 채굴 타격 연출 배율: 다리(HomeboundUiBridge)의 기본값(MineShake·MineSquash·MineSparks)에 도구 세기(ToolPower)와 함께 곱한다.
    // 기본값은 덮어쓰지 않는다 (타격마다 잠깐 바꿔 부르고 곧바로 되돌린다). 낡은 곡괭이(ToolPower 1) = 예전 값 0.06 / 1.1 / 7
    public static float HbMineShakeMul = 1.2f;       // 흔들림 (기본 0.05 × 1.2 = 0.06)
    public static float HbMineSquashMul = 1.1f;      // 찌그러짐
    public static float HbMineSquashMax = 1.5f;
    public static float HbMineSparkMul = 1.4f;       // 화면 불꽃 수 (기본 5 × 1.4 = 7)

    const float HbSwingPeriod = 0.5f;                // 곡괭이가 한 번 내리치는 간격 (UpdatePickaxe와 같은 값)

    // ---------- 채굴 ----------

    Deposit hbDirectTarget;     // 지금 직접 캐고 있는 광물 (UpdateMining이 MineStep 동안만 넣는다)
    Deposit hbSquashDep;        // 타격으로 찌그러지는 중인 광물
    float hbSquashUntil;

    // 이 광물을 다 캐는 데 걸리는 시간(초). MineStep의 식과 같다
    float HbMineSeconds(Deposit t)
    {
        return state.MineTime * OreHardness[Mathf.Clamp(t.ore, 0, OreHardness.Length - 1)]
               * Balance.RunHardnessAt(state.Data.expedition);
    }

    // 원본 채굴에는 타격 횟수가 없다 (진행도가 연속으로 찬다). 0.5초마다 보이는 곡괭이 타격을 세어 "몇 번째 / 총 몇 번"을 만든다.
    // 총 횟수 = 캐는 동안 보이는 타격 수 + 1 이 아니라, 마지막 한 번을 '광물이 깨지는 순간'으로 친 값이다.
    int HbMineHitsTotal(Deposit t) => Mathf.Max(2, Mathf.CeilToInt(HbMineSeconds(t) / HbSwingPeriod));

    // 곡괭이가 광물에 맞은 순간 (UpdatePickaxe). 보이는 타격은 마지막 타격이 되지 않는다
    void HbMineHit(Deposit t)
    {
        int total = HbMineHitsTotal(t);
        int hit = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(t.progress) * HbMineSeconds(t) / HbSwingPeriod + 0.5f), 1, total - 1);
        Transform ore = t.revealT < 0f ? t.t : null;   // 솟아오르는 중인 광물은 크기를 건드리지 않는다
        if (ore != null) { hbSquashDep = t; hbSquashUntil = Time.unscaledTime + 0.14f; }
        // 좋은 도구일수록 흔들림·찌그러짐·불꽃이 세다 (낡은 곡괭이 = 기본값)
        HbMineHitScaled(ore, t.pos + Vector3.up * 0.5f, HbOreColor(t.ore), hit, total);
    }

    // 다리의 타격 연출을 도구 세기만큼 키워 부른다. 다리의 기본값은 부른 뒤 그대로 되돌린다
    void HbMineHitScaled(Transform ore, Vector3 pos, Color color, int hit, int total)
    {
        float pw = ToolPower;
        float shake0 = HomeboundUiBridge.MineShake, squash0 = HomeboundUiBridge.MineSquash;
        float break0 = HomeboundUiBridge.MineBreakShake;
        int sparks0 = HomeboundUiBridge.MineSparks;
        HomeboundUiBridge.MineShake = shake0 * HbMineShakeMul * pw;
        HomeboundUiBridge.MineBreakShake = break0 * HbMineShakeMul * pw;   // 마지막(깨지는) 타격도 같은 배율: 좋은 도구에서 마지막 타격이 일반 타격보다 약해지지 않게
        HomeboundUiBridge.MineSquash = Mathf.Min(HbMineSquashMax, squash0 * HbMineSquashMul * pw);
        HomeboundUiBridge.MineSparks = Mathf.RoundToInt(sparks0 * HbMineSparkMul * pw);
        try { HomeboundUiBridge.OnMineHit(ore, pos, color, hit, total); }
        finally
        {
            HomeboundUiBridge.MineShake = shake0;
            HomeboundUiBridge.MineBreakShake = break0;
            HomeboundUiBridge.MineSquash = squash0;
            HomeboundUiBridge.MineSparks = sparks0;
        }
    }

    static Color HbOreColor(int ore) => OreGlow[Mathf.Clamp(ore, 0, OreGlow.Length - 1)];

    // 찌그러지는 0.12초 동안은 MineStep이 광물 크기를 덮어쓰지 않는다 (끝나면 다시 진행도에 맞춘다)
    bool HbSquashing(Deposit t) => t == hbSquashDep && Time.unscaledTime < hbSquashUntil;

    // 광물을 다 캐서 화물에 담은 뒤 (Harvest). true면 원본의 "+N (화물)" 알림 카드를 띄우지 않는다
    bool HbHarvested(Deposit d, double amount)
    {
        bool direct = d == hbDirectTarget;
        if (direct)
        {
            int total = HbMineHitsTotal(d);
            HbMineHitScaled(null, d.pos, HbOreColor(d.ore), total, total);   // 마지막 타격 = 광물이 깨지는 순간
        }
        HomeboundUiBridge.OnOreMined(d.ore, amount, d.pos + Vector3.up * 0.5f, HbOreColor(d.ore), direct);
        return !HomeboundUiBridge.HarvestToast;
    }

    // 화물칸이 가득 차서 캐지 못할 때 (채굴 키를 누르고 있는 동안 매 프레임 온다: 다리가 간격을 둔다)
    void HbCargoBlocked()
    {
        HomeboundUiBridge.OnMineBlockedByCargo();
    }

    // ---------- 스캔 ----------

    // 이번 스캔 범위 안에서 스캔 전부터 보이던 광물 수 (스캔이 끝난 순간에 센다)
    int HbScanAlreadyVisible()
    {
        int near = 0;
        foreach (var d in deposits)
            if (d.scanned && Dist(scanOrigin, d.pos) <= scanRadiusMax) near++;
        return Mathf.Max(0, near - scanFound);
    }

    // ---------- 제출 · 드론 운반 ----------

    double[] hbWhBefore;
    float hbSubmitFill;

    void HbSubmitBegin()
    {
        var wh = state.Data.warehouse;
        if (hbWhBefore == null || hbWhBefore.Length != wh.Length) hbWhBefore = new double[wh.Length];
        System.Array.Copy(wh, hbWhBefore, wh.Length);
        hbSubmitFill = state.CargoCap > 0 ? (float)(state.CargoTotal / state.CargoCap) : 0f;
    }

    // fromPlayer: 기지에서 직접 제출(true) / 드론이 내려놓음(false)
    void HbSubmitEnd(bool fromPlayer)
    {
        if (hbWhBefore == null) return;
        var wh = state.Data.warehouse;
        var gains = new double[wh.Length];
        for (int k = 0; k < wh.Length && k < hbWhBefore.Length; k++) gains[k] = System.Math.Max(0, wh[k] - hbWhBefore[k]);
        HomeboundUiBridge.OnCargoSubmittedAll(gains, HbBaseFxPos(), fromPlayer && hbSubmitFill >= 0.9f);
    }

    // 기지 연출의 기준점: 기지 몸통 가운데쯤
    Vector3 HbBaseFxPos()
    {
        float h = BaseTierDiameter[ClampTier(state.VisualTier(planetIndex))] * 0.25f;
        return new Vector3(BaseOrigin.x, SurfaceY(BaseOrigin.x, BaseOrigin.z) + h, BaseOrigin.z);
    }

    // ---------- 강화 구매 ----------

    double hbBuyCost;
    int hbBuyOre, hbBuyUpperOre, hbUnlockMask;
    string hbUnlockNote;   // 모델이 바뀌는 순간에 띄울 "새 항로" 알림 (보상 고르기 창이 닫힌 뒤가 된다)

    void HbBuyBegin(int idx)
    {
        if (idx < 0 || idx >= Balance.Upgrades.Length) return;
        hbBuyCost = state.Cost(idx);
        hbBuyOre = state.CostOre(idx);
        hbBuyUpperOre = state.NeedsUpper(idx) ? state.UpperOre(idx) : -1;
        hbUnlockMask = 0;
        for (int p = 0; p < Balance.Planets.Length; p++) if (state.IsPlanetUnlocked(p)) hbUnlockMask |= 1 << p;
    }

    void HbBought(int idx)
    {
        HomeboundUiBridge.OnSpent(hbBuyOre, hbBuyCost);
        if (hbBuyUpperOre >= 0) HomeboundUiBridge.OnSpent(hbBuyUpperOre, Balance.UpperAmount);
        // 산 강화의 새 레벨이 기지 위로 튀어 오른다 (숫자가 오르는 손맛)
        HbWorldFx.Camera = cam;
        // 자리 이름 "upgrade": 연달아 사면 앞 글자를 지우고 새로 띄운다 (두 이름이 한 자리에 겹쳐 읽히지 않게).
        // 키트가 화면 위 HUD 띠 아래로 당겨 그린다 (기지 위 7m가 화면 위쪽이면 연료 막대와 겹치고 위 끝에서 잘렸다)
        HbWorldFx.FloatText(BaseOrigin + Vector3.up * 7f, Balance.Upgrades[idx].name + "  Lv " + state.Level((Balance.Up)idx), HbTheme.Gold, 36, "upgrade");
        if (idx != (int)Balance.Up.BaseEvolve) return;
        // 1회차의 첫 해금은 원본의 큰 안내 카드와 노바 대사가 알린다 (Tutorial.cs UpdateHopHint): 겹치지 않게 뺀다
        bool hopHintWillShow = state.Data.expedition == 1 && !state.Data.hopHintShown;
        for (int p = 0; p < Balance.Planets.Length; p++)
            if ((hbUnlockMask & (1 << p)) == 0 && state.IsPlanetUnlocked(p) && !hopHintWillShow) hbUnlockNote = Balance.Planets[p].name;
    }

    // 기지·탐사선 모델이 다음 단계로 바뀌는 순간 (UpdateBase). 원본의 축포·섬광·고리 위에 얹는다
    void HbEvolveSwapped()
    {
        HomeboundUiBridge.OnModelUpgraded(HbBaseFxPos());
        if (hbUnlockNote == null) return;
        ShowFeedback("새 항로: " + hbUnlockNote + "으로 가는 길이 열렸습니다");
        hbUnlockNote = null;
    }

    // ---------- 단계 달성 · 행성 도착 ----------

    void HbStageCleared(int from, int cur)
    {
        string next = cur >= 0 && cur < Balance.Stages.Length ? Balance.Stages[cur].title : null;
        HomeboundUiBridge.OnStageCleared(from + 1, next);
    }

    bool[] hbVisited;   // 이번에 게임을 켠 뒤로 내려 본 행성 (세이브에는 남기지 않는다)

    // 표시하지 않고 묻기만 한다 (이륙 장면 길이를 정할 때: 도착해서 HbFirstVisit이 표시한다)
    bool HbFirstVisitPeek(int p)
    {
        if (hbVisited == null || hbVisited.Length != Balance.Planets.Length) return true;
        return p >= 0 && p < hbVisited.Length && !hbVisited[p];
    }

    bool HbFirstVisit(int p)
    {
        if (hbVisited == null || hbVisited.Length != Balance.Planets.Length) HbVisitedReset();
        if (p < 0 || p >= hbVisited.Length) return false;
        bool first = !hbVisited[p];
        hbVisited[p] = true;
        return first;
    }

    void HbVisitedReset()
    {
        hbVisited = new bool[Balance.Planets.Length];
        hbVisited[0] = true;   // 불러오면 항상 첫 행성에서 시작한다
    }

    // 세이브를 불러왔거나 새 게임·새 회차를 시작했을 때 (HbGameLoaded)
    void HbStagingReset()
    {
        HbVisitedReset();
        HbLookCancel();
        hbUnlockNote = null;
        hbWhBefore = null;
        hbSquashDep = null;
        HbTutorial.Stop();   // 다른 세이브의 튜토리얼 카드가 남지 않게. 이어서 할 단계는 UpdateTutorial이 다시 띄운다
    }

    // ---------- 기지 건설: 카메라가 기지를 돌아본다 ----------

    float hbLookT = -1f;   // 진행 시간 (-1이면 하지 않는 중)
    float hbLookYaw0, hbLookPitch0, hbLookYaw1, hbLookPitch1;
    float hbLookDeadline;  // 실제 시간으로 이때가 지나면 무조건 끝낸다 (도중에 일시정지·이동으로 멈춰 있었던 경우)

    bool HbLookBusy => hbLookT >= 0f;

    void HbLookCancel() { hbLookT = -1f; }

    void HbBaseBuilt()
    {
        if (probe == null) return;
        Vector3 at = HbBaseFxPos();
        HomeboundUiBridge.OnBaseBuilt(at);
        HbLookAt(at);
    }

    // 카메라가 at 쪽을 돌아보게 한다 (돌리는 일은 HbLookTick). 이미 그쪽을 보고 있으면 돌지 않는다.
    // 기지 건설과 튜토리얼 끝에 세워 둔 탐사선을 돌아볼 때 함께 쓴다 (Tutorial.cs UpdateTutHomeGoal)
    void HbLookAt(Vector3 at)
    {
        if (probe == null) return;
        Vector3 to = at - (probe.position + Vector3.up * EyeHeight);
        if (to.sqrMagnitude < 0.01f) return;
        float yawTo = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        float pitchTo = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(to.normalized.y, -1f, 1f)) * Mathf.Rad2Deg, -80f, 80f);
        if (Mathf.Abs(Mathf.DeltaAngle(yaw, yawTo)) < HbBuildLookMinAngle) return;   // 이미 그쪽을 보고 있다
        hbLookYaw0 = yaw; hbLookPitch0 = pitch;
        hbLookYaw1 = yawTo; hbLookPitch1 = pitchTo;
        hbLookT = 0f;
        hbLookDeadline = Time.unscaledTime + HbBuildLookTurn + HbBuildLookHold + 0.5f;
    }

    // Look()이 맨 먼저 부른다. true면 이번 프레임의 시점 입력을 받지 않는다.
    // 강화 창이 열려도 끝까지 간다. 도중에 일시정지·보상 창·이동으로 멈춰 있었다면 돌아왔을 때 그 자리에서 그만둔다(실제 시간 기한).
    // 행성이 바뀌면(이동·불러오기) EnterPlanet도 그만두게 한다. 어느 길로도 정해진 시간 뒤에는 입력이 돌아온다.
    bool HbLookTick(float dt)
    {
        if (hbLookT < 0f) return false;
        if (Time.unscaledTime > hbLookDeadline) { hbLookT = -1f; return false; }
        hbLookT += dt;
        float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(hbLookT / Mathf.Max(0.01f, HbBuildLookTurn)));
        yaw = Mathf.Repeat(Mathf.LerpAngle(hbLookYaw0, hbLookYaw1, k), 360f);
        pitch = Mathf.Clamp(Mathf.Lerp(hbLookPitch0, hbLookPitch1, k), -80f, 80f);
        if (hbLookT >= HbBuildLookTurn + HbBuildLookHold) hbLookT = -1f;   // 끝: 시점은 기지를 본 채로 플레이어에게 돌려준다
        return true;
    }

    // ---------- 파편이 카메라를 덮지 않게 ----------

    // 타격 불꽃·부서진 조각·빛 조각을 내뿜기 직전에 부른다. 카메라 반대쪽 위로 기운 원뿔로 튀게 하고,
    // 가까이서 캘 때는 개수를 줄여 돌려준다. 예전 UI에서는 아무것도 바꾸지 않는다.
    int HbDebrisAim(ParticleSystem ps, Vector3 at, int count)
    {
        if (ps == null || cam == null) return count;
        Vector3 away = at - cam.transform.position;
        away.y = 0f;
        float dist = away.magnitude;
        away = dist > 0.01f ? away / dist : Vector3.forward;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = HbDebrisCone;
        shape.rotation = Vector3.zero;
        ps.transform.rotation = Quaternion.LookRotation((Vector3.up + away * HbDebrisTilt).normalized);
        return dist < HbDebrisNear ? Mathf.Max(1, Mathf.RoundToInt(count * HbDebrisKeep)) : count;
    }

    // ---------- 오프닝 추락 (Story.cs OpeningInner) ----------

    bool hbOpeningImpact;   // 이번 오프닝에서 충돌 장면까지 갔는가 (건너뛰면 false)

    // 충돌한 프레임에 한 번: 흰 번쩍임과 센 흔들림. 암전은 원본의 페이드(fadeImage) 하나로만 한다
    void HbOpeningImpact()
    {
        hbOpeningImpact = true;
        HbScreenFx.Flash(Color.white, HbOpenFlashTime, HbOpenFlashPeak);
        HbScreenFx.Shake(HbOpenShake, HbOpenShakeTime);
    }

    // 충돌 뒤 s초가 지났을 때의 페이드 색: 장면 위로 검은 막이 빠르게 닫힌다 (흰색→회색→검정으로 천천히 바뀌던 것을 대신한다)
    Color HbOpeningFade(float s)
    {
        return new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(s / Mathf.Max(0.01f, HbOpenBlackTime))));
    }

    // 오프닝이 끝나 행성 화면이 열리기 직전: 충돌까지 봤다면 화면이 밝아질 즈음 약한 여진
    void HbOpeningWake()
    {
        if (!hbOpeningImpact) return;
        hbOpeningImpact = false;
        HbTween.Delay(0.35f, () => HbScreenFx.Shake(HbOpenWakeShake, 0.8f));
    }

    // ---------- 튜토리얼 카드 (Tutorial.cs UpdateTutorial) ----------
    // 진행 상태의 기준은 세이브의 tutorialStep 그대로다 (칸마다 따로, 재해·회차 이월이 이 값을 본다).
    // 키트의 HbTutorial은 '보여 주는 카드'로만 쓴다: 단계 판정은 원본이 하고, 카드는 그 값을 따라간다.
    // 키트가 PlayerPrefs에 남기는 "끝냄" 기록은 쓰지 않는다 (항상 evenIfDone 으로 시작한다).

    bool hbTutCardDirty;   // 조작 키가 바뀌어 카드를 다시 그려야 한다

    HbTutorialStep[] HbTutSteps()
    {
        return new[]
        {
            new HbTutorialStep("move", MoveKeysLabel(), "걸어서 주변을 둘러보세요"),
            new HbTutorialStep("scan", KeyLabel(KeyScan, "E"), "스캔으로 주변 광물을 찾으세요"),
            new HbTutorialStep("mine", KeyLabel(KeyMine, "좌클릭"), "광물 가까이에서 길게 눌러 캐세요"),
            new HbTutorialStep("build", KeyLabel(KeyBuild, "B"), "착륙 지점에 기지를 세우세요 · 광석 " + Balance.BaseBuildCost + "개"),
            new HbTutorialStep("submit", KeyLabel(KeyInteract, "F"), "기지 앞에서 화물을 넣으세요"),
            new HbTutorialStep("upgrade", "Enter", "↑↓로 골라 강화를 하나 사세요"),
        };
    }

    // 탐사 화면에서 매 프레임. step = 세이브의 tutorialStep (TutorialDone이면 끝)
    void HbTutCardSync(int step)
    {
        if (step >= TutorialDone)
        {
            if (!HbTutorial.IsActive) return;
            // 마지막 단계를 막 끝냈다: 체크 표시를 보여 주고 카드가 스스로 닫힌다. 그 밖의 경우(예전 세이브 판별 등)는 바로 닫는다
            if (HbTutorial.Index >= HbTutorial.Count - 1) HbTutorial.Complete(HbTutorial.CurrentId);
            else HbTutorial.Stop();
            return;
        }
        if (!HbTutorial.IsActive || hbTutCardDirty || HbTutorial.Index > step)
        {
            hbTutCardDirty = false;
            HbTutorial.Caption = "튜토리얼";
            HbTutorial.SkipKey = KeyCode.T;                    // 원본의 건너뛰기 키 그대로. 실수로 넘기지 않게 1초 누르고 있어야 한다
            HbTutorial.SkipHold = 1f;
            HbTutorial.SkipText = "T 길게 눌러 건너뛰기";
            HbTutorial.FinishLine = null;                      // 대사는 원본의 노바 대사 큐가 맡는다 (TutorialNova, TutorialEndNova)
            HbTutorial.SkipLine = null;
            HbTutorial.SfxStep = HbSfx.Confirm;                // 강화 구매음(upgrade)과 헷갈리지 않게 짧은 확인음
            HbTutorial.Start(HbTutSteps(), HbTutCardFinished, true, step);
        }
        else if (HbTutorial.Index < step) HbTutorial.Complete(HbTutorial.CurrentId);   // 체크 표시 뒤 다음 단계로 (한 번에 한 단계씩 따라간다)
        // 마지막 단계(강화): 강화 창이 닫혀 있으면 창을 여는 법을 보여 준다. 예전에는 필드에서도 '↑↓로 골라 강화'만 떠 있었다 (7차 아트·디자인 점검)
        if (HbTutorial.IsActive && HbTutorial.CurrentId == "upgrade")
        {
            if (upPanelOpen) HbTutorial.SetCurrent("Enter", "↑↓로 골라 강화를 하나 사세요");
            else HbTutorial.SetCurrent(KeyLabel(KeyInteract, "F"), "기지 근처에서 강화 창을 여세요");
        }
    }

    // 키트 카드가 닫혔을 때: 끝까지 해서 닫힌 것이면 할 일이 없고, T를 길게 눌러 건너뛴 것이면 세이브 값을 끝으로 돌린다
    void HbTutCardFinished()
    {
        var d = state.Data;
        if (d.tutorialStep >= TutorialDone) return;
        d.tutorialStep = TutorialDone;
        tutStartSet = false;
        ShowFeedback("튜토리얼을 건너뛰었습니다");
        tutHomePending = true;   // 건너뛰어도 귀환 약속('집으로 가는 길')은 보여 준다 (Tutorial.cs UpdateTutHomeGoal)
    }
}
