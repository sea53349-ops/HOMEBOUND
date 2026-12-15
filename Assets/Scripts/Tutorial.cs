using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 초반 튜토리얼: 화면 위쪽 안내 카드가 지금 할 일을 알려 주고, 그 행동을 하면 다음 단계로 넘어간다.
// 노바 대사(Story.cs)와 따로 돈다. 단계는 세이브에 남아, 이어 할 때도 이어진다.
public partial class GameManager
{
    static readonly string[] TutorialTitles = { "이동", "스캔", "채굴", "기지 건설", "화물 운반", "강화" };
    static readonly string[] TutorialTexts =
    {
        "<b>WASD</b>로 걸어 보고, <b>Space</b>로 뛰어 보세요.",
        "<b>E</b>를 누르면 주변의 광물 매장지가 드러납니다.",
        "광물 가까이 가서 <b>좌클릭</b>을 누르고 있으면 캐져요. 캔 광석은 화물칸에 쌓입니다.",
        "행성 중앙(착륙 지점)에서 <b>B</b>를 누르세요. 같은 행성 광석 5개가 필요합니다.",
        "기지 근처에서 기지에 커서를 맞추고 <b>F</b>를 누르면 화물이 창고에 들어가고 강화 창이 열립니다.",
        "강화 창에서 칸을 <b>클릭</b>하거나 <b>↑↓</b>로 고르고 <b>Enter</b>로 강화하세요.",
    };
    // 단계 대사: 노바가 말하며 단계를 알려 준다 (카드 문구와 같은 행동을 가리킨다)
    // 엔딩과 이야기를 잇는다. 키·행동 안내는 그대로 두고 앞뒤에 한 마디씩만 더한다.
    //  1(스캔): 오프닝에서 받은 광물 지도는 대충이라 스캔으로 정확한 자리를 찾는다 (지도 = 엔딩에서 하모니 호가 보낸 것)
    //  2(채굴): 스캔이 지도를 확인해 준다. "누가 보냈든 우리 은인" → 엔딩의 "우리를 살린 게 이 사람들이었어요"
    //  5(강화): 엔진부터 올리는 까닭을 '집까지 먼 길'로 잇는다
    // 새 UI 쪽 같은 대사는 HbInput.cs HbTutorialNova 에 있다 (두 곳을 함께 고친다)
    static readonly string[] TutorialNova =
    {
        "먼저 몸부터 풀어 볼까요? WASD로 걸어 보세요. 방향은 당신이 정하는 거예요.",
        "지도는 대충이에요. 정확한 자리는 스캔해야 보여요. E를 누르면 펄스가 퍼지면서 매장지가 드러나요.",
        "지도대로 있네요. 누가 보냈든 우리 은인이에요. 광물 가까이 가서 좌클릭을 누르고 있으면 캐요. 캔 건 화물칸에 쌓여요.",
        "화물칸에 광석 다섯 개가 모이면 행성 중앙, 착륙 지점에서 B. 거기에 기지를 세워요.",
        "기지 근처에서 F. 화물이 창고에 들어가고 강화 창이 열려요.",
        "강화 창에서 칸을 누르면 바로 강화돼요. 엔진부터 올려 보죠. 집까지 먼 길이니까요.",
    };
    // 튜토리얼 마지막 말은 귀환 약속이다. 엔딩의 "자, 진짜 집으로 가요. 같이요."와
    // 마지막 "같이 와 줘서 고마워요."가 이 줄을 받는다 (키트 튜토리얼 카드의 기본 맺음말 "지구까지, 같이 가요."와도 같은 말)
    const string TutorialEndNova = "좋아요, 감 잡았죠? 연료가 100%까지 차면 집에 가요. 지구까지, 같이 가요.";
    // '신호'는 엔딩에서 하모니 호의 신호탑을 가리키는 말이라 여기서는 '통신'이라 부른다.
    // 거리는 착륙 지점(BaseOrigin)에서 재고, 기지를 세우기 전(0~2단계)에도 뜨므로 '기지' 대신 '착륙 지점'이라 부른다
    const string TutorialFarNova = "잠깐만요, 거기까지는 아직 통신이 약해요. 착륙 지점 근처로 돌아와 주세요. 튜토리얼이 끝나면 마음껏 가도 돼요.";
    const float TutFarDist = 40f;     // 기지(착륙 지점)에서 이 거리를 넘으면 노바가 말린다
    const float TutNearDist = 28f;    // 이 거리 안으로 돌아오면 다시 말릴 수 있게 된다
    bool tutFarWarned;
    const int TutorialDone = 6;   // 단계 수 = 완료 값

    Text tutText;
    Image tutBg;
    Text hopText;                 // 행성 이동 키 안내 (큰 글씨, 잠깐 떴다 사라진다)
    Image hopBg;
    float hopT;
    Vector3 tutStart;
    bool tutStartSet;
    int tutShownStep = -1;
    string tutNovaPending;
    bool TutorialNovaWaiting => tutNovaPending != null && state.Data.novaSaid[0];
    bool tutHomePending;   // 튜토리얼을 막 끝냈다(건너뛴 것 포함). 탐사 화면으로 돌아오면 '집으로 가는 길'을 띄운다 (UpdateTutHomeGoal)

    void BuildTutorial(Transform H)
    {
        tutBg = MakePanel(H, new Vector2(0, -66), new Vector2(1000, 150), new Vector2(0.5f, 1));
        tutBg.raycastTarget = false;
        tutBg.gameObject.SetActive(false);
        tutText = MakeText(H, 26, TextAnchor.MiddleCenter);
        tutText.supportRichText = true;
        tutText.lineSpacing = 1.1f;
        AddSoftShadow(tutText);
        Place(tutText.rectTransform, new Vector2(0, -66), new Vector2(960, 150), new Vector2(0.5f, 1));
        tutText.gameObject.SetActive(false);

        hopBg = MakePanel(H, new Vector2(0, 60), new Vector2(1000, 190), new Vector2(0.5f, 0.5f));
        hopBg.raycastTarget = false;
        hopBg.gameObject.SetActive(false);
        hopText = MakeText(H, 34, TextAnchor.MiddleCenter);
        hopText.supportRichText = true;
        hopText.lineSpacing = 1.15f;
        AddSoftShadow(hopText);
        Place(hopText.rectTransform, new Vector2(0, 60), new Vector2(960, 190), new Vector2(0.5f, 0.5f));
        hopText.gameObject.SetActive(false);

        BuildInteractPrompt(H);
        BuildTravelPanel(H);
        BuildKeyGuide(H);
    }

    // 기지 근처에서 마우스 커서 옆에 뜨는 상호작용 안내: 키캡 F + 글자 (키캡은 PlayUI의 KeycapSprite로 그린다)
    GameObject interactRoot;
    bool interactShown;
    Text interactLabel;
    int interactKind = -1;   // 지금 띄운 안내 (종류 × 1000 + 드론 남은 초). UpdateInteractPrompt
    const string BasePromptText = "<b>제출 · 강화 창 열기</b>\n<size=17><color=#9fb4c8>화물을 창고에 넣고 마우스로 강화</color></size>";
    const string ShipPromptText = "<b>행성 이동</b>\n<size=17><color=#9fb4c8>행성 목록을 열고 숫자 키로 고르세요</color></size>";

    void BuildInteractPrompt(Transform H)
    {
        interactRoot = new GameObject("InteractPrompt", typeof(RectTransform));
        interactRoot.transform.SetParent(H, false);
        var rt = interactRoot.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(330f, 70f);

        var key = new GameObject("Keycap", typeof(RectTransform), typeof(Image));
        key.transform.SetParent(interactRoot.transform, false);
        var keyImg = key.GetComponent<Image>();
        keyImg.sprite = KeycapSprite();
        keyImg.raycastTarget = false;
        var krt = keyImg.rectTransform;
        krt.anchorMin = krt.anchorMax = new Vector2(0f, 0.5f);
        krt.pivot = new Vector2(0f, 0.5f);
        krt.anchoredPosition = new Vector2(0f, 0f);
        krt.sizeDelta = new Vector2(40f, 44f);
        var kt = MakeText(key.transform, 24, TextAnchor.MiddleCenter);
        kt.text = "F";
        kt.color = new Color(0.12f, 0.14f, 0.18f);
        kt.fontStyle = FontStyle.Bold;
        kt.horizontalOverflow = HorizontalWrapMode.Overflow;
        var ktr = kt.rectTransform;
        ktr.anchorMin = Vector2.zero;
        ktr.anchorMax = Vector2.one;
        ktr.offsetMin = new Vector2(0f, 3f);   // 키 윗면 (아래 3px은 옆면)
        ktr.offsetMax = Vector2.zero;
        interactKeyText = kt; interactKeyRt = krt;   // 새 UI: 바꾼 키 이름으로 다시 적는다 (HbInput.cs HbInteractKeycap)

        interactLabel = MakeText(interactRoot.transform, 22, TextAnchor.MiddleLeft);
        interactLabel.supportRichText = true;
        interactLabel.lineSpacing = 1.05f;
        interactLabel.text = BasePromptText;
        AddSoftShadow(interactLabel);
        var lrt = interactLabel.rectTransform;
        lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 0.5f);
        lrt.pivot = new Vector2(0f, 0.5f);
        lrt.anchoredPosition = new Vector2(50f, 0f);
        lrt.sizeDelta = new Vector2(290f, 70f);

        interactRoot.SetActive(false);
    }

    void FlushTutorialNova()
    {
        if (tutNovaPending == null || !state.Data.novaSaid[0]) return;
        if (novaCur != null || novaQueue.Count > 0) return;
        NovaEnqueue(tutNovaPending);
        tutNovaPending = null;
    }

    // 커서(잠겨 있으면 화면 가운데 조준점)가 물체 위에 있는지.
    // 메시 전체를 감싼 상자로 보면 카메라가 그 상자 안에 들어갔을 때 어디를 보든 맞는다.
    // 그래서 물체를 세운 원기둥(가로 반경은 실제 폭의 80%)으로 보고, 카메라가 그 안에 있으면 맞지 않는 것으로 친다.
    const float AimMaxDist = 40f;
    readonly System.Collections.Generic.List<MeshRenderer> aimMeshBuf = new System.Collections.Generic.List<MeshRenderer>();
    Canvas interactCanvas;   // 안내 글 위치를 화면 크기에 맞추는 데 쓴다
    bool AimHitsMeshes(Transform root)
    {
        if (root == null || cam == null) return false;
        var meshes = aimMeshBuf;
        root.GetComponentsInChildren(meshes);   // 매 프레임 부르므로 배열을 새로 만들지 않고 같은 목록에 담는다
        Bounds b = default;
        bool any = false;
        foreach (var r in meshes)
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        if (!any || b.size == Vector3.zero) return false;

        Vector3 sp = Cursor.lockState == CursorLockMode.Locked
            ? new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f)
            : Input.mousePosition;
        Ray ray = cam.ScreenPointToRay(sp);
        Vector3 o = ray.origin, d = ray.direction;
        float r2 = (b.extents.x + b.extents.z) * 0.5f * 0.8f;
        r2 *= r2;
        float ox = o.x - b.center.x, oz = o.z - b.center.z;
        float A = d.x * d.x + d.z * d.z;
        float B = 2f * (ox * d.x + oz * d.z);
        float C = ox * ox + oz * oz - r2;
        if (C <= 0f) return false;              // 카메라가 원기둥 안: 조준으로 치지 않는다
        if (A < 1e-6f) return false;             // 바로 위/아래를 보는 중
        float disc = B * B - 4f * A * C;
        if (disc < 0f) return false;
        float sq = Mathf.Sqrt(disc);
        float t0 = (-B - sq) / (2f * A), t1 = (-B + sq) / (2f * A);
        if (t1 <= 0f || t0 > AimMaxDist) return false;
        t0 = Mathf.Max(t0, 0f);
        float y0 = o.y + d.y * t0, y1 = o.y + d.y * t1;
        // 원기둥 안을 지나는 동안의 높이 구간이 물체 높이와 겹쳐야 맞는다
        return Mathf.Max(y0, y1) >= b.min.y && Mathf.Min(y0, y1) <= b.max.y;
    }

    // 조준 대상: 0 없음, 1 탐사기지, 2 세워 둔 탐사선.
    // 모델 전체를 감싼 원기둥으로 재면 큰 기지 원기둥이 바로 옆에 세운 탐사선까지 덮어 탐사선 대신 기지가 눌린다.
    // 그래서 실제 모델 면(메시 충돌체)에 광선을 쏘아 가장 가까운 쪽을 고른다.
    readonly HashSet<MeshFilter> aimColliderDone = new HashSet<MeshFilter>();
    readonly List<MeshFilter> aimFilterBuf = new List<MeshFilter>();
    int aimFrame = -1, aimTarget;

    void EnsureAimColliders(Transform root)
    {
        if (root == null) return;
        root.GetComponentsInChildren(true, aimFilterBuf);
        foreach (var mf in aimFilterBuf)
        {
            if (mf.sharedMesh == null || !aimColliderDone.Add(mf)) continue;
            if (aimColliderDone.Count > 4000) { aimColliderDone.RemoveWhere(x => x == null); }   // 지워진 기지·탐사선 항목 정리
            if (mf.GetComponent<Collider>() != null) continue;
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
        }
    }

    int AimTarget()
    {
        if (aimFrame == Time.frameCount) return aimTarget;
        aimFrame = Time.frameCount;
        aimTarget = 0;
        if (cam == null) return 0;
        Transform baseT = baseRoot, shipT = parkedProbe != null ? parkedProbe.transform : null;
        EnsureAimColliders(baseT);
        EnsureAimColliders(shipT);
        Vector3 sp = Cursor.lockState == CursorLockMode.Locked
            ? new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f) : Input.mousePosition;
        var hits = Physics.RaycastAll(cam.ScreenPointToRay(sp), AimMaxDist, ~0, QueryTriggerInteraction.Collide);
        float best = float.MaxValue;
        foreach (var h in hits)
        {
            if (h.distance >= best) continue;
            if (shipT != null && h.transform.IsChildOf(shipT)) { best = h.distance; aimTarget = 2; }
            else if (baseT != null && h.transform.IsChildOf(baseT)) { best = h.distance; aimTarget = 1; }
        }
        return aimTarget;
    }

    bool AimingAtBase() => AimTarget() == 1;
    bool AimingAtParked() => parkedProbe != null && AimTarget() == 2;
    bool BaseTargeted() => AtBase() && AimingAtBase();

    // 기지 근처에서, 커서가 기지 위에 있을 때만 보이고, 커서를 따라간다 (화면 밖으로 나가지 않게 가장자리에서 멈춘다)
    void UpdateInteractPrompt()
    {
        if (interactRoot == null) return;
        // F 하나가 상황에 따라 세 가지 일을 한다 (HandleBaseInput): 지금 F가 하는 일을 조준점 옆에 늘 보여 준다
        //   0 기지를 조준: 제출·강화 창 / 1 탐사선을 조준: 행성 이동 / 2 기지 밖에서 화물이 있고 드론이 있음: 드론 호출 (준비 중이면 남은 초)
        //   3 기지 곁이지만 기지를 보지 않고 화물이 있음: 기지를 바라보라는 안내
        bool free = mode == Mode.Planet && probe != null && !traveling && !endingFlight && !upPanelOpen && !travelPanelOpen;
        bool onBase = free && BaseTargeted();
        bool onShip = free && !onBase && AimingAtParked();
        bool hasCargo = state.CargoTotal > 0;
        bool here = state.IsBaseBuilt(planetIndex);
        bool drone = free && !onBase && !onShip && here && hasCargo && !AtBase() && state.HasDrone && !droneBusy;
        bool lookBase = free && !onBase && !onShip && here && hasCargo && AtBase();
        bool show = onBase || onShip || drone || lookBase;
        if (UseNewUi)
        {
            // 새 UI: 커서 옆 옛 안내는 끄고, 키트의 아래 가운데 행동 안내 한 곳에서 띄운다 (HomeboundUiBridge.PushPrompts).
            // 큰 안내 카드·말풍선과 화면 가운데에서 겹치지 않는다. 드론 남은 초는 매초 안내가 다시 튀지 않게 적지 않는다
            if (interactShown) { interactShown = false; HbUiKit.HbUI.SetShown(interactRoot, false); }
            hbInteractHint = !show ? null
                : onBase ? "제출 · 강화 창"
                : onShip ? "행성 이동 목록"
                : drone ? (droneTimer > 0f ? "드론 준비 중" : "드론 호출 · 화물을 창고로")
                : "기지를 바라보고 제출";
            return;
        }
        if (show != interactShown) { interactShown = show; HbUiKit.HbUI.SetShown(interactRoot, show); }   // 서서히 사라진다
        if (!show) return;
        int kind = onBase ? 0 : onShip ? 1 : drone ? 2 : 3;
        int wait = kind == 2 ? Mathf.CeilToInt(Mathf.Max(0f, droneTimer)) : 0;
        int key = kind * 1000 + Mathf.Min(wait, 999);
        if (key != interactKind)
        {
            interactKind = key;
            interactLabel.text = kind == 0 ? HbBasePromptText()
                : kind == 1 ? ShipPromptText
                : kind == 2 ? (wait > 0 ? "<b>드론 준비 중 · " + wait + "초</b>\n<size=17><color=#9fb4c8>준비되면 화물을 기지 창고로 보냅니다</color></size>"
                                        : "<b>드론 호출</b>\n<size=17><color=#9fb4c8>화물을 기지 창고로 보냅니다</color></size>")
                : "<b>기지를 바라보세요</b>\n<size=17><color=#9fb4c8>기지에 조준점을 맞추고 누르면 제출</color></size>";
        }
        Vector3 m = Cursor.lockState == CursorLockMode.Locked
            ? new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f) : Input.mousePosition;
        // 여백은 1080p 기준 값이라 화면 배율을 곱한다 (그대로 쓰면 1080p가 아닐 때 위치가 어긋난다)
        // 옛 hud는 새 UI에서 하위 캔버스(키트 HUD 아래 정렬)라, scaleFactor는 루트 캔버스에서 읽는다
        if (interactCanvas == null) { var c = interactRoot.GetComponentInParent<Canvas>(); interactCanvas = c != null ? c.rootCanvas : null; }
        float sf = interactCanvas != null ? interactCanvas.scaleFactor : 1f;
        m.x = Mathf.Min(m.x + 26f * sf, Screen.width - 330f * sf);
        m.y = Mathf.Min(m.y + 22f * sf, Screen.height - 36f * sf);
        interactRoot.transform.position = m;
    }

    // 1회차에 두 번째 행성이 열리면 한 번만: 1·2·3·4 키로 행성을 바로 넘어간다는 것을 알려 준다
    void UpdateHopHint()
    {
        if (hopText == null) return;
        UpdateBigNotice(Time.deltaTime);   // 가운데 큰 안내: 한 번에 하나씩, 창·배너가 떠 있으면 기다린다 (아래)
        var d = state.Data;
        if (!d.hopHintShown && d.expedition == 1 && state.IsPlanetUnlocked(1))
        {
            d.hopHintShown = true;
            // 첫머리를 "지도에 있던 다음 행성"으로: 오프닝에서 받은 광물 지도(행성 네 곳)를 따라 집에 간다는 흐름을 잇는다
            // 어떻게 가는지(키)는 큰 카드가 말한다. 노바는 왜 가는지만 말한다 (같은 안내를 두 번 하지 않는다)
            NovaEnqueue("지도에 있던 다음 행성이 열렸어요. 이 행성 광석만으론 지구까지 연료가 모자라요.");
            string gold = "<color=" + TcGold + ">", end = "</color>";
            ShowBigNoticeKit("다른 행성으로 가려면",
                "탐사선 앞에서 " + KeyBold(KeyInteract, "F", "", "", gold + "<b>", "</b>" + end) + ", 그다음 " + gold + "<b>1 2 3 4</b>" + end,
                "열린 행성을 고르면 바로 이동합니다. 다른 행성에 남은 연료를 모으러 가세요", 0, 9f);
        }
        else if (!d.droneHintShown && state.HasDrone)
        {
            d.droneHintShown = true;
            ShowBigNoticeKit("드론 구매",
                "기지 밖에서 " + KeyBold(KeyInteract, "F", "를", "를", "<color=" + TcGold + "><b>", "</b></color>") + " 누르면 드론이 화물을 기지 창고로 날라 줍니다",
                null, 0, 12f);
        }
        else if (!d.areaHintShown && state.IsOpenInRun((int)Balance.Up.Signal))
        {
            // 광역 채굴은 3회차(마지막 탐사)부터 강화 목록에 열린다 (Balance minExpedition). 열린 순간 한 번 알린다.
            // 사기 전에 알리면 구매 카드는 따로 띄우지 않는다 (같은 플래그 areaHintShown 하나로 '열림 + 쓰는 법'을 한 장에 담는다)
            d.areaHintShown = true;
            string r = KeyBold(KeyArea, "R", "을", "를", "<color=" + TcGold + "><b>", "</b></color>");
            bool bought = state.Level(Balance.Up.Signal) >= 1;
            string note = bought ? "범위와 시간은 강화할수록 커지고, 쓴 뒤 30초 충전"
                : state.IsUnlocked((int)Balance.Up.Signal) ? "기지의 강화 창에서 살 수 있어요"
                : "먼저 스캐너를 Lv " + Balance.Upgrades[(int)Balance.Up.Signal].prereqLevel + "로 올리면 강화 창에서 살 수 있어요";
            ShowBigNoticeKit(bought ? "광역 채굴 구매" : "새 강화: 광역 채굴",
                (bought ? "" : "사고 나면 ") + r + " 누르면 일정 시간 주변 광물을 한꺼번에 캡니다", note, 1, 12f);
        }
    }

    // ---------- 화면 가운데의 큰 설명 카드 (대기열) ----------
    // 새 카드가 떠 있던 카드를 바로 덮어쓰거나 강화·이동 창, '단계 완료' 배너와 겹쳐 뜨지 않게 한다.
    //  - 한 번에 하나씩 차례로 띄운다 (카드 사이 0.5초 쉼)
    //  - 강화·이동 창이 열려 있거나 탐사 화면이 아니면 기다린다. 떠 있던 카드는 창이 닫힐 때까지 내렸다가 남은 시간만큼 다시 띄운다
    //  - 키트의 큰 제목 배너(행성 도착·단계 완료·귀환 준비)가 떠 있는 동안도 같은 방식으로 비켜 준다 (배너가 먼저)
    //  - 급한 카드(재해 접근)는 줄 맨 앞에 서고, 떠 있던 카드는 남은 시간만큼 그 뒤로 미룬다. 기한이 지난 카드는 버린다
    class BigNotice { public string text, title, body, note; public int tone; public float secs, until; }
    readonly List<BigNotice> bigNotices = new List<BigNotice>();
    BigNotice bigCur;      // 지금 떠 있는 카드 (남은 시간은 hopT)
    bool bigHidden;        // 창·배너 때문에 잠깐 내려 둔 상태
    float bigGap;          // 카드 사이 쉬는 시간

    // 제목·본문·보조 줄로 나눠 넘기는 큰 안내 (새 UI는 키트 모양 카드, 예전 UI는 같은 글을 옛 카드에). tone: 0 기본, 1 금색(새 기능), 2 위험
    void ShowBigNoticeKit(string title, string body, string note, int tone, float secs, bool urgent = false, float validFor = 120f)
    {
        string head = tone == 2 ? TcBad : tone == 1 ? TcGold : TcText;
        string legacy = "<size=40><b><color=" + head + ">" + title + "</color></b></size>"
                      + (string.IsNullOrEmpty(body) ? "" : "\n<size=30>" + body + "</size>")
                      + (string.IsNullOrEmpty(note) ? "" : "\n<size=24><color=" + TcDim + ">" + note + "</color></size>");
        ShowBigNotice(legacy, secs, urgent, validFor);
        var n = urgent ? bigNotices[0] : bigNotices[bigNotices.Count - 1];
        n.title = title; n.body = body; n.note = note; n.tone = tone;
    }

    void ShowBigNotice(string text, float secs, bool urgent = false, float validFor = 120f)
    {
        var n = new BigNotice { text = text, secs = secs, until = Time.time + validFor, tone = -1 };
        if (!urgent) { bigNotices.Add(n); return; }
        bigNotices.Insert(0, n);
        if (bigCur != null)
        {
            if (hopT > 1.5f) bigNotices.Insert(1, new BigNotice { text = bigCur.text, title = bigCur.title, body = bigCur.body, note = bigCur.note, tone = bigCur.tone, secs = hopT, until = bigCur.until });
            bigCur = null;
            hopT = 0f;
            bigGap = 0f;   // 급한 카드는 쉬지 않고 바로 바꿔 띄운다
        }
    }

    bool BigNoticeBlocked => upPanelOpen || travelPanelOpen || !HbExploring || HbUiKit.HomeboundUiBridge.BannerBusy;

    void UpdateBigNotice(float dt)
    {
        bool blocked = BigNoticeBlocked;
        if (bigCur != null)
        {
            if (blocked)
            {
                if (!bigHidden) { bigHidden = true; BigCardHide(true); }
                return;   // 창이 닫힐 때까지 남은 시간을 멈춘다
            }
            if (bigHidden) { bigHidden = false; BigCardShow(null); }
            hopT -= dt;
            if (hopT > 0f) return;
            bigCur = null;
            bigGap = 0.5f;
            BigCardHide(false);   // 서서히 사라진다
            return;
        }
        if (bigGap > 0f) { bigGap -= dt; return; }
        if (blocked || bigNotices.Count == 0) return;
        for (int i = bigNotices.Count - 1; i >= 0; i--)
            if (bigNotices[i].until < Time.time) bigNotices.RemoveAt(i);   // 기한이 지난 카드(끝난 재해 경고 등)는 버린다
        if (bigNotices.Count == 0) return;
        bigCur = bigNotices[0];
        bigNotices.RemoveAt(0);
        bigHidden = false;
        BigCardShow(bigCur);
        hopT = bigCur.secs;
    }

    // ---------- 큰 안내 카드 그리기 ----------
    // 새 UI: 키트 패널 모양(테마 색·글꼴·크기)의 카드를 키트 캔버스에 그린다. 자리는 화면 가운데 조준점 위:
    //   위 가운데 튜토리얼 카드·연료 막대, 아래 가운데 행동 안내, 왼쪽 아래 말풍선, 오른쪽 위 알림 카드와 겹치지 않는다.
    // 예전 UI: 원래의 옛 카드(hopBg/hopText) 그대로. 새 UI에서는 옛 카드를 꺼 둔다(지우지 않는다)
    Canvas hbNoticeCanvas;
    HbUiKit.HbPanel hbNotice;
    UnityEngine.UI.Text hbNoticeTitle, hbNoticeBody;
    float hbNoticeScale;
    const float NoticeY = 160f;          // 화면 가운데에서 위로 (카드 가운데). 21:9(캔버스 높이 935)에서도 위 튜토리얼 카드와 겹치지 않는 높이
    const float NoticeMinW = 640f, NoticeMaxW = 1040f, NoticePadX = 40f, NoticePadY = 24f, NoticeGap = 8f;

    void HbNoticeEnsure()
    {
        if (hbNoticeCanvas != null && Mathf.Approximately(hbNoticeScale, HbUiKit.HbTheme.FontScale)) return;
        if (hbNoticeCanvas != null) Destroy(hbNoticeCanvas.gameObject);   // 글자 크기 설정이 바뀌었다: 새 크기로 다시 만든다
        hbNoticeScale = HbUiKit.HbTheme.FontScale;
        hbNoticeCanvas = HbUiKit.HbUI.CreateCanvas("HbNoticeCanvas", HbUiKit.HbTheme.HudSortingOrder + 4);
        hbNotice = HbUiKit.HbUI.Panel("notice", hbNoticeCanvas.transform, true, false);
        hbNoticeTitle = HbUiKit.HbUI.Label("title", hbNotice.rt, "", HbUiKit.HbTheme.Px(36), HbUiKit.HbTheme.Text, TextAnchor.UpperCenter, true);
        hbNoticeBody = HbUiKit.HbUI.Label("body", hbNotice.rt, "", HbUiKit.HbTheme.Px(28), HbUiKit.HbTheme.Text, TextAnchor.UpperCenter);
        hbNoticeBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        hbNoticeBody.lineSpacing = 1.1f;
        hbNotice.rt.gameObject.SetActive(false);
    }

    // n == null: 내려 두었던 카드를 그대로 다시 띄운다
    void BigCardShow(BigNotice n)
    {
        if (!UseNewUi)
        {
            if (n != null)
            {
                hopText.text = n.text;
                hopBg.rectTransform.sizeDelta = new Vector2(Mathf.Clamp(hopText.preferredWidth + 80f, 760f, 1100f), 210f);
            }
            HbUiKit.HbUI.FadeShow(hopBg.gameObject);
            HbUiKit.HbUI.FadeShow(hopText.gameObject);
            return;
        }
        HbNoticeEnsure();
        if (n == null) n = bigCur;   // 다시 띄울 때도 다시 배치한다 (글자 크기 설정이 바뀌어 카드를 새로 만들었을 수 있다)
        if (n != null) HbNoticeLayout(n);
        HbUiKit.HbUI.FadeShow(hbNotice.rt.gameObject, 0.18f);
    }

    void BigCardHide(bool instant)
    {
        if (!UseNewUi)
        {
            if (instant) { hopBg.gameObject.SetActive(false); hopText.gameObject.SetActive(false); }
            else { HbUiKit.HbUI.FadeHide(hopBg.gameObject); HbUiKit.HbUI.FadeHide(hopText.gameObject); }
            return;
        }
        if (hbNotice == null) return;
        if (instant) hbNotice.rt.gameObject.SetActive(false);
        else HbUiKit.HbUI.FadeHide(hbNotice.rt.gameObject);
    }

    void HbNoticeLayout(BigNotice n)
    {
        string title = n.title, body = n.body, note = n.note;
        int tone = n.tone;
        if (tone < 0) HbNoticeParse(n.text, out title, out body, out note, out tone);   // 다른 파일의 예전 형식 글 (재해 접근, 새 채굴 도구 등)
        Color head = tone == 2 ? HbUiKit.HbTheme.Danger : tone == 1 ? HbUiKit.HbTheme.Gold : HbUiKit.HbTheme.Text;
        hbNoticeTitle.text = title ?? "";
        hbNoticeTitle.color = head;
        string b = body ?? "";
        if (!string.IsNullOrEmpty(note))
            b += (b.Length > 0 ? "\n" : "") + "<size=" + HbUiKit.HbTheme.SizeBody + "><color=" + TcDim + ">" + note + "</color></size>";
        hbNoticeBody.text = b;
        hbNotice.line.color = HbUiKit.HbUI.A(tone == 0 ? HbUiKit.HbTheme.Line : head, tone == 0 ? HbUiKit.HbTheme.LineAlpha : 0.8f);
        if (hbNotice.brackets != null) hbNotice.brackets.color = tone == 0 ? HbUiKit.HbTheme.Line : head;

        // 폭: 글 길이에 맞추되 최대 폭을 넘으면 본문을 줄바꿈한다. 높이: 제목 + 본문 실제 높이
        hbNoticeTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
        hbNoticeBody.horizontalOverflow = HorizontalWrapMode.Overflow;
        float want = Mathf.Max(hbNoticeTitle.preferredWidth, hbNoticeBody.preferredWidth) + NoticePadX * 2f;
        float w = Mathf.Clamp(Mathf.Ceil(want), NoticeMinW, NoticeMaxW);
        float tw = w - NoticePadX * 2f;
        hbNoticeBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        hbNoticeTitle.horizontalOverflow = HorizontalWrapMode.Wrap;
        var tr = hbNoticeTitle.rectTransform;
        var br = hbNoticeBody.rectTransform;
        tr.sizeDelta = new Vector2(tw, 10f);
        br.sizeDelta = new Vector2(tw, 10f);
        float th = Mathf.Ceil(hbNoticeTitle.preferredHeight);
        float bh = b.Length > 0 ? Mathf.Ceil(hbNoticeBody.preferredHeight) : 0f;
        float h = NoticePadY + th + (bh > 0f ? NoticeGap + bh : 0f) + NoticePadY;
        HbUiKit.HbUI.Place(hbNotice.rt, HbUiKit.HbUI.MC, HbUiKit.HbUI.MC, new Vector2(0f, NoticeY), new Vector2(w, h));
        HbUiKit.HbUI.Place(tr, HbUiKit.HbUI.TC, HbUiKit.HbUI.TC, new Vector2(0f, -NoticePadY), new Vector2(tw, th));
        HbUiKit.HbUI.Place(br, HbUiKit.HbUI.TC, HbUiKit.HbUI.TC, new Vector2(0f, -(NoticePadY + th + NoticeGap)), new Vector2(tw, Mathf.Max(bh, 1f)));
    }

    // 예전 형식("<size=40>제목</size>\n<size=30>본문</size>\n<size=24>보조</size>")을 제목·본문으로 나눈다.
    // 글자 크기 태그는 버리고(카드가 테마 크기로 그린다), 직접 적힌 색은 테마 색으로 바꾼다
    static readonly System.Text.RegularExpressions.Regex NoticeSizeTag = new System.Text.RegularExpressions.Regex("</?size(=[0-9]+)?>");
    static readonly System.Text.RegularExpressions.Regex NoticeAnyTag = new System.Text.RegularExpressions.Regex("<[^>]+>");

    static void HbNoticeParse(string text, out string title, out string body, out string note, out int tone)
    {
        title = body = note = null;
        tone = 0;
        if (string.IsNullOrEmpty(text)) return;
        string[] lines = text.Split('\n');
        string first = lines[0];
        if (first.IndexOf("#ff8a70", System.StringComparison.OrdinalIgnoreCase) >= 0) tone = 2;
        else if (first.IndexOf("#ffd76a", System.StringComparison.OrdinalIgnoreCase) >= 0) tone = 1;
        title = NoticeAnyTag.Replace(first, "");
        var sb = new System.Text.StringBuilder();
        for (int i = 1; i < lines.Length; i++)
        {
            string l = ThemeColors(NoticeSizeTag.Replace(lines[i], ""));
            if (i == 1) { sb.Append(l); continue; }
            sb.Append("\n<size=").Append(HbUiKit.HbTheme.SizeBody).Append('>').Append(l).Append("</size>");
        }
        body = sb.ToString();
    }

    // 리치 텍스트 속 직접 적은 색을 테마 색으로
    static string ThemeColors(string s)
    {
        return s.Replace("#ffd76a", TcGold).Replace("#9fb4c8", TcDim).Replace("#ff8a70", TcBad)
                .Replace("#9fe8ff", TcAccent).Replace("#ffd2c8", TcBad).Replace("#8ff0c8", TcGood).Replace("#9be29b", TcGood);
    }

    // 엔딩·타이틀로 갈 때: 기다리던 카드와 떠 있던 카드를 모두 치운다
    void ClearBigNotices()
    {
        bigNotices.Clear();
        bigCur = null;
        bigHidden = false;
        bigGap = 0f;
        hopT = 0f;
        if (hopBg != null) hopBg.gameObject.SetActive(false);
        if (hopText != null) hopText.gameObject.SetActive(false);
        if (hbNotice != null) hbNotice.rt.gameObject.SetActive(false);
    }

    void UpdateTutorial()
    {
        if (tutText == null) return;
        if (KeyDown(KeyInv, KeyCode.I) && invRoot != null) { invRoot.SetActive(!invRoot.activeSelf); Sfx.Play("ui_move", 0.6f); }   // I: 인벤토리
        UpdateKeyGuide();
        // 튜토리얼을 방금 끝냈다면 창이 닫힌 뒤 '집으로 가는 길' (아래 UpdateTutHomeGoal).
        // 큰 안내 카드를 돌리는 UpdateHopHint보다 먼저 불러, 같은 프레임에 기다리던 카드가 한 번 떴다가 배너에 밀려 깜박이지 않게 한다
        if (tutHomePending) UpdateTutHomeGoal();
        UpdateHopHint();
        UpdateInteractPrompt();
        FlushTutorialNova();
        UpdateTravelPanel();
        var d = state.Data;
        if (d.tutorialVer < 1)
        {
            // 예전 세이브: 이미 플레이한 적이 있으면 튜토리얼을 띄우지 않는다
            d.tutorialVer = 1;
            if (TutorialProgressed()) d.tutorialStep = TutorialDone;
        }
        // 새 UI: 건너뛰기는 안내 카드가 받는다 (T를 1초 누르고 있기: 실수로 한 번 눌러 넘기지 않게. HbStaging.cs HbTutCardFinished)
        if (!UseNewUi && d.tutorialStep < TutorialDone && Input.GetKeyDown(KeyCode.T))
        {
            d.tutorialStep = TutorialDone;
            ShowFeedback("튜토리얼을 건너뛰었습니다");
            tutHomePending = true;   // 건너뛰어도 귀환 약속('집으로 가는 길')은 보여 준다
        }
        if (d.tutorialStep >= TutorialDone)
        {
            if (tutBg != null && tutBg.gameObject.activeSelf) { tutBg.gameObject.SetActive(false); tutText.gameObject.SetActive(false); }
            HbTutCardSync(TutorialDone);   // 새 UI: 떠 있던 안내 카드를 닫는다
            return;
        }

        int step = d.tutorialStep;
        if (step == 0 && !tutStartSet && probe != null) { tutStart = probe.position; tutStartSet = true; }

        bool done = false;
        if (step == 0) done = probe != null && Vector3.Distance(probe.position, tutStart) > 4f;
        else if (step == 1) { foreach (bool s in d.scanned) if (s) done = true; }
        else if (step == 2) done = TutSum(d.mined) > 0;
        else if (step == 3) done = state.BasesBuilt >= 1;
        else if (step == 4) done = TutSum(d.warehouse) > 0;
        else if (step == 5) done = AnyUpgradeAboveStart();

        if (done)
        {
            d.tutorialStep = ++step;
            tutStartSet = false;
            if (step >= TutorialDone)
            {
                tutBg.gameObject.SetActive(false);
                tutText.gameObject.SetActive(false);
                // 귀환 약속(TutorialEndNova)이 튜토리얼의 마지막 말이 되게 한다. 노바가 말하던 중에
                // 강화를 바로 사면 아직 못 한 5단계 안내가 약속 뒤에 뒤늦게 나오므로 버린다
                tutNovaPending = null;
                NovaEnqueue(TutorialEndNova);
                // 예전 UI: 무엇을 모으는지(귀환 연료)까지 알림으로 적는다.
                // 새 UI: 같은 말을 노바 맺음말과 '집으로 가는 길' 배너가 하므로 알림 카드는 띄우지 않는다 (같은 안내 세 번 → 두 번)
                if (!UseNewUi) ShowFeedback("튜토리얼 끝! 행성을 돌며 광물을 모아 귀환 연료를 채우세요");
                HbTutCardSync(step);   // 새 UI: 마지막 단계에 체크 표시를 하고 카드가 닫힌다
                tutHomePending = true;   // 강화 창이 닫히면 '집으로 가는 길' (UpdateTutHomeGoal)
                tutHomeWait = 0f;
                return;
            }
        }

        // 튜토리얼 중 기지에서 너무 멀어지면 노바가 말린다 (한 번 말린 뒤에는 돌아올 때까지 다시 말리지 않는다)
        if (probe != null)
        {
            float far = Dist(probe.position, BaseOrigin);
            if (!tutFarWarned && far > TutFarDist) { tutFarWarned = true; NovaEnqueue(TutorialFarNova); }
            else if (tutFarWarned && far < TutNearDist) tutFarWarned = false;
        }

        if (tutShownStep != step || hbTutTextDirty)   // 새 UI: 조작 키를 바꾸면 카드 글만 다시 쓴다 (대사는 다시 하지 않는다)
        {
            bool newStep = tutShownStep != step;
            if (hbTutTextDirty) hbTutCardDirty = true;   // 새 UI: 안내 카드의 키 이름도 다시 그린다
            hbTutTextDirty = false;
            tutShownStep = step;
            if (newStep) tutNovaPending = HbTutorialNova(step);   // 노바 대사는 첫 대사 뒤에, 퍼센트 대사보다 먼저 한 줄씩 넣는다
            tutText.text = "<color=#ffd76a><size=32><b>튜토리얼 " + (step + 1) + "/" + TutorialDone + " · " + TutorialTitles[step] + "</b></size></color>\n"
                + HbTutorialText(step) + "\n<size=18><color=#9fb4c8>T: 튜토리얼 건너뛰기</color></size>";
            // 새 UI: 왼쪽 목표 패널과 오른쪽 알림 카드 사이에 들어가게 폭을 조금 줄인다
            tutBg.rectTransform.sizeDelta = new Vector2(Mathf.Clamp(tutText.preferredWidth + 80f, 640f, UseNewUi ? 960f : 1100f), 150f);
            // 새 UI: 긴 글 카드 대신 키트의 한 줄 안내 카드(키 그림 + 할 일)를 쓴다. 단계 값과 대사는 위 코드 그대로다
            tutBg.gameObject.SetActive(!UseNewUi);
            tutText.gameObject.SetActive(!UseNewUi);
        }
        HbTutCardSync(step);   // 새 UI: 안내 카드를 세이브의 단계에 맞춘다 (HbStaging.cs)
    }

    // 튜토리얼을 마쳤거나 건너뛴 뒤 한 번, 귀환 목표를 '집으로 가는 길'로 크게 알린다.
    // 엔딩의 "자, 진짜 집으로 가요. 같이요."와 크레딧 부제 '집으로 가는 길'을 시작에서 먼저 약속해 두는 장면이다.
    // 마지막 단계(강화)는 강화 창 안에서 끝나므로, 창이 닫히고 탐사 화면으로 돌아온 뒤에 띄운다.
    // 착륙 지점에 세워 둔 탐사선을 카메라가 잠깐 돌아보고(새 UI) 그 위로 청록 빛기둥을 올린다: 엔딩에서 기지 위에
    // 금빛 기둥이 서고 바로 이 탐사선이 이륙하므로, 시작에서 '저 배로 집에 간다'를 먼저 보여 두는 것이다
    // 튜토리얼 끝 연출 간격: 체크 표시 → 노바 맺음말 → (말이 끝나고 TutHomeGap초 쉼) → '집으로 가는 길' 배너.
    // 예전에는 창을 닫자마자 배너와 카메라 돌아보기가 노바 맺음말과 함께 떠서 한꺼번에 몰렸다
    const float TutHomeGap = 1.2f, TutHomeMaxWait = 12f;
    float tutHomeWait, tutHomeQuiet;

    void UpdateTutHomeGoal()
    {
        if (upPanelOpen || travelPanelOpen || !HbExploring) { tutHomeQuiet = 0f; return; }
        tutHomeWait += Time.deltaTime;
        bool novaTalking = novaCur != null || novaQueue.Count > 0;
        tutHomeQuiet = novaTalking ? 0f : tutHomeQuiet + Time.deltaTime;
        if (tutHomeQuiet < TutHomeGap && tutHomeWait < TutHomeMaxWait) return;
        tutHomePending = false;
        if (state.Data.expedition != 1) return;   // 2회차부터 목표는 '지구에 보낼 에너지'라 이 약속과 맞지 않는다
        if (UseNewUi) HbUiKit.HomeboundUiBridge.OnHomeGoal();   // 큰 제목 배너 + 귀환 연료 칸 튀기기 (다른 배너가 떠 있으면 차례를 기다린다)
        else ShowBigNotice("<size=26><color=#9fe8ff>목표: 연료 100%</color></size>\n<size=44><b>집으로 가는 길</b></size>\n"
            + "<size=24><color=#9fb4c8>행성을 돌며 광물을 모아 연료를 채우면 탐사선으로 지구에 갑니다</color></size>", 6f);
        if (parkedProbe == null) return;
        Bounds ship = RendererBounds(parkedProbe);
        Vector3 shipTop = new Vector3(ship.center.x, ship.max.y, ship.center.z);
        // 새 UI: 기지를 지었을 때처럼 0.45초 돌아보고 0.75초 머문다. 이미 그쪽을 보고 있으면 돌지 않는다 (HbStaging.cs).
        // 몸통 가운데가 아니라 꼭대기를 보게 해, 탐사선과 그 위로 솟는 빛기둥이 함께 화면에 들어오게 한다
        HbLookAt(shipTop);
        // 빛기둥은 탐사선 꼭대기에서 솟아 2.4초 동안 2.5m 떠오르며 사라진다. 색은 노바 대화창 이름 색(청록)
        VfxPop(VfxPillarTex, shipTop + Vector3.up * 1.5f, new Vector2(2.6f, 8f), 2.4f, new Color(0.45f, 0.95f, 1f, 0.9f), false, 2.5f);
    }

    // 예전 세이브를 판별한다: 탐사기지를 세웠거나, 채굴·강화를 한 적이 있거나, 2회차 이상이면 이미 진행 중
    bool TutorialProgressed()
    {
        var d = state.Data;
        return state.BasesBuilt > 0 || TutSum(d.mined) > 0 || d.expedition > 1 || AnyUpgradeAboveStart();
    }

    bool AnyUpgradeAboveStart()
    {
        for (int i = 0; i < Balance.Upgrades.Length; i++)
        {
            int start = i == (int)Balance.Up.Engine || i == (int)Balance.Up.Scanner ? 1 : 0;
            if (state.Data.levels[i] > start) return true;
        }
        return false;
    }

    static double TutSum(double[] a)
    {
        double s = 0;
        foreach (double v in a) s += v;
        return s;
    }

    // ---------- 처음 조작 키 안내: 모든 키를 키캡 그림으로 ----------
    static readonly string[][] KeyGuideKeys =
    {
        new[] { "W", "A", "S", "D" }, new[] { "Space" }, new[] { "좌클릭" }, new[] { "E" }, new[] { "R" },
        new[] { "F" }, new[] { "I" }, new[] { "B" }, new[] { "1", "2", "3", "4", "5" }, new[] { "Esc" },
    };
    static readonly string[] KeyGuideDesc =
    {
        "이동", "점프", "채굴 (누르고 있기)", "스캔", "광역 채굴",
        "상호작용 (기지·탐사선)", "인벤토리", "기지 건설", "행성 이동 (탐사선 목록)", "메뉴",
    };
    GameObject keyGuideRoot;
    float keyGuideT;

    // 키캡 하나: 글자 길이에 맞춰 폭을 늘린다
    RectTransform MakeKeycap(Transform parent, string label, float h)
    {
        var go = new GameObject("Key_" + label, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var im = go.GetComponent<Image>();
        im.sprite = KeycapSprite();
        im.raycastTarget = false;
        var rt = im.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        float w = label.Length <= 1 ? h * 0.9f : 18f * label.Length + 26f;
        rt.sizeDelta = new Vector2(w, h);
        var t = MakeText(go.transform, Mathf.RoundToInt(h * 0.45f), TextAnchor.MiddleCenter);
        t.text = label;
        t.color = new Color(0.12f, 0.14f, 0.18f);
        t.fontStyle = FontStyle.Bold;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        var tr = t.rectTransform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(0f, h * 0.08f);
        tr.offsetMax = Vector2.zero;
        return rt;
    }

    void BuildKeyGuide(Transform H)
    {
        keyGuideRoot = new GameObject("KeyGuide", typeof(RectTransform), typeof(Image));
        keyGuideRoot.transform.SetParent(H, false);
        var bg = keyGuideRoot.GetComponent<Image>();
        bg.color = new Color(0.02f, 0.04f, 0.08f, 0.9f);
        bg.raycastTarget = false;
        var rt = bg.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, 20f);
        rt.sizeDelta = new Vector2(1120f, 470f);

        var title = MakeText(keyGuideRoot.transform, 34, TextAnchor.MiddleCenter);
        title.supportRichText = true;
        title.text = "<b>조작 키</b>   <size=18><color=#9fb4c8>Enter로 닫기</color></size>";
        var trt = title.rectTransform;
        trt.anchorMin = new Vector2(0f, 1f); trt.anchorMax = new Vector2(1f, 1f); trt.pivot = new Vector2(0.5f, 1f);
        trt.anchoredPosition = new Vector2(0f, -14f); trt.sizeDelta = new Vector2(0f, 50f);

        const float KeyH = 46f, RowH = 72f;
        int half = (KeyGuideKeys.Length + 1) / 2;
        for (int i = 0; i < KeyGuideKeys.Length; i++)
        {
            int col = i / half, row = i % half;
            var line = new GameObject("Row" + i, typeof(RectTransform));
            line.transform.SetParent(keyGuideRoot.transform, false);
            var lrt = line.GetComponent<RectTransform>();
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0f, 1f);
            lrt.anchoredPosition = new Vector2(50f + col * 540f, -84f - row * RowH);
            lrt.sizeDelta = new Vector2(520f, RowH);
            float x = 0f;
            foreach (var k in KeyGuideKeys[i])
            {
                var cap = MakeKeycap(line.transform, k, KeyH);
                cap.anchoredPosition = new Vector2(x, 0f);
                x += cap.sizeDelta.x + 6f;
            }
            var d = MakeText(line.transform, 24, TextAnchor.MiddleLeft);
            d.text = KeyGuideDesc[i];
            d.horizontalOverflow = HorizontalWrapMode.Overflow;
            var drt = d.rectTransform;
            drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0f, 0.5f);
            drt.anchoredPosition = new Vector2(x + 12f, 0f);
            drt.sizeDelta = new Vector2(320f, RowH);
        }
        keyGuideRoot.SetActive(false);
    }

    // 새 게임 처음에 한 번 띄운다 (Enter 또는 20초 뒤 닫힘). 예전 세이브(튜토리얼을 끝낸 사람)에는 띄우지 않는다
    void UpdateKeyGuide()
    {
        if (keyGuideRoot == null) return;
        // 새 UI: 조작 키 표를 띄우지 않는다 (오른쪽 아래 조작 범례와 상황별 키 안내가 대신한다).
        // keyGuideShown은 건드리지 않으므로, 스위치를 끄면 아직 보지 않은 세이브에서는 한 번 뜬다
        if (UseNewUi) { if (keyGuideRoot.activeSelf) keyGuideRoot.SetActive(false); return; }
        var d = state.Data;
        if (!d.keyGuideShown)
        {
            d.keyGuideShown = true;
            if (d.tutorialVer >= 1 && d.tutorialStep >= TutorialDone) return;
            if (TutorialProgressed()) return;
            keyGuideRoot.SetActive(true);
            keyGuideT = 20f;
        }
        if (!keyGuideRoot.activeSelf) return;
        keyGuideT -= Time.deltaTime;
        if (keyGuideT <= 0f || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            keyGuideRoot.SetActive(false);
    }
}
