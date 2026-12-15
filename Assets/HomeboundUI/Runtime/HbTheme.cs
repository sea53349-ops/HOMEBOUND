using System;
using UnityEngine;

namespace HbUiKit
{
    /// <summary>
    /// HOMEBOUND UI 테마. 색, 글자 크기, 간격, 글꼴, 효과음 연결을 한 곳에 모았습니다.
    /// 원본 프로젝트에서는 게임 시작 시 TitleFont / BodyFont / PlaySfx 세 가지만 연결하면 됩니다.
    /// 모든 크기는 1920x1080 기준이며 화면 크기에 맞춰 자동으로 비례합니다.
    /// </summary>
    public static class HbTheme
    {
        // ── 색 ───────────────────────────────────────────────
        /// <summary>패널 바탕 (짙은 남색, 반투명)</summary>
        public static Color PanelFill = C(8, 17, 30, 218);
        /// <summary>선택된 버튼 바탕</summary>
        public static Color PanelFillActive = C(16, 66, 86, 236);
        /// <summary>테두리 선 (로고의 청록)</summary>
        public static Color Line = C(104, 220, 236);
        /// <summary>강조색. 진행 막대, 선택 표시</summary>
        public static Color Accent = C(56, 226, 240);
        /// <summary>"현재/중요"에만 쓰는 금색</summary>
        public static Color Gold = C(255, 200, 64);
        public static Color Warn = C(255, 150, 60);
        public static Color Danger = C(255, 92, 76);
        public static Color Good = C(110, 230, 140);
        public static Color Text = C(236, 246, 255);
        public static Color TextDim = C(156, 180, 202);
        public static Color TextMuted = C(100, 120, 142);
        public static Color BarBack = C(255, 255, 255, 30);
        public static Color Shadow = new Color(0f, 0f, 0f, 0.65f);

        /// <summary>테두리 선의 기본 투명도 (강조하지 않는 패널)</summary>
        public static float LineAlpha = 0.42f;

        // ── 글자 크기 (3단계 + 보조) ─────────────────────────
        // SizeTitle~SizeTiny 는 설정의 "글자 크기"(SetFontScale)에 따라 바뀌는 값입니다. 화면을 만들 때마다 지금 값을 읽습니다.
        public const int SizeDisplay = 60;   // 배너 제목 (이미 충분히 커서 글자 크기 설정을 따르지 않습니다)
        // 본문은 24px 아래로 내리지 않는다(1920x1080 기준). 보조 설명·캡션은 위계를 위해 한 단계씩만 작게 둔다.
        // (예전 21/18/15는 '크게'(1.2배)에서 25/22/18이 되던 값이라, 그 크기에서 이미 자리가 맞춰져 있다)
        const int BaseTitle = 30, BaseHeading = 26, BaseBody = 24, BaseSmall = 22, BaseTiny = 18;
        public static int SizeTitle = BaseTitle;       // 패널 제목
        public static int SizeHeading = BaseHeading;   // 숫자, 강조 값
        public static int SizeBody = BaseBody;         // 본문
        public static int SizeSmall = BaseSmall;       // 보조 설명
        public static int SizeTiny = BaseTiny;         // 캡션

        /// <summary>글자 크기 배수: 보통 1, 크게 1.2.</summary>
        public const float FontScaleNormal = 1f, FontScaleLarge = 1.2f;
        static float fontScale = FontScaleNormal;
        /// <summary>지금 글자 크기 배수.</summary>
        public static float FontScale { get { return fontScale; } }

        /// <summary>
        /// 글자 크기 배수를 바꿉니다(1~1.5). SizeTitle~SizeTiny 와 Px() 가 새 값을 돌려줍니다.
        /// 이미 만들어진 화면의 글자는 바뀌지 않으므로, 부른 뒤 HbHud.Rebuild() 등으로 화면을 새로 만드세요(HbSettings.SetLargeText 가 대신 해 줍니다).
        /// </summary>
        public static void SetFontScale(float scale)
        {
            fontScale = Mathf.Clamp(scale, 1f, 1.5f);
            SizeTitle = Scaled(BaseTitle);
            SizeHeading = Scaled(BaseHeading);
            SizeBody = Scaled(BaseBody);
            SizeSmall = Scaled(BaseSmall);
            SizeTiny = Scaled(BaseTiny);
        }

        /// <summary>테마 값이 아닌 글자 크기(예: 20)를 지금 글자 크기 배수에 맞춥니다. 본문·버튼 글자에 씁니다.</summary>
        public static int Px(int size)
        {
            return Scaled(size);
        }

        static int Scaled(int size)
        {
            return fontScale == 1f ? size : Mathf.RoundToInt(size * fontScale);
        }

        // ── 간격 ─────────────────────────────────────────────
        public const float Margin = 32f;     // 화면 가장자리 여백
        public const float Pad = 18f;        // 패널 안쪽 여백

        // ── 캔버스 ───────────────────────────────────────────
        public static Vector2 ReferenceResolution = new Vector2(1920f, 1080f);
        /// <summary>0 = 가로 기준, 1 = 세로 기준으로 비례</summary>
        public static float CanvasMatch = 0.5f;
        public static int HudSortingOrder = -10;
        public static int MenuSortingOrder = 10;
        public static int FxSortingOrder = 1000;

        // ── 글꼴 ─────────────────────────────────────────────
        /// <summary>제목용 글꼴. 원본이 쓰는 제목 글꼴(Font)을 넣으세요. 비워 두면 본문 글꼴을 굵게 씁니다.</summary>
        public static Font TitleFont;
        /// <summary>본문용 글꼴. 원본이 쓰는 본문 글꼴(Font)을 넣으세요. 비워 두면 시스템 한글 글꼴을 찾습니다.</summary>
        public static Font BodyFont;
        /// <summary>제목 글꼴에 적용할 스타일. 전용 제목 글꼴을 넣었다면 Normal 로 바꾸세요.</summary>
        public static FontStyle TitleStyle = FontStyle.Bold;

        static Font fallbackFont;

        public static Font GetBodyFont()
        {
            if (BodyFont != null) return BodyFont;
            if (fallbackFont == null)
            {
                try
                {
                    fallbackFont = Font.CreateDynamicFontFromOSFont(
                        new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "NanumGothic" }, 32);
                }
                catch (Exception) { fallbackFont = null; }
                if (fallbackFont == null) fallbackFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            return fallbackFont;
        }

        public static Font GetTitleFont()
        {
            return TitleFont != null ? TitleFont : GetBodyFont();
        }

        // ── 효과음 연결 ──────────────────────────────────────
        /// <summary>
        /// UI가 소리를 내야 할 때 호출됩니다. 원본의 효과음 재생 함수를 연결하세요.
        /// 전달되는 이름은 HbSfx 의 상수이며, 대부분 StreamingAssets/Audio/sfx 의 파일 이름과 같습니다.
        /// </summary>
        public static Action<string> PlaySfx;

        internal static void Sfx(string id)
        {
            if (PlaySfx == null || string.IsNullOrEmpty(id)) return;
            try { PlaySfx(id); }
            catch (Exception e) { Debug.LogException(e); }
        }

        internal static void ResetStatics()
        {
            fallbackFont = null;
            SetFontScale(FontScaleNormal);
        }

        static Color C(byte r, byte g, byte b, byte a = 255)
        {
            return new Color32(r, g, b, a);
        }
    }

    /// <summary>UI가 요청하는 효과음 이름. 기존 파일이 있는 것은 그 이름을 그대로 씁니다.</summary>
    public static class HbSfx
    {
        public const string Move = "ui_move";          // 기존 파일
        public const string Confirm = "ui_confirm";    // 기존 파일
        public const string Deny = "fail";             // 기존 파일
        public const string CargoFull = "cargo_full";  // 기존 파일
        public const string Milestone = "fanfare";     // 기존 파일 (연료 25/50/75/100%)
        public const string GoalDone = "upgrade";      // 기존 파일 (목표 한 줄 달성)
        public const string Toast = "toast";           // 새로 필요 (없으면 무시해도 됨)
        public const string Type = "type";             // 새로 필요 (대사 타자 소리)
        public const string Collect = "collect";       // 새로 필요 (광물이 숫자에 닿는 소리)
        public const string Banner = "banner";         // 새로 필요 (행성 도착 배너)
    }
}
