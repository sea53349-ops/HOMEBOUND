using System.IO;
using UnityEditor;
using UnityEngine;

namespace HbUiKit.EditorTools
{
    /// <summary>
    /// 에디터 메뉴 Tools ▸ Homebound UI.
    ///   데모 실행           : 플레이 중에 새 UI를 샘플 값으로 띄워 봅니다.
    ///   스프라이트 PNG 내보내기 : 코드로 그리는 UI 그림을 PNG 파일로 꺼냅니다(직접 고쳐 그리고 싶을 때).
    /// </summary>
    static class HbEditorMenu
    {
        const string Root = "Tools/Homebound UI/";
        const string DemoName = "HbDemo (Homebound UI)";

        [MenuItem(Root + "데모 실행 (배경 그림 포함)", false, 1)]
        static void DemoWithBackdrop() { StartDemo(true); }

        [MenuItem(Root + "데모 실행 (지금 게임 화면 위에)", false, 2)]
        static void DemoOverGame() { StartDemo(false); }

        static void StartDemo(bool backdrop)
        {
            if (!EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("Homebound UI",
                    "먼저 플레이(▶)를 누른 뒤 이 메뉴를 다시 고르세요.\n\n" +
                    "F1 타이틀  F2 탐사 HUD  F3 바쁜 상황  F4 도착 배너  F5 행성 이동\n" +
                    "M 채굴  V 제출  N 연료  T 알림  G 대사  H HUD 숨김", "확인");
                return;
            }
            GameObject go = GameObject.Find(DemoName);
            if (go == null)
            {
                go = new GameObject(DemoName);
                go.AddComponent<HbDemo>().backdrop = backdrop;
            }
            else
            {
                HbDemo.UseBackdrop = backdrop;
                HbDemo.ShowHud();
            }
        }

        [MenuItem(Root + "스프라이트 PNG 내보내기", false, 20)]
        static void ExportSprites()
        {
            string dir = Path.Combine(Application.streamingAssetsPath, HbSprites.OverrideFolder);
            bool exists = false;
            foreach (string name in HbSprites.Names)
                if (File.Exists(Path.Combine(dir, name + ".png"))) { exists = true; break; }
            if (exists && !EditorUtility.DisplayDialog("Homebound UI",
                    "이미 내보낸 PNG가 있습니다. 덮어쓰면 직접 고친 그림이 사라집니다.\n\n" + dir, "덮어쓰기", "취소"))
                return;

            Directory.CreateDirectory(dir);
            int count = 0;
            foreach (string name in HbSprites.Names)
            {
                Vector4 border;
                Texture2D tex = HbSprites.Generate(name, out border);
                if (tex == null) continue;
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                count++;
            }
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog("Homebound UI",
                count + "개의 PNG를 내보냈습니다.\n" + dir + "\n\n" +
                "이 파일들이 있으면 코드로 그린 그림 대신 쓰입니다.\n" +
                "고쳐 그릴 때는 픽셀 크기를 그대로 두세요. 필요 없어지면 hb_*.png 를 지우면 됩니다.", "확인");
        }
    }
}
