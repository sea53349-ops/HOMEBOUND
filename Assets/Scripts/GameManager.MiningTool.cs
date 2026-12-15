using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.Mining.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): 타격 빛(HitFlash) 풀, 채굴 도구 바꾸기, 곡괭이 휘두르기.
public partial class GameManager
{
    // 곡갱이가 광물을 칠 때 짧게 번쩍이는 빛 (0.15초 뒤 사라진다)
    class HitFlash { public GameObject go; public Light light; public float age; public Transform flash; public MeshRenderer flashRend; public MaterialPropertyBlock flashMpb; }
    readonly List<HitFlash> hitFlashes = new List<HitFlash>();
    const float HitFlashTime = 0.15f;

    // 채굴 빛은 매번 만들지 않고 쓰고 난 것을 되돌려 쓴다 (오브젝트·Light 생성 비용 방지)
    readonly Stack<HitFlash> hitPool = new Stack<HitFlash>();

    void SpawnHitLight(Vector3 pos)
    {
        if (hitPool.Count > 0)
        {
            var pooled = hitPool.Pop();
            pooled.go.transform.position = pos;
            pooled.go.SetActive(true);
            pooled.light.intensity = 3f;
            pooled.age = 0f;
            UpdateHitFlashQuad(pooled, 0f);
            hitFlashes.Add(pooled);
            return;
        }
        var go = new GameObject("HitLight");
        go.transform.position = pos;
        var lt = go.AddComponent<Light>();
        lt.type = LightType.Point;
        lt.color = new Color(1f, 0.85f, 0.5f);
        lt.range = 4f;
        lt.intensity = 3f;
        lt.shadows = UnityEngine.LightShadows.None;
        var hf = new HitFlash { go = go, light = lt };
        // 타격 섬광: Flow로 만든 별빛 섬광 이미지를 카메라를 향한 사각형에 붙여 0.15초 동안 번쩍인다 (텍스처가 없으면 빛만)
        var fm = HitFlashMat;
        if (fm != null)
        {
            var fg = new GameObject("HitFlashQuad");
            fg.transform.SetParent(go.transform, false);
            fg.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            hf.flashRend = fg.AddComponent<MeshRenderer>();
            hf.flashRend.sharedMaterial = fm;
            hf.flashRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hf.flashRend.receiveShadows = false;
            hf.flashMpb = new MaterialPropertyBlock();
            hf.flash = fg.transform;
        }
        hitFlashes.Add(hf);
    }

    // 섬광 사각형: 처음 0.05초에 커지며 가장 밝고, 이후 줄어들며 사라진다. 광물 안에 묻히지 않게 카메라 쪽으로 0.45m 당긴다.
    void UpdateHitFlashQuad(HitFlash f, float t)
    {
        if (f.flash == null || cam == null) return;
        var ct = cam.transform;
        f.flash.position = f.go.transform.position + (ct.position - f.go.transform.position).normalized * 0.45f;
        f.flash.rotation = ct.rotation;
        float grow = t < 0.33f ? Mathf.Lerp(0.5f, 1.3f, t / 0.33f) : Mathf.Lerp(1.3f, 0.9f, (t - 0.33f) / 0.67f);
        f.flash.localScale = new Vector3(grow, grow, 1f);
        float a = 1f - t * t;
        f.flashMpb.SetColor("_TintColor", new Color(0.6f, 0.5f, 0.36f, 0.5f * a));
        f.flashRend.SetPropertyBlock(f.flashMpb);
    }

    void UpdateHitFlashes(float dt)
    {
        for (int i = hitFlashes.Count - 1; i >= 0; i--)
        {
            var f = hitFlashes[i];
            f.age += dt;
            float t = f.age / HitFlashTime;
            if (t >= 1f || f.light == null)
            {
                if (f.go != null && f.light != null) { f.go.SetActive(false); hitPool.Push(f); }   // 다시 쓰도록 되돌린다
                else if (f.go != null) Destroy(f.go);
                hitFlashes.RemoveAt(i);
                continue;
            }
            f.light.intensity = 3f * (1f - t);
            UpdateHitFlashQuad(f, t);
        }
    }
    // 곡갱이 휘두르기: 채굴 중에는 곡갱이가 보이고 0.5초마다 내리친다. 내리칠 때 불꽃이 튄다.
    // 채굴 팔 레벨에 맞는 도구로 바꾼다 (모델이 없으면 그 아래 단계 도구를 쓴다). announce: 강화로 바뀐 순간 알린다
    void RefreshMiningTool(bool announce)
    {
        if (toolTemplates == null || cam == null) return;
        int want = Balance.MiningToolAt(state.Level(Balance.Up.Mining));
        int t = want;
        while (t > 0 && toolTemplates[t] == null) t--;
        if (t == toolShown || toolTemplates[t] == null) return;
        bool wasActive = pickaxeInstance != null && pickaxeInstance.activeSelf;
        if (pickaxeInstance != null) Destroy(pickaxeInstance);
        pickaxeInstance = Instantiate(toolTemplates[t], cam.transform);
        pickaxeInstance.transform.localPosition = pickaxeBasePos;
        pickaxeInstance.transform.localRotation = Quaternion.Euler(pickaxeBaseRot);
        pickaxeInstance.SetActive(wasActive);
        if (Balance.MiningTools[t].drill)
        {
            pickaxeInstance.transform.localPosition = drillBasePos;
            pickaxeInstance.transform.localRotation = Quaternion.Euler(Balance.MiningTools[t].fixRot);
            pickaxeInstance.transform.localScale *= 0.8f;   // 드릴은 몸통이 커서 오른쪽 아래 조작 안내를 가렸다
        }
        bool upgraded = toolShown >= 0 && t > toolShown;
        toolShown = t;
        if (announce && upgraded)
        {
            string nm = Balance.MiningTools[t].name;
            ShowBigNotice("<size=30><color=#9fb4c8>새 채굴 도구</color></size>\n<size=46><color=#ffd76a><b>" + nm + "</b></color></size>", 3.5f);
            NovaEnqueue(t == Balance.MiningTools.Length - 1
                ? "채굴 드릴이에요. 녹슨 곡괭이로 시작했는데 여기까지 왔네요."
                : nm + "로 바꿨어요. 채굴이 한결 빨라질 거예요.");
            Sfx.Play("fanfare");
        }
    }

    // 휘두르기 곡선 (p: 0~1, 0.5초 한 주기). 코사인처럼 부드럽게 오가면 타격이 밋밋하다.
    //  뒤로 살짝 젖혀 힘을 모으고 → 빠르게 가속해 내리찍고 → 맞은 자리에 잠깐 박혀 튕기고 → 다시 든다
    static float SwingCurve(float p)
    {
        if (p < 0.5f) return -0.12f * Mathf.SmoothStep(0f, 1f, p / 0.5f);           // 힘 모으기
        if (p < 0.66f) { float u = (p - 0.5f) / 0.16f; return -0.12f + 1.12f * u * u; } // 내리찍기 (가속)
        if (p < 0.78f) { float u = (p - 0.66f) / 0.12f; return 1f - 0.06f * Mathf.Sin(u * Mathf.PI); }   // 박힘 + 튕김
        return 1f - Mathf.SmoothStep(0f, 1f, (p - 0.78f) / 0.22f);                  // 다시 들기
    }

    // 좋은 도구일수록 타격이 세다 (0 = 낡은 곡괭이 … 4 = 드릴)
    float ToolPower => 1f + 0.22f * Mathf.Max(0, toolShown);
    float camPunch;   // 타격 순간 카메라가 아래로 튀었다 돌아오는 양 (0~1)

    void UpdatePickaxe(float dt)
    {
        RefreshMiningTool(toolBought);
        toolBought = false;
        if (pickaxeInstance == null) return;

        bool mining = IsMining() && state.CargoTotal < state.CargoCap;
        pickaxeInstance.SetActive(mining);
        if (!mining)
        {
            swingT = 0f;
            swingHit = false;
            return;
        }

        swingT += dt * HazardMineMul;   // 눈보라 속에서는 곡괭이·드릴 타격도 느려진다 (Hazard.cs, 채굴 진행과 같은 배율)
        float k = SwingCurve(Mathf.Repeat(swingT, 0.5f) / 0.5f);   // 0 = 들어 올림, 1 = 내리침 (0.5초에 한 번)

        var tr = pickaxeInstance.transform;
        var toolDef = Balance.MiningTools[Mathf.Max(0, toolShown)];
        Vector3 fix = toolDef.fixRot;
        if (toolDef.drill)
        {
            // 드릴: 휘두르지 않는다. 0.5초마다 앞으로 밀어 넣고(타격), 늘 잘게 떤다
            float jit = 0.006f;
            tr.localRotation = Quaternion.Euler(fix) * Quaternion.Euler(Random.Range(-1f, 1f) * 0.8f, 0f, Random.Range(-1f, 1f) * 0.8f);
            tr.localPosition = drillBasePos + new Vector3(Random.Range(-jit, jit), Random.Range(-jit, jit), 0.1f * k);
        }
        else
        {
        // 곡갱이의 얇은 면(Z)을 축으로 돌려, 날 끝이 아래로 호를 그리며 내려찍게 한다
        tr.localRotation = Quaternion.Euler(pickaxeBaseRot) * Quaternion.Euler(0f, 0f, Mathf.Lerp(-70f, 75f, k)) * Quaternion.Euler(fix);   // 145도 호, 날 끝이 아래로 오도록 방향을 뒤집음
        tr.localPosition = pickaxeBasePos + new Vector3(0f, 0f, 0.12f * k);
        }

        if (k > 0.95f && !swingHit)
        {
            swingHit = true;
            var target = TargetDeposit();
            if (target != null)
            {
                SpawnPing(target.pos + Vector3.up * 0.5f, 0.6f, true, 0.25f);   // 제미나이 검수: 노란 고리가 넓게 퍼져 시선을 흩뜨렸다 (1.2m·0.9초 → 0.6m·0.25초)
                SpawnHitLight(target.pos + Vector3.up * 0.5f);
                SpawnSparks(target);
                if (ToolPower > 1.4f) SpawnSparks(target);   // 좋은 도구는 불꽃도 한 번 더
                // 플라즈마·항성핵 곡괭이는 타격 순간 빛의 칼날을 긋는다 (드릴은 파고드는 손맛이라 제외)
                if (toolShown >= 2 && !toolDef.drill) VfxPop(VfxPlasmaTex, target.pos + Vector3.up * 0.5f, new Vector2(2.4f, 1.2f), 0.22f, new Color(0.8f, 0.9f, 1f, 1f));
                // 손맛: 카메라가 아래로 툭 튀고, 묵직한 바위 소리를 타격음 아래에 깐다 (드릴은 파고드는 소리)
                if (!HbShakeOff) camPunch = Mathf.Min(1f, 0.55f + 0.12f * Mathf.Max(0, toolShown));
                if (toolDef.drill) Sfx.Play("drill_hit", 1f, 0.06f);
                else Sfx.Play(Random.value < 0.5f ? "rock_impact" : "rock_impact_b", Mathf.Min(1f, 0.75f + 0.08f * toolShown), 0.07f);
                HbMineHit(target);   // 새 UI: 광물 찌그러짐 + 약한 흔들림 + 칠수록 올라가는 타격음 (HbStaging.cs)
            }
            else Sfx.Play("pick_miss", 0.7f);
        }
        else if (k < 0.5f)
        {
            swingHit = false;
        }
    }
}
