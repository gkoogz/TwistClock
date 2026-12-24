param([string]$Mode="Widget")
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$wpf=Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\WPF"
$refs=@("PresentationCore","PresentationFramework","WindowsBase","WindowsFormsIntegration") | ForEach-Object {"/reference:$wpf\$_.dll"}
$opts=@("/nologo","/optimize+","/unsafe","/platform:x64","/resource:Glass.cso,Glass","/win32icon:FoldClock.ico","/reference:System.Xaml.dll")
. .\Toolchain.ps1
if ($Mode -in 'Widget','Recovery') {
    $out='.'
    $defines=@('/define:RECOVERY_HOST')
    if($Mode -eq 'Recovery'){
        $out='preview\recovery'
        New-Item -ItemType Directory -Path $out -Force|Out-Null
        Copy-Item FoldGlass.dll $out -Force
        $defines+='/define:CHECK_RECOVERY'
        $opts+='/define:CHECK_RECOVERY'
    }
    & $compiler /nologo /optimize+ /platform:x64 /target:winexe /win32icon:FoldClock.ico @defines "/out:$out\FoldClockRecovery.exe" Recovery.cs
    if ($LASTEXITCODE){throw "Recovery helper failed to build"}
    $opts+='/target:winexe',"/out:$out\FoldClock.exe"
} else {
    $tag=@{Order='CHECK_ORDER';Lens='CHECK_LENS';Agenda='CHECK_AGENDA'}[$Mode]
    if(!$tag){throw "Unknown mode"}
    $opts+='/target:exe',"/define:$tag","/out:preview\Test$Mode.exe"
    if($Mode -eq 'Agenda'){$opts+='/main:Widget','Preview.cs'}
    if(!(Test-Path preview\FoldGlass.dll) -or (Get-FileHash FoldGlass.dll).Hash -ne (Get-FileHash preview\FoldGlass.dll).Hash){
        Copy-Item FoldGlass.dll preview\FoldGlass.dll -Force
    }
}
& $compiler @opts @refs Widget.cs Ribbon.cs Schedule.cs Interaction.cs Panels.cs AgendaTests.cs Recovery.cs
if ($LASTEXITCODE){throw "$Mode failed to build"}
