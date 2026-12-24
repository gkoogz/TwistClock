$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
.\Compiler.ps1 Lens
.\preview\TestLens.exe
if ($LASTEXITCODE) { throw 'Lens test failed' }
