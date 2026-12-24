$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if ($PSVersionTable.PSVersion -lt [Version]'7.4') { throw 'Use PowerShell 7.4 or later for the binary video pipe.' }
.\preview\Render.exe 416 events | ffmpeg -y -nostdin -loglevel error -f rawvideo -pix_fmt bgra -s 416x416 -framerate 30 -i pipe:0 -c:v libx264 -pix_fmt yuv420p -preset fast -crf 12 -movflags +faststart preview/FoldClock-events.mp4
if ($LASTEXITCODE){throw 'Events preview failed'}
.\preview\Render.exe 416 hover | ffmpeg -y -nostdin -loglevel error -f rawvideo -pix_fmt bgra -s 416x416 -framerate 30 -i pipe:0 -c:v libx264 -pix_fmt yuv420p -preset fast -crf 12 -movflags +faststart preview/FoldClock-hover.mp4
if ($LASTEXITCODE){throw 'Hover preview failed'}
.\preview\Render.exe 416 wave | ffmpeg -y -nostdin -loglevel error -f rawvideo -pix_fmt bgra -s 416x416 -framerate 30 -i pipe:0 -c:v libx264 -pix_fmt yuv420p -preset fast -crf 12 -movflags +faststart preview/FoldClock-wave.mp4
if ($LASTEXITCODE){throw 'Wave preview failed'}
.\preview\Render.exe 720 orbit | ffmpeg -y -nostdin -loglevel error -f rawvideo -pix_fmt bgra -s 720x720 -framerate 30 -i pipe:0 -c:v libx264 -pix_fmt yuv420p -preset fast -crf 15 -movflags +faststart preview/FoldClock-3D.mp4
if ($LASTEXITCODE){throw 'Orbit preview failed'}
.\preview\Render.exe 512 movie | ffmpeg -y -nostdin -loglevel error -f rawvideo -pix_fmt bgra -s 512x512 -framerate 30 -i pipe:0 -c:v libx264 -pix_fmt yuv420p -preset fast -crf 15 -movflags +faststart preview/FoldClock.mp4
if ($LASTEXITCODE){throw 'Day preview failed'}
