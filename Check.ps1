$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if (!(Test-Path Glass.cso) -or (Get-Item Glass.hlsl).LastWriteTime -gt (Get-Item Glass.cso).LastWriteTime){
    .\preview\ShaderBuild.exe
    if ($LASTEXITCODE){throw "Shader failed"}
}
. .\Toolchain.ps1
& $compiler /nologo /optimize+ /platform:x64 /unsafe /resource:Glass.cso,Glass /target:exe /out:preview\Render.exe Preview.cs Ribbon.cs
if ($LASTEXITCODE) { throw 'Renderer build failed' }
Copy-Item FoldGlass.dll preview\FoldGlass.dll -Force
.\preview\Render.exe 512 studio
if ($LASTEXITCODE) {throw 'Render failed'}
