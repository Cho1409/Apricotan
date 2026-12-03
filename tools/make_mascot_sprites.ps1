# Builds the four mascot pose sprites from ONE transparent character image (PNG/WebP with alpha).
#   neutral.png    = the art as is
#   updating.png   = + gold "refresh" badge  (quota query running)
#   near_limit.png = + amber "!" badge
#   error.png      = + red "x" badge
# The art is trimmed to its opaque bounds and scaled to -Height pixels. When real per-pose
# art exists (different expressions), drop those PNGs in place of these; no code change needed.
# Runs in Windows PowerShell 5.1 (WPF/WIC decode WebP on Windows 10/11).
param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$Out,
    [int]$Height = 800,
    [switch]$Mirror,
    # write just this file (trimmed, defringed, scaled, no badge) instead of the 4 poses
    [string]$Only,
    # keep soft alpha (glows, sparkle trails) instead of hardening the edge
    [switch]$KeepSoftAlpha
)

Add-Type -AssemblyName PresentationCore, WindowsBase, PresentationFramework
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Out | Out-Null
$M = [System.Windows.Media.Imaging.BitmapSource]

# ---- decode + trim to opaque bounds ----
$dec = [System.Windows.Media.Imaging.BitmapDecoder]::Create([Uri](Resolve-Path $Source).Path, 'IgnoreColorProfile', 'OnLoad')
$src = New-Object System.Windows.Media.Imaging.FormatConvertedBitmap $dec.Frames[0], ([System.Windows.Media.PixelFormats]::Bgra32), $null, 0
$w = $src.PixelWidth; $h = $src.PixelHeight; $stride = $w * 4
$px = New-Object byte[] ($stride * $h); $src.CopyPixels($px, $stride, 0)

Add-Type -TypeDefinition @'
public static class Trim {
  // Lossy-alpha cutouts carry a fringe of wrongly coloured semi-transparent pixels that
  // glow on a dark desktop. Harden the edge alpha and repaint each edge pixel with the mean
  // colour of the opaque pixels around it.
  public static void Defringe(byte[] p, int w, int h, int lo, int opaque, int radius) {
    byte[] src = (byte[])p.Clone();
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
      int i = (y * w + x) * 4; int a = src[i + 3];
      if (a == 0 || a >= opaque) continue;
      int na = (a - lo) * 255 / (opaque - lo); if (na < 0) na = 0;
      long sb = 0, sg = 0, sr = 0; int n = 0;
      for (int dy = -radius; dy <= radius; dy++) for (int dx = -radius; dx <= radius; dx++) {
        int xx = x + dx, yy = y + dy; if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
        int j = (yy * w + xx) * 4; if (src[j + 3] < opaque) continue;
        sb += src[j]; sg += src[j + 1]; sr += src[j + 2]; n++;
      }
      if (n > 0) { p[i] = (byte)(sb / n); p[i + 1] = (byte)(sg / n); p[i + 2] = (byte)(sr / n); }
      else na = 0;
      p[i + 3] = (byte)na;
    }
  }
  public static int[] Bounds(byte[] p, int w, int h, byte min) {
    int l = w, t = h, r = -1, b = -1;
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
      if (p[(y * w + x) * 4 + 3] > min) { if (x < l) l = x; if (x > r) r = x; if (y < t) t = y; if (y > b) b = y; }
    return new[] { l, t, r, b };
  }
}
'@
if (-not $KeepSoftAlpha) { [Trim]::Defringe($px, $w, $h, 96, 240, 3) }
$src = [System.Windows.Media.Imaging.BitmapSource]::Create($w, $h, 96, 96, [System.Windows.Media.PixelFormats]::Bgra32, $null, $px, $stride)
$bd = [Trim]::Bounds($px, $w, $h, 8)
if ($bd[2] -lt 0) { throw "image has no opaque pixels: $Source" }
$crop = New-Object System.Windows.Media.Imaging.CroppedBitmap $src, (New-Object System.Windows.Int32Rect $bd[0], $bd[1], ($bd[2] - $bd[0] + 1), ($bd[3] - $bd[1] + 1))

$scale = $Height / $crop.PixelHeight
$W = [int][Math]::Round($crop.PixelWidth * $scale)
$pad = [int]($Height * 0.02)                 # room for the badge above the head
$CW = $W + $pad; $CH = $Height + $pad

function Save-Pose([string]$name, [scriptblock]$badge) {
    $dv = New-Object System.Windows.Media.DrawingVisual
    $dc = $dv.RenderOpen()
    [System.Windows.Media.RenderOptions]::SetBitmapScalingMode($dv, 'HighQuality')
    if ($Mirror) { $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform -1, 1, ($CW / 2), 0)) }
    $dc.DrawImage($crop, (New-Object System.Windows.Rect 0, $pad, $W, $Height))
    if ($Mirror) { $dc.Pop() }
    if ($badge) { & $badge $dc }
    $dc.Close()
    $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $CW, $CH, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($dv)
    $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($rtb))
    $fs = [IO.File]::Create((Join-Path $Out $name)); $enc.Save($fs); $fs.Close()
}

function Brush([string]$hex) { $b = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.ColorConverter]::ConvertFromString($hex)); $b.Freeze(); $b }

# badge: round disc with a glyph, top-right of the canvas
$R = [int]($Height * 0.075)
$C = New-Object System.Windows.Point ($CW - $R - 4), ($R + 4)
function Disc($dc, [string]$fill, [string]$ring) {
    $dc.DrawEllipse((Brush '#55000000'), $null, (New-Object System.Windows.Point ($C.X + 3), ($C.Y + 4)), $R, $R)
    $dc.DrawEllipse((Brush $fill), (New-Object System.Windows.Media.Pen (Brush $ring), ($R * 0.16)), $C, $R, $R)
}
function Glyph($dc, [string]$text, [string]$color) {
    $ft = New-Object System.Windows.Media.FormattedText $text, ([Globalization.CultureInfo]::InvariantCulture), 'LeftToRight', (New-Object System.Windows.Media.Typeface 'Segoe UI Black'), ($R * 1.45), (Brush $color), 1.0
    $dc.DrawText($ft, (New-Object System.Windows.Point ($C.X - $ft.Width / 2), ($C.Y - $ft.Height / 2 - $R * 0.04)))
}

if ($Only) { Save-Pose $Only $null; "canvas ${CW}x${CH}"; return }
Save-Pose 'neutral.png' $null
Save-Pose 'updating.png'   { param($dc) Disc $dc '#FFF6D5' '#E8B530'; Glyph $dc ([string][char]0x21BB) '#B07A00' }
Save-Pose 'near_limit.png' { param($dc) Disc $dc '#FFC83D' '#FFF3C4'; Glyph $dc '!' '#4A2E00' }
Save-Pose 'error.png'      { param($dc) Disc $dc '#FF4D6D' '#FFE0E6'; Glyph $dc ([string][char]0x00D7) '#FFFFFF' }

Get-ChildItem $Out -Filter *.png | Select-Object Name, Length
"canvas ${CW}x${CH}"
