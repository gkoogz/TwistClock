param([switch]$Idle)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
.\Compiler.ps1 Agenda
if($Idle){ .\preview\TestAgenda.exe --idle } else { .\preview\TestAgenda.exe }
if ($LASTEXITCODE) { throw 'Agenda test failed' }
