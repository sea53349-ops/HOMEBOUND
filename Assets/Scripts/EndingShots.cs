using System;
using System.Collections;
using System.IO;
using UnityEngine;

// 개발 빌드 검수: 엔딩(미지의 행성) 무대의 하모니 호를 여러 각도에서 찍고 끝낸다.
// HOMEBOUND.exe -uishots -endingshots -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
// → Screenshots/ending/*.png. 무대 진행 코루틴과 다투지 않도록 따로 만든 카메라로 렌더 텍스처에 찍는다.
public partial class GameManager
{
    static bool EndingShotsRequested() => Array.IndexOf(Environment.GetCommandLineArgs(), "-endingshots") >= 0;

    IEnumerator EndingShotsRun()
    {
        float waited = 0f;
        while (!worldReady && waited < 120f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(2f);

        GameState.Slot = 1;
        state.ResetData();
        state.Data.tutorialVer = 1; state.Data.tutorialStep = TutorialDone;
        ResetRunSession();
        EnterPlanet(0);
        StartGame();
        HbGameLoaded();
        yield return new WaitForSeconds(1f);

        StartCoroutine(UnknownPlanetStage());
        waited = 0f;
        while (unknownWreck == null && waited < 60f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(7f);   // 착륙 연출이 끝나고 화면이 밝아질 때까지

        if (unknownWreck != null)
        {
            var rs = unknownWreck.GetComponentsInChildren<Renderer>();
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            GameLog.Write("하모니 호 크기: " + b.size + " 바닥 " + b.min.y.ToString("0.00") + " / 지면 " + UnknownGround(b.center.x, b.center.z).y.ToString("0.00"));
            float dist = Mathf.Max(b.size.x, b.size.z) * 1.15f + 4f;
            float[] yaws = { 20f, 110f, 200f, 300f };
            for (int i = 0; i < yaws.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, yaws[i], 0f) * Vector3.forward;
                Vector3 pos = b.center + dir * dist;
                pos.y = Mathf.Max(UnknownGround(pos.x, pos.z).y + 1.7f, b.center.y + b.size.y * 0.35f);
                yield return EndingShot("e" + i + "_harmony", pos, b.center);
            }
            // 플레이어 눈높이에서 멀리 (신호탑과 함께)
            Vector3 far = b.center + Quaternion.Euler(0f, 35f, 0f) * Vector3.back * (dist * 2.6f);
            far.y = UnknownGround(far.x, far.z).y + 1.7f;
            yield return EndingShot("e4_harmony_far", far, b.center);
        }
        else GameLog.Write("하모니 호가 무대에 없습니다");
        // 1인칭 시점 그대로 (발 앞의 금빛 안내 화살표와 주변 밀도 확인, UnknownArrow.cs)
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(uiShotDir, "e5_firstperson.png"));
        yield return null;
        yield return new WaitForSeconds(0.5f);
        Application.Quit();
    }

    IEnumerator EndingShot(string name, Vector3 pos, Vector3 look)
    {
        yield return new WaitForEndOfFrame();
        var go = new GameObject("EndingShotCam");
        var c = go.AddComponent<Camera>();
        c.CopyFrom(cam);
        c.enabled = false;
        go.transform.position = pos;
        go.transform.rotation = Quaternion.LookRotation(look - pos);
        var rt = RenderTexture.GetTemporary(1920, 1080, 24, RenderTextureFormat.ARGB32);
        c.targetTexture = rt;
        c.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        File.WriteAllBytes(Path.Combine(uiShotDir, name + ".png"), tex.EncodeToPNG());
        GameLog.Write("엔딩 캡처: " + name);
        c.targetTexture = null;
        RenderTexture.ReleaseTemporary(rt);
        Destroy(tex);
        Destroy(go);
        yield return null;
    }
}
