using UnityEngine;
using UnityEngine.UI;

// 기지가 없는 행성에서 화면 가운데에 띄우는 기지 건설 안내.
// (예전에는 광물 교환 창과 같은 파일에 있었다. 교환 창은 쓰이지 않아 Backup_Code/removed_dead_code로 옮겼다)
public partial class GameManager
{
    Text baseHintText;
    Image baseHintBg;             // 건설 안내 뒤의 카드 (밝은 눈밭에서도 읽히게)

    // 기지가 없는 행성: 화면 가운데에 기지 건설 안내 (필요한 광물을 모았는지 함께 보인다)
    void BuildBaseHint(Transform H)
    {
        // 글자 외곽선 대신 어두운 카드를 깐다 (외곽선만 두르면 눈밭 위에서 글자가 뭉개져 보였다)
        baseHintBg = MakePanel(H, new Vector2(0, 110), new Vector2(640, 132), new Vector2(0.5f, 0.5f));
        baseHintBg.raycastTarget = false;
        baseHintBg.gameObject.SetActive(false);
        baseHintText = MakeText(H, 21, TextAnchor.MiddleCenter);
        baseHintText.supportRichText = true;
        baseHintText.lineSpacing = 1.05f;
        AddSoftShadow(baseHintText);
        Place(baseHintText.rectTransform, new Vector2(0, 110), new Vector2(900, 124), new Vector2(0.5f, 0.5f));
        baseHintText.gameObject.SetActive(false);
    }

    void UpdateBaseHint()
    {
        if (baseHintText == null) return;
        // 새 UI에서는 이 가운데 상자를 띄우지 않는다: 같은 내용이 목표 패널의 맨 아래 줄과 [B] 키 안내로 나온다 (HbBridgeAccess.cs)
        bool show = !UseNewUi && mode == Mode.Planet && probe != null && !state.IsBaseBuilt(planetIndex);
        baseHintText.gameObject.SetActive(show);
        if (baseHintBg != null) baseHintBg.gameObject.SetActive(show);
        if (!show) return;

        int ore = Balance.Planets[planetIndex].ore;
        double have = state.Data.cargo[ore];
        bool ready = have >= Balance.BaseBuildCost;
        baseHintText.text = "<b>이 행성에는 탐사기지가 없습니다</b>\n"
            + "<color=#ffd76a>" + Balance.OreName[ore] + " " + Balance.BaseBuildCost + "개</color>를 모아 <color=#ffd76a><b>B</b></color> 키로 기지를 세우세요\n"
            + "<size=18><color=" + (ready ? "#8ff0c8" : "#c8d4e0") + ">화물 " + Balance.Format(have) + " / " + Balance.BaseBuildCost
            + (ready ? "  ·  지금 <b>B</b>를 누르세요" : "") + "</color></size>";
        if (baseHintBg != null)
            baseHintBg.rectTransform.sizeDelta = new Vector2(Mathf.Clamp(baseHintText.preferredWidth + 80f, 520f, 900f), 132f);
    }
}
