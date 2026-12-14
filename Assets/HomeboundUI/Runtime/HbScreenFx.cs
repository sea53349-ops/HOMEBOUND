using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>
    /// 화면 전체에 거는 연출 모음.
    ///
    ///   Fade / FadeThrough  : 암전, 장면 전환
    ///   Flash               : 번쩍임 (착륙, 강화 완료)
    ///   Banner              : 행성 도착/단계 시작을 알리는 큰 제목
    ///   Letterbox/Cinematic : 위아래 검은 띠 (이동, 엔딩 같은 "보는" 장면)
    ///   Vignette            : 가장자리 어둡게 (스캔 중, 위험 상태)
    ///   TravelBegin/Progress/End : 행성 이동 화면의 목적지 + 진행 막대 (+ 선택: 행성별 배경 그림)
    ///   Shake               : 카메라 흔들림 (Camera.main 에 자동 적용, 그리는 순간에만 밀었다 되돌림)
    ///   HitStop             : 타격 순간 아주 짧게 시간 멈춤
    /// </summary>
    public static class HbScreenFx
    {
        static Canvas canvas;
        static Image fade, flash, vignette, barTop, barBottom;
        static bool built;

        static void Ensure()
        {
            if (built && canvas != null) return;
            built = true;
            canvas = HbUI.CreateCanvas("HbFxCanvas", HbTheme.FxSortingOrder);
            Transform root = canvas.transform;


            vignette = HbUI.Img("vignette", root, HbSprites.Vignette, new Color(0f, 0f, 0f, 0f));
            HbUI.Fill(vignette.rectTransform);
            vignette.enabled = false;

            BuildTravel(root);
            BuildBanner(root);

            barTop = HbUI.Img("letterTop", root, HbSprites.White, Color.black);
            var t = barTop.rectTransform;
            t.anchorMin = new Vector2(0f, 1f); t.anchorMax = new Vector2(1f, 1f); t.pivot = new Vector2(0.5f, 1f);
            t.anchoredPosition = Vector2.zero; t.sizeDelta = new Vector2(0f, 0f);
            barBottom = HbUI.Img("letterBottom", root, HbSprites.White, Color.black);
            var b = barBottom.rectTransform;
            b.anchorMin = new Vector2(0f, 0f); b.anchorMax = new Vector2(1f, 0f); b.pivot = new Vector2(0.5f, 0f);
            b.anchoredPosition = Vector2.zero; b.sizeDelta = new Vector2(0f, 0f);

            flash = HbUI.Img("flash", root, HbSprites.White, new Color(1f, 1f, 1f, 0f));
            HbUI.Fill(flash.rectTransform);
            flash.enabled = false;
            fade = HbUI.Img("fade", root, HbSprites.White, new Color(0f, 0f, 0f, 0f));
            HbUI.Fill(fade.rectTransform);
            fade.enabled = false;

            HbRuntime.AddTicker(Tick);
            HookCameras(true);
        }

        // ── 암전 ─────────────────────────────────────────────

        static Action fadeDone; // 진행 중인 Fade 의 완료 콜백
        static int fadeSerial;  // Fade 를 부른 횟수. 예약해 둔 "다시 밝아짐"이 더 새로운 Fade 를 끊지 않게 하는 데 씁니다.

        /// <summary>
        /// 화면을 지정한 불투명도까지 덮습니다. 1 = 완전히 가림, 0 = 걷힘.
        /// 앞선 Fade 가 끝나기 전에 다시 부르면, 앞선 Fade 의 done 을 그 자리에서 먼저 실행한 뒤 새로 시작합니다.
        /// (done 에 장면 전환 코드가 걸려 있어도 잃어버리지 않습니다)
        /// </summary>
        public static void Fade(float toAlpha, float duration = 0.5f, Action done = null, Color? color = null)
        {
            Ensure();
            Color c = color ?? Color.black;
            for (int guard = 0; guard < 4 && fadeDone != null; guard++)
            {
                Action pending = fadeDone;
                fadeDone = null;
                HbTween.KillOwner(fade);
                try { pending(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            HbTween.KillOwner(fade);
            fadeSerial++;
            float from = fade.enabled ? fade.color.a : 0f;
            fade.enabled = true;
            fadeDone = done;
            HbTween.Run(duration, k => fade.color = HbUI.A(c, Mathf.Lerp(from, toAlpha, k)), () =>
            {
                if (toAlpha <= 0.001f) fade.enabled = false;
                Action d = fadeDone;
                fadeDone = null;
                if (d != null) d();
            }, HbEase.InOutQuad, 0f, fade);
        }

        /// <summary>암전 → (가려진 사이 atBlack 실행) → 다시 밝아짐. 장면을 바꿀 때 씁니다.</summary>
        public static void FadeThrough(Action atBlack, float outDuration = 0.4f, float hold = 0.15f, float inDuration = 0.5f, Color? color = null)
        {
            Fade(1f, outDuration, () =>
            {
                if (atBlack != null) atBlack();
                int serial = fadeSerial;
                // 그 사이 다른 Fade 가 새로 시작됐다면(전환이 겹침) 밝히지 않고 새 Fade 에 맡깁니다.
                HbTween.Delay(hold, () => { if (serial == fadeSerial) Fade(0f, inDuration, null, color); });
            }, color);
        }

        /// <summary>한 번 번쩍입니다.</summary>
        public static void Flash(Color color, float duration = 0.4f, float peak = 0.55f)
        {
            Ensure();
            flash.enabled = true;
            HbTween.KillOwner(flash);
            HbTween.Run(duration, k => flash.color = HbUI.A(color, peak * (1f - k)), () => flash.enabled = false,
                HbEase.OutQuad, 0f, flash);
        }

        // ── 위아래 띠, 가장자리 ──────────────────────────────

        /// <summary>위아래 검은 띠를 넣거나 뺍니다.</summary>
        public static void Letterbox(bool on, float duration = 0.5f, float height = 110f)
        {
            Ensure();
            float from = barTop.rectTransform.sizeDelta.y;
            float to = on ? height : 0f;
            HbTween.KillOwner(barTop);
            HbTween.Run(duration, k =>
            {
                float h = Mathf.Lerp(from, to, k);
                barTop.rectTransform.sizeDelta = new Vector2(0f, h);
                barBottom.rectTransform.sizeDelta = new Vector2(0f, h);
                travelRt.anchoredPosition = new Vector2(0f, h); // 이동 화면 문구가 띠에 가리지 않게 함께 올립니다.
            }, null, HbEase.InOutCubic, 0f, barTop);
        }

        /// <summary>"보는 장면"으로 전환: 위아래 띠를 넣고 HUD를 숨깁니다. false 로 되돌립니다.</summary>
        public static void Cinematic(bool on, float duration = 0.5f)
        {
            Letterbox(on, duration);
            if (HbHud.IsBuilt) HbHud.SetVisible(!on, duration * 0.6f);
        }

        /// <summary>가장자리를 어둡게 합니다. strength 0~1, color 를 주면 그 색으로(예: 위험 = 붉은색).</summary>
        public static void Vignette(float strength, float duration = 0.4f, Color? color = null)
        {
            Ensure();
            Color c = color ?? Color.black;
            float from = vignette.enabled ? vignette.color.a : 0f;
            vignette.enabled = true;
            HbTween.KillOwner(vignette);
            HbTween.Run(duration, k => vignette.color = HbUI.A(c, Mathf.Lerp(from, strength, k)), () =>
            {
                if (strength <= 0.001f) vignette.enabled = false;
            }, HbEase.OutCubic, 0f, vignette);
        }

        // ── 배너 ─────────────────────────────────────────────

        static RectTransform bannerRt;
        static CanvasGroup bannerGroup;
        static Text bannerTitle, bannerSub;
        static RectTransform bannerLineTop, bannerLineBottom;
        static Image bannerLineTopImg, bannerLineBottomImg;

        static void BuildBanner(Transform root)
        {
            bannerRt = HbUI.Rect("banner", root);
            HbUI.Place(bannerRt, HbUI.MC, HbUI.MC, new Vector2(0f, 150f), new Vector2(1500f, 190f));
            bannerGroup = bannerRt.gameObject.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerGroup.blocksRaycasts = false;

            var band = HbUI.Img("band", bannerRt, HbSprites.GradH, new Color(0f, 0f, 0f, 0.72f));
            HbUI.Fill(band.rectTransform, 0f, 14f, 0f, 14f);

            bannerLineTopImg = HbUI.Img("lineTop", bannerRt, HbSprites.GradH, HbTheme.Accent);
            bannerLineTop = bannerLineTopImg.rectTransform;
            HbUI.Place(bannerLineTop, HbUI.TC, HbUI.MC, new Vector2(0f, -14f), new Vector2(1000f, 2f));
            bannerLineBottomImg = HbUI.Img("lineBottom", bannerRt, HbSprites.GradH, HbTheme.Accent);
            bannerLineBottom = bannerLineBottomImg.rectTransform;
            HbUI.Place(bannerLineBottom, HbUI.BC, HbUI.MC, new Vector2(0f, 14f), new Vector2(1000f, 2f));

            bannerSub = HbUI.Label("sub", bannerRt, "", HbTheme.SizeHeading, HbTheme.Accent, TextAnchor.MiddleCenter, true);
            HbUI.Place(bannerSub.rectTransform, HbUI.MC, HbUI.MC, new Vector2(0f, 46f), new Vector2(1200f, 34f));
            bannerTitle = HbUI.Label("title", bannerRt, "", HbTheme.SizeDisplay, HbTheme.Text, TextAnchor.MiddleCenter, true);
            HbUI.Place(bannerTitle.rectTransform, HbUI.MC, HbUI.MC, new Vector2(0f, -14f), new Vector2(1400f, 80f));
        }

        /// <summary>글자 크기 설정이 바뀌었을 때: 이미 만들어 둔 배너 부제와 이동 띠 안내 글의 크기를 지금 테마 값으로 맞춥니다.</summary>
        internal static void RefreshFonts()
        {
            if (bannerSub != null) bannerSub.fontSize = HbTheme.SizeHeading;
            if (travelTip != null) travelTip.fontSize = HbTheme.SizeSmall;
        }

        /// <summary>
        /// 화면 가운데 위쪽에 큰 제목을 띄웁니다. 행성 도착, 단계 시작, 강화 완료에 씁니다.
        /// 예: HbScreenFx.Banner("얼음 행성", "2단계 탐사 시작");
        /// </summary>
        public static void Banner(string title, string sub = null, float hold = 2.2f, Color? accent = null)
        {
            Ensure();
            Color col = accent ?? HbTheme.Accent;
            bannerTitle.text = title ?? "";
            bannerSub.text = sub ?? "";
            bannerSub.color = col;
            bannerLineTopImg.color = col;
            bannerLineBottomImg.color = col;
            bannerSub.gameObject.SetActive(!string.IsNullOrEmpty(sub));
            bannerTitle.rectTransform.anchoredPosition = new Vector2(0f, string.IsNullOrEmpty(sub) ? 0f : -14f);

            HbTween.KillOwner(bannerRt);
            bannerGroup.alpha = 0f;
            HbTheme.Sfx(HbSfx.Banner);
            // 나타남: 선이 가운데서 양옆으로 펼쳐지고 글자가 살짝 내려앉음
            HbTween.Run(0.55f, k =>
            {
                bannerGroup.alpha = Mathf.Clamp01(k * 1.6f);
                bannerLineTop.localScale = new Vector3(k, 1f, 1f);
                bannerLineBottom.localScale = new Vector3(k, 1f, 1f);
                float s = 1.06f - 0.06f * k;
                bannerTitle.rectTransform.localScale = new Vector3(s, s, 1f);
            }, null, HbEase.OutCubic, 0f, bannerRt);
            // 사라짐
            HbTween.Run(0.6f, k => bannerGroup.alpha = 1f - k, null, HbEase.InQuad, 0.55f + hold, bannerRt);
        }

        /// <summary>떠 있는 배너를 짧게(0.2초) 지웁니다. (장면을 급히 바꿀 때) 곧바로 Banner 를 다시 불러도 새 배너가 이깁니다.</summary>
        public static void BannerHide()
        {
            if (bannerRt == null) return;
            HbTween.KillOwner(bannerRt);
            float a0 = bannerGroup.alpha;
            if (a0 <= 0.001f) { bannerGroup.alpha = 0f; return; }
            CanvasGroup g = bannerGroup;
            HbTween.Run(0.2f, k => g.alpha = a0 * (1f - k), null, HbEase.InQuad, 0f, bannerRt);
        }

        // ── 행성 이동 화면 ───────────────────────────────────

        static RectTransform travelRt;
        static CanvasGroup travelGroup;
        static Text travelLabel, travelTip;
        static HbBar travelBar;

        static void BuildTravel(Transform root)
        {
            travelRt = HbUI.Rect("travel", root);
            travelRt.anchorMin = new Vector2(0f, 0f); travelRt.anchorMax = new Vector2(1f, 0f); travelRt.pivot = new Vector2(0.5f, 0f);
            travelRt.anchoredPosition = Vector2.zero; travelRt.sizeDelta = new Vector2(0f, 300f);
            travelGroup = travelRt.gameObject.AddComponent<CanvasGroup>();
            travelGroup.alpha = 0f;
            travelGroup.blocksRaycasts = false;

            var shade = HbUI.Img("shade", travelRt, HbSprites.GradV, new Color(0f, 0f, 0f, 0.8f));
            HbUI.Fill(shade.rectTransform);
            travelLabel = HbUI.Label("label", travelRt, "", 30, HbTheme.Text, TextAnchor.MiddleCenter, true);
            HbUI.Place(travelLabel.rectTransform, HbUI.BC, HbUI.MC, new Vector2(0f, 150f), new Vector2(1200f, 40f));
            travelBar = HbUI.Bar("bar", travelRt, HbTheme.Accent);
            HbUI.Place(travelBar.rt, HbUI.BC, HbUI.MC, new Vector2(0f, 112f), new Vector2(640f, 8f));
            travelTip = HbUI.Label("tip", travelRt, "", HbTheme.SizeSmall, HbTheme.TextDim, TextAnchor.MiddleCenter);
            HbUI.Place(travelTip.rectTransform, HbUI.BC, HbUI.MC, new Vector2(0f, 76f), new Vector2(1400f, 28f));
        }

        /// <summary>
        /// 행성 이동 화면 시작. label 은 그대로 표시됩니다(예: "용암 행성으로 비행 중").
        /// tip 에는 도착할 행성의 특징이나 NOVA 한마디를 넣으세요.
        /// 화면을 덮지 않고 아래쪽에 글자와 진행 막대만 얹으므로, 원본의 3D 이동 장면이 그대로 보입니다.
        /// </summary>
        public static void TravelBegin(string label, string tip = null)
        {
            Ensure();
            travelLabel.text = label ?? "";
            travelTip.text = tip ?? "";
            travelBar.Set(0f, false);
            HbUI.Fade(travelGroup, 1f, 0.4f);
        }

        /// <summary>이동 진행도(0~1).</summary>
        public static void TravelProgress(float value01)
        {
            Ensure();
            travelBar.Set(value01, false);
        }

        public static void TravelEnd()
        {
            Ensure();
            HbUI.Fade(travelGroup, 0f, 0.35f);
        }

        // ── 흔들림, 타격 멈춤 ────────────────────────────────

        /// <summary>
        /// true(기본)면 Shake 가 Camera.main(HbWorldFx.Camera 를 지정했다면 그 카메라)에 자동으로 적용됩니다.
        /// 화면을 그리는 순간에만 카메라를 밀었다가 곧바로 제자리로 돌리므로, 원본 카메라 코드와 부딪히지 않습니다.
        /// 원본 카메라 코드에서 ShakeOffset 을 직접 더해 쓰고 싶으면 false 로 두세요.
        /// </summary>
        public static bool AutoApplyShake = true;
        /// <summary>모든 흔들림에 곱해지는 값. 0이면 흔들리지 않습니다(설정의 "화면 흔들림: 끔").</summary>
        public static float ShakeScale = 1f;

        /// <summary>
        /// 지금 프레임의 카메라 흔들림 값(카메라 기준 좌우/상하). AutoApplyShake 를 껐을 때 직접 씁니다.
        ///   cam.transform.position += cam.transform.rotation * HbScreenFx.ShakeOffset;
        /// </summary>
        public static Vector3 ShakeOffset { get; private set; }

        static float shakeAmp, shakeDur, shakeLeft;
        static Camera shakenCam;
        static Vector3 shakenFrom;

        /// <summary>카메라를 흔듭니다. amplitude 는 월드 단위(0.05~0.3 권장), duration 은 초.</summary>
        public static void Shake(float amplitude = 0.12f, float duration = 0.3f)
        {
            amplitude *= ShakeScale;
            if (amplitude <= 0f) return;
            Ensure();
            if (amplitude < shakeAmp * (shakeDur > 0f ? shakeLeft / shakeDur : 0f)) return; // 더 센 흔들림이 진행 중
            shakeAmp = amplitude; shakeDur = Mathf.Max(0.01f, duration); shakeLeft = shakeDur;
        }

        static void HookCameras(bool on)
        {
            Camera.onPreCull -= ShakeApply;
            Camera.onPostRender -= ShakeRevert;
            RenderPipelineManager.beginCameraRendering -= SrpBegin;
            RenderPipelineManager.endCameraRendering -= SrpEnd;
            if (!on) return;
            Camera.onPreCull += ShakeApply;                           // 기본(Built-in) 렌더 파이프라인
            Camera.onPostRender += ShakeRevert;
            RenderPipelineManager.beginCameraRendering += SrpBegin;   // URP / HDRP
            RenderPipelineManager.endCameraRendering += SrpEnd;
        }

        static void SrpBegin(ScriptableRenderContext context, Camera cam) { ShakeApply(cam); }
        static void SrpEnd(ScriptableRenderContext context, Camera cam) { ShakeRevert(cam); }

        static void ShakeApply(Camera cam)
        {
            if (shakenCam != null) RestoreShaken();
            if (!AutoApplyShake || cam == null || ShakeOffset == Vector3.zero) return;
            Camera target = HbWorldFx.Camera != null ? HbWorldFx.Camera : Camera.main;
            if (cam != target) return;
            shakenCam = cam;
            shakenFrom = cam.transform.position;
            cam.transform.position = shakenFrom + cam.transform.rotation * ShakeOffset;
        }

        static void ShakeRevert(Camera cam)
        {
            if (shakenCam != null && cam == shakenCam) RestoreShaken();
        }

        static void RestoreShaken()
        {
            if (shakenCam != null) shakenCam.transform.position = shakenFrom;
            shakenCam = null;
        }

        static bool hitStopActive, hitStopPending;
        static float hitStopLeft, hitStopPrevScale, hitStopScale;

        /// <summary>
        /// 타격 순간 아주 짧게(0.04~0.08초) 시간을 거의 멈춥니다. 채굴의 손맛을 만듭니다.
        /// 게임이 일시정지(timeScale 0) 상태면 아무것도 하지 않습니다.
        /// 멈춘 사이에 게임이 일시정지했다가 "저장해 둔 값"으로 되돌려도 느린 채로 남지 않게 한 번 더 확인합니다.
        /// </summary>
        public static void HitStop(float seconds = 0.05f, float timeScale = 0.05f)
        {
            Ensure();
            if (Time.timeScale <= 0f) return;
            FixPendingHitStop();
            if (!hitStopActive)
            {
                hitStopPrevScale = Time.timeScale;
                hitStopScale = timeScale;
                hitStopActive = true;
                Time.timeScale = timeScale;
            }
            hitStopLeft = Mathf.Max(hitStopLeft, seconds);
        }

        // 타격 멈춤 도중 게임이 일시정지했던 경우: 일시정지가 풀린 뒤 시간이 "멈춤용 느린 값"으로 돌아와 있으면 원래 속도로 고칩니다.
        static void FixPendingHitStop()
        {
            if (!hitStopPending || Time.timeScale <= 0f) return;
            hitStopPending = false;
            if (Mathf.Abs(Time.timeScale - hitStopScale) < 0.0001f) Time.timeScale = hitStopPrevScale;
        }

        static void Tick(float dt)
        {
            if (shakenCam != null) RestoreShaken(); // 혹시 되돌리지 못한 프레임이 있었다면 여기서 정리

            if (shakeLeft > 0f)
            {
                shakeLeft -= dt;
                float k = Mathf.Clamp01(shakeLeft / shakeDur);
                float a = shakeAmp * k * k;
                float t = HbRuntime.Now * 38f;
                ShakeOffset = new Vector3((Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2f * a, (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f * a, 0f);
            }
            else if (ShakeOffset != Vector3.zero) ShakeOffset = Vector3.zero;


            if (hitStopActive)
            {
                hitStopLeft -= dt;
                if (hitStopLeft <= 0f)
                {
                    hitStopActive = false;
                    hitStopLeft = 0f;
                    // 그 사이 게임이 일시정지했다면 건드리지 않고, 풀릴 때 한 번 더 확인합니다.
                    if (Time.timeScale <= 0f) hitStopPending = true;
                    else if (Time.timeScale < hitStopPrevScale) Time.timeScale = hitStopPrevScale;
                }
            }
            else FixPendingHitStop();
        }

        internal static void ResetStatics()
        {
            canvas = null; fade = null; flash = null; vignette = null; barTop = null; barBottom = null;
            built = false;
            fadeDone = null;
            fadeSerial = 0;
            bannerRt = null; bannerGroup = null; bannerTitle = null; bannerSub = null;
            bannerLineTop = null; bannerLineBottom = null; bannerLineTopImg = null; bannerLineBottomImg = null;
            travelRt = null; travelGroup = null; travelLabel = null; travelTip = null; travelBar = null;

            ShakeOffset = Vector3.zero;
            shakeAmp = 0f; shakeDur = 0f; shakeLeft = 0f;
            shakenCam = null;
            HookCameras(false);
            hitStopActive = false; hitStopPending = false; hitStopLeft = 0f; hitStopPrevScale = 1f; hitStopScale = 0.05f;
        }
    }
}
