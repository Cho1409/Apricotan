# Keys out a flat #00FF00 background: removes every green pixel connected to the border plus
# strongly green islands (gaps between arms/legs), softens the 1-2 px edge and removes green
# spill. Output: transparent PNG. Windows PowerShell 5.1 (WPF/WIC).
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Out)
Add-Type -AssemblyName PresentationCore, WindowsBase
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System; using System.Collections.Generic;
public static class Chroma {
  // 0 = not green .. 1 = pure key green
  static double G(byte b, byte g, byte r) {
    double m = Math.Max(r, b); double d = g - m;
    if (g < 90 || d < 25) return 0;
    return Math.Min(1.0, (d - 25) / 110.0);
  }
  public static void Key(byte[] p, int w, int h) {
    var bg = new bool[w * h]; var q = new Queue<int>();
    Func<int, bool> green = k => G(p[k * 4], p[k * 4 + 1], p[k * 4 + 2]) > 0.55;
    for (int x = 0; x < w; x++) { q.Enqueue(x); q.Enqueue((h - 1) * w + x); }
    for (int y = 0; y < h; y++) { q.Enqueue(y * w); q.Enqueue(y * w + w - 1); }
    while (q.Count > 0) {
      int k = q.Dequeue(); if (bg[k] || !green(k)) continue; bg[k] = true;
      int x = k % w, y = k / w;
      if (x > 0) q.Enqueue(k - 1); if (x < w - 1) q.Enqueue(k + 1);
      if (y > 0) q.Enqueue(k - w); if (y < h - 1) q.Enqueue(k + w);
    }
    for (int k = 0; k < w * h; k++) if (!bg[k] && G(p[k * 4], p[k * 4 + 1], p[k * 4 + 2]) > 0.9) bg[k] = true;
    for (int k = 0; k < w * h; k++) {
      int i = k * 4;
      if (bg[k]) { p[i + 3] = 0; continue; }
      int x = k % w, y = k / w; bool edge = false;
      for (int dy = -2; dy <= 2 && !edge; dy++) for (int dx = -2; dx <= 2; dx++) {
        int xx = x + dx, yy = y + dy; if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
        if (bg[yy * w + xx]) { edge = true; break; }
      }
      double gr = G(p[i], p[i + 1], p[i + 2]);
      if (edge && gr > 0) p[i + 3] = (byte)(255 * (1 - gr));
      byte mx = Math.Max(p[i], p[i + 2]);
      if (p[i + 1] > mx) p[i + 1] = mx;   // despill
    }
  }
}
'@
$dec = [System.Windows.Media.Imaging.BitmapDecoder]::Create([Uri](Resolve-Path $Source).Path, 'IgnoreColorProfile', 'OnLoad')
$src = New-Object System.Windows.Media.Imaging.FormatConvertedBitmap $dec.Frames[0], ([System.Windows.Media.PixelFormats]::Bgra32), $null, 0
$w = $src.PixelWidth; $h = $src.PixelHeight; $px = New-Object byte[] ($w * $h * 4); $src.CopyPixels($px, $w * 4, 0)
[Chroma]::Key($px, $w, $h)
$bmp = [System.Windows.Media.Imaging.BitmapSource]::Create($w, $h, 96, 96, [System.Windows.Media.PixelFormats]::Bgra32, $null, $px, $w * 4)
$enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder; $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))
$fs = [IO.File]::Create([IO.Path]::GetFullPath($Out)); $enc.Save($fs); $fs.Close()
"keyed ${w}x${h} -> $Out"
