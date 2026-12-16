using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): 지구 귀환 준비·엔딩 비행·마지막 엔딩·감사 카드
public partial class GameManager
{
    // 마지막 단계를 끝내면 한 번만: 글자 없이 우주선 비행 연출 뒤 타이틀로 돌아간다 (클리어 메시지 원칙 유지)
    // 엔딩은 자동으로 시작하지 않는다: 조건을 채우면 알려 주고, 플레이어가 5를 눌러야 지구로 귀환한다
    bool endingReadyNotified;
    const int EndingKeyNumber = 5;

    // 지구 귀환 준비: 모든 단계 끝 (마지막 단계 = 용암 결정 채굴 + 기지 4곳). 강화 레벨은 조건이 아니다
    bool EndingReady() => state.CurrentStage >= Balance.Stages.Length;

    void CheckEnding()
    {
        if (endingFlight || endingReadyNotified || !EndingReady()) return;
        endingReadyNotified = true;
        ShowFeedback("귀환 준비 완료!  탐사선 앞에서 " + KeyWith(KeyInteract, "F", "를", "를") + " 누르고 " + EndingKeyNumber + "를 누르세요");
        ShowFeedback(ReturnCostNote());   // 귀환하면 창고가 비워지고 다음 탐사 비용이 크게 오른다: 떠나기 전에 강화를 사 두라고 알린다
        Sfx.Play("fanfare");
        SpawnEndingBeacon();   // 놓치지 않도록 기지 위 금색 기둥을 남긴다 (MapFill.cs)
    }

    // 귀환 전 안내: 귀환하면 창고 광물은 사라지고, 다음 탐사 강화 비용은 회차 배율만큼 오른다
    string ReturnCostNote()
    {
        int can = state.AffordableUpgrades;
        string s = "귀환하면 창고 광물은 사라지고, 다음 탐사에 새로 열리는 레벨은 지금의 약 " + Balance.Ratio(state.NextRunCostRatio) + "배 값입니다 (이번에 안 산 레벨은 지금 값 그대로)";
        if (can > 0) s += "  ·  지금 살 수 있는 강화 " + can + "개: 기지에서 올려 두세요";
        return s;
    }

    // 지구 귀환 줄의 작은 글 (TravelPanel.cs): 다음 탐사 비용 배율과 지금 살 수 있는 강화 수
    string ReturnRowNote()
    {
        int can = state.AffordableUpgrades;
        string s = "다음 탐사 새 레벨 비용 ×" + Balance.Ratio(state.NextRunCostRatio);
        return can > 0 ? s + " · 강화 " + can + "개 가능" : s;
    }

    float endingConfirmUntil = -1f;   // 이 시각까지 5를 한 번 더 누르면 남은 강화가 있어도 떠난다

    // 5를 눌렀을 때 (오토플레이도 같은 함수를 쓴다). 조건이 안 되면 false.
    bool TryStartEnding()
    {
        if (endingFlight || traveling || !EndingReady()) return false;
        state.Data.endingSeen = true;
        state.Save();
        StartCoroutine(EndingSequence());
        return true;
    }

    bool endingFlight;   // 엔딩(귀환 비행 → 크레딧)이 진행 중인지
    const float EarthArriveHold = 6f;   // 귀환 비행 끝에 지구 앞에서 머무는 시간 (Travel.cs)
    bool earthLineSaid;                 // 지구 앞에서 도착 대사를 이미 했다: 탐사 결과 창에서 다시 하지 않는다 (Prestige.cs)

    // 지구 앞에서 노바가 하는 도착 대사 (1~2회차와 자유 탐사). 마지막 엔딩은 FinalEnding이 따로 정한다
    string EarthArrivalLine()
    {
        int run = state.Data.expedition;
        if (run > Balance.FinalExpedition) return "무한 모드 배달 완료. 지구가 이제 우리 이름을 외웠대요.";
        return run >= 1 && run < EarthLines.Length && !string.IsNullOrEmpty(EarthLines[run]) ? EarthLines[run] : null;
    }

    System.Collections.IEnumerator EndingSequence()
    {
        endingFlight = true;
        Sfx.StopAmbience();
        // 이륙 장면 위에 "귀환 준비 완료! … 5를 누르세요" 알림이나 가운데 안내가 남지 않게 모두 치운다
        ClearBigNotices();
        HbUiKit.HomeboundUiBridge.OnEndingStart();
        // 마지막 회차(3회차)를 처음 끝냈을 때: 지구 대신 신호 좌표의 미지의 행성으로 간다 → 엔딩 (FinalEnding).
        // 엔딩을 이미 본 세이브(자유 탐사)는 다른 회차처럼 지구로 귀환해 탐사 결과 화면으로 간다
        if (state.IsFinalExpedition && !state.Data.finalSeen)
        {
            yield return LiftoffSequence();   // 이륙 대사: Story.cs LiftoffLine (마지막 회차)
            yield return FinalEnding();
            yield break;
        }
        // 엔딩 칸의 ???가 '지구로 귀환'으로 바뀌고, 비행 뒤 타이틀로 돌아간다
        // 귀환 비행의 목적지는 1번 행성이 아니라 VARCO로 만든 지구 모델 (Models/planet_earth.glb)
        var earthTask = LoadGlbTemplate("Models/planet_earth.glb", 40f);
        yield return new WaitUntil(() => earthTask.IsCompleted);
        var earth = earthTask.IsFaulted ? null : earthTask.Result;
        var earthMats = FixEarthMaterials(earth);
        yield return LiftoffSequence();   // 스토리: 기지 옆 탐사선이 이륙하는 장면 + 노바의 대사 (Story.cs)
        // 지구 앞에서 잠깐 머물며 노바가 도착 대사를 한다 (비행이 끝나자마자 결과 창으로 넘어가지 않게)
        string arrive = EarthArrivalLine();
        yield return TravelTo(0, "지구로 귀환", earth, EarthArriveHold, arrive);
        earthLineSaid = arrive != null;
        UnloadEarthReturnScene();   // 지구 귀환 전용 씬을 내린다 (조명은 EnterPlanet이 이미 행성 것으로 되돌렸다)
        if (earth != null) Destroy(earth);
        foreach (var em in earthMats) if (em != null) Destroy(em);   // 지구 재질도 함께 해제한다 (비행 중 쓴 복제본은 이미 사라졌다)
        OpenExpeditionPanel();
        ClearFade();             // 비행이 검은 화면으로 끝났다: 결과 창을 띄운 뒤에 걷는다 (행성·HUD가 먼저 비치지 않게)
        // 지구 도착: 1~2회차는 에너지가 더 필요하다 → 다음 회차 (Prestige.cs)
    }

    // 3회차 엔딩: 미지의 행성으로 비행 → 미지의 행성 무대(신호탑 셋 → 앞선 탐사대의 기록) → 지구 귀환 → 노바 → 크레딧 → 자유 탐사
    // 다른 화면(탐사 준비)은 거치지 않는다. 무대 도중에 끄면 엔딩은 본 것으로 치지 않는다: 이어하면 5를 눌러 다시 떠난다
    System.Collections.IEnumerator FinalEnding()
    {
        hud.SetActive(false);
        PreloadCreditEarth();   // 노바 마지막 대사·크레딧의 3D 지구 (CreditOrbs.cs): 미리 읽어 크레딧 순간 멈칫하지 않게

        // 1) 미지의 행성으로 비행 (이 장면이 엔딩으로 가는 장면이다)
        var unknownTask = LoadGlbTemplate("Models/planet_unknown.glb", 40f);
        yield return new WaitUntil(() => unknownTask.IsCompleted);
        var planet = !unknownTask.IsFaulted && unknownTask.Result != null ? unknownTask.Result : MakeUnknownPlanet();
        yield return TravelTo(0, "미지의 행성으로", planet);
        UnloadEarthReturnScene();
        if (planet != null) Destroy(planet);

        // 2) 미지의 행성 무대 (UnknownPlanet.cs). 검은 화면으로 끝난다
        yield return UnknownPlanetStage();
        traveling = false;

        // 3) 지구로 귀환
        var earthTask = LoadGlbTemplate("Models/planet_earth.glb", 40f);
        yield return new WaitUntil(() => earthTask.IsCompleted);
        var earth = earthTask.IsFaulted ? null : earthTask.Result;
        var earthMats = FixEarthMaterials(earth);
        // 첫 대사는 지구를 크게 보여 주는 동안 한다 (Travel.cs). 나머지는 검은 화면에서 이어진다
        yield return TravelTo(0, "지구로 귀환", earth, EarthArriveHold, "지구 도착. …이번엔 경보가 아니라 환영 인사가 들려요.");
        UnloadEarthReturnScene();
        if (earth != null) Destroy(earth);
        foreach (var em in earthMats) if (em != null) Destroy(em);
        hud.SetActive(false);

        // 4) 노바의 마지막 대사 (NovaFarewell): 검은 화면 위로 지구 그림이 희미하게 비치고, 조각 사이마다 숨을 쉰다.
        //    마지막 한 줄 동안 그 그림이 천천히 어두워져 완전한 검은 화면이 된 뒤 크레딧으로 넘어간다
        if (fadeImage != null && fadeImage.color.a < 0.99f) yield return Fade(fadeImage.color.a, 1f, 1.2f);
        yield return NovaFarewell();
        HideNova();
        state.Data.finalSeen = true;   // 엔딩을 끝까지 봤다
        // 엔딩 기록과 회차 넘기기를 한 번에 저장한다: 크레딧 중에 끄면 finalSeen만 남고 회차가 그대로라
        //   이어하기 뒤 5를 누르면 지구 귀환 비행이 다시 돌았다 (메타 디렉터 채점)
        AchieveRunDone(state.Data.runSeconds);
        double gain = state.CompleteExpedition();
        state.Save();
        GameLog.Write("마지막 엔딩 끝: 항성 데이터 +" + gain + " → 자유 탐사 " + state.Data.expedition + "회차");

        // 5) 크레딧 → 감사 문구 → 타이틀
        yield return CreditsRoll();
        ReleaseCreditEarth();
        yield return ThanksCard("Thank You for Playing", 3f);
        // 무한 모드 안내: 엔딩 뒤에도 이어하기로 계속 탐사할 수 있다
        yield return ThanksCard("<b>무한 모드가 열렸습니다</b>\n<size=26><color=#c8d4e0>이어하기를 누르면 지금의 기지·강화를 그대로 가지고 계속 탐사해요.\n목표 광물과 강화 최대 레벨이 끝없이 커집니다.</color></size>", 4.5f);
        // 엔딩 뒤 자유 탐사: 이 세이브를 5회차로 넘겨 둔다. 이어하기를 하면 강화·기지가 이어진 채로 계속 캘 수 있다
        lastStage = -1;
        regrowAt.Clear();
        endingReadyNotified = false;
        EnterPlanet(0);   // 타이틀 뒤 배경과 다음 '이어하기'를 새 회차 상태로 맞춘다
        ReturnToTitle();  // 여기서 저장한다
    }

    // ---------- 노바의 마지막 대사 (크레딧 직전) ----------
    // 해요체, 조각마다 두 문장 이하. NovaNext로 나눈 조각을 하나씩 말하고 조각 사이에 FarewellBreath초 침묵을 둔다.
    // 412일·귀향·하모니 호의 마지막 기록("이 신호를 받은 당신은, 꼭 집에 돌아가기를", UnknownPlanet.cs)을 받는다
    static readonly string FarewellLines =
        "하모니 호 이야기도 전했어요. 끝내 다시 날지 못한 그 배가 잠든 행성을, 지구가 '귀향'이라 부르기로 했대요."
        + NovaNext + "412일 동안 아무것도 못 찾던 탐사였는데, 결국 집을 찾았네요."
        + NovaNext + "'이 신호를 받은 당신은, 꼭 집에 돌아가기를.' …그 부탁, 우리가 들어준 거예요."
        + NovaNext + "같이 와 줘서 고마워요. 어서 와요, 집에.";
    // 조정 값
    public static float FarewellStartDelay = 1.2f;      // 검은 화면이 된 뒤 첫 조각까지의 정적
    public static float FarewellBreath = 1.6f;          // 조각 사이 침묵 (초)
    public static float FarewellLastBreath = 2.2f;      // 마지막 한 줄 앞의 침묵은 조금 더 길게
    public static float FarewellHold = 3.2f;            // 조각이 다 찍힌 뒤 머무는 시간
    public static float FarewellLastHold = 7f;          // 마지막 한 줄이 머무는 시간
    public static float FarewellDimTime = 6f;           // 마지막 한 줄 동안 뒤의 지구 그림이 어두워지는 시간
    public static float FarewellAfter = 2f;             // 마지막 대사가 닫힌 뒤 크레딧까지의 정적
    public static float FarewellBackdropAlpha = 0.4f;   // 대사 뒤로 비치는 지구 그림의 세기 (0이면 그림 없이 검은 화면)
    public static float FarewellMusicLevel = 0.55f;     // 이 동안 엔딩 곡 크기 (크레딧에서 1로 커진다)
    public static float FarewellEarthSize = 620f;       // 대사 뒤 3D 지구 그림 한 변 (UI 단위. 지구 자체는 그 중 CreditOrbs.FillRatio)
    // 예전에는 Art/UI/ui_planet_earth.png를 띄웠는데 어두운 네모 배경이 비쳐 3D 지구 모델로 바꿨다 (CreditOrbs.cs)

    RawImage farewellBackdrop, farewellHalo;
    CreditOrbs farewellOrbs;
    CreditOrbs.Orb farewellOrb;
    float farewellStartU;

    System.Collections.IEnumerator NovaFarewell()
    {
        Sfx.ScoreTo(FarewellMusicLevel, 3f);
        MakeFarewellBackdrop();
        try
        {
            string[] parts = NovaFormat(FarewellLines).Split(NovaNext[0]);
            for (float w = 0f; w < FarewellStartDelay; w += Time.unscaledDeltaTime) { FarewellBackdropTick(w / 2.5f, 1f); yield return null; }
            float shown = FarewellStartDelay;
            for (int i = 0; i < parts.Length; i++)
            {
                bool last = i == parts.Length - 1;
                NovaSayNow(parts[i].Trim(), last ? FarewellLastHold : FarewellHold);
                float dimT = 0f;
                for (float w = 0f; novaCur != null && w < 30f; w += Time.unscaledDeltaTime)
                {
                    shown += Time.unscaledDeltaTime;
                    if (last) dimT += Time.unscaledDeltaTime;
                    FarewellBackdropTick(shown / 2.5f, last ? 1f - Mathf.SmoothStep(0f, 1f, dimT / Mathf.Max(0.1f, FarewellDimTime)) : 1f);
                    yield return null;
                }
                HideNova();
                float gap = last ? FarewellAfter : i == parts.Length - 2 ? FarewellLastBreath : FarewellBreath;
                for (float w = 0f; w < gap; w += Time.unscaledDeltaTime)
                {
                    shown += Time.unscaledDeltaTime;
                    FarewellBackdropTick(shown / 2.5f, last ? 0f : 1f);
                    yield return null;
                }
            }
        }
        finally
        {
            ClearFarewellBackdrop();
        }
    }

    // 지구 그림·빛 번짐을 지운다 (CreditOrbs가 붙은 오브젝트가 사라지면 3D 지구·카메라·RenderTexture도 함께 정리된다)
    void ClearFarewellBackdrop()
    {
        if (farewellBackdrop != null) Destroy(farewellBackdrop.gameObject);
        if (farewellHalo != null) Destroy(farewellHalo.gameObject);
        farewellBackdrop = null;
        farewellHalo = null;
        farewellOrbs = null;
        farewellOrb = null;
    }

    // 검은 화면(fadeImage) 바로 위, 노바 대화창 아래에 3D 지구를 둔다. 지구 모델이 아직 읽히는 중이면 다 읽힌 뒤 나타난다
    void MakeFarewellBackdrop()
    {
        ClearFarewellBackdrop();
        if (FarewellBackdropAlpha <= 0f || fadeImage == null) return;
        PreloadCreditEarth();
        var parent = fadeImage.transform.parent;
        int at = fadeImage.transform.GetSiblingIndex() + 1;
        farewellBackdrop = MakeOrbImage(parent, "FarewellEarth", out farewellHalo, 4);
        if (farewellHalo != null) farewellHalo.transform.SetSiblingIndex(at++);
        farewellBackdrop.transform.SetSiblingIndex(at);
        farewellOrbs = farewellBackdrop.gameObject.AddComponent<CreditOrbs>();
        farewellStartU = Time.unscaledTime;
    }

    // fadeIn: 0→1로 서서히 보인다, dim: 1 = 제 세기, 0 = 완전히 어둡게. 아주 천천히 커진다
    void FarewellBackdropTick(float fadeIn, float dim)
    {
        if (farewellBackdrop == null) return;
        if (farewellOrb == null && farewellOrbs != null)
        {
            var tpl = CreditEarthReady();
            if (tpl != null)
            {
                farewellOrb = farewellOrbs.Add(tpl);
                if (farewellOrb != null) farewellBackdrop.texture = farewellOrb.rt;
                farewellStartU = Time.unscaledTime;   // 늦게 읽혔으면 그때부터 서서히 나타난다
            }
        }
        float a = farewellOrb == null ? 0f
            : FarewellBackdropAlpha * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(fadeIn, (Time.unscaledTime - farewellStartU) / 2.5f))) * Mathf.Clamp01(dim);
        float s = FarewellEarthSize * (1f + 0.05f * Mathf.Clamp01((Time.unscaledTime - farewellStartU) / 30f));
        PlaceOrbImage(farewellBackdrop, farewellHalo, new Vector2(0f, 60f), s, a);
        if (a > 0.002f) CreditOrbs.Render(farewellOrb, Time.unscaledDeltaTime);
    }

    // 엔딩 끝의 글자 카드 (페이드 인 → 유지 → 페이드 아웃). 키를 누르면 유지 중에도 넘어간다
    System.Collections.IEnumerator ThanksCard(string message, float hold)
    {
        var canvasGo = new GameObject("ThanksCanvas", typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        var bg = new GameObject("ThanksBg", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(canvasGo.transform, false);
        var bgi = bg.GetComponent<Image>();
        bgi.color = Color.black;
        bgi.raycastTarget = false;
        Stretch(bgi.rectTransform);
        var t = MakeText(canvasGo.transform, 44, TextAnchor.MiddleCenter);
        UseHeadFont(t);
        t.supportRichText = true;
        t.text = message;
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(1500, 320);   // 여러 줄 카드(무한 모드 안내)도 들어가게
        GameLog.Write("엔딩 카드: " + message);
        const float FadeIn = 2f, FadeOut = 1.2f;
        for (float k = 0f; k < FadeIn + hold + FadeOut; k += Time.unscaledDeltaTime)
        {
            float a = k < FadeIn ? k / FadeIn : k < FadeIn + hold ? 1f : 1f - (k - FadeIn - hold) / FadeOut;
            t.color = new Color(1f, 0.92f, 0.7f, a);
            if (k > 1.5f && Input.anyKeyDown) { GameLog.Write("엔딩 카드 건너뜀"); break; }
            yield return null;
        }
        Destroy(canvasGo);
    }
}
