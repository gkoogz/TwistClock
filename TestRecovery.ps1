$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
.\Compiler.ps1 Recovery
$dir=(Resolve-Path -LiteralPath .\preview\recovery).Path
$clock=Join-Path $dir 'FoldClock.exe'
$helper=Join-Path $dir 'FoldClockRecovery.exe'
$log=Join-Path $dir 'recovery.log'
$events=Join-Path $dir 'events.xml'

if(!('RecoveryProbe' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class RecoveryProbe {
    delegate bool EnumProc(IntPtr hwnd,IntPtr data);
    [DllImport("user32")] static extern bool EnumWindows(EnumProc cb,IntPtr data);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int id);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder name,int length);
    [DllImport("user32")] public static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    public static IntPtr Window(int id){
        IntPtr result=IntPtr.Zero;
        EnumWindows((h,x)=>{
            int owner;
            GetWindowThreadProcessId(h,out owner);
            if(owner!=id || !IsWindowVisible(h))return true;
            var text=new StringBuilder(50);GetWindowText(h,text,50);
            if(text.ToString()=="Fold Clock")result=h;
            return true;
        },IntPtr.Zero);
        return result;
    }
}
'@
}
function Get-RecoveryTestProcess([string]$path){
    Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($path)) -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $path }
}
function Wait-RecoveryWindow([int]$previous=0){
    $elapsed=[Diagnostics.Stopwatch]::StartNew()
    while($elapsed.ElapsedMilliseconds -lt 12500){
        $match=@(Get-RecoveryTestProcess $clock | Where-Object {
            $_.Id -ne $previous -and [RecoveryProbe]::Window($_.Id) -ne [IntPtr]::Zero
        })
        if($match.Count -eq 1 -and @(Get-RecoveryTestProcess $helper).Count -eq 1){
            Write-Host "Visible test clock $($match[0].Id) after $($elapsed.ElapsedMilliseconds) ms"
            return $match[0]
        }
        Start-Sleep -Milliseconds 80
    }
    throw 'Timed out waiting for exactly one recovered test window'
}
function Send-RecoveryTestMessage($process,[int]$message){
    if($process.Path -ne $clock){throw 'Unexpected test executable'}
    $window=[RecoveryProbe]::Window($process.Id)
    if(!$window -or ![RecoveryProbe]::PostMessage($window,$message,0,0)){throw 'Test message failed'}
}
function Confirm-RecoveryStop($process){
    $guard=Get-RecoveryTestProcess $helper
    Send-RecoveryTestMessage $process 0x8051
    if(!$process.WaitForExit(4000) -or !$guard.WaitForExit(4000)){throw 'Exit menu failed to stop both processes'}
    Start-Sleep -Milliseconds 1200
    if((Get-RecoveryTestProcess $clock) -or (Get-RecoveryTestProcess $helper)){throw 'Test clock restarted despite Exit'}
    'PASS Exit Fold Clock stops both processes'
}
if((Get-RecoveryTestProcess $clock) -or (Get-RecoveryTestProcess $helper)){throw 'Test already active'}
Set-Content -LiteralPath $log -Value '' -Encoding utf8
Set-Content -LiteralPath (Join-Path $dir 'position.txt') -Value @('65','320','352','0','0','12','-6','1','1')
$base=(Get-Date).AddMinutes(-2)
$prior=$base.ToString('yyyy-MM-ddTHH:mm:00')
$later=$base.AddMinutes(15).ToString('yyyy-MM-ddTHH:mm:00')
Set-Content -LiteralPath $events -Value @"
<ArrayOfClockEvent>
  <ClockEvent><Title>Sample start</Title><Start>$prior</Start><Lead>15</Lead></ClockEvent>
  <ClockEvent><Title>Sample advance</Title><Start>$later</Start><Lead>15</Lead></ClockEvent>
</ArrayOfClockEvent>
"@
try{
    Start-Process -FilePath $clock -WorkingDirectory $dir
    $app=Wait-RecoveryWindow
    Start-Process -FilePath $clock -WorkingDirectory $dir
    Start-Sleep -Milliseconds 500
    if(@(Get-RecoveryTestProcess $clock).Count -ne 1 -or @(Get-RecoveryTestProcess $helper).Count -ne 1){throw 'Duplicate clock or helper'}
    if(Select-String -LiteralPath $log -Pattern 'Test popup' -Quiet){throw 'Old alert on manual start'}
    'PASS duplicate launch keeps one clock and one helper'
    Send-RecoveryTestMessage $app 0x10
    $app=Wait-RecoveryWindow $app.Id
    if(!(Select-String -LiteralPath $log -Pattern 'Test popup visible=True, count=2' -Quiet)){throw 'Missing catch-up popup'}
    [xml]$saved=Get-Content -Raw -LiteralPath $events
    $list=$saved.ArrayOfClockEvent.ClockEvent
    if($list[0].LastStart -ne $prior -or $list[1].LastReminder -ne $later){throw 'Missed delivery markers'}
    'PASS WM_CLOSE recovers and shows the missed start and advance together'
    if($app.Path -ne $clock){throw 'Unexpected process'}
    $app.Kill()
    $app=Wait-RecoveryWindow $app.Id
    'PASS forced process termination recovers'
    Send-RecoveryTestMessage $app 0x8052
    $app=Wait-RecoveryWindow $app.Id
    if(@(Select-String -LiteralPath $log -Pattern 'Test popup').Count -ne 1){throw 'Replayed alerts'}
    'PASS UI exception recovers without duplicate alerts'
    Confirm-RecoveryStop $app
    Start-Process -FilePath $clock -WorkingDirectory $dir
    $app=Wait-RecoveryWindow
    'PASS manual reopening enables recovery again'
    Confirm-RecoveryStop $app
}finally{
    foreach($path in @($helper,$clock)){
        foreach($p in (Get-RecoveryTestProcess $path)){
            if($p.Path -eq $path){$p.Kill();$p.WaitForExit(3000)|Out-Null}
        }
    }
    Get-Content -LiteralPath $log
}
