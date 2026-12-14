using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 마지막 무대: 미지의 행성 (Docs/ENDING_PLAN.md)
//  - 3회차 귀환 준비를 마치고 5를 누르면, 지구 대신 신호 좌표의 미지의 행성으로 날아간다 (엔딩으로 가는 장면)
//  - 행성 맵·채굴·기지 규칙은 쓰지 않는 짧은 무대다: 행성 맵과 멀리 떨어진 하늘 위(UnknownOrigin)에 따로 만든다.
//    카메라가 지점을 옮겨 다니고, 플레이어는 상호작용 키(F)를 길게 눌러 신호탑 셋을 되살린 뒤 앞선 탐사대의 잔해에서 기록을 연다
//  - 기록을 읽으면 지구로 귀환 → 크레딧 → 자유 탐사로 넘어간다 (GameManager.FinalEnding)
//  - 그림: 지면 Art/surface_unknown_v1.png (Gemini 나노바나나3), 모델: 수정 탑·잔해 (Gemini 컨셉 → VARCO 3D),
//    신호탑·탐사선 잔해·행성 모델은 예전에 만든 것을 쓴다. 파일이 없으면 코드로 만든 대체물을 쓴다
public partial class GameManager
{
    static readonly Vector3 UnknownOrigin = new Vector3(0f, 9000f, 0f);   // 행성 맵(0 근처)·비행 장면(5000)과 겹치지 않는 높이
    const float UnknownHoldTime = 1.4f;                                    // F를 이만큼 누르고 있으면 복구된다

    // 신호탑·잔해 위치 (무대 원점 기준, 착륙한 탐사선이 원점)
    static readonly Vector3[] UnknownTowerPos = { new Vector3(-40f, 0f, 44f), new Vector3(48f, 0f, 36f), new Vector3(6f, 0f, 96f) };
    static readonly Vector3 UnknownWreckPos = new Vector3(-12f, 0f, 150f);

    Transform unknownRoot;
    readonly List<Object> unknownOwned = new List<Object>();   // 무대가 만든 재질·메시 (끝나면 지운다)
    Text unknownPrompt;
    RectTransform unknownBarFill;
    GameObject unknownPromptRoot;

    // 낮은 구릉: 두 겹의 노이즈 (m)
    static float UnknownHeight(float x, float z)
        => (Mathf.PerlinNoise(x * 0.011f + 3.1f, z * 0.011f + 7.7f) - 0.5f) * 9f
         + (Mathf.PerlinNoise(x * 0.05f + 1.3f, z * 0.05f + 4.2f) - 0.5f) * 1.4f;

    // 무대 좌표(원점 기준 x,z) → 지면 위 세계 좌표
    static Vector3 UnknownGround(float x, float z) => UnknownOrigin + new Vector3(x, UnknownHeight(x, z), z);

    // ---------- 무대 진행 ----------

    // 검은 화면에서 시작해 검은 화면으로 끝난다 (앞뒤 비행이 화면을 연다)
    IEnumerator UnknownPlanetStage()
    {
        traveling = true;
        hud.SetActive(false);
        if (pickaxeInstance != null) pickaxeInstance.SetActive(false);
        GameLog.Write("미지의 행성 무대 시작");

        // 모델 읽기 (없으면 null → 대체물)
        var towerTask = LoadGlbTemplate("Models/prop_signal_tower.glb", 11f);
        var probeWreckTask = LoadGlbTemplate("Models/prop_probe_wreck.glb", 9f);
        var pylonTask = LoadGlbTemplate("Models/unknown_pylon.glb", 10f);
        var debrisTask = LoadGlbTemplate("Models/unknown_wreck.glb", 6f);
        yield return new WaitUntil(() => towerTask.IsCompleted && probeWreckTask.IsCompleted && pylonTask.IsCompleted && debrisTask.IsCompleted);
        GameObject towerTpl = towerTask.IsFaulted ? null : towerTask.Result;
        GameObject wreckTpl = probeWreckTask.IsFaulted ? null : probeWreckTask.Result;
        GameObject pylonTpl = pylonTask.IsFaulted ? null : pylonTask.Result;
        GameObject debrisTpl = debrisTask.IsFaulted ? null : debrisTask.Result;

        var towers = new List<Transform>();
        var towerLights = new List<Light>();
        var towerBeams = new List<LineRenderer>();
        Transform wreck = null;
        bool ok = true;
        try
        {
            BuildUnknownScene(towerTpl, wreckTpl, pylonTpl, debrisTpl, towers, towerLights, towerBeams, out wreck);
        }
        catch (System.Exception e)
        {
            Debug.LogError("미지의 행성 무대 만들기 실패: " + e);
            ok = false;
        }
        foreach (var t in new[] { towerTpl, wreckTpl, pylonTpl, debrisTpl }) if (t != null) Destroy(t);

        if (ok)
        {
            var inner = UnknownStageInner(towers, towerLights, towerBeams, wreck);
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
                    Debug.LogError("미지의 행성 무대 오류: " + e);
                    break;
                }
                yield return cur;
            }
        }

        // 정리: 어떤 경로로 끝나도 검은 화면 + 무대 제거
        if (fadeImage != null) fadeImage.color = Color.black;
        ClearUnknownStage();
        ClearNova();
        GameLog.Write("미지의 행성 무대 끝");
    }

    IEnumerator UnknownStageInner(List<Transform> towers, List<Light> towerLights, List<LineRenderer> beams, Transform wreck)
    {
        // 1) 착륙: 하늘 높은 곳에서 탐사선 뒤로 내려온다
        Vector3 shipAt = UnknownGround(0f, 0f);
        Vector3 camFrom = shipAt + new Vector3(-30f, 60f, -70f);
        Vector3 camTo = shipAt + new Vector3(-6f, 5.5f, -14f);
        Vector3 lookTo = UnknownGround(0f, 60f) + Vector3.up * 6f;
        cam.transform.position = camFrom;
        cam.transform.LookAt(shipAt);
        StartCoroutine(Fade(1f, 0f, 2.2f));
        Sfx.Play("land", 0.8f);
        NovaSayNow("착륙 완료. …여기예요. 지도에 없는 그 행성.", 1.8f);
        for (float t = 0f; t < 5f; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / 5f);
            cam.transform.position = Vector3.Lerp(camFrom, camTo, k);
            cam.transform.rotation = Quaternion.Slerp(Quaternion.LookRotation(shipAt - camFrom), Quaternion.LookRotation(lookTo - camTo), k);
            UpdateUnknownFx();
            yield return null;
        }
        NovaEnqueue("저기 탑 세 개 보이세요? 신호는 저기서 나와요. 누가 세운 거예요. 우리보다 먼저요.");
        NovaEnqueue("세 개 다 꺼지기 직전이에요. 하나씩 다시 켜 봐요.");
        yield return WaitNova(30f);

        // 2) 신호탑 셋을 차례로 되살린다
        string[] towerLines =
        {
            "하나 켜졌어요! 신호가 조금 또렷해졌어요.",
            "둘! 두 신호가 같은 곳을 가리켜요. 언덕 너머예요.",
            "셋 다 켜졌어요. 이제 신호가 한 줄로 모여요. 저 언덕 너머로 가 봐요.",
        };
        for (int i = 0; i < towers.Count; i++)
        {
            Vector3 tp = towers[i].position;
            // 지금 카메라 쪽에서 탑을 바라보는 16m 앞 지점
            Vector3 dir = tp - cam.transform.position; dir.y = 0f;
            if (dir.sqrMagnitude < 1f) dir = Vector3.forward;
            dir.Normalize();
            Vector3 view = tp - dir * 16f;
            view.y = UnknownHeight(view.x - UnknownOrigin.x, view.z - UnknownOrigin.z) + UnknownOrigin.y + 4.5f;
            yield return UnknownGlide(view, tp + Vector3.up * 4f, 2.4f);
            yield return UnknownHold("신호탑 복구 (" + (i + 1) + "/" + towers.Count + ")", tp + Vector3.up * 4f);
            // 켜짐: 빛 + 하늘로 솟는 신호 줄기
            Sfx.Play("build", 0.9f);
            if (i < towerLights.Count && towerLights[i] != null) towerLights[i].enabled = true;
            if (i < beams.Count && beams[i] != null) beams[i].enabled = true;
            NovaSayNow(towerLines[Mathf.Min(i, towerLines.Length - 1)], 2.2f);
            for (float t = 0f; t < 2.2f; t += Time.deltaTime) { UpdateUnknownFx(); yield return null; }
        }

        // 3) 잔해로 간다: 앞선 탐사대의 흔적
        Vector3 wp = wreck != null ? wreck.position : UnknownGround(UnknownWreckPos.x, UnknownWreckPos.z);
        Vector3 hill = UnknownGround(-4f, 118f) + Vector3.up * 9f;
        yield return UnknownGlide(hill, wp + Vector3.up * 2f, 3.2f);
        NovaSayNow("…탐사선이에요. 아주 오래된 거요. 우리 탐사선이랑 같은 모양이에요.", 2.4f);
        Vector3 near = wp + new Vector3(-7f, 0f, -9f);
        near.y = UnknownHeight(near.x - UnknownOrigin.x, near.z - UnknownOrigin.z) + UnknownOrigin.y + 3.2f;
        yield return UnknownGlide(near, wp + Vector3.up * 1.5f, 2.2f);
        yield return WaitNova(20f);
        yield return UnknownHold("기록 장치 열기", wp + Vector3.up * 1.5f);
        Sfx.Play("ui_move", 0.8f);

        // 4) 옛 기록 → 노바
        NovaSayNow("[기록] 탐사선 하모니 호. 연료 0%. 이름 없는 행성에 비상 착륙.", 2.6f);
        NovaEnqueue("[기록] 지구까지 갈 연료는 끝내 못 모았다. 대신 신호탑을 셋 세운다.");
        NovaEnqueue("[기록] 이 성계의 광물 지도를 신호에 실어 보낸다. 다음에 오는 누군가는 집에 돌아가기를.");
        NovaEnqueue("…그 광물 지도, 우리가 처음 불시착했을 때 받은 그 데이터예요. 우리를 살린 게 이 사람들이었어요.");
        NovaEnqueue("이번엔 우리가 이 사람들 이야기를 지구에 전해 줄 차례예요.");
        NovaEnqueue("자, 진짜 집으로 가요. 같이요.");
        float orbit = 0f;
        Vector3 center = wp + Vector3.up * 1.5f;
        Vector3 off = near - center;
        float waited = 0f;
        while ((novaCur != null || novaQueue.Count > 0) && waited < 80f)
        {
            waited += Time.deltaTime;
            orbit += Time.deltaTime * 4f;   // 잔해 둘레를 천천히 돈다
            Vector3 p = center + Quaternion.Euler(0f, orbit, 0f) * off;
            cam.transform.position = p;
            cam.transform.rotation = Quaternion.LookRotation(center - p);
            UpdateUnknownFx();
            yield return null;
        }
        HideNova();

        // 5) 하늘로: 신호 줄기 사이로 카메라가 떠오르며 검게
        Vector3 up0 = cam.transform.position;
        Sfx.Play("takeoff", 0.9f);
        var fade = StartCoroutine(Fade(0f, 1f, 2.6f));
        for (float t = 0f; t < 2.8f; t += Time.deltaTime)
        {
            float k = t / 2.8f;
            cam.transform.position = up0 + new Vector3(0f, k * k * 60f, -k * 20f);
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(UnknownGround(0f, 60f) + Vector3.up * 40f - cam.transform.position), 2f * Time.deltaTime);
            UpdateUnknownFx();
            yield return null;
        }
        StopCoroutine(fade);
        fadeImage.color = Color.black;
    }

    // 카메라를 부드럽게 옮긴다
    IEnumerator UnknownGlide(Vector3 to, Vector3 look, float time)
    {
        Vector3 from = cam.transform.position;
        Quaternion r0 = cam.transform.rotation;
        Quaternion r1 = Quaternion.LookRotation(look - to);
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / time);
            cam.transform.position = Vector3.Lerp(from, to, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 3f;
            cam.transform.rotation = Quaternion.Slerp(r0, r1, k);
            UpdateUnknownFx();
            yield return null;
        }
        cam.transform.position = to;
        cam.transform.rotation = r1;
    }

    // 상호작용 키를 길게 누를 때까지 기다린다 (막대가 찬다. 떼면 천천히 줄어든다)
    IEnumerator UnknownHold(string what, Vector3 look)
    {
        EnsureUnknownPrompt();
        unknownPromptRoot.SetActive(true);
        unknownPrompt.text = KeyBold(KeyInteract, "F", "를", "를", "<color=#7ff3ff><b>", "</b></color>") + " 길게 눌러  " + what;
        float held = 0f;
        Vector3 basePos = cam.transform.position;
        while (held < UnknownHoldTime)
        {
            bool down = KeyHeld(KeyInteract, KeyCode.F);
            held = down ? held + Time.deltaTime : Mathf.Max(0f, held - Time.deltaTime * 0.8f);
            unknownBarFill.anchorMax = new Vector2(held / UnknownHoldTime, 1f);
            // 누르는 동안 살짝 떨린다
            cam.transform.position = basePos + (down ? Random.insideUnitSphere * 0.03f * HbShakeMul : Vector3.zero);
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(look - cam.transform.position), 4f * Time.deltaTime);
            UpdateUnknownFx();
            yield return null;
        }
        cam.transform.position = basePos;
        unknownPromptRoot.SetActive(false);
    }

    IEnumerator WaitNova(float max)
    {
        float waited = 0f;
        while ((novaCur != null || novaQueue.Count > 0) && waited < max)
        {
            waited += Time.deltaTime;
            UpdateUnknownFx();
            yield return null;
        }
    }

    void EnsureUnknownPrompt()
    {
        if (unknownPromptRoot != null) return;
        var bg = MakePanel(uiCanvas.transform, new Vector2(0, 290), new Vector2(620, 78), new Vector2(0.5f, 0));
        bg.color = new Color(0.02f, 0.05f, 0.08f, 0.82f);
        unknownPromptRoot = bg.gameObject;
        unknownPromptRoot.name = "UnknownPrompt";
        unknownPrompt = MakeText(bg.transform, 24, TextAnchor.MiddleCenter);
        var tr = unknownPrompt.rectTransform;
        tr.anchorMin = new Vector2(0f, 0.35f); tr.anchorMax = new Vector2(1f, 1f);
        tr.offsetMin = tr.offsetMax = Vector2.zero;
        var bar = new GameObject("HoldBar", typeof(RectTransform), typeof(Image));
        bar.transform.SetParent(bg.transform, false);
        var bi = bar.GetComponent<Image>();
        bi.color = new Color(0.12f, 0.2f, 0.26f, 1f);
        bi.raycastTarget = false;
        var br = bar.GetComponent<RectTransform>();
        br.anchorMin = new Vector2(0.08f, 0.14f); br.anchorMax = new Vector2(0.92f, 0.26f);
        br.offsetMin = br.offsetMax = Vector2.zero;
        var fill = new GameObject("HoldFill", typeof(RectTransform), typeof(Image));
        fill.transform.SetParent(bar.transform, false);
        var fi = fill.GetComponent<Image>();
        fi.color = new Color(0.45f, 0.95f, 1f);
        fi.raycastTarget = false;
        unknownBarFill = fill.GetComponent<RectTransform>();
        unknownBarFill.anchorMin = Vector2.zero;
        unknownBarFill.anchorMax = new Vector2(0f, 1f);
        unknownBarFill.offsetMin = unknownBarFill.offsetMax = Vector2.zero;
        unknownPromptRoot.SetActive(false);
    }

    // ---------- 무대 만들기 ----------

    void BuildUnknownScene(GameObject towerTpl, GameObject wreckTpl, GameObject pylonTpl, GameObject debrisTpl,
                           List<Transform> towers, List<Light> towerLights, List<LineRenderer> beams, out Transform wreck)
    {
        ClearUnknownStage();
        unknownRoot = new GameObject("UnknownPlanetStage").transform;
        unknownRoot.position = UnknownOrigin;

        // 하늘·빛·안개: 청록빛 낮은 해 + 보랏빛 하늘 (크리스탈 행성의 절차적 하늘을 쓰고 색을 덧입힌다)
        ApplySky(Balance.Planets[2], false);
        if (sun != null)
        {
            sun.color = new Color(0.72f, 0.95f, 1f);
            sun.intensity = 0.95f;
            sun.transform.rotation = Quaternion.Euler(24f, 150f, 0f);
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.26f, 0.36f, 0.42f);
        RenderSettings.ambientEquatorColor = new Color(0.16f, 0.24f, 0.27f);
        RenderSettings.ambientGroundColor = new Color(0.07f, 0.1f, 0.11f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.28f, 0.42f, 0.47f);
        RenderSettings.fogStartDistance = 70f;
        RenderSettings.fogEndDistance = 430f;
        cam.farClipPlane = 1200f;

        // 지면
        BuildUnknownGround();

        // 오로라처럼 흐르는 청록 하늘 띠 (얼음 행성 오로라 셰이더를 다른 색으로)
        if (EnsureSkyFxShaders() && auroraShader != null && auroraShader.isSupported)
        {
            if (auroraMesh == null) auroraMesh = BuildAuroraMesh();
            var keepRoot = planetFxRoot;
            var sky = new GameObject("UnknownSky").transform;
            sky.SetParent(unknownRoot, false);
            planetFxRoot = sky;
            AddAuroraCurtain(10f, 1f, new Color(0.2f, 1f, 0.9f), new Color(0.55f, 0.35f, 1f), 0.8f, 2.2f);
            AddAuroraCurtain(-95f, 1.1f, new Color(0.3f, 0.85f, 1f), new Color(0.2f, 1f, 0.7f), 0.55f, 7.4f);
            planetFxRoot = keepRoot;
        }

        // 착륙한 우리 탐사선
        var shipTpl = TierTemplate(probeTemplates, state.ProbeTier);
        if (shipTpl != null)
        {
            var s = PlaceUnknownProp(shipTpl, 0f, 0f, 5f, 200f);
            if (s != null) s.name = "OurShip";
        }

        // 신호탑 셋 (꺼진 상태: 빛과 신호 줄기는 복구하면 켜진다)
        for (int i = 0; i < UnknownTowerPos.Length; i++)
        {
            var p = UnknownTowerPos[i];
            Transform t = towerTpl != null ? PlaceUnknownProp(towerTpl, p.x, p.z, 11f, 30f * i) : MakeFallbackTower(p.x, p.z);
            towers.Add(t);
            var lgo = new GameObject("TowerLight");
            lgo.transform.SetParent(t, true);
            lgo.transform.position = UnknownGround(p.x, p.z) + Vector3.up * 9f;
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.4f, 1f, 0.95f);
            l.range = 30f;
            l.intensity = 2.4f;
            l.shadows = LightShadows.None;
            l.enabled = false;
            towerLights.Add(l);
            beams.Add(MakeSignalBeam(UnknownGround(p.x, p.z) + Vector3.up * 9f));
        }

        // 앞선 탐사대의 잔해
        wreck = wreckTpl != null ? PlaceUnknownProp(wreckTpl, UnknownWreckPos.x, UnknownWreckPos.z, 9f, 35f, 0.6f) : null;
        if (debrisTpl != null)
        {
            PlaceUnknownProp(debrisTpl, UnknownWreckPos.x - 9f, UnknownWreckPos.z - 5f, 5.5f, 120f, 0.3f);
            PlaceUnknownProp(debrisTpl, UnknownWreckPos.x + 8f, UnknownWreckPos.z + 6f, 4.5f, 250f, 0.3f);
            PlaceUnknownProp(debrisTpl, 30f, 120f, 4f, 60f, 0.3f);
        }
        var wl = new GameObject("WreckBeacon");
        wl.transform.SetParent(unknownRoot, true);
        wl.transform.position = UnknownGround(UnknownWreckPos.x, UnknownWreckPos.z) + Vector3.up * 3f;
        var wlight = wl.AddComponent<Light>();
        wlight.type = LightType.Point;
        wlight.color = new Color(0.4f, 1f, 0.9f);
        wlight.range = 16f;
        wlight.intensity = 1.6f;
        wlight.shadows = LightShadows.None;

        // 수정 탑: 무대 둘레에 흩어 놓는다 (동선·카메라 길은 피한다). 일부는 바닥을 물들이는 빛
        var rng = new System.Random(5150);
        int lights = 0;
        for (int i = 0; i < 26; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = 28f + (float)rng.NextDouble() * 190f;
            float x = Mathf.Sin(a) * r, z = Mathf.Cos(a) * r + 50f;
            if (Mathf.Abs(x) < 16f && z > -20f && z < 160f) continue;   // 가운데 길
            bool nearKey = false;
            foreach (var tp in UnknownTowerPos) if ((new Vector2(x - tp.x, z - tp.z)).sqrMagnitude < 14f * 14f) nearKey = true;
            if ((new Vector2(x - UnknownWreckPos.x, z - UnknownWreckPos.z)).sqrMagnitude < 18f * 18f) nearKey = true;
            if (nearKey) continue;
            float size = 6f + (float)rng.NextDouble() * 10f;
            Transform t = pylonTpl != null ? PlaceUnknownProp(pylonTpl, x, z, size, (float)rng.NextDouble() * 360f, 0.4f) : MakeFallbackCrystal(x, z, size, rng);
            if (t == null) continue;
            GlowUnknownProp(t, new Color(0.25f, 0.85f, 0.8f) * 0.6f);
            if (lights < 7 && r < 140f)
            {
                var lgo = new GameObject("PylonLight");
                lgo.transform.SetParent(t, true);
                lgo.transform.position = UnknownGround(x, z) + Vector3.up * (size * 0.5f);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(0.35f, 1f, 0.9f);
                l.range = size * 2.2f;
                l.intensity = 1.4f;
                l.shadows = LightShadows.None;
                lights++;
            }
        }

        // 떠다니는 빛 알갱이
        MakeUnknownMotes();
    }

    // 모델을 지면에 세운다 (바닥을 지면에 맞추고 조금 묻는다)
    Transform PlaceUnknownProp(GameObject tpl, float x, float z, float size, float yaw, float sink = 0.15f)
    {
        var go = Instantiate(tpl, unknownRoot);
        go.SetActive(true);
        go.transform.localScale = tpl.transform.localScale * (size / Mathf.Max(0.01f, TemplateSize(tpl)));
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.position = UnknownGround(x, z);
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length > 0)
        {
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            go.transform.position += Vector3.up * (UnknownGround(x, z).y - b.min.y - sink);
        }
        return go.transform;
    }

    // 템플릿은 LoadGlbTemplate가 가장 긴 변을 정해진 크기로 맞춰 두었다: 지금 크기를 다시 잰다
    static float TemplateSize(GameObject tpl)
    {
        bool was = tpl.activeSelf;
        var rs = tpl.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return 1f;
        tpl.SetActive(true);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        tpl.SetActive(was);
        return Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
    }

    // 표면 그림을 그대로 빛으로도 써서 결정 무늬대로 은은하게 빛나게 한다 (재질은 무대 전용 복제본)
    void GlowUnknownProp(Transform t, Color c)
    {
        foreach (var r in t.GetComponentsInChildren<Renderer>())
        {
            var mats = r.materials;
            foreach (var m in mats)
            {
                unknownOwned.Add(m);
                if (m.HasProperty("_EmissionColor"))
                {
                    m.EnableKeyword("_EMISSION");
                    if (m.HasProperty("_EmissionMap") && m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null)
                        m.SetTexture("_EmissionMap", m.GetTexture("_MainTex"));
                    m.SetColor("_EmissionColor", c);
                }
                else if (m.HasProperty("emissiveFactor"))
                {
                    if (m.HasProperty("emissiveTexture") && m.HasProperty("baseColorTexture") && m.GetTexture("baseColorTexture") != null)
                        m.SetTexture("emissiveTexture", m.GetTexture("baseColorTexture"));
                    m.SetColor("emissiveFactor", c);
                }
            }
        }
    }

    void BuildUnknownGround()
    {
        const int N = 160;
        const float Size = 640f, Center = 60f;
        var v = new Vector3[(N + 1) * (N + 1)];
        var uv = new Vector2[v.Length];
        var tri = new int[N * N * 6];
        for (int j = 0, k = 0; j <= N; j++)
            for (int i = 0; i <= N; i++, k++)
            {
                float x = -Size / 2f + Size * i / N, z = Center - Size / 2f + Size * j / N;
                v[k] = new Vector3(x, UnknownHeight(x, z), z);
                uv[k] = new Vector2(x / 14f, z / 14f);
            }
        for (int j = 0, t = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                int a = j * (N + 1) + i;
                tri[t++] = a; tri[t++] = a + N + 1; tri[t++] = a + 1;
                tri[t++] = a + 1; tri[t++] = a + N + 1; tri[t++] = a + N + 2;
            }
        var mesh = new Mesh { name = "UnknownGround", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.vertices = v; mesh.uv = uv; mesh.triangles = tri;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        unknownOwned.Add(mesh);

        var go = new GameObject("UnknownGround");
        go.transform.SetParent(unknownRoot, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        var mat = new Material(Shader.Find("Standard")) { name = "UnknownGround" };
        var sp = LoadSpriteCached("Art/surface_unknown_v1.png");
        if (sp != null)
        {
            sp.texture.wrapMode = TextureWrapMode.Repeat;
            sp.texture.anisoLevel = 8;
            mat.mainTexture = sp.texture;
            mat.color = new Color(0.92f, 0.98f, 1f);
        }
        else mat.color = new Color(0.42f, 0.55f, 0.56f);
        mat.SetFloat("_Glossiness", 0.12f);
        mat.SetFloat("_Metallic", 0f);
        // 갈라진 틈의 청록 광맥이 어둠 속에서도 살짝 보이게
        if (sp != null)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", sp.texture);
            mat.SetColor("_EmissionColor", new Color(0.02f, 0.07f, 0.07f));
        }
        mr.sharedMaterial = mat;
        unknownOwned.Add(mat);
    }

    // 신호 줄기: 탑 꼭대기에서 하늘로 오르는 빛 (켜지기 전에는 숨겨 둔다)
    LineRenderer MakeSignalBeam(Vector3 top)
    {
        var mat = SkyFxMat(true);
        if (mat == null) return null;
        var go = new GameObject("SignalBeam");
        go.transform.SetParent(unknownRoot, true);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = mat;
        lr.positionCount = 2;
        lr.SetPosition(0, top);
        lr.SetPosition(1, top + Vector3.up * 260f);
        lr.startWidth = 2.4f; lr.endWidth = 0.6f;
        lr.startColor = new Color(0.45f, 1f, 0.95f, 0.85f);
        lr.endColor = new Color(0.45f, 1f, 0.95f, 0f);
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.textureMode = LineTextureMode.Stretch;
        lr.enabled = false;
        return lr;
    }

    // 모델 파일이 없을 때: 기둥 + 꼭대기 원판
    Transform MakeFallbackTower(float x, float z)
    {
        var root = new GameObject("FallbackTower").transform;
        root.SetParent(unknownRoot, true);
        root.position = UnknownGround(x, z);
        var col = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(col.GetComponent<Collider>());
        col.transform.SetParent(root, false);
        col.transform.localScale = new Vector3(0.8f, 4.5f, 0.8f);
        col.transform.localPosition = Vector3.up * 4.5f;
        var dish = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(dish.GetComponent<Collider>());
        dish.transform.SetParent(root, false);
        dish.transform.localScale = new Vector3(3f, 0.6f, 3f);
        dish.transform.localPosition = Vector3.up * 9f;
        return root;
    }

    Transform MakeFallbackCrystal(float x, float z, float size, System.Random rng)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(unknownRoot, true);
        go.transform.localScale = new Vector3(size * 0.25f, size, size * 0.25f);
        go.transform.rotation = Quaternion.Euler((float)rng.NextDouble() * 14f - 7f, (float)rng.NextDouble() * 360f, 45f * 0f);
        go.transform.position = UnknownGround(x, z) + Vector3.up * size * 0.45f;
        var m = go.GetComponent<Renderer>().material;
        m.color = new Color(0.35f, 0.9f, 0.85f);
        unknownOwned.Add(m);
        return go.transform;
    }

    ParticleSystem unknownMotes;

    void MakeUnknownMotes()
    {
        var mat = SkyFxMat(true);
        if (mat == null) return;
        var go = new GameObject("UnknownMotes");
        go.transform.SetParent(unknownRoot, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = 9f;
        main.startSpeed = 0.3f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.35f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.4f, 1f, 0.95f, 0.7f), new Color(0.7f, 0.6f, 1f, 0.5f));
        main.maxParticles = 500;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = -0.01f;
        var em = ps.emission;
        em.rateOverTime = 45f;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(70f, 14f, 70f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        ps.Play();
        unknownMotes = ps;
    }

    // 빛 알갱이가 카메라를 따라오고, 켜진 신호 줄기가 숨 쉰다
    void UpdateUnknownFx()
    {
        if (unknownMotes != null)
        {
            var p = cam.transform.position;
            unknownMotes.transform.position = new Vector3(p.x, p.y - 2f, p.z + 10f);
        }
    }

    // ---------- 크레딧 ----------

    static readonly string[] CreditLines =
    {
        "<size=64><b>HOMEBOUND</b></size>",
        "<size=26><color=#7ff3ff>집으로 가는 길</color></size>",
        "", "", "",
        "<size=22><color=#8aa4b8>탐사선 AI</color></size>",
        "NOVA",
        "", "",
        "<size=22><color=#8aa4b8>먼저 길을 낸 사람들</color></size>",
        "하모니 호 탐사대",
        "", "",
        "<size=22><color=#8aa4b8>그리고</color></size>",
        "이 성계의 모든 광물과 기지",
        "끝까지 함께한 당신",
        "", "", "",
        "<size=24><color=#ffd76a>지구는 오늘도 불이 켜져 있습니다.</color></size>",
    };

    // 검은 화면 위로 글이 천천히 올라간다 (약 16초, 아무 키나 누르면 넘어간다)
    IEnumerator CreditsRoll()
    {
        var canvasGo = new GameObject("CreditsCanvas", typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        var bg = new GameObject("CreditsBg", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(canvasGo.transform, false);
        var bgi = bg.GetComponent<Image>();
        bgi.color = Color.black;
        bgi.raycastTarget = false;
        Stretch(bgi.rectTransform);
        var t = MakeText(canvasGo.transform, 32, TextAnchor.UpperCenter);
        UseHeadFont(t);
        t.supportRichText = true;
        t.color = new Color(0.92f, 0.96f, 1f);
        t.text = string.Join("\n", CreditLines);
        t.lineSpacing = 1.25f;
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(1400, 1500);
        GameLog.Write("크레딧 시작");
        const float Dur = 16f, Travel = 1080f + 1100f;
        for (float k = 0f; k < Dur; k += Time.unscaledDeltaTime)
        {
            rt.anchoredPosition = new Vector2(0f, Mathf.Lerp(0f, Travel, k / Dur));
            float a = Mathf.Clamp01(k / 1.2f) * Mathf.Clamp01((Dur - k) / 1.5f);
            t.color = new Color(0.92f, 0.96f, 1f, a);
            if (k > 1.5f && Input.anyKeyDown) break;
            yield return null;
        }
        Destroy(canvasGo);
    }

    void ClearUnknownStage()
    {
        if (unknownRoot != null) Destroy(unknownRoot.gameObject);
        unknownRoot = null;
        unknownMotes = null;
        foreach (var o in unknownOwned) if (o != null) Destroy(o);
        unknownOwned.Clear();
        if (unknownPromptRoot != null) unknownPromptRoot.SetActive(false);
    }
}
