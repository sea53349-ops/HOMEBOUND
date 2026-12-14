using UnityEngine;
using UnityEngine.UI;

// 탐사선 앞에서 F를 누르면 열리는 행성 이동 목록 (화면 가운데). 1~4는 행성, 5는 지구 귀환 (HandleEndingKey)
public partial class GameManager
{
    GameObject shipListRoot;
    Image[] travelRowBg;
    Text[] travelRowText;
    bool travelPanelOpen;
    const float TravelPanelReach = 16f;   // 탐사선에서 이 거리를 넘어가면 목록이 닫힌다

    void BuildTravelPanel(Transform H)
    {
        int rows = Balance.Planets.Length + 1;
        shipListRoot = new GameObject("TravelPanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
        shipListRoot.transform.SetParent(H, false);
        var rt = shipListRoot.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(460f, 40f + rows * 46f + 40f);
        var bg = shipListRoot.GetComponent<Image>();
        bg.color = new Color(0.02f, 0.04f, 0.08f, 0.88f);
        bg.raycastTarget = false;
        var vlg = shipListRoot.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(18, 18, 14, 14);
        vlg.spacing = 6f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var title = MakeText(shipListRoot.transform, 24, TextAnchor.MiddleCenter);
        title.supportRichText = true;
        title.text = "<b>행성 이동</b>  <size=18><color=#9fb4c8>Esc 닫기</color></size>";
        title.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;

        travelRowBg = new Image[rows];
        travelRowText = new Text[rows];
        for (int k = 0; k < rows; k++)
        {
            var row = new GameObject("Row" + k, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            row.transform.SetParent(shipListRoot.transform, false);
            row.GetComponent<LayoutElement>().preferredHeight = 40f;
            travelRowBg[k] = row.GetComponent<Image>();
            travelRowBg[k].raycastTarget = false;

            // 키캡 (숫자) + 이름
            var key = new GameObject("Keycap", typeof(RectTransform), typeof(Image));
            key.transform.SetParent(row.transform, false);
            var ki = key.GetComponent<Image>();
            ki.sprite = KeycapSprite();
            ki.raycastTarget = false;
            var krt = ki.rectTransform;
            krt.anchorMin = new Vector2(0f, 0.5f);
            krt.anchorMax = new Vector2(0f, 0.5f);
            krt.pivot = new Vector2(0f, 0.5f);
            krt.anchoredPosition = new Vector2(8f, 0f);
            krt.sizeDelta = new Vector2(30f, 34f);
            var kt = MakeText(key.transform, 20, TextAnchor.MiddleCenter);
            kt.text = k < rows - 1 ? (k + 1).ToString() : EndingKeyNumber.ToString();
            kt.color = new Color(0.12f, 0.14f, 0.18f);
            kt.fontStyle = FontStyle.Bold;
            var ktr = kt.rectTransform;
            ktr.anchorMin = Vector2.zero;
            ktr.anchorMax = Vector2.one;
            ktr.offsetMin = new Vector2(0f, 2f);
            ktr.offsetMax = Vector2.zero;

            travelRowText[k] = MakeText(row.transform, 22, TextAnchor.MiddleLeft);
            var trt = travelRowText[k].rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(52f, 0f);
            trt.offsetMax = new Vector2(-8f, 0f);
        }
        shipListRoot.SetActive(false);
    }

    void ToggleTravelPanel()
    {
        travelPanelOpen = !travelPanelOpen;
        Sfx.Play("ui_move", 0.6f);
    }

    // 목록 표시·자동 닫기 (기지로 가거나, 이동 중이거나, 탐사선에서 멀어지면 닫는다)
    void UpdateTravelPanel()
    {
        if (shipListRoot == null) return;
        if (travelPanelOpen && (traveling || endingFlight || mode != Mode.Planet || parkedProbe == null || probe == null
                                || Dist(probe.position, parkedProbe.transform.position) > TravelPanelReach))
            travelPanelOpen = false;
        if (shipListRoot.activeSelf != travelPanelOpen) shipListRoot.SetActive(travelPanelOpen);
        if (!travelPanelOpen) return;

        var lit = new Color(1f, 0.78f, 0.3f, 0.95f);
        var normal = new Color(0.14f, 0.24f, 0.34f, 0.9f);
        var dim = new Color(0.07f, 0.09f, 0.13f, 0.8f);
        int n = travelRowText.Length;
        for (int p = 0; p < n - 1; p++)
        {
            string name = Balance.Planets[p].name.Replace(" 행성", "");
            string s;
            if (p == planetIndex) { travelRowBg[p].color = lit; travelRowText[p].color = new Color(0.08f, 0.06f, 0.02f); s = name + "  · 현재"; }
            else if (state.IsPlanetUnlocked(p)) { travelRowBg[p].color = normal; travelRowText[p].color = new Color(0.9f, 0.97f, 1f); s = name; }
            else { travelRowBg[p].color = dim; travelRowText[p].color = new Color(0.42f, 0.46f, 0.52f); s = "???  · 잠김"; }
            if (travelRowText[p].text != s) travelRowText[p].text = s;
        }
        bool ready = EndingReady();
        int last = n - 1;
        travelRowBg[last].color = ready ? new Color(0.4f, 0.9f, 1f, 0.95f) : dim;
        travelRowText[last].color = ready ? new Color(0.03f, 0.08f, 0.1f) : new Color(0.42f, 0.46f, 0.52f);
        string es = ready ? "지구 귀환" : "지구 귀환 · 조건 미달";
        if (travelRowText[last].text != es) travelRowText[last].text = es;
    }
}
