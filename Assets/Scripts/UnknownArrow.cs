using UnityEngine;

// 미지의 행성(마지막 무대) 길 안내: 탐사선 귀환 화살표(ReturnMarker.cs)와 같은 방식으로, 발 앞 땅 위에 금빛 화살표 하나를 눕혀
// 탑 배열 순서(UnknownTowerPos: 착륙 지점에서 잔해 쪽으로 이어지는 길)대로 다음 꺼진 신호탑(다 켰으면 하모니 호)을 가리킨다.
// 가장 가까운 탑을 가리키면 길 중간에서 뒤로 돌아가거나 엇갈리게 안내했다. 목표에 가까워지면 부드럽게 사라진다.
// 화살표는 unknownRoot 아래에 만들어 무대가 끝나면 함께 지워진다.
public partial class GameManager
{
    const float UnknownArrowShowDist = 14f;   // 목표에서 이 거리(m)까지는 보이지 않는다 (F로 켜는 자리 근처)
    const float UnknownArrowFullDist = 40f;   // 이 거리(m) 이상이면 완전히 진하다
    // 발밑 2.6m에 2.2m짜리를 그리면 눈높이 1.6m에서 화면 아래를 거의 다 덮고 노바 대사창을 가렸다 (7차 아트 점검).
    //  6m 앞(시선 아래 약 15도, 화면 아래 3분의 1 위쪽)에 1.7m로, 가장 진해도 75%
    const float UnknownArrowAhead = 6f, UnknownArrowLen = 1.7f, UnknownArrowAlpha = 0.75f;

    Transform unknownGroundArrow;
    MeshRenderer unknownArrowRend;
    MaterialPropertyBlock unknownArrowMpb;

    // 배열 순서로 다음 꺼진 탑 (없으면 -1). 가장 가까운 탑(UnknownPlanet.UnknownNearestUnlit)과 달리 길을 따라 하나씩 이끈다
    int UnknownNextUnlitInOrder()
    {
        for (int i = 0; i < unknownTowers.Count; i++)
            if (!unknownTowers[i].lit) return i;
        return -1;
    }

    void UpdateUnknownArrow(bool allLit, bool hide = false)
    {
        if (unknownPlayer == null || unknownRoot == null) return;
        Vector3 goal;
        if (!allLit)
        {
            int i = UnknownNextUnlitInOrder();
            if (i < 0) hide = true;
            goal = i >= 0 ? unknownTowers[i].t.position : Vector3.zero;
        }
        else goal = unknownWreck != null ? unknownWreck.position : new Vector3(UnknownWreckPos.x, 0f, UnknownWreckPos.z);

        Vector3 to = goal - unknownPlayer.position;
        to.y = 0f;
        float fade = hide ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(UnknownArrowShowDist, UnknownArrowFullDist, to.magnitude));

        if (unknownGroundArrow == null)
        {
            if (fade <= 0.01f) return;
            var sp = LoadSpriteCached("Art/VFX/fx_arrow_v3.png");
            Texture tex = sp != null ? sp.texture : Texture2D.whiteTexture;
            var mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex };
            unknownOwned.Add(mat);
            var go = new GameObject("UnknownArrow");
            go.transform.SetParent(unknownRoot, true);
            go.transform.localScale = new Vector3(UnknownArrowLen, UnknownArrowLen * (tex.height / (float)tex.width), 1f);
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            unknownArrowRend = go.AddComponent<MeshRenderer>();
            unknownArrowRend.sharedMaterial = mat;
            unknownArrowRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            unknownArrowRend.receiveShadows = false;
            unknownArrowMpb = new MaterialPropertyBlock();
            unknownGroundArrow = go.transform;
        }

        bool on = fade > 0.01f;
        if (unknownGroundArrow.gameObject.activeSelf != on) unknownGroundArrow.gameObject.SetActive(on);
        if (!on) return;

        Vector3 dir = to.normalized;
        float yaw = Mathf.Atan2(-dir.z, dir.x) * Mathf.Rad2Deg;   // 판의 로컬 X(화살촉)가 목표를 향하게 (ReturnMarker와 같다)
        Vector3 center = unknownPlayer.position + dir * UnknownArrowAhead;
        Vector3 back = center - dir * (UnknownArrowLen * 0.5f), front = center + dir * (UnknownArrowLen * 0.5f);
        float y = Mathf.Max(UnknownFloorY(back.x, back.z), Mathf.Max(UnknownFloorY(center.x, center.z), UnknownFloorY(front.x, front.z))) + ReturnMarkerLift;
        unknownGroundArrow.position = new Vector3(center.x, y, center.z);
        unknownGroundArrow.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(90f, 0f, 0f);

        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 3f);
        unknownArrowMpb.SetColor("_Color", new Color(1f, 1f, 1f, pulse * fade * UnknownArrowAlpha));
        unknownArrowRend.SetPropertyBlock(unknownArrowMpb);
    }
}
