$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
.\Compiler.ps1 Order
.\preview\TestOrder.exe
if ($LASTEXITCODE) { throw 'Order test failed' }
