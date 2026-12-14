using UnityEngine;
using UnityEngine.UI;

// 선택된 카드의 주사선처럼 밝기를 천천히 오르내리는 겹침 그림 (HbHolo.cs).
// 시간 배율과 상관없이 돈다 (unscaledTime).
public class HbHoloPulse : MonoBehaviour
{
    public float minAlpha = 0.04f;
    public float maxAlpha = 0.13f;
    public float speed = 2.6f;
    Graphic g;

    void Awake() { g = GetComponent<Graphic>(); }

    void Update()
    {
        if (g == null) return;
        float t = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * speed);
        var c = g.color;
        c.a = Mathf.Lerp(minAlpha, maxAlpha, t);
        g.color = c;
    }
}
