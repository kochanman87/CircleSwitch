<#
.SYNOPSIS
    アプリのアイコン（.ico）を作り直す。絵の正はこのファイル（2026-11-26 ユーザー決定: 案 K7「カーソルから咲く・青墨×青緑」）。

.DESCRIPTION
    64×64 の座標で描いた絵を、各サイズへそのまま縮めて描き、PNG 形式で1つの .ico にまとめる。
    出力: src\CircleSwitch.App\Assets\CircleSwitch.ico（exe・インストーラー・常駐のアイコンが共通で使う）と、
    README 用の docs\images\icon.png（128px）。
    -Preview を付けると、各サイズを並べた確認用の PNG を .cache\ に書く。
    使うのは PowerShell 7 の System.Drawing だけ（外部の道具・パッケージは使わない）。

.EXAMPLE
    ./scripts/make-icon.ps1 -Preview
#>
param([switch]$Preview)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$out = Join-Path $root 'src\CircleSwitch.App\Assets\CircleSwitch.ico'
$sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256

# 色（案 K7）。板＝青墨、輪＝灰青、選んだ1枠＝青緑（円の表示の色と同じ）、カーソル＝白
$board = [Drawing.Color]::FromArgb(0x2B, 0x35, 0x47)
$segment = [Drawing.Color]::FromArgb(0x8D, 0x9A, 0xB0)
$accent = [Drawing.Color]::FromArgb(0x43, 0xE0, 0xD0)
$cursorFill = [Drawing.Color]::White

function New-IconBitmap([int]$size) {
    $bitmap = New-Object Drawing.Bitmap $size, $size, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([Drawing.Color]::Transparent)
        $u = $size / 64.0
        $g.ScaleTransform($u, $u)

        # 角丸の板（x3 y3 幅58 角15）
        $path = New-Object Drawing.Drawing2D.GraphicsPath
        $d = 30.0
        $path.AddArc(3, 3, $d, $d, 180, 90)
        $path.AddArc(61 - $d, 3, $d, $d, 270, 90)
        $path.AddArc(61 - $d, 61 - $d, $d, $d, 0, 90)
        $path.AddArc(3, 61 - $d, $d, $d, 90, 90)
        $path.CloseFigure()
        $brush = New-Object Drawing.SolidBrush $board
        $g.FillPath($brush, $path)
        $brush.Dispose(); $path.Dispose()

        # 区切りの輪: 中心(30,30) 半径18 太さ8。6等分の各枠は前後7度ずつ隙間。右下（カーソルの入る所）は描かない。
        # 角度は真上を0度・時計回り。GDI+ は右が0度なので -90 する
        $ring = New-Object Drawing.RectangleF 12, 12, 36, 36
        for ($i = 0; $i -lt 6; $i++) {
            if ($i -eq 2) { continue }
            $start = $i * 60 - 30 + 7 - 90
            $pen = New-Object Drawing.Pen ($(if ($i -eq 0) { $accent } else { $segment })), 8
            $g.DrawArc($pen, $ring, [single]$start, [single]46)
            $pen.Dispose()
        }

        # カーソル: 先端が輪の中心。白の塗り＋板の色の縁（輪と重なっても形が分かるように）
        $points = @(@(0, 0), @(0, 22), @(5.5, 16.5), @(9.5, 25), @(13.5, 23.2), @(9.6, 14.8), @(17, 14.8)) |
            ForEach-Object { New-Object Drawing.PointF (30 + $_[0] * 0.9), (30 + $_[1] * 0.9) }
        $cursor = New-Object Drawing.Drawing2D.GraphicsPath
        $cursor.AddPolygon([Drawing.PointF[]]$points)
        $edge = New-Object Drawing.Pen $board, 2
        $edge.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
        $fill = New-Object Drawing.SolidBrush $cursorFill
        $g.FillPath($fill, $cursor)
        $g.DrawPath($edge, $cursor)
        $fill.Dispose(); $edge.Dispose(); $cursor.Dispose()
    }
    finally { $g.Dispose() }
    return $bitmap
}

# 各サイズを PNG にして .ico へ詰める（ICONDIR + ICONDIRENTRY×n + PNG 本体）
$pngs = foreach ($s in $sizes) {
    $bmp = New-IconBitmap $s
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

New-Item -ItemType Directory -Force -Path (Split-Path $out) | Out-Null
$file = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $file
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($png in $pngs) { $w.Write($png) }
$w.Flush()
[IO.File]::WriteAllBytes($out, $file.ToArray())
$w.Dispose()
Write-Output "wrote $out ($((Get-Item -LiteralPath $out).Length) bytes, sizes: $($sizes -join ','))"

# README に載せる画像（128px。GitHub は .ico を表示しないため PNG で別に置く）
$readmeIcon = Join-Path $root 'docs\images\icon.png'
New-Item -ItemType Directory -Force -Path (Split-Path $readmeIcon) | Out-Null
[IO.File]::WriteAllBytes($readmeIcon, $pngs[[array]::IndexOf($sizes, 128)])
Write-Output "wrote $readmeIcon"

if ($Preview) {
    # 明るい背景と暗い背景に各サイズを実寸で並べる（拡大して見る用）
    $width = [int](($sizes | Measure-Object -Sum).Sum + 12 * ($sizes.Count + 1))
    $sheet = New-Object Drawing.Bitmap $width, 560
    $g = [Drawing.Graphics]::FromImage($sheet)
    $g.Clear([Drawing.Color]::FromArgb(0xF3, 0xF3, 0xF3))
    $dark = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0x20, 0x20, 0x20))
    $g.FillRectangle($dark, 0, 280, $width, 280)
    $dark.Dispose()
    $x = 12
    foreach ($s in $sizes) {
        $bmp = New-IconBitmap $s
        $g.DrawImageUnscaled($bmp, $x, 268 - $s)
        $g.DrawImageUnscaled($bmp, $x, 548 - $s)
        $bmp.Dispose()
        $x += $s + 12
    }
    $g.Dispose()
    $previewPath = Join-Path $root '.cache\icon-preview.png'
    New-Item -ItemType Directory -Force -Path (Split-Path $previewPath) | Out-Null
    $sheet.Save($previewPath, [Drawing.Imaging.ImageFormat]::Png)
    $sheet.Dispose()
    Write-Output "preview $previewPath"
}
