using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

// 이펙트 검수 프레임(Screenshots\fxclip\f0000.png …, FxClip.cs)을 mp4 한 개로 묶는다. 외부 도구 없이 유니티 내장 인코더를 쓴다.
//   Unity.exe -batchmode -quit -projectPath . -executeMethod FxClipEncode.Run -logFile Build\fxclip.log
//   결과: Screenshots\fxclip.mp4
public static class FxClipEncode
{
    const int Fps = 24;   // FxClip.FxClipFps와 같게

    public static void Run()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string dir = Path.Combine(root, "Screenshots", "fxclip");
        var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "f*.png").OrderBy(f => f).ToArray() : new string[0];
        if (files.Length == 0) { Debug.LogError("[FxClipEncode] 프레임이 없습니다: " + dir); EditorApplication.Exit(1); return; }

        var first = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        first.LoadImage(File.ReadAllBytes(files[0]));
        int w = first.width & ~1, h = first.height & ~1;   // H.264는 짝수 크기
        Object.DestroyImmediate(first);

        var attrs = new VideoTrackEncoderAttributes(new H264EncoderAttributes { gopSize = 24, numConsecutiveBFrames = 2, profile = VideoEncodingProfile.H264High })
        {
            frameRate = new MediaRational(Fps), width = (uint)w, height = (uint)h, targetBitRate = 6000000
        };
        string outPath = Path.Combine(root, "Screenshots", "fxclip.mp4");
        if (File.Exists(outPath)) File.Delete(outPath);
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        var frame = new Texture2D(w, h, TextureFormat.RGBA32, false);
        using (var enc = new MediaEncoder(outPath, attrs))
        {
            foreach (var f in files)
            {
                tex.LoadImage(File.ReadAllBytes(f));
                // LoadImage는 PNG를 ARGB32로 읽는다. 인코더는 RGBA32만 받으므로 옮겨 담는다
                frame.SetPixels(tex.GetPixels(0, 0, w, h));
                frame.Apply();
                enc.AddFrame(frame);
            }
        }
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(frame);
        Debug.Log("[FxClipEncode] 완료: " + files.Length + "프레임 → " + outPath);
    }
}
