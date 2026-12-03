# Draws the four PLACEHOLDER mascot sprites (transparent PNG, 512x692).
# Replace the files in SidebarDiagnostics\Mascot\sprites (or %LOCALAPPDATA%\SideMon\mascot)
# with the real cut-out character art; no code change is needed.
param([string]$Out = (Join-Path $PSScriptRoot '..\SidebarDiagnostics\Mascot\sprites'))

Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null

function C([string]$hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }

# generic fairy (gold hair in two buns, pointed ears, iridescent wings, petal dress)
$hair = C '#F5C542'; $hairDark = C '#E09A1E'; $skin = C '#FFE3D3'; $white = C '#F7E36A'
$red = C '#C9A227'; $yellow = C '#FFF3B0'; $brown = C '#FFE3D3'; $eye = C '#8A5A3C'; $ink = C '#3B2A20'
$wingA = C '#9966D9F2'; $wingB = C '#99F2A7E8'

function Draw-Sprite([string]$file, [string]$pose) {
    $W = 512; $H = 692
    $bmp = New-Object System.Drawing.Bitmap $W, $H, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Transparent)
    $b = { param($c) New-Object System.Drawing.SolidBrush $c }
    $pen = New-Object System.Drawing.Pen $ink, 5

    # wings behind the body
    $g.FillEllipse((& $b $wingA), 20, 230, 230, 150); $g.FillEllipse((& $b $wingB), 262, 230, 230, 150)
    $g.FillEllipse((& $b $wingB), 60, 360, 170, 110); $g.FillEllipse((& $b $wingA), 282, 360, 170, 110)
    # legs + boots
    $g.FillRectangle((& $b $skin), 200, 560, 40, 70); $g.FillRectangle((& $b $skin), 272, 560, 40, 70)
    $g.FillRectangle((& $b $brown), 192, 600, 56, 70); $g.FillRectangle((& $b $brown), 264, 600, 56, 70)
    # coat (white trapezoid) with yellow panel and red trim
    $coat = [System.Drawing.Point[]]@((New-Object System.Drawing.Point 176,330),(New-Object System.Drawing.Point 336,330),(New-Object System.Drawing.Point 400,580),(New-Object System.Drawing.Point 112,580))
    $g.FillPolygon((& $b $white), $coat); $g.DrawPolygon($pen, $coat)
    $g.FillRectangle((& $b $yellow), 236, 360, 40, 210)
    $g.FillRectangle((& $b $red), 112, 566, 288, 14)
    # red bow at the neck
    $g.FillEllipse((& $b $red), 214, 322, 40, 30); $g.FillEllipse((& $b $red), 258, 322, 40, 30)
    # head
    $g.FillEllipse((& $b $hair), 116, 60, 280, 280)
    $g.FillEllipse((& $b $skin), 146, 120, 220, 210)
    # pointed elf ears
    $g.FillPolygon((& $b $skin), [System.Drawing.Point[]]@((New-Object System.Drawing.Point 150,200),(New-Object System.Drawing.Point 92,170),(New-Object System.Drawing.Point 156,240)))
    $g.FillPolygon((& $b $skin), [System.Drawing.Point[]]@((New-Object System.Drawing.Point 362,200),(New-Object System.Drawing.Point 420,170),(New-Object System.Drawing.Point 356,240)))
    # bangs
    $g.FillPie((& $b $hair), 140, 96, 232, 120, 180, 180)
    # two fluffy buns + flower
    $g.FillEllipse((& $b $hairDark), 70, 20, 150, 130); $g.FillEllipse((& $b $hair), 80, 26, 130, 112)
    $g.FillEllipse((& $b $hairDark), 292, 20, 150, 130); $g.FillEllipse((& $b $hair), 302, 26, 130, 112)
    $g.FillEllipse((& $b (C '#FFFFFF')), 330, 70, 34, 34); $g.FillEllipse((& $b $hairDark), 340, 80, 14, 14)

    # face per pose
    $eyeB = & $b $eye; $inkB = & $b $ink
    switch ($pose) {
        'neutral'    { $g.FillEllipse($eyeB, 186, 200, 40, 52); $g.FillEllipse($eyeB, 286, 200, 40, 52); $g.DrawArc($pen, 236, 262, 40, 20, 0, 180) }
        'updating'   { $g.DrawArc($pen, 186, 214, 40, 24, 180, 180); $g.DrawArc($pen, 286, 214, 40, 24, 180, 180); $g.FillEllipse($inkB, 246, 268, 20, 16)
                       $g.FillRectangle((& $b (C '#5A5F6E')), 150, 430, 210, 18); $g.FillRectangle((& $b (C '#7C8294')), 170, 360, 170, 74) }
        'near_limit' { $g.FillEllipse($eyeB, 180, 192, 50, 62); $g.FillEllipse($eyeB, 282, 192, 50, 62); $g.FillEllipse($inkB, 240, 266, 32, 30)
                       $g.FillRectangle((& $b $yellow), 440, 40, 26, 90); $g.FillEllipse((& $b $yellow), 440, 140, 26, 26) }
        'error'      { $g.DrawLine($pen, 186, 206, 226, 246); $g.DrawLine($pen, 226, 206, 186, 246); $g.DrawLine($pen, 286, 206, 326, 246); $g.DrawLine($pen, 326, 206, 286, 246)
                       $g.DrawArc($pen, 236, 272, 40, 20, 180, 180)
                       $g.FillEllipse((& $b $red), 420, 40, 70, 70); $g.DrawLine((New-Object System.Drawing.Pen $white, 8), 438, 58, 472, 92); $g.DrawLine((New-Object System.Drawing.Pen $white, 8), 472, 58, 438, 92) }
    }
    # blush
    $g.FillEllipse((& $b (C '#66FF8FB0')), 160, 262, 44, 20); $g.FillEllipse((& $b (C '#66FF8FB0')), 308, 262, 44, 20)

    # label so nobody mistakes it for the final art
    $font = New-Object System.Drawing.Font 'Segoe UI', 30, ([System.Drawing.FontStyle]::Bold)
    $tag = "PLACEHOLDER`n$pose"
    $fmt = New-Object System.Drawing.StringFormat; $fmt.Alignment = 'Center'
    $g.FillRectangle((& $b (C '#CC151220')), 96, 470, 320, 96)
    $g.DrawString($tag, $font, (& $b (C '#FF7EB6')), (New-Object System.Drawing.RectangleF 96, 474, 320, 96), $fmt)

    $g.Dispose()
    $bmp.Save((Join-Path $Out $file), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

Draw-Sprite 'neutral.png' 'neutral'
Draw-Sprite 'updating.png' 'updating'
Draw-Sprite 'near_limit.png' 'near_limit'
Draw-Sprite 'error.png' 'error'
Get-ChildItem $Out -Filter *.png | Select-Object Name, Length
