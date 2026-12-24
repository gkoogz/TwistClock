$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if (!(Test-Path 'preview')){New-Item -ItemType Directory -Path 'preview'|Out-Null}
. .\Toolchain.ps1
.\Native.cmd $vsRoot
if ($LASTEXITCODE){throw 'Native renderer build failed'}
.\Check.ps1
.\preview\Render.exe 256 icon
if ($LASTEXITCODE){throw 'Icon generation failed'}
.\Compiler.ps1
Compress-Archive -LiteralPath .\FoldClock.exe,.\FoldClockRecovery.exe,.\FoldGlass.dll -DestinationPath .\FoldClock-3D-Windows-x64.zip -Force
