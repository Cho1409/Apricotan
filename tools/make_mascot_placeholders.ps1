# Draws the four PLACEHOLDER mascot sprites (transparent PNG, 512x692).
# Replace the files in SidebarDiagnostics\Mascot\sprites (or %LOCALAPPDATA%\SideMon\mascot)
# with the real cut-out character art; no code change is needed.
param([string]$Out = (Join-Path $PSScriptRoot '..\SidebarDiagnostics\Mascot\sprites'))

Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null

function C([string]$hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }

$hair = C '#F7A1C4'; $hairDark = C '#E07AA6'; $skin = C '#FFE6DA'; $white = C '#FBF8F4'
$red = C '#D8263F'; $yellow = C '#F4C430'; $brown = C '#3A2A28'; $eye = C '#4FA3E8'; $ink = C '#2B2230'

function Draw-Sprite([string]$file, [string]$pose) {
    $W = 512; $H = 692
    $bmp = New-Object System.Drawing.Bitmap $W, $H, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Transparent)
    $b = { param($c) New-Object System.Drawing.SolidBrush $c }
    $pen = New-Object System.Drawing.Pen $ink, 5

    # long side ponytail
    $g.FillEllipse((& $b $hairDark), 360, 150, 110, 420)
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
    # cat ears
    $g.FillPolygon((& $b $hair), [System.Drawing.Point[]]@((New-Object System.Drawing.Point 130,120),(New-Object System.Drawing.Point 150,30),(New-Object System.Drawing.Point 210,90)))
    $g.FillPolygon((& $b $hair), [System.Drawing.Point[]]@((New-Object System.Drawing.Point 382,120),(New-Object System.Drawing.Point 362,30),(New-Object System.Drawing.Point 302,90)))
    # bangs
    $g.FillPie((& $b $hair), 140, 96, 232, 120, 180, 180)
    # bun + yellow ribbon
    $g.FillEllipse((& $b $hair), 300, 40, 90, 80); $g.FillPolygon((& $b $yellow), [System.Drawing.Point[]]@((New-Object System.Drawing.Point 380,120),(New-Object System.Drawing.Point 440,150),(New-Object System.Drawing.Point 400,200)))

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
