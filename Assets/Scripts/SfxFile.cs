using System;
using System.IO;
using UnityEngine;

// VARCO Sound 등으로 만든 효과음 파일(StreamingAssets/Audio/sfx/{id}.wav)을 읽는다.
// 16비트 PCM WAV만 읽는다. 파일이 없거나 형식이 다르면 실패를 돌려주고, 호출한 쪽이 합성 효과음으로 대신한다.
public static class SfxFile
{
    public static bool TryLoad(string id, out AudioClip clip)
    {
        clip = null;
        try
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Audio", "sfx", id + ".wav");
            if (!File.Exists(path)) return false;
            clip = ParseWav(File.ReadAllBytes(path), id);
            return clip != null;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Sfx] 효과음 파일을 읽지 못해 합성음을 씁니다: " + id + " (" + e.Message + ")");
            return false;
        }
    }

    static AudioClip ParseWav(byte[] b, string name)
    {
        if (b.Length < 44 || b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F') return null;
        int channels = 0, rate = 0, bits = 0, dataOffset = -1, dataLen = 0;
        int pos = 12;
        while (pos + 8 <= b.Length)
        {
            string tag = System.Text.Encoding.ASCII.GetString(b, pos, 4);
            int len = BitConverter.ToInt32(b, pos + 4);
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
        if (dataOffset < 0 || channels <= 0 || bits != 16) return null;

        int frames = dataLen / (2 * channels);
        var samples = new float[frames * channels];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = BitConverter.ToInt16(b, dataOffset + i * 2) / 32768f;

        var clip = AudioClip.Create(name, frames, channels, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
