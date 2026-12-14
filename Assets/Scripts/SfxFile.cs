using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

// VARCO Sound 등으로 만든 효과음 파일(StreamingAssets/Audio/sfx/{id}.wav)을 읽는다.
// 16비트 PCM WAV만 읽는다. 파일이 없거나 형식이 다르면 실패를 돌려주고, 호출한 쪽이 합성 효과음으로 대신한다.
// 한 번 읽은 클립은 여기에 남겨 두고 같은 id면 그대로 돌려준다 (부르는 쪽 어디에서도 효과음 클립을 지우지 않는다).
// 로딩 화면에서 PreloadAllAsync가 파일을 모두 미리 읽어 둔다. 예전에는 효과음마다 처음 날 때 그 자리에서 파일을 읽고 풀어,
// 첫 스캔·첫 채굴·첫 기지 건설·행성마다 첫 발걸음(파일 4개)에서 화면이 20~50ms 멈칫했다
// (2026-12-14 오토플레이 처리 시간 기록: UpdateScanner 43·48ms, MoveProbe 28~44ms, UpdateMining 29ms, HandleBaseInput 26ms)
public static class SfxFile
{
    static readonly Dictionary<string, AudioClip> loaded = new Dictionary<string, AudioClip>();

    // 도메인 리로드가 꺼져 있어도 정적 상태 초기화 (Sfx.cs와 같은 방식)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => loaded.Clear();

    sealed class Pcm
    {
        public float[] samples;
        public int frames, channels, rate;
    }

    static string SfxDir => Path.Combine(Application.streamingAssetsPath, "Audio", "sfx");

    public static bool TryLoad(string id, out AudioClip clip)
    {
        if (loaded.TryGetValue(id, out clip) && clip != null) return true;
        clip = null;
        try
        {
            string path = Path.Combine(SfxDir, id + ".wav");
            if (!File.Exists(path)) return false;
            var pcm = ParseWav(File.ReadAllBytes(path));
            clip = pcm != null ? MakeClip(id, pcm) : null;
            if (clip != null) loaded[id] = clip;
            return clip != null;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Sfx] 효과음 파일을 읽지 못해 합성음을 씁니다: " + id + " (" + e.Message + ")");
            clip = null;
            return false;
        }
    }

    // 효과음 파일을 모두 미리 읽는다 (GameManager.LoadAssetsAsync가 로딩 화면에서 부른다).
    // 파일 읽기·풀기는 작업 스레드에서 하고(다음 파일을 미리 하나 더), AudioClip 만들기는 메인 스레드에서 한 프레임에 4ms까지만 한다.
    // 실패한 파일은 건너뛴다: 그 효과음은 처음 날 때 예전처럼 TryLoad가 읽거나 합성음으로 대신한다
    public static async Task PreloadAllAsync()
    {
        if (Application.isBatchMode || AudioSettings.outputSampleRate <= 0) return;   // 소리를 낼 수 없으면 Sfx도 꺼진다
        string[] files;
        try { files = Directory.GetFiles(SfxDir, "*.wav"); }
        catch (Exception) { return; }
        if (files.Length == 0) return;
        Array.Sort(files, StringComparer.Ordinal);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        Task<Pcm> next = ReadPcmAsync(files[0]);
        for (int i = 0; i < files.Length; i++)
        {
            Task<Pcm> cur = next;
            next = i + 1 < files.Length ? ReadPcmAsync(files[i + 1]) : null;
            float waitFrom = Time.realtimeSinceStartup;
            while (!cur.IsCompleted && Time.realtimeSinceStartup - waitFrom < 3f)   // 파일 하나에 3초를 넘기면 그 파일은 건너뛴다 (로딩 화면이 멈춰 있지 않게)
            {
                await Task.Yield();
                sw.Restart();
            }
            Pcm pcm = cur.Status == TaskStatus.RanToCompletion ? cur.Result : null;
            string id = Path.GetFileNameWithoutExtension(files[i]);
            if (pcm != null && !(loaded.TryGetValue(id, out var have) && have != null))
            {
                try
                {
                    var clip = MakeClip(id, pcm);
                    if (clip != null) loaded[id] = clip;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Sfx] 효과음을 미리 읽지 못했습니다: " + id + " (" + e.Message + ")");
                }
            }
            if (sw.ElapsedMilliseconds >= 4)
            {
                await Task.Yield();
                sw.Restart();
            }
        }
    }

    // 작업 스레드: 유니티 API를 쓰지 않는다 (파일 읽기 + 16비트 PCM → float)
    static Task<Pcm> ReadPcmAsync(string path) => Task.Run(() =>
    {
        try { return ParseWav(File.ReadAllBytes(path)); }
        catch (Exception) { return null; }
    });

    static Pcm ParseWav(byte[] b)
    {
        if (b.Length < 44 || b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F') return null;
        int channels = 0, rate = 0, bits = 0, dataOffset = -1, dataLen = 0;
        int pos = 12;
        while (pos + 8 <= b.Length)
        {
            string tag = System.Text.Encoding.ASCII.GetString(b, pos, 4);
            int len = BitConverter.ToInt32(b, pos + 4);
            if (len < 0) return null;   // 깨진 길이: 예전 코드는 뒤로 돌아가 같은 자리를 끝없이 돌 수 있었다
            int body = pos + 8;
            if (tag == "fmt ")
            {
                int format = BitConverter.ToInt16(b, body);
                channels = BitConverter.ToInt16(b, body + 2);
                rate = BitConverter.ToInt32(b, body + 4);
                bits = BitConverter.ToInt16(b, body + 14);
                if (format != 1) return null;   // PCM만
            }
            else if (tag == "data")
            {
                dataOffset = body;
                dataLen = Math.Min(len, b.Length - body);
                break;
            }
            pos = body + len + (len & 1);
        }
        if (dataOffset < 0 || channels <= 0 || bits != 16 || rate <= 0) return null;

        int frames = dataLen / (2 * channels);
        if (frames <= 0) return null;
        var samples = new float[frames * channels];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = BitConverter.ToInt16(b, dataOffset + i * 2) / 32768f;
        return new Pcm { samples = samples, frames = frames, channels = channels, rate = rate };
    }

    // 메인 스레드에서만
    static AudioClip MakeClip(string name, Pcm p)
    {
        var clip = AudioClip.Create(name, p.frames, p.channels, p.rate, false);
        clip.SetData(p.samples, 0);
        return clip;
    }
}
