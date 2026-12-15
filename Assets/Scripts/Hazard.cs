using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using HbUiKit;

// 행성별 환경 재해.
// 공통 규칙: 90~150초마다 한 번, 10초 전에 경고, 기지·탐사선 근처는 안전.
//   암석 = 유성우 (붉은 원이 뜬 뒤 충돌, 맞으면 화물 10% 손실)
//   얼음 = 눈보라 (시야가 좁아지고 이동 속도 -40%, 안전 구역에서는 속도 그대로)
//   크리스탈 = 방전 폭풍 (스캔 불가, 드러난 광물의 빛 기둥이 꺼진다)
//   용암 = 분출 지대 (균열이 달아오른 뒤 분출, 밟으면 화물 20% 손실 + 밀려남)
// 수치는 Balance.cs의 Hazard* 값. 화물 손실 계산은 GameState.LoseCargo.
public partial class GameManager
{
    enum HazardPhase { Idle, Warning, Active }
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
        public MaterialPropertyBlock mpb;
        public LineRenderer line;
        public Vector3 pos;
        public float age, warn, radius;
        public bool erupt;      // false: 유성, true: 분출
        public bool done;       // 충돌·분출이 끝나고 잔상만 남은 상태
        public bool meteorSent; // 이 낙하 지점으로 운석을 떨어뜨렸는지 (HazardFx.cs)
    }
    readonly List<HazardStrike> hazardStrikes = new List<HazardStrike>();
    readonly Stack<HazardStrike> hazardPool = new Stack<HazardStrike>();
    Transform hazardRoot;
    const float HazardAfterglow = 0.6f;   // 충돌·분출 뒤 잔상이 남는 시간

    int HazardKind => Mathf.Clamp(Balance.Planets[planetIndex].ore, 0, Balance.HazardNames.Length - 1);
    bool HazardActive => hazardPhase == HazardPhase.Active;
    bool BlizzardActive => HazardActive && HazardKind == 1;
    bool DischargeActive => HazardActive && HazardKind == 2;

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

    // 1회차 암석 행성의 튜토리얼이 끝나기 전에는 재해가 오지 않는다
    bool HazardAllowed => !(state.Data.expedition == 1 && planetIndex == 0 && state.Data.tutorialStep < TutorialDone);

    void BuildHazardBanner(Transform H)
    {
        // 두 줄: 이름·남은 시간·피하는 법 / 무슨 일이 일어나는지
        hazardBg = MakePanel(H, new Vector2(0, 322), new Vector2(900, 88), new Vector2(0.5f, 0.5f));
        if (UseNewUi) { HbHolo.Sliced(hazardBg, HbHolo.Warn()); hazardBg.pixelsPerUnitMultiplier = 1.2f; }   // 새 UI: 홀로그램 경고 틀
        else hazardBg.color = new Color(0.35f, 0.05f, 0.03f, 0.82f);
        hazardBg.raycastTarget = false;
        hazardBg.gameObject.SetActive(false);
        hazardText = MakeText(H, 24, TextAnchor.MiddleCenter);
        hazardText.supportRichText = true;
        Place(hazardText.rectTransform, new Vector2(0, 322), new Vector2(1000, 88), new Vector2(0.5f, 0.5f));
        hazardText.gameObject.SetActive(false);
        hazardBannerOn = false;
    }

    // 행성을 떠나거나 새 판을 시작할 때: 진행 중이던 재해를 끝내고 화면을 되돌린다 (ClearPlanet에서 부른다)
    void ResetHazard()
    {
        EndHazardEffects();
        ClearMeteors();   // 박혀 있던 운석도 치운다 (HazardFx.cs)
        hazardPhase = HazardPhase.Idle;
        hazardWait = -1f;
        hazardT = 0f;
        hazardHitCooldown = 0f;
        ShowHazardBanner(null);
        HbHud.HideHazard();
    }

    void EndHazardEffects()
    {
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

    // 재해를 처음 만나 가운데 큰 안내가 떠 있는 동안에는 위쪽 띠를 숨긴다 (같은 내용이 두 곳에 동시에 떴다)
    float hazardIntroUntil = -1f;
    bool hazardBannerOn;

    void ShowHazardBanner(string text)
    {
        if (hazardText == null) return;
        bool on = !string.IsNullOrEmpty(text) && Time.time >= hazardIntroUntil;
        if (on) hazardText.text = text;
        if (on == hazardBannerOn) return;
        hazardBannerOn = on;
        // 바로 끄지 않고 서서히 (키트 공통 도우미)
        HbUI.SetShown(hazardBg.gameObject, on, HbUI.FadeOutTime, HbUI.FadeInTime);
        HbUI.SetShown(hazardText.gameObject, on, HbUI.FadeOutTime, HbUI.FadeInTime);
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
        UpdateMeteors(dt);   // 떨어진 운석은 재해가 끝난 뒤에도 식고 가라앉을 때까지 남는다 (HazardFx.cs)
        int kind = HazardKind;

        if (hazardPhase == HazardPhase.Idle)
        {
            if (!HazardAllowed) return;
            if (hazardWait < 0f) hazardWait = Random.Range(Balance.HazardMinGap, Balance.HazardMaxGap);
            hazardWait -= dt;
            if (hazardWait > 0f) return;
            hazardPhase = HazardPhase.Warning;
            hazardT = Balance.HazardWarnSeconds;
            Sfx.Play("scan_cooldown");
            bool firstTime = !state.Data.hazardSeen[kind];
            hazardBig = firstTime || !UseNewUi;   // 예전 UI에는 작은 줄이 없어 늘 띠를 쓴다
            if (hazardBig)
            {
                if (novaCur == null && novaQueue.Count == 0) NovaSayNow(Balance.HazardWarnLines[kind], 4f);   // 다른 대사 중이면 끼어들지 않는다
                HazardIntro(kind);   // 처음 만나면 무엇이 일어나고 어떻게 피하는지 크게 알린다 (HazardFx.cs)
            }
            if (firstTime)
            {
                state.Data.hazardSeen[kind] = true;
                hazardSeenMemo[kind] = true;
                state.Save();
            }
            DroneHazardWarn();   // 재해 중에는 드론이 뜨지 못한다: 화물이 있으면 지금 보내 두라고 알린다 (Drone.cs)
            GameLog.Write("재해 경고: " + Balance.HazardNames[kind]);
        }

        if (hazardPhase == HazardPhase.Warning)
        {
            hazardT -= dt;
            if (hazardBig)
                ShowHazardBanner("<color=#ffd76a><b>" + Balance.HazardNames[kind] + " 접근</b></color>  " + Mathf.CeilToInt(Mathf.Max(0f, hazardT)) + "초  ·  "
                                 + Balance.HazardTips[kind] + "\n<size=19><color=#ffd2c8>" + Balance.HazardEffects[kind] + "</color></size>");
            else HbHud.SetHazard(Balance.HazardNames[kind], HazardTimeText(true, hazardT), Balance.HazardTips[kind], false);
            if (hazardT > 0f) return;
            hazardPhase = HazardPhase.Active;
            hazardT = Balance.HazardDuration[kind];
            hazardSpawnT = 0f;
            if (kind == 1)
            {
                hazardFogDensity = RenderSettings.fogDensity;
                hazardFogColor = RenderSettings.fogColor;
                hazardFogSaved = true;
            }
            if (kind == 2) SetBeamsVisible(false);
            Sfx.Play("fail", 0.6f);
        }

        // 진행 중
        hazardT -= dt;
        bool safe = InHazardSafeZone();
        float left = Mathf.Max(0f, hazardT);
        if (hazardBig)
            ShowHazardBanner("<color=#ff8a70><b>" + Balance.HazardNames[kind] + "</b></color>  " + Mathf.CeilToInt(left) + "초  ·  "
                             + (safe ? "<color=#9be29b>안전 구역</color>" : Balance.HazardTips[kind])
                             + "\n<size=19><color=#ffd2c8>" + (safe ? Balance.HazardAvoid[kind] : Balance.HazardEffects[kind]) + "</color></size>");
        else HbHud.SetHazard(Balance.HazardNames[kind], HazardTimeText(false, left), safe ? "안전 구역" : Balance.HazardTips[kind], true, safe);

        if (kind == 0) { UpdateStrikeSpawns(dt, false, safe); if (hazardT > 0f) UpdateSkyMeteors(dt); }
        else if (kind == 1) UpdateBlizzard(dt, left);
        else if (kind == 2) UpdateDischarge(dt);
        else UpdateStrikeSpawns(dt, true, safe);
        UpdateStrikes(dt, safe);

        if (hazardT <= 0f && hazardStrikes.Count == 0)
        {
            EndHazardEffects();
            hazardPhase = HazardPhase.Idle;
            state.Data.runHazards++;   // 첫 재해를 겪고 나면 '재해 대응' 갈림길이 열린다 (Forks.cs)
            hazardWait = -1f;
            ShowHazardBanner(null);
            HbHud.HideHazard();
            if (hazardBig) ShowFeedback(Balance.HazardNames[kind] + " 종료. 이제 안전합니다");   // 작은 줄로 안내한 재해는 줄이 사라지는 것으로 끝을 알린다
        }
    }

    // 눈보라: 안개가 짙어졌다가 끝날 때 걷힌다
    void UpdateBlizzard(float dt, float left)
    {
        float total = Balance.HazardDuration[1];
        float k = Mathf.Clamp01(Mathf.Min((total - left) / 2.5f, left / 2.5f));   // 2.5초에 걸쳐 짙어지고 걷힌다
        RenderSettings.fogDensity = Mathf.Lerp(hazardFogDensity, Balance.BlizzardFogDensity, k);
        RenderSettings.fogColor = Color.Lerp(hazardFogColor, new Color(0.86f, 0.9f, 0.95f), k * 0.8f);
        UpdateBlizzardFx(k);   // 날리는 눈발 + 눈바람 판 (HazardFx.cs)
    }

    // 방전 폭풍: 주변 땅에 방전 고리가 번쩍인다 (스캔과 빛 기둥은 꺼져 있다)
    void UpdateDischarge(float dt)
    {
        hazardSpawnT -= dt;
        if (hazardSpawnT > 0f) return;
        hazardSpawnT = Random.Range(0.25f, 0.6f);
        Vector2 off = Random.insideUnitCircle * 16f;
        float x = probe.position.x + off.x, z = probe.position.z + off.y;
        var at = new Vector3(x, SurfaceY(x, z), z);
        SpawnPing(at, Random.Range(1.5f, 4f), true);
        // 셋 중 하나꼴로 하늘에서 번개가 내리친다 (피해 없음)
        if (Random.value < 0.4f)
        {
            SpawnLightning(at);
            float d = Dist(probe.position, at);
            if (d < 20f) shakeT = Mathf.Max(shakeT, 0.12f);
        }
    }

    // 유성 낙하 지점·분출 균열을 플레이어 근처에 만든다 (안전 구역 안에 있으면 만들지 않는다)
    void UpdateStrikeSpawns(float dt, bool erupt, bool safe)
    {
        if (hazardT <= 0f || safe) return;
        hazardSpawnT -= dt;
        if (hazardSpawnT > 0f) return;
        hazardSpawnT = erupt ? Balance.EruptInterval : Balance.MeteorInterval;

        // 셋 중 하나는 가는 길 앞, 나머지는 주변 아무 데나: 가만히 서 있으면 맞고, 원을 보고 움직이면 피한다
        Vector2 off = Random.insideUnitCircle * (erupt ? 9f : 11f);
        Vector3 at = probe.position + new Vector3(off.x, 0f, off.y);
        if (Random.value < 0.34f) at = probe.position + new Vector3(probeVel.x, 0f, probeVel.z) * (erupt ? 1.2f : 1.0f);
        float half = Balance.Planets[planetIndex].half - 1f;
        Vector2 flat = new Vector2(at.x, at.z);
        if (flat.magnitude > half) flat = flat.normalized * half;
        at = new Vector3(flat.x, SurfaceY(flat.x, flat.y), flat.y);
        if (Dist(at, BaseOrigin) <= BaseReach + HazardSafeMargin) return;   // 안전 구역에는 떨어지지 않는다

        SpawnStrike(at, erupt);
    }

    void SpawnStrike(Vector3 at, bool erupt)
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
        s.erupt = erupt;
        s.done = false;
        s.meteorSent = false;
        s.warn = (erupt ? Balance.EruptWarnSeconds : Balance.MeteorWarnSeconds) * (state.ForkIs(Balance.ForkHazard, 1) ? Balance.ForkDodgeWarnMul : 1f);   // 갈림길 '회피 반응'
        s.radius = erupt ? Balance.EruptRadius : Balance.MeteorRadius;
        s.go.transform.position = at + Vector3.up * 0.08f;
        s.line.enabled = false;
        s.go.SetActive(true);
        hazardStrikes.Add(s);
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
            Color hot = s.erupt ? new Color(1f, 0.45f, 0.1f) : new Color(1f, 0.15f, 0.1f);

            if (!s.done)
            {
                // 경고 단계: 원이 깜빡이며 점점 밝아진다
                // (제미나이 검수: 고리가 가늘고 어두워 지형에 묻히고, 떨어질 때까지의 긴장감이 약했다)
                //   밝기 1.2 → 2.8, 안쪽 원이 0.2 → 1.0으로 차오르고, 마지막 0.3초는 12Hz로 빠르게 점멸
                float k = Mathf.Clamp01(s.age / s.warn);
                float left = s.warn - s.age;
                float blink = left < 0.3f ? (Mathf.Repeat(s.age * 12f, 1f) < 0.5f ? 1f : 0.35f) : 0.7f + 0.3f * Mathf.Sin(s.age * (6f + 10f * k));
                float bright = (1.2f + 1.6f * k * k) * blink;
                SetStrikeRing(s, s.radius * (s.erupt ? 0.5f + 0.5f * k : 1f), hot * bright, 1f);
                SetStrikeFill(s, s.radius * (0.2f + 0.8f * k * k), hot * (0.8f + 1.2f * k), 0.35f + 0.4f * k);

                // 유성: 실제 바위에 불덩이를 입힌 운석이 하늘에서 떨어져 경고 원이 끝나는 순간 닿는다 (HazardFx.cs)
                if (!s.erupt && !s.meteorSent && s.age >= s.warn - MeteorFallTime)
                {
                    s.meteorSent = true;
                    SpawnMeteor(s.pos, s.warn - s.age);
                }
                if (s.erupt) EruptWarnEmbers(s.pos, k);   // 분출 직전 균열에서 열기 불티

                if (s.age < s.warn) continue;
                s.done = true;
                s.age = 0f;
                StrikeImpact(s, safe);
                if (s.erupt) SpawnLavaFountain(s.pos, s.radius);   // 용암 분수 + 튀는 용암 방울 (HazardFx.cs)
                continue;
            }

            // 잔상: 원이 퍼지며 사라지고, 분출은 불기둥이 솟았다 꺼진다 (용암 분수 그림이 없을 때만 예전 선 기둥)
            float t = Mathf.Clamp01(s.age / HazardAfterglow);
            SetStrikeRing(s, s.radius * (1f + 0.5f * t), hot * 2.2f, 1f - t);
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
        SpawnPing(s.pos, s.radius * 1.6f);
        if (d < 30f) Sfx.Play("land", Mathf.Lerp(0.7f, 0.15f, d / 30f));
        if (d < 12f) shakeT = Mathf.Max(shakeT, Mathf.Lerp(0.3f, 0.1f, d / 12f));

        // 갈림길 '회피 반응': 원 가장자리 바로 밖에서 피하면 화물을 조금 더 얻는다
        if (!safe && d > s.radius && d <= s.radius * Balance.ForkDodgeEdgeMul && state.ForkIs(Balance.ForkHazard, 1) && Time.time >= dodgeCd)
        {
            dodgeCd = Time.time + Balance.ForkDodgeCooldown;
            double got = state.GainCargo(Balance.ForkDodgeGain);
            if (got > 0)
            {
                Sfx.Play("collect", 0.7f);
                if (UseNewUi) HbUiKit.HbWorldFx.FloatText(probe.position + Vector3.up * 1.6f, "회피 +" + Balance.Format(got), new Color(0.6f, 1f, 0.85f), 30);
                else ShowFeedback("아슬아슬하게 피했습니다: 화물 +" + Balance.Format(got));
            }
        }
        if (safe || d > s.radius || hazardHitCooldown > 0f) return;
        hazardHitCooldown = Balance.HazardHitCooldown;
        double loss = (s.erupt ? Balance.EruptCargoLoss : Balance.MeteorCargoLoss) * (state.ForkIs(Balance.ForkHazard, 2) ? Balance.ForkShieldLossMul : 1);   // 갈림길 '방호막'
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
        string what = s.erupt ? "분출에 휩쓸렸습니다" : "유성에 맞았습니다";
        ShowFeedback(lost > 0 ? what + ": 화물 -" + Balance.Format(lost) : what + " (화물이 없어 잃은 것은 없습니다)");
        if (lost > 0) state.Save();
    }

    // 재해에 맞은 순간의 화면 반응: 작은 흔들림, 테두리가 붉게 번쩍였다가 0.7초에 걸쳐 빠진다, 아주 옅은 붉은 섬광.
    // 분출(밀려남)은 유성보다 조금 세게
    static readonly Color HazardHitRed = new Color(0.85f, 0.05f, 0.03f, 1f);

    void HazardHitFx(bool strong)
    {
        shakeT = Mathf.Max(shakeT, strong ? 0.22f : 0.16f);   // 1인칭 카메라 흔들림 (UpdateCamera)
        if (!UseNewUi) return;
        // (제미나이 검수: 피격 테두리·흔들림이 거의 느껴지지 않았다 → 테두리 0.65까지, 0.4초에 빠지고, 흔들림 0.25초·진폭 0.18)
        HbUiKit.HbScreenFx.Shake(strong ? 0.18f : 0.13f, 0.25f);
        HbUiKit.HbScreenFx.Vignette(strong ? 0.65f : 0.5f, 0.05f, HazardHitRed);
        HbUiKit.HbTween.Delay(0.12f, () => HbUiKit.HbScreenFx.Vignette(0f, 0.4f, HazardHitRed));
        HbUiKit.HbScreenFx.Flash(HazardHitRed, 0.15f, strong ? 0.07f : 0.05f);   // 아주 옅게: 가운데 시야는 그대로
    }
}
