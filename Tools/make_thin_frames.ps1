# 얇은 테두리 UI 틀을 그린다 (9-슬라이스용). 실행: powershell -File Tools\make_thin_frames.ps1
# 결과: Assets/StreamingAssets/Art/UI/ ui_hud_frame_fit.png, ui_panel_tall_fit.png, ui_button_fit.png, ui_button_hover_fit.png
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "Assets\StreamingAssets\Art\UI"

function New-Frame([string]$name, [int]$w, [int]$h, [int]$cut, $fill, $line, [float]$lineW, $inner, $accent, [int]$accentLen) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    function Get-Shape([float]$i, [float]$c) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $pts = @(
            (New-Object System.Drawing.PointF ($i + $c), $i),
            (New-Object System.Drawing.PointF ($w - $i - $c), $i),
            (New-Object System.Drawing.PointF ($w - $i), ($i + $c)),
            (New-Object System.Drawing.PointF ($w - $i), ($h - $i - $c)),
            (New-Object System.Drawing.PointF ($w - $i - $c), ($h - $i)),
            (New-Object System.Drawing.PointF ($i + $c), ($h - $i)),
            (New-Object System.Drawing.PointF $i, ($h - $i - $c)),
            (New-Object System.Drawing.PointF $i, ($i + $c)))
        $p.AddPolygon([System.Drawing.PointF[]]$pts)
        return $p
    }

    $o = 1.5
    $shape = Get-Shape $o $cut
    $g.FillPath((New-Object System.Drawing.SolidBrush $fill), $shape)
    $g.DrawPath((New-Object System.Drawing.Pen $line, $lineW), $shape)
    if ($inner) {
        $in = Get-Shape ($o + 4) ([Math]::Max(1, $cut - 2))
        $g.DrawPath((New-Object System.Drawing.Pen $inner, 1), $in)
    }
    if ($accent) {
        # 모서리마다 짧고 밝은 선 (꺾인 모서리 옆)
        $pen = New-Object System.Drawing.Pen $accent, ($lineW + 1)
        $a = $accentLen
        $g.DrawLine($pen, ($o + $cut), $o, ($o + $cut + $a), $o)
        $g.DrawLine($pen, $o, ($o + $cut), $o, ($o + $cut + $a))
        $g.DrawLine($pen, ($w - $o - $cut), $o, ($w - $o - $cut - $a), $o)
        $g.DrawLine($pen, ($w - $o), ($o + $cut), ($w - $o), ($o + $cut + $a))
        $g.DrawLine($pen, ($o + $cut), ($h - $o), ($o + $cut + $a), ($h - $o))
        $g.DrawLine($pen, $o, ($h - $o - $cut), $o, ($h - $o - $cut - $a))
        $g.DrawLine($pen, ($w - $o - $cut), ($h - $o), ($w - $o - $cut - $a), ($h - $o))
        $g.DrawLine($pen, ($w - $o), ($h - $o - $cut), ($w - $o), ($h - $o - $cut - $a))
    }
    $g.Dispose()
    $path = Join-Path $out $name
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    "saved $name ${w}x${h}"
}

$C = [System.Drawing.Color]
# 큰 패널 (HUD, 교환, 조작 안내): 128x128, 슬라이스 테두리 16
New-Frame "ui_hud_frame_fit.png" 128 128 9 `
    $C::FromArgb(196, 6, 14, 26) $C::FromArgb(215, 110, 220, 255) 1.5 `
    $C::FromArgb(40, 110, 220, 255) $C::FromArgb(255, 170, 240, 255) 12
# 세로 패널 (강화 창): 같은 모양
New-Frame "ui_panel_tall_fit.png" 128 128 9 `
    $C::FromArgb(196, 6, 14, 26) $C::FromArgb(215, 110, 220, 255) 1.5 `
    $C::FromArgb(40, 110, 220, 255) $C::FromArgb(255, 170, 240, 255) 12
# 버튼: 128x48, 슬라이스 테두리 12
New-Frame "ui_button_fit.png" 128 48 7 `
    $C::FromArgb(205, 8, 20, 36) $C::FromArgb(240, 120, 225, 255) 1.5 `
    $null $null 0
# 버튼 선택/마우스 올림: 채움이 밝은 청록, 선이 더 밝다
New-Frame "ui_button_hover_fit.png" 128 48 7 `
    $C::FromArgb(225, 18, 72, 96) $C::FromArgb(255, 175, 245, 255) 2 `
    $C::FromArgb(70, 175, 245, 255) $null 0
