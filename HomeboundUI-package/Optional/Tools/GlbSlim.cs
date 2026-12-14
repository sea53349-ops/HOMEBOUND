// GlbSlim: glb 모델 안에 들어 있는 그림(텍스처)을 줄여 용량을 낮추는 도구입니다. Unity 스크립트가 아니라 따로 실행하는 프로그램입니다.
//   - 그림의 긴 변을 maxSize 이하로 줄입니다(1024 권장).
//   - 불투명한 색 그림은 JPEG 로, 노멀맵과 투명한 그림은 PNG 로 둡니다.
//   - 형상(점, 면, 뼈대, 애니메이션)은 한 바이트도 건드리지 않습니다.
//   - 원본 폴더는 읽기만 하고, 결과는 outDir 에 새로 씁니다.
// 만들기 (Windows, 따로 설치할 것 없음):
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /r:System.Drawing.dll /r:System.Web.Extensions.dll /out:GlbSlim.exe GlbSlim.cs
// 쓰기:
//   GlbSlim.exe <원본 Models 폴더> <결과 폴더> 1024 88
// 이 프로젝트에서 잰 결과: 76개 572MB → 220MB, 76개 모두 glTFast 로 읽히고 점·면 수가 원본과 같았습니다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

static class GlbSlim
{
    static int Main(string[] args)
    {
        string inDir = args[0], outDir = args[1];
        int max = int.Parse(args[2]);
        long q = args.Length > 3 ? long.Parse(args[3]) : 88L;
        Directory.CreateDirectory(outDir);
        long totalIn = 0, totalOut = 0;
        int fail = 0;
        foreach (string f in Directory.GetFiles(inDir, "*.glb"))
        {
            string o = Path.Combine(outDir, Path.GetFileName(f));
            try
            {
                string note = Process(f, o, max, q);
                long a = new FileInfo(f).Length, b = new FileInfo(o).Length;
                totalIn += a; totalOut += b;
                Console.WriteLine("{0,-34} {1,6:0.0} -> {2,5:0.0} MB  {3}", Path.GetFileName(f), a / 1048576.0, b / 1048576.0, note);
            }
            catch (Exception e)
            {
                fail++;
                File.Copy(f, o, true);
                Console.WriteLine("FAILED {0}: {1} (copied unchanged)", Path.GetFileName(f), e.Message);
            }
        }
        Console.WriteLine("TOTAL {0:0.0} -> {1:0.0} MB, failed={2}", totalIn / 1048576.0, totalOut / 1048576.0, fail);
        return fail == 0 ? 0 : 1;
    }

    static int Int(object o) { return Convert.ToInt32(o); }

    static string Process(string src, string dst, int max, long quality)
    {
        byte[] all = File.ReadAllBytes(src);
        if (BitConverter.ToUInt32(all, 0) != 0x46546C67) throw new Exception("not glb");
        int jsonLen = (int)BitConverter.ToUInt32(all, 12);
        if (BitConverter.ToUInt32(all, 16) != 0x4E4F534A) throw new Exception("first chunk is not JSON");
        string json = Encoding.UTF8.GetString(all, 20, jsonLen);
        int binHead = 20 + jsonLen;
        int binLen = (int)BitConverter.ToUInt32(all, binHead);
        if (BitConverter.ToUInt32(all, binHead + 4) != 0x004E4942) throw new Exception("second chunk is not BIN");
        int binStart = binHead + 8;

        var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 512 };
        var root = (Dictionary<string, object>)ser.DeserializeObject(json);
        var buffers = (object[])root["buffers"];
        if (buffers.Length != 1) throw new Exception("expected one buffer");
        var views = (object[])root["bufferViews"];
        object[] images = root.ContainsKey("images") ? (object[])root["images"] : new object[0];
        object[] textures = root.ContainsKey("textures") ? (object[])root["textures"] : new object[0];
        object[] materials = root.ContainsKey("materials") ? (object[])root["materials"] : new object[0];

        // images used as normal maps stay PNG (JPEG blocks show up as lighting noise)
        var normalImages = new HashSet<int>();
        foreach (Dictionary<string, object> m in materials)
        {
            if (!m.ContainsKey("normalTexture")) continue;
            int ti = Int(((Dictionary<string, object>)m["normalTexture"])["index"]);
            var t = (Dictionary<string, object>)textures[ti];
            if (t.ContainsKey("source")) normalImages.Add(Int(t["source"]));
        }

        var replaced = new Dictionary<int, byte[]>();
        var notes = new List<string>();
        for (int i = 0; i < images.Length; i++)
        {
            var im = (Dictionary<string, object>)images[i];
            if (!im.ContainsKey("bufferView")) continue;
            int vi = Int(im["bufferView"]);
            var v = (Dictionary<string, object>)views[vi];
            int off = v.ContainsKey("byteOffset") ? Int(v["byteOffset"]) : 0, len = Int(v["byteLength"]);
            using (var ms = new MemoryStream(all, binStart + off, len))
            using (var bmp = new Bitmap(ms))
            {
                int w = bmp.Width, h = bmp.Height;
                float s = Math.Min(1f, (float)max / Math.Max(w, h));
                int nw = Math.Max(1, (int)Math.Round(w * s)), nh = Math.Max(1, (int)Math.Round(h * s));
                bool alpha = HasAlpha(bmp);
                bool jpeg = !alpha && !normalImages.Contains(i);
                byte[] data = Encode(bmp, nw, nh, alpha, jpeg, quality);
                if (data.Length >= len) { notes.Add(w + "=keep"); continue; }
                replaced[vi] = data;
                im["mimeType"] = jpeg ? "image/jpeg" : "image/png";
                notes.Add(w + ">" + nw + (jpeg ? "jpg" : alpha ? "png+a" : "png"));
            }
        }

        // rebuild BIN: every view copied in order, 4-byte aligned
        var bin = new MemoryStream();
        for (int i = 0; i < views.Length; i++)
        {
            var v = (Dictionary<string, object>)views[i];
            int off = v.ContainsKey("byteOffset") ? Int(v["byteOffset"]) : 0, len = Int(v["byteLength"]);
            while (bin.Length % 4 != 0) bin.WriteByte(0);
            v["byteOffset"] = (int)bin.Length;
            byte[] rep;
            if (replaced.TryGetValue(i, out rep)) { bin.Write(rep, 0, rep.Length); v["byteLength"] = rep.Length; }
            else bin.Write(all, binStart + off, len);
        }
        while (bin.Length % 4 != 0) bin.WriteByte(0);
        ((Dictionary<string, object>)buffers[0])["byteLength"] = (int)bin.Length;

        byte[] jsonOut = Encoding.UTF8.GetBytes(ser.Serialize(root));
        int pad = (4 - jsonOut.Length % 4) % 4;
        using (var fs = File.Create(dst))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write(0x46546C67u); bw.Write(2u);
            bw.Write((uint)(12 + 8 + jsonOut.Length + pad + 8 + bin.Length));
            bw.Write((uint)(jsonOut.Length + pad)); bw.Write(0x4E4F534Au);
            bw.Write(jsonOut);
            for (int i = 0; i < pad; i++) bw.Write((byte)0x20);
            bw.Write((uint)bin.Length); bw.Write(0x004E4942u);
            bw.Write(bin.GetBuffer(), 0, (int)bin.Length);
        }
        return string.Join(" ", notes.ToArray());
    }

    static bool HasAlpha(Bitmap bmp)
    {
        if (!Image.IsAlphaPixelFormat(bmp.PixelFormat)) return false;
        // sample a grid: an alpha channel that is 255 everywhere is treated as opaque
        int sx = Math.Max(1, bmp.Width / 64), sy = Math.Max(1, bmp.Height / 64);
        for (int y = 0; y < bmp.Height; y += sy)
            for (int x = 0; x < bmp.Width; x += sx)
                if (bmp.GetPixel(x, y).A < 250) return true;
        return false;
    }

    static byte[] Encode(Bitmap src, int w, int h, bool alpha, bool jpeg, long quality)
    {
        using (var dst = new Bitmap(w, h, alpha ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(dst))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingMode = CompositingMode.SourceCopy;
                using (var wrap = new ImageAttributes())
                {
                    wrap.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, wrap);
                }
            }
            using (var ms = new MemoryStream())
            {
                if (jpeg)
                {
                    ImageCodecInfo codec = null;
                    foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders()) if (c.MimeType == "image/jpeg") codec = c;
                    var ep = new EncoderParameters(1);
                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                    dst.Save(ms, codec, ep);
                }
                else dst.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }
    }
}
