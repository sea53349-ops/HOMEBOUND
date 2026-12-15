using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 행성 이동 연출: 1~4 키로 열린 행성을 고르면 우주선이 별 사이를 날아가 목적지 행성에 다가간 뒤 착륙한다.
// 연출은 행성 맵과 멀리 떨어진 하늘 위(TravelOrigin)에 임시로 만들고, 끝나면 지운다.
public partial class GameManager
{
    bool traveling;
    Text travelText;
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
        bool finished = false;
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
                break;
            }
            yield return cur;
        }
        finished = true;

        // 정리: 어떤 경로로 끝나도 이 행동을 보장한다
        TravelLiftCleanup();   // 이륙 장면 도중 끊겼다면 탐사선 자리·화염을 되돌린다
        if (travelRoot != null) Destroy(travelRoot.gameObject);   // 예외로 끊겼을 때 남은 임시 장면을 치운다
        travelRoot = null;
        ReleaseTravelMats();
        Sfx.TravelLoop(false);
        RenderSettings.fog = true;
        cam.farClipPlane = 900f;
        if (travelLabel != null) travelLabel.gameObject.SetActive(false);
        HbTravelEnd();   // 새 UI: 예외로 끊겼을 때도 키트의 이동 띠를 걷는다
        // 엔딩 비행(지구·미지의 행성)은 검은 화면인 채로 끝낸다: 다음 화면(탐사 결과·감사 문구)을 부르는 쪽이 화면을 연다.
        // 여기서 열면 암석 행성과 HUD가 잠깐 보인 뒤에야 결과 창이 뜬다. 예외로 끊긴 경우에는 검은 화면에 갇히지 않게 연다
        bool stayDark = finished && planetOverride != null;
        if (!stayDark && !inTitle && !paused) hud.SetActive(true);
        traveling = false;
        if (finished && !stayDark && fadeImage != null) fadeImage.color = new Color(fadeImage.color.r, fadeImage.color.g, fadeImage.color.b, 0f);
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
        Sfx.Play("takeoff");
        SpawnPing(probe.position, 3.5f);   // 이륙 먼지 링 (기존 파동 재사용)
        VfxPop(VfxSteamTex, probe.position, new Vector2(5f, 5f), 1.8f, new Color(1f, 1f, 1f, 0.75f), false, 2.5f);   // 이륙 증기
        Sfx.StopAmbience();

        // 일반 행성 이동: 세워 둔 탐사선이 화염을 뿜으며 떠오르는 짧은 장면 (처음 가는 행성이면 조금 길게).
        // 엔딩 비행(이미 LiftoffSequence로 이륙했다)과 검은 화면에서 시작하는 비행은 건너뛴다. 끝 무렵 검게 닫힌다
        if (planetOverride == null && !endingFlight && parkedProbe != null && fadeImage.color.a < 0.5f)
            yield return TravelLiftoff(HbFirstVisitPeek(p) ? TravelLiftFirst : TravelLiftRepeat);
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
        travelLabel.gameObject.SetActive(!UseNewUi);
        // 새 UI: 비행 문구는 키트의 아래 띠(목적지 + 진행 막대)가 대신한다. 3D 비행 장면은 그대로다
        HbTravelBegin(travelLabel.text, label == null ? Balance.Planets[p].desc : null);

        var fadeIn = StartCoroutine(Fade(1f, 0f, 0.45f));
        for (float t = 0f; t < TravelTime; t += Time.deltaTime)
        {
            float k = t / TravelTime;
            float dt = Time.deltaTime;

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

            float labelA = Mathf.Clamp01(t / 0.5f) * Mathf.Clamp01((TravelTime - t) / 0.5f);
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

        yield return Fade(0f, 1f, 0.35f);
        travelLabel.gameObject.SetActive(false);
        ReleaseTravelMats();
        KeepStreaks(streaks);   // 줄기는 장면과 함께 지우지 않고 다음 비행에 다시 쓴다
        Destroy(root.gameObject);
        travelRoot = null;
        RenderSettings.fog = oldFog;
        cam.farClipPlane = 900f;

        EnterPlanet(p);   // 하늘·안개·땅을 다시 만든다
        UpdateCamera();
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
    public static float TravelLiftRepeat = 1.0f;    // 이미 가 본 행성으로 갈 때
    public static float TravelLiftFirst = 1.45f;    // 이번에 켠 뒤 처음 가는 행성 (조금 더 길게 보여 준다)
    public static float TravelLiftFadeTime = 0.35f;
    public static float TravelLiftHeight = 9f;      // 장면 끝까지 떠오르는 높이 (m)
    public static float TravelLiftShake = 0.04f;    // 점화 떨림 (화면 흔들림 설정을 따른다)

    EnginePlume travelLiftPlume;
    Transform travelLiftProbe;
    Vector3 travelLiftFrom;

    IEnumerator TravelLiftoff(float time)
    {
        var pt = parkedProbe.transform;
        travelLiftProbe = pt;
        travelLiftFrom = pt.position;
        Bounds b = RendererBounds(parkedProbe);
        float size = Mathf.Max(2f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
        Vector3 nozzleOff = new Vector3(b.center.x, b.min.y + 0.15f, b.center.z) - travelLiftFrom;
        travelLiftPlume = MakeLiftPlume(pt.parent, size);   // Story.cs (엔딩 이륙과 같은 화염)
        Vector3 camPos = cam.transform.position;
        Quaternion camRot0 = cam.transform.rotation;
        float fadeFrom = fadeImage.color.a;
        time = Mathf.Max(0.4f, time);
        for (float t = 0f; t < time; t += Mathf.Min(Time.deltaTime, 0.05f))
        {
            float k = t / time;
            float ign = Mathf.Clamp01(t / 0.25f);
            float rise = TravelLiftHeight * k * k;   // 천천히 떠서 점점 빨라진다
            pt.position = travelLiftFrom + Vector3.up * rise;
            if (travelLiftPlume != null)
            {
                travelLiftPlume.transform.position = pt.position + nozzleOff;
                travelLiftPlume.power = Mathf.Lerp(0.15f, 1f, ign);
            }
            // 카메라는 제자리에서 떠오르는 탐사선을 올려다본다 (점화 순간에만 살짝 떨린다)
            Vector3 look = b.center + Vector3.up * rise - camPos;
            Quaternion want = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : camRot0;
            cam.transform.rotation = Quaternion.Slerp(camRot0, want, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.5f)));
            cam.transform.position = camPos + Random.insideUnitSphere * TravelLiftShake * (1f - k) * HbShakeMul;
            float fadeStart = time - TravelLiftFadeTime;
            if (t >= fadeStart) fadeImage.color = new Color(0f, 0f, 0f, Mathf.Lerp(fadeFrom, 1f, (t - fadeStart) / TravelLiftFadeTime));
            yield return null;
        }
        fadeImage.color = Color.black;
        cam.transform.position = camPos;
    }

    // 이륙 장면이 끝났거나 끊겼을 때: 화염을 지우고 탐사선을 제자리로 (행성을 다시 만들기 전에 끊기면 떠 있는 채로 남지 않게)
    void TravelLiftCleanup()
    {
        if (travelLiftPlume != null) Destroy(travelLiftPlume.gameObject);
        travelLiftPlume = null;
        if (travelLiftProbe != null) travelLiftProbe.position = travelLiftFrom;
        travelLiftProbe = null;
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
