# Generates ONE mascot pose sprite by AI image generation, using the user's character art as
# reference.
#   -Executor codex : Codex image_generation, asks for a transparent PNG
#   -Executor agy   : Gemini generate_image via agy, asks for a flat #00FF00 background
#                     (key it out afterwards with tools/chroma_key.ps1)
# Usage: pose_gen.ps1 -Ref a.png,b.png -Pose "<expression/action>" -Out <png> [-Executor agy]
param(
    [Parameter(Mandatory)][string[]]$Ref,
    [Parameter(Mandatory)][string]$Pose,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('codex', 'agy')][string]$Executor = 'codex',
    [int]$TimeoutSec = 900
)
$ErrorActionPreference = 'Stop'
$Ref = @($Ref | ForEach-Object { $_ -split ',' } | Where-Object { $_ } | ForEach-Object { (Resolve-Path $_).Path })
$Out = [IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null

$bg = if ($Executor -eq 'codex') {
    'TRANSPARENT background (PNG with alpha, no backdrop'
} else {
    'perfectly flat, uniform pure chroma-key green background #00FF00 (RGB 0,255,0) filling everything around her, no gradient, no green light or green reflections on her, no backdrop scenery'
}
$refText = if ($Executor -eq 'codex') { 'The FIRST attached image' } else { "The FIRST reference image file ($($Ref[0]))" }
$task = @"
Use the image generation tool once. $refText is the character (identity, art style, palette, outfit and proportions to keep exactly). The other reference image(s) only show her expressions.
Draw this same fairy, full body, as a desktop mascot sprite: $Pose
Keep: golden curly hair in two big fluffy buns, pointed elf ears, brown eyes, iridescent cyan-pink-violet veined wings, yellow strapless petal dress, barefoot, soft painterly illustration style matching the first image.
Requirements: $bg, no floor, no shadow plate, no text, no frame, no sparkles detached far from her), a single character, whole figure including wings and feet inside the image with a small margin, three-quarter view facing slightly to the viewer's left, portrait aspect about 3:4, at least 1024 px tall.
Save the result as PNG exactly at: $Out
Then reply only with the path and the resolution. Do not read or edit any other file.
"@
if ($Executor -eq 'agy') { $task += "`nReference image files: $($Ref -join '; ')" }

$taskFile = Join-Path $env:TEMP ("pose_gen_" + [guid]::NewGuid().ToString('N') + '.md')
Set-Content -Path $taskFile -Value $task -Encoding utf8
$log = [IO.Path]::ChangeExtension($Out, '.log')
$sw = [Diagnostics.Stopwatch]::StartNew()
if ($Executor -eq 'codex') {
    $images = @(); foreach ($r in $Ref) { $images += @('-i', $r) }
    $job = Start-Job -ScriptBlock { param($imgs, $tf, $lg, $wd)
        Set-Location $wd
        Get-Content $tf -Raw | & codex.cmd exec --skip-git-repo-check -s danger-full-access @imgs - *> $lg } -ArgumentList $images, $taskFile, $log, (Split-Path $Out)
} else {
    $job = Start-Job -ScriptBlock { param($tf, $lg, $wd)
        Set-Location $wd
        & agy -p "Leia $tf e execute a tarefa" --dangerously-skip-permissions --print-timeout 900s *> $lg } -ArgumentList $taskFile, $log, (Split-Path $Out)
}
$done = Wait-Job $job -Timeout $TimeoutSec
if (-not $done) { Stop-Job $job }
Remove-Job $job -Force
Remove-Item $taskFile -ErrorAction SilentlyContinue
$status = if (Test-Path $Out) { 'ok' } elseif (-not $done) { 'timeout' } else { 'error' }
"{0} {1} {2:n0}s log={3}" -f $status, $Out, $sw.Elapsed.TotalSeconds, $log
