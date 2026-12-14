using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 메뉴 버튼 공통 연출 (GameManager.MakeButton이 붙인다)
//  - 마우스를 올리면 그 버튼이 '선택'된다. 키보드로 고른 버튼과 마우스가 올라간 버튼이 동시에 강조되지 않는다.
//  - 선택된 버튼은 왼쪽에 금색 막대가 보이고 글자가 따뜻한 흰색이 된다.
//  - 누를 수 없는 버튼은 글자를 흐리게 한다.
public class UiButtonFx : MonoBehaviour, IPointerEnterHandler
{
    public Button button;
    public Text label;
    public Image accent;

    static readonly Color LabelNormal = Color.white;
    static readonly Color LabelSelected = new Color(1f, 0.95f, 0.82f);
    static readonly Color LabelDisabled = new Color(1f, 1f, 1f, 0.38f);

    bool shown, lastSel, lastOn;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (button == null || !button.IsInteractable()) return;
        var es = EventSystem.current;
        if (es != null && es.currentSelectedGameObject != gameObject) es.SetSelectedGameObject(gameObject);
    }

    void OnEnable() => shown = false;   // 다시 켜질 때 한 번은 꼭 새로 칠한다

    void LateUpdate()
    {
        if (button == null) return;
        var es = EventSystem.current;
        bool sel = es != null && es.currentSelectedGameObject == gameObject;
        bool on = button.IsInteractable();
        if (shown && sel == lastSel && on == lastOn) return;
        shown = true; lastSel = sel; lastOn = on;
        if (accent != null) accent.enabled = sel && on;
        if (label != null) label.color = !on ? LabelDisabled : sel ? LabelSelected : LabelNormal;
    }
}
