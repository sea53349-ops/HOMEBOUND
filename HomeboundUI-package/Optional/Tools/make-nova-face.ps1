<#
make-nova-face.ps1  -  build a NOVA expression portrait from a generated picture.

What it does
  The game's portrait (nova_icon_face.png, 256x256, transparent) is kept pixel for pixel.
  Only the inside of the face screen (the round dark visor) is replaced with the visor of a
  generated picture, so every expression has exactly the same head outline.

What the generated picture must look like
  - the same robot head, facing the same way, the whole head inside the frame
  - a flat single-colour background (pure magenta #FF00FF works best)
  - any size (1024x1024 is fine), PNG or JPG

Usage (Windows PowerShell 5.1, the one that ships with Windows; not tested on PowerShell 7)
  .\make-nova-face.ps1 -Original "<game>\StreamingAssets\Art\UI\nova_icon_face.png" `
                       -OutDir   ".\out" `
                       -Faces    "surprised=C:\pictures\surprised.png","angry=C:\pictures\angry.png"

Try it with the pictures in this folder (rebuilds the three portraits shipped in Optional\Art\UI):
  .\make-nova-face.ps1 -Original "<game>\StreamingAssets\Art\UI\nova_icon_face.png" -OutDir ".\out" `
                       -Faces "smug=.\face-sources\smug.png","worried=.\face-sources\worried.png","happy=.\face-sources\happy.png"

Output
  <OutDir>\nova_face_<name>.png        the portrait to copy to StreamingAssets/Art/UI
  <OutDir>\whole_<name>.png            the whole generated head, background removed, same size (for comparison)

Check the printed numbers: the "visor box" of a generated picture should be roughly square, and
"scale x" and "scale y" should be nearly equal. If they are not, the visor was not found
(for example the head is cut off or the background is not flat) and the result will look wrong.
#>
param(
    [Parameter(Mandatory=$true)][string]$Original,
    [Parameter(Mandatory=$true)][string]$OutDir,
    [Parameter(Mandatory=$true)][string[]]$Faces,       # "name=path-to-generated-picture" ...
    [double]$InnerRadius = 0.90,                        # fully generated inside this fraction of the visor radius
    [double]$OuterRadius = 0.985,                       # fully original outside this fraction
    [int]$DarkBelow = 80                                # luminance under which a pixel counts as "visor dark"
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class NovaFaceTool
{
    public static int[] Load(string path, out int w, out int h)
    {
        using (var src = new Bitmap(path))
        {
            w = src.Width; h = src.Height;
            using (var bmp = src.Clone(new Rectangle(0, 0, w, h), PixelFormat.Format32bppArgb))
            {
                var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var px = new int[w * h];
                Marshal.Copy(data.Scan0, px, 0, w * h);
                bmp.UnlockBits(data);
                return px;
            }
        }
    }

    public static void Save(string path, int[] px, int w, int h)
    {
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(px, 0, data.Scan0, w * h);
            bmp.UnlockBits(data);
            bmp.Save(path, ImageFormat.Png);
        }
    }

    static int Median(List<int> v) { v.Sort(); return v[v.Count / 2]; }
    static void AddRgb(int c, List<int> r, List<int> g, List<int> b) { r.Add((c >> 16) & 255); g.Add((c >> 8) & 255); b.Add(c & 255); }

    // Median colour of the outermost pixel ring = the flat background colour.
    public static int[] BorderColor(int[] px, int w, int h)
    {
        var r = new List<int>(); var g = new List<int>(); var b = new List<int>();
        for (int x = 0; x < w; x++) { AddRgb(px[x], r, g, b); AddRgb(px[(h - 1) * w + x], r, g, b); }
        for (int y = 0; y < h; y++) { AddRgb(px[y * w], r, g, b); AddRgb(px[y * w + w - 1], r, g, b); }
        return new int[] { Median(r), Median(g), Median(b) };
    }

    static int Dist2(int c, int[] bg)
    {
        int dr = ((c >> 16) & 255) - bg[0], dg = ((c >> 8) & 255) - bg[1], db = (c & 255) - bg[2];
        return dr * dr + dg * dg + db * db;
    }

    static void Push(Stack<int> s, bool[] isBg, int[] px, int[] bg, int tf, int i)
    {
        if (isBg[i]) return;
        if (Dist2(px[i], bg) >= tf) return;
        isBg[i] = true; s.Push(i);
    }

    // Foreground = everything that is not background. Background = pixels connected to the border that are
    // within tolFlood of the border colour, plus any pixel within tolGlobal of it.
    public static bool[] KeyMask(int[] px, int w, int h, int[] bg, int tolFlood, int tolGlobal)
    {
        int n = w * h; var isBg = new bool[n];
        int tf = tolFlood * tolFlood, tg = tolGlobal * tolGlobal;
        var stack = new Stack<int>();
        for (int x = 0; x < w; x++) { Push(stack, isBg, px, bg, tf, x); Push(stack, isBg, px, bg, tf, (h - 1) * w + x); }
        for (int y = 0; y < h; y++) { Push(stack, isBg, px, bg, tf, y * w); Push(stack, isBg, px, bg, tf, y * w + w - 1); }
        while (stack.Count > 0)
        {
            int i = stack.Pop(); int x = i % w, y = i / w;
            if (x > 0) Push(stack, isBg, px, bg, tf, i - 1);
            if (x < w - 1) Push(stack, isBg, px, bg, tf, i + 1);
            if (y > 0) Push(stack, isBg, px, bg, tf, i - w);
            if (y < h - 1) Push(stack, isBg, px, bg, tf, i + w);
        }
        var fg = new bool[n];
        for (int i = 0; i < n; i++) fg[i] = !(isBg[i] || Dist2(px[i], bg) < tg);
        return fg;
    }

    public static bool[] AlphaMask(int[] px, int threshold)
    {
        var m = new bool[px.Length];
        for (int i = 0; i < px.Length; i++) m[i] = ((px[i] >> 24) & 255) >= threshold;
        return m;
    }

    // Shrinks the mask by one pixel per iteration; removes the edge pixels that are mixed with the background colour.
    public static bool[] Erode(bool[] m, int w, int h, int iterations)
    {
        var cur = m;
        for (int it = 0; it < iterations; it++)
        {
            var next = new bool[cur.Length];
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int i = y * w + x;
                    next[i] = cur[i] && cur[i - 1] && cur[i + 1] && cur[i - w] && cur[i + w];
                }
            cur = next;
        }
        return cur;
    }

    // x0, y0, x1, y1 (inclusive), count
    public static int[] Bounds(bool[] m, int w, int h)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1, c = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (m[y * w + x]) { c++; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        return new int[] { x0, y0, x1, y1, c };
    }

    static int Lum(int c) { return (299 * ((c >> 16) & 255) + 587 * ((c >> 8) & 255) + 114 * (c & 255)) / 1000; }

    // Largest 4-connected blob of dark foreground pixels (= the visor): x0, y0, x1, y1 (inclusive), area.
    public static int[] LargestDarkBlob(int[] px, bool[] fg, int w, int h, int lumMax)
    {
        int n = w * h; var dark = new bool[n]; var seen = new bool[n];
        for (int i = 0; i < n; i++) dark[i] = fg[i] && Lum(px[i]) < lumMax;
        int[] best = new int[] { 0, 0, -1, -1, 0 };
        var stack = new Stack<int>();
        for (int s = 0; s < n; s++)
        {
            if (!dark[s] || seen[s]) continue;
            int x0 = w, y0 = h, x1 = -1, y1 = -1, area = 0;
            seen[s] = true; stack.Push(s);
            while (stack.Count > 0)
            {
                int i = stack.Pop(); int x = i % w, y = i / w; area++;
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                if (x > 0 && dark[i - 1] && !seen[i - 1]) { seen[i - 1] = true; stack.Push(i - 1); }
                if (x < w - 1 && dark[i + 1] && !seen[i + 1]) { seen[i + 1] = true; stack.Push(i + 1); }
                if (y > 0 && dark[i - w] && !seen[i - w]) { seen[i - w] = true; stack.Push(i - w); }
                if (y < h - 1 && dark[i + w] && !seen[i + w]) { seen[i + w] = true; stack.Push(i + w); }
            }
            if (area > best[4]) best = new int[] { x0, y0, x1, y1, area };
        }
        return best;
    }

    // Area-average resample into dw x dh. fg == null uses the pixel alpha, otherwise the mask is the alpha.
    // A destination point d maps to the source point (d - dstC) / scale + srcC (pixel i covers [i, i+1)).
    public static int[] Resample(int[] px, bool[] fg, int w, int h, double srcCx, double srcCy, double dstCx, double dstCy, double scale, int dw, int dh)
    {
        var o = new int[dw * dh];
        for (int dy = 0; dy < dh; dy++)
        {
            double sy0 = (dy - dstCy) / scale + srcCy, sy1 = (dy + 1 - dstCy) / scale + srcCy;
            int iy0 = (int)Math.Floor(sy0), iy1 = (int)Math.Ceiling(sy1) - 1;
            for (int dx = 0; dx < dw; dx++)
            {
                double sx0 = (dx - dstCx) / scale + srcCx, sx1 = (dx + 1 - dstCx) / scale + srcCx;
                int ix0 = (int)Math.Floor(sx0), ix1 = (int)Math.Ceiling(sx1) - 1;
                double sa = 0, sr = 0, sg = 0, sb = 0, area = (sx1 - sx0) * (sy1 - sy0);
                for (int y = iy0; y <= iy1; y++)
                {
                    if (y < 0 || y >= h) continue;
                    double wy = Math.Min(sy1, y + 1) - Math.Max(sy0, y); if (wy <= 0) continue;
                    for (int x = ix0; x <= ix1; x++)
                    {
                        if (x < 0 || x >= w) continue;
                        double wx = Math.Min(sx1, x + 1) - Math.Max(sx0, x); if (wx <= 0) continue;
                        int i = y * w + x; int c = px[i];
                        double a = fg != null ? (fg[i] ? 1.0 : 0.0) : ((c >> 24) & 255) / 255.0;
                        double wgt = wx * wy * a;
                        sa += wgt; sr += wgt * ((c >> 16) & 255); sg += wgt * ((c >> 8) & 255); sb += wgt * (c & 255);
                    }
                }
                if (sa <= 1e-9) { o[dy * dw + dx] = 0; continue; }
                int A = (int)Math.Round(255.0 * sa / area); if (A > 255) A = 255;
                int R = (int)Math.Round(sr / sa), G = (int)Math.Round(sg / sa), B = (int)Math.Round(sb / sa);
                o[dy * dw + dx] = (A << 24) | (R << 16) | (G << 8) | B;
            }
        }
        return o;
    }

    // Keeps 'orig' everywhere except a disc around (cx, cy): fully 'gen' inside r0, smooth blend out to r1.
    // 'gen' must already be resampled onto the same pixel grid. The alpha of 'orig' is kept.
    public static int[] DiscComposite(int[] orig, int[] gen, int w, int h, double cx, double cy, double r0, double r1)
    {
        var o = new int[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x; int a = orig[i];
                double ddx = x + 0.5 - cx, ddy = y + 0.5 - cy; double d = Math.Sqrt(ddx * ddx + ddy * ddy);
                double t = (r1 - d) / (r1 - r0); if (t < 0) t = 0; if (t > 1) t = 1;
                double k = t * t * (3 - 2 * t);
                int b = gen[i];
                if (k <= 0 || ((b >> 24) & 255) < 250) { o[i] = a; continue; }
                int R = (int)Math.Round(((a >> 16) & 255) * (1 - k) + ((b >> 16) & 255) * k);
                int G = (int)Math.Round(((a >> 8) & 255) * (1 - k) + ((b >> 8) & 255) * k);
                int B = (int)Math.Round((a & 255) * (1 - k) + (b & 255) * k);
                o[i] = (a & unchecked((int)0xFF000000)) | (R << 16) | (G << 8) | B;
            }
        return o;
    }
}
'@
# .NET resolves relative paths against the process directory, not the PowerShell location,
# so turn every path into a full path first.
function Resolve-InputFile([string]$path, [string]$what) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "$what not found: $path" }
    return (Resolve-Path -LiteralPath $path).ProviderPath
}
$Original = Resolve-InputFile $Original "Original portrait"
$OutDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
New-Item -ItemType Directory -Force $OutDir | Out-Null

$ow = 0; $oh = 0
$orig = [NovaFaceTool]::Load($Original, [ref]$ow, [ref]$oh)
$omask = [NovaFaceTool]::AlphaMask($orig, 128)
$ov = [NovaFaceTool]::LargestDarkBlob($orig, $omask, $ow, $oh, $DarkBelow)
$ovW = $ov[2] - $ov[0] + 1; $ovH = $ov[3] - $ov[1] + 1
$ocx = ($ov[0] + $ov[2] + 1) / 2.0; $ocy = ($ov[1] + $ov[3] + 1) / 2.0
$orad = ($ovW + $ovH) / 4.0
"original {0}x{1}: visor box {2}x{3}, centre {4:0.0},{5:0.0}" -f $ow, $oh, $ovW, $ovH, $ocx, $ocy
if ($ov[4] -lt 100) { throw "No dark visor found in the original portrait. Try a higher -DarkBelow value." }

foreach ($f in $Faces) {
    $name, $path = $f.Split('=', 2)
    if (-not $name -or -not $path) { throw "Each -Faces entry must look like name=path (got: $f)" }
    $path = Resolve-InputFile $path "Generated picture '$name'"
    $gw = 0; $gh = 0
    $gen = [NovaFaceTool]::Load($path, [ref]$gw, [ref]$gh)
    $bg = [NovaFaceTool]::BorderColor($gen, $gw, $gh)
    $mask = [NovaFaceTool]::Erode([NovaFaceTool]::KeyMask($gen, $gw, $gh, $bg, 120, 70), $gw, $gh, 2)
    $gv = [NovaFaceTool]::LargestDarkBlob($gen, $mask, $gw, $gh, $DarkBelow)
    $gvW = $gv[2] - $gv[0] + 1; $gvH = $gv[3] - $gv[1] + 1
    $gcx = ($gv[0] + $gv[2] + 1) / 2.0; $gcy = ($gv[1] + $gv[3] + 1) / 2.0
    $sx = $ovW / [double]$gvW; $sy = $ovH / [double]$gvH; $scale = ($sx + $sy) / 2.0
    "{0}: {1}x{2}, background R{3} G{4} B{5}, visor box {6}x{7}, scale x {8:0.0000}, scale y {9:0.0000}" -f $name, $gw, $gh, $bg[0], $bg[1], $bg[2], $gvW, $gvH, $sx, $sy
    if ($gv[4] -lt 100) { Write-Warning "$name`: no dark visor found - skipped. Is the background flat, and is the whole head inside the frame?"; continue }
    if ([Math]::Abs($sx - $sy) / $scale -gt 0.03) { Write-Warning "$name`: scale x and scale y differ by more than 3% - the visor was probably not found correctly. Check the result by eye." }

    # the whole generated head with the background removed, aligned on the visor (for comparison)
    $whole = [NovaFaceTool]::Resample($gen, $mask, $gw, $gh, $gcx, $gcy, $ocx, $ocy, $scale, $ow, $oh)
    [NovaFaceTool]::Save((Join-Path $OutDir ("whole_" + $name + ".png")), $whole, $ow, $oh)

    # the game's own head with only the visor taken from the generated picture
    $full = [NovaFaceTool]::Resample($gen, $null, $gw, $gh, $gcx, $gcy, $ocx, $ocy, $scale, $ow, $oh)
    $face = [NovaFaceTool]::DiscComposite($orig, $full, $ow, $oh, $ocx, $ocy, $orad * $InnerRadius, $orad * $OuterRadius)
    $out = Join-Path $OutDir ("nova_face_" + $name + ".png")
    [NovaFaceTool]::Save($out, $face, $ow, $oh)
    "   -> $out"
}
