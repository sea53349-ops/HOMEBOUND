using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 행성 이동 연출: 1~4 키로 열린 행성을 고르면 우주선이 별 사이를 날아가 목적지 행성에 다가간 뒤 착륙한다.
// 연출은 행성 맵과 멀리 떨어진 하늘 위(TravelOrigin)에 임시로 만들고, 끝나면 지운다.
public partial class GameManager
{
    bool traveling;
    Image fadeImage;
    Text travelLabel;
    // 비행 연출이 만든 임시 재질 (끝나면 해제한다. 예외로 끊겨도 TravelTo의 정리 단계에서 해제한다)
    readonly List<Material> travelMats = new List<Material>();
    Transform travelRoot;   // 비행 연출 임시 장면

    static readonly Vector3 TravelOrigin = new Vector3(0f, 5000f, 0f);
    const float TravelTime = 3.4f;
    // 탐사선 모델 보정 (모델 단계 = ProbeTiers 인덱스). 모델 GLB의 정점을 직접 재서 정했다:
    //  - 머리(뾰족한 쪽)는 probe_ship·probe_stage3이 +Z, probe_stage4가 -Z. glTFast는 X만 뒤집으므로 Z는 그대로다.
    //  - 위(Y)는 세 모델 모두 가장 얇은 축이 Y다. 그래서 롤 보정은 0이다 (이전 180도 롤이 뒤집힌 원인).
    //  - 진행 방향은 +Z이므로 머리가 -Z인 모델만 Yaw 180도 돌린다.
    static readonly float[] ProbeYawFix = { 0f, 0f, 0f, 180f, 270f, 180f, 180f, 0f, 180f, 0f };   // 4~9단계 VARCO 모델 기수(glTF): 5=-X(glTFast가 X를 뒤집어 Unity에선 +X → 270), 6·7·9=-Z, 8·10=+Z. 점 렌더로 직접 확인
    static readonly float[] ProbeRollFix = { 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
    // 비행 화면에서 우주선 크기(m). 4단계 우주선은 더 크게 보이도록 키운다.
    static readonly float[] FlightShipSize = { 3f, 3f, 3f, 4.8f, 4.8f, 4.8f, 4.8f, 4.8f, 4.8f, 4.8f };
    const float ShipYawOffset = 0f;   // 우주선 모델의 앞쪽이 진행 방향을 보도록 돌리는 각도

    void EnsureTravelUI()
    {
        if (fadeImage != null) return;
        var canvas = uiCanvas.transform;
        var go = new GameObject("TravelFade", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(canvas, false);
        fadeImage = go.GetComponent<Image>();
        fadeImage.color = new Color(0, 0, 0, 0);
        fadeImage.raycastTarget = false;
        Stretch(fadeImage.rectTransform);

        travelLabel = MakeText(canvas, 30, TextAnchor.MiddleCenter);
        travelLabel.fontStyle = FontStyle.Bold;
        // 노바 대화창(바닥에서 138~254)이 비행 중에도 말하므로 그 위로 올린다
        Place(travelLabel.rectTransform, new Vector2(0, 270), new Vector2(1000, 56), new Vector2(0.5f, 0));
        AddReadable(travelLabel);   // 밝은 행성 표면 위에서도 읽히게
        travelLabel.gameObject.SetActive(false);
        go.transform.SetAsLastSibling();
    }

    IEnumerator Fade(float from, float to, float time)
    {
        // 한 프레임에 50ms 넘게는 나아가지 않는다: 행성 생성처럼 무거운 프레임 바로 뒤에는 deltaTime이 0.33초로 커져,
        // 0.4초짜리 페이드가 한 프레임 만에 83% 건너뛰고 화면이 툭 튀어나온다
        for (float t = 0; t < time; t += Mathf.Min(Time.deltaTime, 0.05f))
        {
            if (fadeImage == null) yield break;   // 게임을 끄는 중 (화면이 먼저 지워졌다)
            fadeImage.color = new Color(0, 0, 0, Mathf.Lerp(from, to, t / time));
            yield return null;
        }
        if (fadeImage != null) fadeImage.color = new Color(0, 0, 0, to);
    }

    // 비행 연출이 예외로 끊겨도 화면·상태가 검은 채로 남지 않게 정리한다
    // arriveHold > 0 (엔딩 귀환): 목적지(지구) 앞에서 그만큼 머물며 크게 보여 주고, 그동안 노바가 arriveLine을 말한다
    IEnumerator TravelTo(int p, string label = null, GameObject planetOverride = null, float arriveHold = 0f, string arriveLine = null)
    {
        traveling = true;
        travelPanelOpen = false;   // 이동 목록은 출발과 함께 닫는다 (도착 뒤 열린 채로 남지 않게)
        // 다른 행성으로 떠날 때 싣고 있던 화물은 창고로 자동으로 내린다 (정제 배율 없이 그대로. 정제는 기지 제출·드론만).
        // 그래야 기지에서 F로 제출하지 않고 떠나도 캔 광물이 화물칸에만 남지 않는다
        // 지구 귀환 비행은 빼야 한다: 귀환하면 창고는 비워지고 화물칸만 다음 회차로 이어지므로, 여기서 내리면 화물이 사라진다
        if (!endingFlight && state.CargoTotal > 0)
        {
            bool refineLost = state.RefineMultiplier > 1.0001 && !state.ForkIs(Balance.ForkHaul, 2);   // 갈림길 '궤도 수송'은 정제가 붙는다
            double got = state.BankCargoRaw();
            state.Save();
            ShowFeedback("출발 전 화물 자동 보관 +" + Balance.Format(got) + (refineLost ? " (정제 없음. 기지에서 " + KeyWith(KeyInteract, "F", "로", "로") + " 내면 정제 적용)" : " (창고)"));
        }
        bool finished = false, failed = false;
        var inner = TravelSequence(p, label, planetOverride, arriveHold, arriveLine);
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
                Debug.LogError("비행 연출 오류: " + e);
                GameLog.Write("비행 연출 오류: " + e.Message);
                failed = true;
                break;
            }
            yield return cur;
        }
        finished = !failed;   // 예전에는 예외로 끊겨도 늘 true였다 (끊긴 엔딩 비행이 검은 화면에 갇혔다)

        // 정리: 어떤 경로로 끝나도 이 행동을 보장한다
        TravelLiftCleanup();   // 이륙 장면 도중 끊겼다면 탐사선 자리·화염을 되돌린다
        TravelShowPlanetUi();  // 이륙 때 숨긴 빛 기둥을 되돌린다 (HUD·화살표·카드는 탐사 화면으로 돌아오면 스스로 다시 뜬다)
        if (travelRoot != null) Destroy(travelRoot.gameObject);   // 예외로 끊겼을 때 남은 임시 장면을 치운다
        travelRoot = null;
        ReleaseTravelMats();
        Sfx.TravelLoop(false);
        RenderSettings.fog = true;
        cam.farClipPlane = 900f;
        if (travelLabel != null) travelLabel.gameObject.SetActive(false);
        HbTravelEnd();   // 새 UI: 예외로 끊겼을 때도 키트의 이동 띠를 걷는다
        if (failed) TravelRestoreWorldLook();   // 우주 조명·하늘·지구 귀환 씬이 남지 않게 지금 행성의 모습으로 되돌린다
        // 엔딩 비행(지구·미지의 행성)은 검은 화면인 채로 끝낸다: 다음 화면(탐사 결과·감사 문구)을 부르는 쪽이 화면을 연다.
        // 여기서 열면 암석 행성과 HUD가 잠깐 보인 뒤에야 결과 창이 뜬다. 예외로 끊긴 경우에는 검은 화면에 갇히지 않게 연다
        bool stayDark = finished && planetOverride != null;
        if (!stayDark && !inTitle && !paused) hud.SetActive(true);
        traveling = false;
        if (!stayDark && fadeImage != null) fadeImage.color = new Color(fadeImage.color.r, fadeImage.color.g, fadeImage.color.b, 0f);
    }

    // 비행이 예외로 끊겼을 때: 지금 있는 행성의 하늘·안개·조명·카메라를 되돌린다 (정리 중 또 예외가 나도 나머지 정리는 이어지게)
    void TravelRestoreWorldLook()
    {
        try
        {
            UnloadEarthReturnScene();
            if (planetIndex >= 0 && planetIndex < Balance.Planets.Length && !inTitle)
            {
                var def = Balance.Planets[planetIndex];
                ApplySky(def);
                ApplyAtmosphere(def);
            }
            if (worldReady && probe != null) UpdateCamera();
        }
        catch (System.Exception e) { Debug.LogError("비행 정리 오류: " + e); }
    }

    // 검은 화면(페이드)을 바로 걷는다
    void ClearFade()
    {
        if (fadeImage != null) fadeImage.color = new Color(0f, 0f, 0f, 0f);
    }

    IEnumerator TravelSequence(int p, string label = null, GameObject planetOverride = null, float arriveHold = 0f, string arriveLine = null)
    {
        traveling = true;
        EnsureTravelUI();
        if (pickaxeInstance != null) pickaxeInstance.SetActive(false);
        probeVel = Vector3.zero;
        TravelHidePlanetUi();   // 이륙 장면을 가리지 않게 행성 UI(HUD·알림·안내 카드·빛 기둥·화살표)를 먼저 걷는다
        // 이륙 소리는 일반 이동에서만. 엔딩 비행은 앞 장면(LiftoffSequence·미지의 행성 상승)이 이미 냈다 (두 번 나지 않게)
        bool endingLeg = planetOverride != null || endingFlight;
        // 다시 가는 행성: 비행을 짧게 하고 상호작용·점프 키로 건너뛸 수 있다. 처음 가는 행성과 엔딩 비행은 그대로 보여 준다
        bool quickTrip = !endingLeg && !HbFirstVisitPeek(p);
        float cruiseTime = quickTrip ? TravelTimeRepeat : TravelTime;
        if (!endingLeg) Sfx.Play("takeoff");
        Sfx.StopAmbience();
        // 엔딩 비행(지구·미지의 행성)도 끝에 EnterPlanet(p)로 암석 행성 땅을 만든다: 미리 만들지 않아 도착 프레임이 517~533ms 멈췄다 (-travelbench -endbench)
        PrewarmGround(p);
        if (planetOverride == null) PrebakeAimMeshes();   // 목적지 지표 텍스처를 비행하는 동안 미리 만든다 (착륙 프레임 멈춤 방지, GroundPrewarm.cs)

        // 일반 행성 이동: 세워 둔 탐사선이 화염을 뿜으며 떠오르는 짧은 장면 (처음 가는 행성이면 조금 길게).
        // 엔딩 비행(이미 LiftoffSequence로 이륙했다)과 검은 화면에서 시작하는 비행은 건너뛴다. 끝 무렵 검게 닫힌다
        if (!endingLeg && parkedProbe != null && fadeImage.color.a < 0.5f)
            yield return TravelLiftoff(quickTrip ? TravelLiftRepeat : TravelLiftFirst, quickTrip);
        else
            yield return Fade(fadeImage.color.a, 1f, 0.35f);   // 이미 검은 화면(엔딩의 두 번째 비행)이면 한 프레임 밝아지지 않게 지금 값에서 시작
        TravelLiftCleanup();
        Sfx.TravelLoop(true);
        hud.SetActive(false);

        // ---- 우주 장면 ----
        var root = new GameObject("TravelScene").transform;
        travelRoot = root;
        root.position = TravelOrigin;
        var oldFog = RenderSettings.fog;
        RenderSettings.fog = false;
        ApplySky(Balance.Planets[p], true);   // 배경은 목적지 행성의 하늘 (우주 공간에서 보이는 별과 성운)
        // 떠나온 행성의 태양색·주변광(예: 용암 행성의 붉은 빛)을 쓰지 않고 우주 조명으로 바꾼다.
        // 지구 귀환(엔딩)은 전용 씬에 담고 지구용 조명을 쓴다.
        bool earthReturn = planetOverride != null;
        ApplySpaceLighting(earthReturn);
        if (earthReturn) MoveToEarthReturnScene(root.gameObject);
        cam.farClipPlane = 2000f;

        // 우주선: 지금까지 연 단계 중 가장 높은 단계의 우주선 (1단계 로버는 날지 않으므로 2단계부터)
        int shipIdx = Mathf.Clamp(state.CurrentStage, 1, Balance.Planets.Length - 1);   // (크기 표는 shipTier로 본다)
        // 우주선은 강화 레벨 그대로의 모습 (행성마다 달라지지 않는다). 다만 0단계(probe_stage1)는 바퀴 달린 로버라 우주를 날지 않는다:
        // 오프닝에서 불시착하는 우주선(1단계, probe_ship)으로 난다 (로버가 별 사이를 날지 않게)
        int shipTier = Mathf.Max(1, state.ProbeTier);
        Transform ship = null;
        var shipTpl = TierTemplate(probeTemplates, shipTier);
        if (shipTpl != null)
        {
            var s = Instantiate(shipTpl, root);
            s.SetActive(true);
            // 크기를 3m 정도로 맞춘다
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

        // 추진 화염: 입체 불꽃 (EnginePlume.cs). 2D 불꽃 그림 한 장은 옆에서 보면 납작하고 약해 보인다.
        // 노즐 위치는 우주선 모델의 맨 뒤(-Z)에서 잰다.
        EnginePlume plume = null;
        Vector3 nozzle = new Vector3(0f, 0f, -1.5f);
        if (ship != null)
        {
            var srs = ship.GetComponentsInChildren<Renderer>();
            if (srs.Length > 0)
            {
                Bounds sb = srs[0].bounds;
                foreach (var r in srs) sb.Encapsulate(r.bounds);
                nozzle = new Vector3(sb.center.x - ship.position.x, sb.center.y - ship.position.y, sb.min.z - ship.position.z + 0.15f);
                float shipW = Mathf.Min(sb.size.x, sb.size.y);
                plume = EnginePlume.Create(root, cam, Mathf.Clamp(shipW * 0.38f, 0.45f, 1.4f), 5.5f,
                                           VfxAdditiveMat("Art/VFX/fx_spark.png", null), VfxAdditiveMat(VfxWarpTex, null));
                plume.power = 0.2f;
                plume.HideOuterCones();   // 우주에서 길게 뻗은 푸른 원뿔이 따로 떠 있는 물체처럼 보였다: 흰 심지·불티만 남긴다
            }
        }

        // 목적지 행성: 3D 행성 모델이 있으면 쓰고, 없으면 지표 텍스처를 입힌 구
        // 엔딩 귀환처럼 목적지 모델을 따로 받으면 그 모델(지구)을 쓴다
        Transform planet;
        var planetTpl = planetOverride != null ? planetOverride : planetTemplates[p];
        if (planetTpl != null)
        {
            var pg = Instantiate(planetTpl, root);
            pg.SetActive(true);
            planet = pg.transform;
        }
        else
        {
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(sphere.GetComponent<Collider>());
            sphere.transform.SetParent(root, false);
            sphere.transform.localScale = Vector3.one * 40f;
            var mat = new Material(Shader.Find("Standard"));
            travelMats.Add(mat);
            var spr = LoadSpriteCached(Balance.Planets[p].mapFile);
            if (spr != null) mat.mainTexture = spr.texture;
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(0.35f, 0.12f, 0.05f));
            mat.SetTexture("_EmissionMap", spr != null ? spr.texture : null);
            sphere.GetComponent<Renderer>().sharedMaterial = mat;
            planet = sphere.transform;
        }
        Vector3 planetBaseScale = planet.localScale;

        // 워프 섬광: 출발 직후 진행 방향 앞에서 번쩍인다
        VfxPop(VfxWarpTex, TravelOrigin + new Vector3(0f, 0f, 40f), new Vector2(50f, 50f), 1.6f, new Color(0.9f, 0.85f, 1f, 1f));

        // 별 줄기: 카메라 쪽으로 빠르게 지나가며 속도감을 준다
        // Flow로 만든 별똥 줄기 텍스처(머리는 밝고 꼬리는 흐려짐)를 공유 재질로 재사용한다 (없으면 LineMat 단색)
        var streakMat = StarStreakMat;
        var streaks = TakeStreaks(root, TravelStreakCount);   // 지난 비행의 줄기를 다시 쓴다 (비행마다 160개를 새로 만들고 지우지 않게)
        var rng = new System.Random(p * 31 + 7);
        for (int i = 0; i < streaks.Count; i++)
        {
            var lr = streaks[i];
            var lgo = lr.gameObject;
            lr.sharedMaterial = streakMat;
            lr.useWorldSpace = false;
            lr.positionCount = 2;
            lr.widthMultiplier = (0.06f + (float)rng.NextDouble() * 0.08f) * (streakMat != LineMat ? 2.2f : 1f);   // 텍스처의 번짐 테두리만큼 넓힌다
            float tint = (float)rng.NextDouble();
            Color c = tint < 0.3f ? new Color(0.7f, 0.85f, 1f) : tint < 0.4f ? new Color(1f, 0.85f, 0.7f) : Color.white;
            lr.startColor = new Color(c.r, c.g, c.b, 0f);
            lr.endColor = new Color(c.r, c.g, c.b, 0.9f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lgo.transform.localPosition = RandomStreakPos(rng, (float)rng.NextDouble() * 400f);
        }

        travelLabel.text = label ?? (Balance.Planets[p].name + "으로 비행 중...");
        travelLabel.color = new Color(0.85f, 0.93f, 1f, 0f);
        travelLabel.gameObject.SetActive(false);
        // 새 UI: 비행 문구는 키트의 아래 띠(목적지 + 진행 막대)가 대신한다. 3D 비행 장면은 그대로다
        string tip = label == null ? Balance.Planets[p].desc : null;
        if (quickTrip) tip = KeyLabel(KeyInteract, "F") + " / " + KeyLabel(KeyJump, "Space") + " 건너뛰기";
        HbTravelBegin(travelLabel.text, tip);

        var fadeIn = StartCoroutine(Fade(1f, 0f, 0.45f));
        for (float t = 0f; t < cruiseTime; t += Time.deltaTime)
        {
            float k = t / cruiseTime;
            float dt = Time.deltaTime;
            if (quickTrip && t > TravelSkipGuard && TravelSkipPressed()) break;   // 다시 가는 행성: 키로 건너뛴다 (바로 착륙 페이드)

            // 우주선은 진행 방향(+Z)으로 날고, 살짝 좌우로 기울며 흔들린다
            if (ship != null)
            {
                ship.localPosition = new Vector3(Mathf.Sin(t * 1.3f) * 0.6f, Mathf.Sin(t * 2.1f) * 0.25f, 0f);
                ship.localRotation = Quaternion.Euler(Mathf.Sin(t * 2.1f) * 3f, ShipYawOffset + ProbeYawFix[shipTier], ProbeRollFix[shipTier] + Mathf.Sin(t * 1.3f) * -12f);
            }

            // 추진 화염: 우주선 뒤 노즐에 붙어 따라오고, 속도가 가장 빠른 중반에 가장 길고 밝다
            if (plume != null && ship != null)
            {
                plume.transform.localPosition = ship.localPosition + nozzle;
                plume.transform.localRotation = Quaternion.Euler(Mathf.Sin(t * 2.1f) * 3f, 0f, 0f);
                // 출발 순간 점화(0.2 → 1)로 확 붙고, 이후 속도 곡선을 따른다
                float ignite = Mathf.Clamp01(t / 0.6f);
                plume.power = Mathf.Lerp(0.2f, 0.75f + 0.25f * Mathf.Sin(k * Mathf.PI), ignite * ignite * (3f - 2f * ignite));
            }

            // 카메라: 우주선 뒤 오른쪽 위에서 쫓아가다가 서서히 뒤로 빠진다
            Vector3 camLocal = new Vector3(3.2f - k * 1.2f, 1.6f + k * 0.6f, -7.5f - k * 2f);
            cam.transform.position = TravelOrigin + camLocal;
            cam.transform.LookAt(TravelOrigin + new Vector3(0f, 0.3f, 12f));

            // 목적지 행성이 앞쪽에서 점점 다가온다
            float ease = k * k * (3f - 2f * k);
            planet.localPosition = new Vector3(-18f, 6f - ease * 4f, Mathf.Lerp(900f, 140f, ease));
            planet.localScale = planetBaseScale * Mathf.Lerp(1.2f, 2.2f, ease);
            planet.Rotate(0f, 6f * dt, 0f, Space.Self);

            // 별 줄기 이동 (속도는 중간에 가장 빠르다)
            float speed = Mathf.Lerp(90f, 260f, Mathf.Sin(k * Mathf.PI));
            Sfx.TravelSpeed(Mathf.Sin(k * Mathf.PI));
            foreach (var lr in streaks)
            {
                var tr = lr.transform;
                var pos = tr.localPosition;
                pos.z -= speed * dt;
                if (pos.z < -20f) pos = RandomStreakPos(rng, 400f);
                tr.localPosition = pos;
                float len = speed * 0.06f;
                lr.SetPosition(0, new Vector3(0, 0, len));
                lr.SetPosition(1, Vector3.zero);
            }

            float labelA = Mathf.Clamp01(t / 0.5f) * Mathf.Clamp01((cruiseTime - t) / 0.5f);
            travelLabel.color = new Color(0.85f, 0.93f, 1f, labelA);
            HbTravelProgress(k);
            yield return null;
        }
        HbTravelProgress(1f);

        // 엔딩 귀환: 지구 앞에서 잠깐 머문다.
        // 우주선은 엔진을 줄이며 미끄러지고, 카메라는 뒤로 빠지며 화면 가운데에 지구를 크게 담는다. 그동안 노바가 도착 대사를 한다.
        // 아래 이동 띠는 이 장면이 끝날 때까지 남겨 둔다 (노바 대화 상자는 띠가 떠 있는 동안 화면 위쪽에 뜬다, HbBridgeAccess.cs)
        if (arriveHold > 0f)
        {
            if (!string.IsNullOrEmpty(arriveLine)) NovaSayNow(arriveLine, 4.5f);
            // 마지막 엔딩(3회차 첫 완료)의 지구 도착: 엔딩 곡을 작게 시작한다. 크레딧이 시작되면 제 크기로 커진다 (UnknownPlanet.cs CreditsRoll)
            if (endingFlight && state.IsFinalExpedition && !state.Data.finalSeen) Sfx.PlayScore("ending", EndingMusicArriveLevel, EndingMusicArriveFade, false);
            Vector3 camFrom = cam.transform.position - TravelOrigin;
            Vector3 lookFrom = new Vector3(0f, 0.3f, 12f);
            Vector3 planetFrom = planet.localPosition, scaleFrom = planet.localScale;
            Vector3 shipFrom = ship != null ? ship.localPosition : Vector3.zero;
            float plumeFrom = plume != null ? plume.power : 0f;
            for (float t = 0f; t < arriveHold; t += Time.deltaTime)
            {
                float dt = Time.deltaTime;
                float k = Mathf.Clamp01(t / arriveHold);
                float e = 1f - (1f - k) * (1f - k) * (1f - k);   // 처음엔 빠르게, 끝에서 천천히 멈춘다
                planet.localPosition = Vector3.Lerp(planetFrom, new Vector3(-12f, 3f, 100f), e);
                planet.localScale = Vector3.Lerp(scaleFrom, planetBaseScale * 2.7f, e);
                planet.Rotate(0f, 3f * dt, 0f, Space.Self);
                if (ship != null)
                {
                    float sway = 1f - e, tt = TravelTime + t;
                    ship.localPosition = Vector3.Lerp(shipFrom, new Vector3(0f, 0f, 4f), e)
                                         + new Vector3(Mathf.Sin(tt * 1.3f) * 0.3f, Mathf.Sin(tt * 2.1f) * 0.12f, 0f) * sway;
                    ship.localRotation = Quaternion.Euler(Mathf.Sin(tt * 2.1f) * 3f * sway, ShipYawOffset + ProbeYawFix[shipTier], ProbeRollFix[shipTier] + Mathf.Sin(tt * 1.3f) * -12f * sway);
                }
                if (plume != null && ship != null)
                {
                    plume.transform.localPosition = ship.localPosition + nozzle;
                    plume.power = Mathf.Lerp(plumeFrom, 0.12f, e);   // 엔진을 줄인다
                }
                cam.transform.position = TravelOrigin + Vector3.Lerp(camFrom, new Vector3(4.5f, 1.2f, -12.5f), e);
                cam.transform.LookAt(TravelOrigin + Vector3.Lerp(lookFrom, new Vector3(-7f, 2.5f, 60f), e));
                // 별 줄기도 느려진다
                float speed = Mathf.Lerp(90f, 4f, e);
                foreach (var lr in streaks)
                {
                    var tr = lr.transform;
                    var pos = tr.localPosition;
                    pos.z -= speed * dt;
                    if (pos.z < -20f) pos = RandomStreakPos(rng, 400f);
                    tr.localPosition = pos;
                    lr.SetPosition(0, new Vector3(0, 0, speed * 0.06f));
                }
                yield return null;
            }
        }
        HbTravelEnd();
        StopCoroutine(fadeIn);
        Sfx.TravelLoop(false);
        Sfx.Play("land");

        yield return Fade(fadeImage.color.a, 1f, 0.35f);   // 건너뛰기로 들어오는 페이드 도중이면 지금 값에서 (한 번 밝아지지 않게)
        travelLabel.gameObject.SetActive(false);
        ReleaseTravelMats();
        KeepStreaks(streaks);   // 줄기는 장면과 함께 지우지 않고 다음 비행에 다시 쓴다
        Destroy(root.gameObject);
        travelRoot = null;
        RenderSettings.fog = oldFog;
        cam.farClipPlane = 900f;

        // 하늘·안개·땅을 다시 만든다. 잔돌·대기 입자·행성 효과는 한 프레임에 하나씩 (한 프레임에 몰면 100ms 넘게 멈췄다)
        EnterPlanet(p, true);
        UpdateCamera();
        var envDef = Balance.Planets[p];
        yield return null;
        SpawnGroundScatter(envDef, p);   // 60~85ms (2026-12-16 측정)
        yield return null;
        SpawnAmbientParticles(p);
        yield return null;
        SpawnPlanetFx(p);
        if (planetOverride == null && state.IsBaseBuilt(p)) { yield return null; EnsureReturnFlow(); }   // 귀환 화살표의 길 지도 (24~32ms, ReturnFlow.cs)
        // 행성을 만든 프레임(0.2~0.5초)과 그 뒤 첫 그리기(텍스처·메시 올리기, 입자 미리 채우기)는 화면이 검은 동안 지나가게 두 프레임 기다린다.
        // 바로 페이드를 시작하면 멈춘 화면이 반쯤 밝아진 채로 보이고, 착륙 고리도 검은 화면 뒤에서 이미 반쯤 퍼진다
        yield return null;
        yield return null;
        VfxPop(VfxLandingTex, probe.position + Vector3.up * 0.05f, new Vector2(7f, 7f), 1.2f, Color.white, true);   // 착륙 충격파 링
        if (planetOverride == null)   // 엔딩 비행은 화면을 열지 않는다 (TravelTo의 설명 참고)
        {
            if (!inTitle && !paused) hud.SetActive(true);
            HbTravelLanded(p);   // 새 UI: 도착한 행성 이름을 크게 띄운다
            CrystalRuleLanded(p);
            yield return Fade(1f, 0f, 0.4f);
        }
        traveling = false;
    }

    // ---------- 일반 이동의 짧은 이륙 장면 ----------
    // 조정 값: 길이(초)는 이 두 숫자만 바꾸면 된다. 마지막 TravelLiftFadeTime초 동안 화면이 검게 닫힌다
    public static float EndingMusicArriveLevel = 0.6f;   // 지구 도착 때 엔딩 곡 크기 (크레딧에서 1)
    public static float EndingMusicArriveFade = 4f;
    public static float TravelLiftRepeat = 0.8f;    // 이미 가 본 행성으로 갈 때 (키로 건너뛸 수 있다)
    public static float TravelTimeRepeat = 1.6f;    // 이미 가 본 행성으로 가는 우주 비행 (처음 가는 행성은 TravelTime 3.4초)
    public static float TravelSkipGuard = 0.25f;    // 장면이 바뀐 뒤 이만큼은 건너뛰기 키를 받지 않는다 (출발 키가 그대로 먹지 않게)

    bool TravelSkipPressed() => KeyDown(KeyInteract, KeyCode.F) || KeyDown(KeyJump, KeyCode.Space) || Input.GetKeyDown(KeyCode.Return);
    public static float TravelLiftFirst = 1.45f;    // 이번에 켠 뒤 처음 가는 행성 (조금 더 길게 보여 준다)
    public static float TravelLiftFadeTime = 0.35f;
    public static float TravelLiftSkipFade = 0.25f;  // 이륙을 건너뛸 때 검게 닫히는 시간 (그동안 탐사선은 이어서 떠오른다)
    public static float TravelLiftHeight = 9f;      // 장면 끝까지 떠오르는 높이 (m)
    public static float TravelLiftShake = 0.04f;    // 점화 떨림 (화면 흔들림 설정을 따른다)

    EnginePlume travelLiftPlume;
    Transform travelLiftProbe;
    Vector3 travelLiftFrom;

    IEnumerator TravelLiftoff(float time, bool skippable = false)
    {
        var pt = parkedProbe.transform;
        travelLiftProbe = pt;
        travelLiftFrom = pt.position;
        Bounds b = LiftShipBounds(parkedProbe);
        float size = Mathf.Max(2f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
        Vector3 nozzleOff = new Vector3(b.center.x, b.min.y + 0.15f, b.center.z) - travelLiftFrom;
        travelLiftPlume = MakeLiftPlume(pt.parent, size);   // Story.cs (엔딩 이륙과 같은 화염. 노즐 섬광 판은 LiftNozzleFlare로 꺼 두었다)
        LiftBlobShadow(parkedProbe, true);   // 접지 그림자 판이 탐사선과 함께 떠오르지 않게 (TravelLiftCleanup이 되돌린다)
        float groundY = SurfaceY(b.center.x, b.center.z);
        bool dustDone = false;
        // 카메라 자리: 1인칭 눈 위치 그대로면 탐사선에 붙어 선 경우 선체·기지 속에 들어가 화면이 가려진다.
        // 탐사선 크기에 맞춘 거리·높이로 물러난 자리 중 땅·기지·바위에 가리지 않는 쪽을 고른다 (TravelLiftCamPos)
        Vector3 camPos = TravelLiftCamPos(b, size, groundY);
        GameLog.Write("이륙 장면: 탐사선 크기 " + size.ToString("0.0") + "m, 카메라 거리 " + Vector3.Distance(camPos, b.center).ToString("0.0") + "m, 먼지 방식 " + TravelDustMode);
        Quaternion camRot0 = cam.transform.rotation;
        if ((camPos - cam.transform.position).sqrMagnitude > 0.0001f)
        {
            // 자리를 옮겼다(컷): 첫 프레임부터 탐사선과 그 아래 땅을 본다
            Vector3 l0 = b.center - camPos;
            if (l0.sqrMagnitude > 0.01f) camRot0 = Quaternion.LookRotation(l0);
            cam.transform.SetPositionAndRotation(camPos, camRot0);
        }
        float fadeFrom = fadeImage.color.a;
        time = Mathf.Max(0.4f, time);
        float skipAt = -1f;   // 건너뛴 시각 (-1 = 건너뛰지 않음)
        for (float t = 0f; t < time; t += Mathf.Min(Time.deltaTime, 0.05f))
        {
            float k = t / time;
            float ign = Mathf.Clamp01(t / 0.25f);
            float rise = TravelLiftHeight * k * k;   // 천천히 떠서 점점 빨라진다
            if (!dustDone && t >= TravelDustDelay)
            {
                dustDone = true;
                TravelLiftDust(new Vector3(b.center.x, groundY, b.center.z), size);   // 화염이 땅에 닿는 순간 엔진 아래 땅에서 먼지가 퍼진다
            }
            pt.position = travelLiftFrom + Vector3.up * rise;
            if (travelLiftPlume != null)
            {
                travelLiftPlume.transform.position = pt.position + nozzleOff;
                travelLiftPlume.power = Mathf.Lerp(0.15f, TravelDustMode == 0 ? 1f : TravelLiftPlumePower, ign);   // 3D 먼지면 최대 세기를 낮춰 먼지가 주인공, 빛만이면 예전 세기
            }
            if (travelLiftGlow != null)   // 빛만(TravelDustMode 0): 분사 빛이 땅에 번진다. 점화 때 가장 밝고 탐사선이 멀어지면 잦아든다
            {
                float away = Mathf.Clamp01(rise / (size * 2f + 4f));
                travelLiftGlow.intensity = TravelLiftGlowPeak * ign * (1f - away) * (0.8f + 0.2f * Mathf.PerlinNoise(t * 18f, 0f));
            }
            // 카메라는 제자리에서 떠오르는 탐사선을 올려다본다 (점화 순간에만 살짝 떨린다).
            // 탐사선을 그대로 따라 올려다보면 땅의 먼지가 화면 밖으로 빠지므로 떠오른 높이의 일부만 따라간다
            Vector3 look = b.center + Vector3.up * (rise * TravelLiftLookFollow) - camPos;
            Quaternion want = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : camRot0;
            cam.transform.rotation = Quaternion.Slerp(camRot0, want, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.5f)));
            cam.transform.position = camPos + Random.insideUnitSphere * TravelLiftShake * (1f - k) * HbShakeMul;
            float fadeStart = time - TravelLiftFadeTime;
            // 건너뛰기: 시간을 건너뛰지 않는다(건너뛰면 탐사선이 한 프레임에 수 m 순간이동한다). 탐사선은 하던 대로 떠오르고
            // 화면만 지금 값에서 TravelLiftSkipFade초에 검게 닫는다
            if (skippable && skipAt < 0f && t > TravelSkipGuard && t < fadeStart && TravelSkipPressed())
            {
                skipAt = t;
                fadeFrom = fadeImage.color.a;
            }
            if (skipAt >= 0f)
            {
                float fk = Mathf.Clamp01((t - skipAt) / Mathf.Max(0.05f, TravelLiftSkipFade));
                fadeImage.color = new Color(0f, 0f, 0f, Mathf.Lerp(fadeFrom, 1f, fk));
                if (fk >= 1f) break;
            }
            else if (t >= fadeStart) fadeImage.color = new Color(0f, 0f, 0f, Mathf.Lerp(fadeFrom, 1f, (t - fadeStart) / TravelLiftFadeTime));
            yield return null;
        }
        fadeImage.color = Color.black;
        cam.transform.position = camPos;
    }

    // 탐사선 겉모습 크기: 땅에 깐 접지 그림자 판(BlobShadow, 몸통보다 2.4배 넓다)은 뺀다.
    // 넣으면 크기가 부풀어 카메라가 너무 멀리 물러나 탐사선과 먼지가 화면에 작게 보였다 (12-15 검수: 7.8m로 잡혀 15m 밖에서 봤다)
    static Bounds LiftShipBounds(GameObject go)
    {
        Bounds b = default;
        bool any = false;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (r.gameObject.name == "BlobShadow") continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return any ? b : RendererBounds(go);
    }

    // ---------- 이륙 장면의 카메라 자리 ----------
    // 탐사선에서 크기에 맞춘 거리만큼 물러나 조금 높은 곳에서 본다: 떠오르는 탐사선과 엔진 아래 먼지가 한 화면에 들어온다.
    // 지금 보던 방향에서 가까운 쪽부터 30도씩 돌려 보며, 카메라가 기지·탐사선·바위 속이 아니고
    // 탐사선과 그 아래 땅까지의 시선을 땅·기지·바위가 가리지 않는 첫 자리를 고른다. 그런 자리가 없으면 한 번 더 멀리, 그래도 없으면 높이 올린다.
    // 조정 값 (임시)
    public static float TravelLiftCamDist = 1.9f;        // 탐사선과의 수평 거리 = 탐사선 크기(가장 긴 변) × 이 값
    public static float TravelLiftCamMin = 6.5f;           // 수평 거리의 최소값 (m)
    public static float TravelLiftCamHeight = 0.35f;     // 땅 위 높이 = 탐사선 크기 × 이 값
    public static float TravelLiftCamHeightMin = 1.6f;   // 땅 위 높이의 최소값 (m)
    public static float TravelLiftLookFollow = 0.75f;    // 시선이 떠오르는 탐사선을 따라가는 비율 (1이면 탐사선 가운데, 낮을수록 땅의 먼지가 오래 보인다)
    public static float TravelLiftCamFar = 1.3f;         // 지금 자리를 그대로 쓰는 최대 거리 (위 거리의 배수)
    const int TravelLiftCamDirs = 12;                   // 살펴볼 방향 수 (30도 간격)

    Vector3 TravelLiftCamPos(Bounds ship, float size, float groundY)
    {
        Vector3 cur = cam.transform.position;
        Vector3 focus = ship.center;
        float dist = Mathf.Max(TravelLiftCamMin, size * TravelLiftCamDist);
        float lift = Mathf.Max(TravelLiftCamHeightMin, size * TravelLiftCamHeight);
        bool hasBase = baseRoot != null && baseRoot.gameObject.activeInHierarchy;
        Bounds baseB = hasBase ? RendererBounds(baseRoot.gameObject) : default;

        // 지금 자리가 이미 충분히 멀고 가리는 것이 없으면 그대로 둔다 (보던 구도를 끊지 않는다)
        Vector3 flat = new Vector3(cur.x - focus.x, 0f, cur.z - focus.z);
        // 너무 멀면(TravelLiftCamFar배 넘게) 탐사선과 먼지가 화면에 작게 보여 다시 고른다
        if (flat.magnitude >= dist * 0.9f && flat.magnitude <= dist * TravelLiftCamFar && cur.y >= groundY + TravelLiftCamHeightMin * 0.5f
            && TravelLiftCamClear(cur, ship, baseB, hasBase, groundY)) return cur;

        Vector3 dir0 = flat;
        if (dir0.sqrMagnitude < 0.01f) dir0 = new Vector3(-cam.transform.forward.x, 0f, -cam.transform.forward.z);
        dir0 = dir0.sqrMagnitude > 1e-4f ? dir0.normalized : Vector3.back;
        float edge = Balance.Planets[planetIndex].half - 2f;
        float step = 360f / TravelLiftCamDirs;
        for (int ring = 0; ring < 2; ring++)
        {
            float d = dist * (ring == 0 ? 1f : 1.35f);
            for (int i = 0; i < TravelLiftCamDirs; i++)
            {
                // 0, +30, -30, +60, -60 … 180도 순서 (지금 보던 방향에서 가까운 쪽부터)
                float a = ((i + 1) / 2) * step * ((i & 1) == 1 ? 1f : -1f);
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * dir0;
                Vector3 p = focus + dir * d;
                if (Mathf.Abs(p.x) > edge || Mathf.Abs(p.z) > edge) continue;   // 맵 밖
                p.y = Mathf.Max(SurfaceY(p.x, p.z), groundY) + lift;
                if (TravelLiftCamClear(p, ship, baseB, hasBase, groundY)) return p;
            }
        }
        // 가리지 않는 자리가 없다: 보던 방향으로 물러나 탐사선 크기만큼 더 높이 올라가 내려다본다
        Vector3 q = focus + dir0 * dist;
        q.x = Mathf.Clamp(q.x, -edge, edge);
        q.z = Mathf.Clamp(q.z, -edge, edge);
        q.y = Mathf.Max(SurfaceY(q.x, q.z), groundY) + lift + size;
        return q;
    }

    // 카메라 자리 p가 기지·탐사선·바위 속이 아니고, 탐사선 가운데와 엔진 아래 땅까지 보이는지
    bool TravelLiftCamClear(Vector3 p, Bounds ship, Bounds baseB, bool hasBase, float groundY)
    {
        Bounds shipPad = ship; shipPad.Expand(2f);
        if (shipPad.Contains(p)) return false;
        Bounds basePad = baseB; basePad.Expand(2f);
        if (hasBase && basePad.Contains(p)) return false;
        for (int i = 0; i < obstacles.Count; i++)
        {
            Bounds op = obstacles[i]; op.Expand(1f);
            if (op.Contains(p)) return false;
        }
        Vector3 dust = new Vector3(ship.center.x, groundY + 0.3f, ship.center.z);
        if (!TravelLiftSightClear(p, ship.center, baseB, hasBase)) return false;
        if (!TravelLiftSightClear(p, dust, baseB, hasBase)) return false;
        // 땅: 엔진 아래 땅까지의 시선이 중간에 언덕에 묻히지 않는지
        for (int i = 1; i < 8; i++)
        {
            Vector3 s = Vector3.Lerp(p, dust, i / 8f);
            if (s.y < SurfaceY(s.x, s.z) + 0.15f) return false;
        }
        return true;
    }

    // p에서 target까지 기지·바위 상자가 가리지 않는지 (target이 그 상자 안에 있으면 그 상자는 보지 않는다: 기지 바로 곁에 세운 탐사선)
    bool TravelLiftSightClear(Vector3 p, Vector3 target, Bounds baseB, bool hasBase)
    {
        Vector3 to = target - p;
        float len = to.magnitude;
        if (len < 0.01f) return true;
        var ray = new Ray(p, to / len);
        if (hasBase && !baseB.Contains(target) && baseB.IntersectRay(ray, out float hb) && hb < len) return false;
        for (int i = 0; i < obstacles.Count; i++)
        {
            if (i == parkedObstacle) continue;   // 세워 둔 탐사선 자신 (바라보는 대상)
            var o = obstacles[i];
            Bounds os = new Bounds(o.center, o.size * ShrinkOf(o));   // 바위 모양은 상자보다 작다 (Blocked와 같은 비율)
            if (os.Contains(target)) continue;
            if (os.IntersectRay(ray, out float ho) && ho < len) return false;
        }
        return true;
    }

    // 이륙 장면이 끝났거나 끊겼을 때: 화염을 지우고 탐사선을 제자리로 (행성을 다시 만들기 전에 끊기면 떠 있는 채로 남지 않게)
    void TravelLiftCleanup()
    {
        TravelDustClear();   // 3D 먼지 입자·바닥 빛 번짐도 함께 지운다 (travelDustGos)
        if (travelLiftPlume != null) Destroy(travelLiftPlume.gameObject);
        travelLiftPlume = null;
        if (travelLiftProbe != null) travelLiftProbe.position = travelLiftFrom;
        if (travelLiftProbe != null) LiftBlobShadow(travelLiftProbe.gameObject, false);
        travelLiftProbe = null;
    }

    // ---------- 이륙 바닥 먼지 ----------
    // TravelDustMode로 고른다 (숫자 하나만 바꾸면 된다):
    //  1 = 3D 흙먼지: 파티클 시스템 두 개. 엔진 아래 땅에서 연기 덩이가 바닥을 타고 방사형으로 밀려나며 굴러 오르고(속도는 빠르게 줄고 크기는 커진다),
    //      가운데에서는 몇 덩이가 위로 말려 오른다. 함께 작은 돌·흙 덩이(잔돌과 같은 울퉁불퉁한 메시·재질, 조명을 받는다)가 튀어 땅에 튕긴다.
    //      예전의 땅에 눕힌 평면 고리 그림은 없앴다 (낮은 카메라에서 납작한 판으로 보였다)
    //  0 = 빛만: 예전처럼 분사 화염을 제 세기(1)로 내고, 엔진 아래 땅에 빛 번짐(점광원)만 깐다. 먼지 입자는 없다
    // 연기는 코드로 만든 부드러운 연기 덩이 그림(위는 밝고 아래는 그늘)을 Sprites/Default(알파 혼합)로 그리고 행성별 먼지 색을 곱한다.
    // 크기는 탐사선 크기(가장 긴 변, 2~12m)에 맞춘다. 카메라는 6.5m 이상 떨어져 본다 (TravelLiftCamMin)
    // 조정 값
    // 2026-12-15 연출 검수(1/30초 고정 연속 캡처, 암석·얼음·용암): 3D 먼지는 1.45초 이륙 동안 제대로 자라지 못하고, 암석에서는 멀리 퍼진 갈색 안개 벽처럼,
    //   얼음에서는 눈과 섞여 거의 안 보였다. 빛만(0)이 땅과 만나는 선이 깔끔해 기본값을 0으로 되돌렸다. 1은 비교용으로 남긴다
    public static int TravelDustMode = 0;               // 0 = 빛만(분사 빛·바닥 빛 번짐), 1 = 3D 흙먼지(연기 입자 + 튀는 잔돌)
    public static float TravelDustDelay = 0.1f;        // 점화 뒤 먼지가 시작되는 시간 (화염이 땅에 닿는 순간)
    public static int TravelDustSmoke = 26;            // 바닥을 타고 밀려나는 연기 덩이 수
    public static int TravelDustRiseSmoke = 7;         // 가운데에서 말려 오르는 연기 덩이 수
    public static float TravelDustSmokeSize = 0.55f;   // 연기 덩이 처음 크기 = 탐사선 크기 × 이 값 (사는 동안 TravelDustSmokeGrow배까지 커진다)
    public static float TravelDustSmokeGrow = 2.2f;
    public static float TravelDustSmokeSpeed = 2.6f;   // 밀려나는 처음 속도 = 탐사선 크기 × 이 값 (m/s). 공기 저항(TravelDustDrag)으로 빠르게 준다
    public static float TravelDustDrag = 2.4f;
    public static float TravelDustCurl = 0.35f;        // 밀려나며 위로 말려 오르는 속도 = 탐사선 크기 × 이 값 (m/s, 사는 동안 커진다)
    public static float TravelDustSmokeLife = 2.4f;    // 연기 수명 (초). 이륙 장면이 먼저 끝나면 검은 화면 뒤에서 지운다
    public static float TravelDustAlpha = 0.85f;       // 연기 최대 불투명도
    public static int TravelDustStones = 18;           // 튀는 작은 돌·흙 덩이 수
    public static float TravelDustStoneMin = 0.05f, TravelDustStoneMax = 0.16f;   // 돌 크기 (m, 탐사선 크기 6m 기준. 크기에 비례)
    public static float TravelDustStoneSpeed = 6f;     // 돌이 튀는 수평 속도 (m/s)
    public static float TravelLiftPlumePower = 0.7f;   // 3D 먼지일 때 이륙 화염 최대 세기 (먼지보다 튀지 않게). 빛만이면 1
    public static float TravelLiftGlowPeak = 2.2f;     // 빛만일 때 땅에 번지는 빛의 최대 세기
    // 행성별 먼지 색 (암석, 얼음, 크리스탈, 용암). 알파 혼합이라 땅보다 어둡거나 다른 색이어야 보인다:
    // 얼음은 흰 땅 위에서 보이게 그늘진 푸른 회색, 용암은 빛이 아니라 검은 재
    public static readonly Color[] TravelDustColor =
    {
        new Color(0.52f, 0.44f, 0.36f), new Color(0.5f, 0.6f, 0.74f), new Color(0.46f, 0.38f, 0.58f), new Color(0.11f, 0.09f, 0.085f),
    };
    // 행성별 바닥 빛 번짐 색 (빛만일 때): 용암은 붉게
    static readonly Color[] TravelLiftGlowColor =
    {
        new Color(1f, 0.72f, 0.48f), new Color(0.75f, 0.9f, 1f), new Color(0.85f, 0.7f, 1f), new Color(1f, 0.45f, 0.2f),
    };
    // 용암: 검은 재 사이로 붉은 불티가 몇 개 섞인다 (a = 섞는 비율, 0이면 없음)
    public static readonly Color[] TravelDustEmberColor =
    {
        new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f), new Color(1f, 0.38f, 0.12f, 0.25f),
    };

    readonly List<GameObject> travelDustGos = new List<GameObject>();   // 먼지 입자·바닥 빛 (TravelDustClear가 지운다)
    Light travelLiftGlow;
    Transform travelDustFloor;   // 튀는 돌이 튕길 땅 높이의 평면

    void TravelLiftDust(Vector3 ground, float size)
    {
        int pi = Mathf.Clamp(planetIndex, 0, TravelDustColor.Length - 1);
        size = Mathf.Clamp(size, 2f, 12f);
        if (TravelDustMode == 0)
        {
            // 빛만: 엔진 아래 땅 바로 위의 점광원 (세기는 TravelLiftoff가 매 프레임 맞춘다)
            var go = new GameObject("LiftGroundGlow");
            go.transform.position = ground + Vector3.up * 0.5f;
            travelLiftGlow = go.AddComponent<Light>();
            travelLiftGlow.type = LightType.Point;
            travelLiftGlow.color = TravelLiftGlowColor[Mathf.Min(pi, TravelLiftGlowColor.Length - 1)];
            travelLiftGlow.range = size * 2.5f + 5f;
            travelLiftGlow.shadows = LightShadows.None;
            travelLiftGlow.intensity = 0f;
            travelDustGos.Add(go);
            return;
        }
        try
        {
            TravelDustSmokeBurst(ground, size, pi);
            TravelDustStoneBurst(ground, size, pi);
        }
        catch (System.Exception e) { Debug.LogWarning("이륙 먼지 만들기 실패: " + e.Message); }
    }

    // 연기: 바닥을 타고 방사형으로 밀려나는 덩이 + 가운데에서 말려 오르는 덩이
    void TravelDustSmokeBurst(Vector3 ground, float size, int pi)
    {
        var mat = TravelDustPuffMat();
        if (mat == null) return;
        var go = new GameObject("LiftDustSmoke");
        go.transform.position = ground;
        travelDustGos.Add(go);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = Mathf.Max(1, TravelDustSmoke + TravelDustRiseSmoke + 8);
        main.startLifetime = TravelDustSmokeLife;
        main.gravityModifier = 0f;
        var emission = ps.emission; emission.enabled = false;
        var shape = ps.shape; shape.enabled = false;

        // 공기 저항: 처음엔 빠르게 밀려나다 금방 느려진다
        var lim = ps.limitVelocityOverLifetime;
        lim.enabled = true;
        lim.limit = 1000f;
        lim.drag = TravelDustDrag;
        lim.multiplyDragByParticleSize = false;
        lim.multiplyDragByParticleVelocity = false;
        // 밀려나며 위로 말려 오른다 (처음 0 → 끝 무렵 TravelDustCurl)
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        // 세 축은 같은 모드(곡선)여야 한다: 섞으면 "Particle Velocity curves must all be in the same mode" 오류가 매 프레임 쌓인다
        vel.x = new ParticleSystem.MinMaxCurve(0f, AnimationCurve.Constant(0f, 1f, 0f));
        vel.z = new ParticleSystem.MinMaxCurve(0f, AnimationCurve.Constant(0f, 1f, 0f));
        vel.y =new ParticleSystem.MinMaxCurve(size * TravelDustCurl, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.35f, 0.6f), new Keyframe(1f, 1f)));
        // 커진다 (빨리 부풀고 천천히)
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.25f, 0.8f, 1.2f, 1.2f), new Keyframe(1f, 1f)));
        // 나타나자마자 진해졌다가 천천히 옅어진다
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.06f), new GradientAlphaKey(0.75f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);

        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.sharedMaterial = mat;
        pr.sortMode = ParticleSystemSortMode.Distance;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        pr.maxParticleSize = 4f;   // 카메라에 가까이 온 덩이가 화면을 다 덮지 않게 (화면 높이 배율)

        Color baseC = TravelDustColor[pi];
        Color ember = pi < TravelDustEmberColor.Length ? TravelDustEmberColor[pi] : Color.clear;
        // 위에서 비치는 빛을 흉내 낸다: 해(방향광)가 있으면 그 색을 조금 섞는다 (연기 재질은 빛을 받지 않는다)
        var sun = RenderSettings.sun;
        Color lightTint = sun != null && sun.isActiveAndEnabled ? Color.Lerp(Color.white, sun.color, 0.35f) : Color.white;
        var ep = new ParticleSystem.EmitParams();
        float a0 = Random.value * 360f;
        int nLow = Mathf.Max(0, TravelDustSmoke), nRise = Mathf.Max(0, TravelDustRiseSmoke);
        for (int i = 0; i < nLow + nRise; i++)
        {
            bool rise = i >= nLow;
            int j = rise ? i - nLow : i, cnt = rise ? nRise : nLow;
            float ang = (a0 + j * 360f / Mathf.Max(1, cnt) + Random.Range(-12f, 12f)) * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            float s = size * TravelDustSmokeSize * Random.Range(0.75f, 1.2f) * (rise ? 1.1f : 1f);
            float grow = TravelDustSmokeGrow * Random.Range(0.85f, 1.15f);
            ep.startSize = s * grow;   // sizeOverLifetime가 0.45배에서 시작해 1배까지 키운다
            // 덩이 가운데를 반지름의 절반쯤 띄워 아래만 땅에 살짝 묻힌다 (땅을 뚫고 잘린 선이 크게 보이지 않게)
            ep.position = ground + dir * size * (rise ? 0.12f : 0.3f) + Vector3.up * (s * 0.35f);
            ep.velocity = rise
                ? dir * size * Random.Range(0.15f, 0.4f) + Vector3.up * size * Random.Range(0.9f, 1.4f)
                : dir * size * TravelDustSmokeSpeed * Random.Range(0.75f, 1.25f) + Vector3.up * size * Random.Range(0f, 0.15f);
            ep.rotation = Random.Range(0f, 360f);
            ep.startLifetime = TravelDustSmokeLife * Random.Range(0.8f, 1.15f);
            float shade = Random.Range(0.82f, 1.08f);
            Color c = new Color(baseC.r * lightTint.r * shade, baseC.g * lightTint.g * shade, baseC.b * lightTint.b * shade, TravelDustAlpha);
            if (ember.a > 0f && Random.value < ember.a) c = new Color(Mathf.Lerp(baseC.r, ember.r, 0.55f), Mathf.Lerp(baseC.g, ember.g, 0.55f), Mathf.Lerp(baseC.b, ember.b, 0.55f), TravelDustAlpha);
            ep.startColor = c;
            ps.Emit(ep, 1);
        }
        ps.Play();
    }

    // 튀는 작은 돌·흙 덩이: 행성 잔돌과 같은 울퉁불퉁한 메시·재질 (조명·그림자 받는다). 땅 높이 평면에 튕긴다
    void TravelDustStoneBurst(Vector3 ground, float size, int pi)
    {
        int n = Mathf.Max(0, TravelDustStones);
        if (n == 0) return;
        Material mat = ScatterMaterial(pi, 0);   // 행성 잔돌과 같은 돌 재질 (지면 무늬, 용암은 현무암)
        if (mat == null) return;
        var go = new GameObject("LiftDustStones");
        go.transform.position = ground;
        travelDustGos.Add(go);
        if (travelDustFloor == null)
        {
            travelDustFloor = new GameObject("LiftDustFloor").transform;
            travelDustGos.Add(travelDustFloor.gameObject);
        }
        travelDustFloor.position = ground + Vector3.up * 0.02f;
        travelDustFloor.rotation = Quaternion.identity;

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = n + 4;
        main.gravityModifier = 1.3f;
        main.startSize3D = true;
        main.startRotation3D = true;
        var emission = ps.emission; emission.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.separateAxes = true;
        rot.x = new ParticleSystem.MinMaxCurve(-9f, 9f);
        rot.y = new ParticleSystem.MinMaxCurve(-9f, 9f);
        rot.z = new ParticleSystem.MinMaxCurve(-9f, 9f);
        var sol = ps.sizeOverLifetime;   // 끝 무렵 작아지며 사라진다
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 1f), new Keyframe(1f, 0f)));
        var colm = ps.collision;
        colm.enabled = true;
        colm.type = ParticleSystemCollisionType.Planes;
        colm.SetPlane(0, travelDustFloor);
        colm.bounce = new ParticleSystem.MinMaxCurve(0.2f, 0.4f);
        colm.dampen = new ParticleSystem.MinMaxCurve(0.4f, 0.6f);
        colm.radiusScale = 0.5f;

        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Mesh;
        pr.mesh = LiftStoneMesh();
        pr.alignment = ParticleSystemRenderSpace.World;
        pr.sharedMaterial = mat;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = true;

        float k = size / 6f;   // 돌 크기는 탐사선 크기에 비례 (6m 기준)
        var ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < n; i++)
        {
            float ang = Random.Range(0f, Mathf.PI * 2f);
            Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            float d = Random.Range(TravelDustStoneMin, TravelDustStoneMax) * k;
            ep.startSize3D = new Vector3(d, d * Random.Range(0.55f, 0.9f), d * Random.Range(0.75f, 1.1f));
            ep.rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
            ep.position = ground + dir * size * Random.Range(0.1f, 0.35f) + Vector3.up * 0.15f;
            ep.velocity = dir * TravelDustStoneSpeed * Mathf.Sqrt(k) * Random.Range(0.5f, 1.2f) + Vector3.up * Random.Range(2f, 4.5f) * Mathf.Sqrt(k);
            ep.startLifetime = Random.Range(1.1f, 1.7f);
            ep.startColor = Color.white;
            ps.Emit(ep, 1);
        }
        ps.Play();
    }

    // 튀는 돌 메시: 잔돌(EnvDetail.cs)의 울퉁불퉁한 돌 모양 하나 (지름 약 1). 게임 중 한 번만 만든다
    static Mesh liftStoneMesh;
    static Mesh LiftStoneMesh()
    {
        if (liftStoneMesh != null) return liftStoneMesh;
        EnsureScatterShapes();
        var sd = stoneShapes != null && stoneShapes.Length > 0 ? stoneShapes[0] : null;
        if (sd == null) return liftStoneMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var m = new Mesh { name = "LiftStone" };
        m.vertices = sd.v;
        m.normals = sd.n;
        m.uv = sd.uv;
        m.triangles = sd.t;
        m.RecalculateBounds();
        return liftStoneMesh = m;
    }

    // 코드로 만든 연기 덩이 그림, Sprites/Default(알파 혼합) 재질. 게임 중 한 번만 만든다
    static Material travelDustPuffMat;
    static Material TravelDustPuffMat()
    {
        if (travelDustPuffMat != null) return travelDustPuffMat;
        var shader = Shader.Find("Sprites/Default");
        if (shader == null) return null;
        const int n = 128;
        var px = new Color32[n * n];
        // 연기 덩이 모양: 겹친 둥근 덩어리 몇 개 (항상 같은 모양)
        var rnd = new System.Random(8);
        const int blobs = 9;
        var bc = new Vector2[blobs];
        var br = new float[blobs];
        for (int i = 0; i < blobs; i++)
        {
            double ang = rnd.NextDouble() * System.Math.PI * 2.0, rad = 0.12 + rnd.NextDouble() * 0.3;
            bc[i] = new Vector2((float)(System.Math.Cos(ang) * rad), (float)(System.Math.Sin(ang) * rad * 0.85) - 0.05f);
            br[i] = 0.24f + (float)rnd.NextDouble() * 0.18f;
        }
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                // 잔 결: 두 겹 펄린 잡음
                float grain = 0.65f * Mathf.PerlinNoise(x * 0.07f + 26.2f, y * 0.07f + 4.7f)
                            + 0.35f * Mathf.PerlinNoise(x * 0.19f + 91.3f, y * 0.19f + 75.8f);
                float d = 0f;
                for (int i = 0; i < blobs; i++)
                {
                    float dx = u - bc[i].x, dy = v - bc[i].y;
                    d += Mathf.Exp(-(dx * dx + dy * dy) / (br[i] * br[i]) * 2f);
                }
                float a = (1f - Mathf.Exp(-d * 1.8f)) * Mathf.Lerp(0.65f, 1f, grain);
                a *= 1f - Mathf.SmoothStep(0.78f, 1f, r);
                // 위는 밝고 아래·가장자리는 그늘: 납작한 판이 아니라 빛을 받는 덩어리로 보이게
                float shade = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(0.5f + 0.65f * v)) * Mathf.Lerp(0.8f, 1f, grain);
                byte s = (byte)Mathf.RoundToInt(Mathf.Clamp01(shade) * 255f);
                px[y * n + x] = new Color32(s, s, s, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
            }
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "DustPuff" };
        tex.SetPixels32(px);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Trilinear;
        tex.Apply(true, true);
        travelDustPuffMat = new Material(shader) { name = "LiftDustSmoke", mainTexture = tex };
        return travelDustPuffMat;
    }

    void TravelDustClear()
    {
        for (int i = 0; i < travelDustGos.Count; i++)
            if (travelDustGos[i] != null) Destroy(travelDustGos[i]);
        travelDustGos.Clear();
        travelLiftGlow = null;
        travelDustFloor = null;
    }

    // ---------- 이륙·비행 동안 행성 UI 숨기기 ----------
    // 키트 HUD(목표·광물·행동 안내·나침반)·옛 HUD·알림 카드·큰 안내 카드·배너, 월드 표지(빛 기둥·귀환 화살표·광물 표식·재해 원·쌓임 숫자).
    // 되돌리기: HUD·화살표·표식·쌓임 숫자·안내 카드는 탐사 화면으로 돌아오면 각자의 매 프레임 갱신이 다시 띄운다.
    // 빛 기둥만 여기서 끈 것을 TravelShowPlanetUi(TravelTo의 정리 단계)가 되돌린다
    bool travelBeamsHidden;

    void TravelHidePlanetUi()
    {
        if (hud != null) hud.SetActive(false);
        HbUiKit.HbHud.SetVisible(false, 0.12f);   // 다리도 비행 중(HbExploring=false)이면 숨기지만 0.25초 늦다
        HbUiKit.HbToast.ClearAll();
        HbUiKit.HbScreenFx.BannerHide();
        if (bigCur != null && !bigHidden) { bigHidden = true; BigCardHide(true); }   // 큰 안내 카드: 남은 시간을 멈추고 내린다 (도착 뒤 다시 뜬다)
        if (hazardPhase != HazardPhase.Idle) ResetHazard();   // 재해 원·낙하물·경고 띠
        HbOreMarksClear();
        if (returnArrows != null) SetReturnArrowsActive(false);
        if (unknownGroundArrow != null) unknownGroundArrow.gameObject.SetActive(false);
        if (pileLabel != null) pileLabel.gameObject.SetActive(false);
        if (!travelBeamsHidden)
        {
            travelBeamsHidden = true;
            foreach (var d in deposits)
            {
                if (d.beam != null) d.beam.enabled = false;
                if (d.core != null) d.core.enabled = false;
            }
        }
    }

    void TravelShowPlanetUi()
    {
        if (!travelBeamsHidden) return;
        travelBeamsHidden = false;
        if (hazardBeamsHidden) return;   // 방전 폭풍이 끈 상태면 재해 쪽이 되돌린다
        foreach (var d in deposits)
        {
            if (d.beam != null) d.beam.enabled = true;
            if (d.core != null) d.core.enabled = true;
        }
    }

    // ---------- 별 줄기 재사용 ----------
    const int TravelStreakCount = 160;
    readonly List<LineRenderer> streakPool = new List<LineRenderer>();

    List<LineRenderer> TakeStreaks(Transform parent, int count)
    {
        var list = new List<LineRenderer>(count);
        for (int i = streakPool.Count - 1; i >= 0 && list.Count < count; i--)
        {
            var lr = streakPool[i];
            streakPool.RemoveAt(i);
            if (lr == null) continue;   // 장면 전환 등으로 이미 지워졌다
            lr.transform.SetParent(parent, false);
            lr.gameObject.SetActive(true);
            list.Add(lr);
        }
        while (list.Count < count)
        {
            var lgo = new GameObject("Streak");
            lgo.transform.SetParent(parent, false);
            list.Add(lgo.AddComponent<LineRenderer>());
        }
        return list;
    }

    // 비행 장면을 지우기 전에 줄기를 떼어 숨겨 둔다
    void KeepStreaks(List<LineRenderer> list)
    {
        if (streakHolder == null)
        {
            streakHolder = new GameObject("StreakPool").transform;
            streakHolder.gameObject.SetActive(false);
        }
        foreach (var lr in list)
        {
            if (lr == null) continue;
            lr.transform.SetParent(streakHolder, false);
            streakPool.Add(lr);
        }
        list.Clear();
    }
    Transform streakHolder;

    void ReleaseTravelMats()
    {
        foreach (var m in travelMats) if (m != null) Destroy(m);
        travelMats.Clear();
    }

    static Vector3 RandomStreakPos(System.Random rng, float z)
    {
        // 우주선 주변 통로를 비워 두고 바깥쪽에 흩뿌린다
        float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
        float r = 9f + (float)rng.NextDouble() * 40f;   // 카메라 바로 앞을 지나가지 않게
        return new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r * 0.6f, z + (float)rng.NextDouble() * 40f);
    }
}
