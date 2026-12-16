using UnityEngine;

// 귀환 표시: 탐사기지에서 멀리 떨어지면, 캐릭터 앞 땅 위에 기지 방향을 가리키는 화살표 1개를 평면 판으로 그린다.
// 화살표는 Flow로 만든 금빛 화살표 이미지(Art/VFX/fx_arrow_v3.png)를 땅에 눕힌 사각형에 붙인 것이다.
// 색이 은은하게 맥동한다. 화물칸이 가득 차면 거리와 상관없이 주황빛으로 조금 작게, 빠르게 맥동해 '돌아갈 때'를 알린다.
// 기지에서 멀수록 진해지고(ReturnMarkerShowDist ~ ReturnMarkerFullDist), 가까우면 완전히 사라진다.
public partial class GameManager
{
    const int ReturnArrowCount = 1;           // 화살표 개수 (하나만 보인다)
    const float ReturnMarkerShowDist = 22f;   // 기지에서 이 거리(m)까지는 화살표가 완전히 투명하다 (여기서부터 페이드 시작)
    const float ReturnMarkerFullDist = 65f;   // 기지에서 이 거리(m) 이상이면 화살표가 완전히 진하다
    const float ReturnMarkerLength = 2.2f;    // 화살표 길이 (m). 폭은 이미지 비율에 맞춘다 (찌그러짐 방지)
    const float ReturnMarkerGap = 2.6f;       // 화살표 중심 간격 (m)
    const float ReturnMarkerStart = 2.0f;     // 첫 화살표 중심까지의 거리 (발밑 기준, m)
    const float ReturnMarkerLift = 0.25f;     // 땅 위로 띄우는 높이 (m), 경사 끝까지 고려해 가장 높은 지면 기준

    GameObject[] returnArrows;                // 화살표 오브젝트 (생성 후 재사용)
    Transform[] returnTr;
    MeshRenderer[] returnRend;
    MaterialPropertyBlock[] returnMpb;        // 화살표마다 색(알파)만 바꾼다 (재질은 공유, 매 프레임 할당 없음)
    Material returnMat;                       // 화살표 재질 (Sprites/Default, 공유)
    float returnWidth;                        // 화살표 폭 (m), 이미지 가로:세로 비율로 계산
    bool cargoFullArrow;                      // 화물칸이 가득 차서 화살표를 강조하는 중

    void UpdateReturnMarker()
    {
        bool show = mode == Mode.Planet && probe != null && state.IsBaseBuilt(planetIndex);
        Vector3 toBase = Vector3.zero;
        float fade = 0f;
        if (show)
        {
            toBase = BaseOrigin - probe.position;
            toBase.y = 0f;
            // 기지에서 멀수록 진해지고, 가까울수록 부드럽게 사라진다 (SmoothStep이라 끝에서 튀지 않는다)
            fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ReturnMarkerShowDist, ReturnMarkerFullDist, toBase.magnitude));
            // 화물이 가득 찼으면 기지 가까이(ShowDist 안쪽)가 아니면 늘 진하게 보인다
            cargoFullArrow = state.CargoTotal >= state.CargoCap;
            if (cargoFullArrow && toBase.magnitude > ReturnMarkerShowDist * 0.6f) fade = 1f;
            show = fade > 0.01f;   // 거의 0이면 화살표를 끈다
        }

        if (!show)
        {
            if (returnArrows != null) SetReturnArrowsActive(false);
            return;
        }

        if (returnArrows == null) CreateReturnArrows();
        SetReturnArrowsActive(true);

        // 기지를 일직선으로 가리키지 않고 바위·소품을 돌아가는 길을 가리킨다 (ReturnFlow.cs). 기지가 가까우면 일직선
        Vector3 dir = toBase.normalized;
        if (toBase.magnitude > BaseReach + 4f)
        {
            Vector3 way = ReturnFlowTarget(probe.position) - probe.position;
            way.y = 0f;
            if (way.sqrMagnitude > 0.04f) dir = way.normalized;
        }
        // 땅에 눕힌 평면 판을 기지 방향(yaw)으로만 돌린다. 기울이지 않으므로 어느 시점에서도 찌그러지지 않는다.
        // 판의 로컬 X축(이미지의 화살촉 방향)이 dir을 가리키도록 yaw를 맞춘다.
        float yaw = Mathf.Atan2(-dir.z, dir.x) * Mathf.Rad2Deg;
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(90f, 0f, 0f);

        float t = Time.time;
        // 기존 맥동 (0.5 ~ 1.0)
        float pulse = cargoFullArrow ? 0.7f + 0.15f * Mathf.Sin(t * 7f) : 0.75f + 0.25f * Mathf.Sin(t * 3f);
        // 가득 참: 따뜻한 주황빛을 섞고 빠르게 맥동한다. 크기는 평소보다 조금 작게 (예전 1.35배는 발밑 시야를 거의 다 가렸다).
        // 눈에 띄는 것은 색·맥동과 HUD의 화물 패널·알림이 맡는다
        float big = cargoFullArrow ? 0.8f + 0.04f * Mathf.Sin(t * 7f) : 1f;
        Color tint = cargoFullArrow ? new Color(1f, 0.78f, 0.45f) : Color.white;
        for (int i = 0; i < ReturnArrowCount; i++)
        {
            Vector3 center = probe.position + dir * (ReturnMarkerStart + i * ReturnMarkerGap);
            Vector3 back = center - dir * (ReturnMarkerLength * 0.5f);
            Vector3 front = center + dir * (ReturnMarkerLength * 0.5f);
            // 화살표 길이 전체에서 가장 높은 지면 위로 띄운다 (경사에서 땅에 묻히지 않게)
            float y = Mathf.Max(SurfaceY(back.x, back.z), Mathf.Max(SurfaceY(center.x, center.z), SurfaceY(front.x, front.z))) + ReturnMarkerLift;
            returnTr[i].position = new Vector3(center.x, y, center.z);
            returnTr[i].rotation = rot;
            returnTr[i].localScale = new Vector3(ReturnMarkerLength * big, returnWidth * big, 1f);

            // 기지 쪽으로 빛이 차례로 흐른다: 파동의 위상을 화살표 순서만큼 늦춘다 (0.45 ~ 1.0)
            float wave = 0.5f + 0.5f * Mathf.Sin(t * 3f - i * 1.1f);
            float seq = 0.45f + 0.55f * wave;
            float a = cargoFullArrow ? pulse * fade : pulse * fade * seq;

            var mpb = returnMpb[i];
            mpb.SetColor("_Color", new Color(tint.r, tint.g, tint.b, a));
            returnRend[i].SetPropertyBlock(mpb);
        }
    }

    void CreateReturnArrows()
    {
        // Flow로 만든 금빛 화살표 이미지 (없으면 흰 사각형으로 대신한다)
        var sp = LoadSpriteCached("Art/VFX/fx_arrow_v3.png");
        Texture tex = sp != null ? sp.texture : Texture2D.whiteTexture;
        returnMat = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex };
        // 이미지 비율을 그대로 써서 화살표가 늘어나지 않게 한다
        returnWidth = ReturnMarkerLength * (tex.height / (float)tex.width);

        returnArrows = new GameObject[ReturnArrowCount];
        returnTr = new Transform[ReturnArrowCount];
        returnRend = new MeshRenderer[ReturnArrowCount];
        returnMpb = new MaterialPropertyBlock[ReturnArrowCount];
        for (int i = 0; i < ReturnArrowCount; i++)
        {
            var go = new GameObject("ReturnArrow" + i);
            go.transform.localScale = new Vector3(ReturnMarkerLength, returnWidth, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = returnMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            returnArrows[i] = go;
            returnTr[i] = go.transform;
            returnRend[i] = mr;
            returnMpb[i] = new MaterialPropertyBlock();
        }
    }

    void SetReturnArrowsActive(bool on)
    {
        for (int i = 0; i < returnArrows.Length; i++)
            if (returnArrows[i].activeSelf != on) returnArrows[i].SetActive(on);
    }
}
