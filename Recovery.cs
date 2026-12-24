using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// The desktop shortcut still opens FoldClock.exe. A separate, per-session
// parent waits on the widget's process handle, without a polling timer.
static class Recovery {
#if CHECK_RECOVERY
    public const string Key=@"Local\FoldClock.RecoveryTest";
    public static readonly string Folder=AppDomain.CurrentDomain.BaseDirectory;
#elif CHECK_ORDER || CHECK_LENS || CHECK_AGENDA
    public const string Key=@"Local\FoldClock.NoSupervisorTest";
    public static readonly string Folder=AppDomain.CurrentDomain.BaseDirectory;
#else
    public const string Key=@"Local\FoldClock.V1";
    public static readonly string Folder=Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FoldClock");
#endif
    const string StopName=Key+".ExitRequested";
    const string Guarded="--guarded",Restart="--recover";
    static readonly string Home=AppDomain.CurrentDomain.BaseDirectory;
    public static void Log(string message){
        try{
            Directory.CreateDirectory(Folder);
            string path=Path.Combine(Folder,"recovery.log");
            if(File.Exists(path) && new FileInfo(path).Length>=65536)
                File.WriteAllText(path,"");
            File.AppendAllText(path,DateTimeOffset.Now.ToString("o")+"  "+message+Environment.NewLine);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static Process Launch(string file,string args){
        return Process.Start(new ProcessStartInfo(Path.Combine(Home,file),args){
            WorkingDirectory=Home,UseShellExecute=false
        });
    }
#if RECOVERY_HOST
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    static bool Ending => GetSystemMetrics(0x2000)!=0; // SM_SHUTTINGDOWN
    static void Main(string[] args){
        bool first;
        using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,StopName,out first)){
            if(!first)return;
            string options=Guarded+(Array.IndexOf(args,"--enable-startup")>=0?" --enable-startup":"");
            int delay=1;
            while(!Ending){
                var lifetime=Stopwatch.StartNew();
                try{
                    using(var clock=Launch("FoldClock.exe",options)){
                        Log("Started widget "+clock.Id+" "+options);
                        clock.WaitForExit();
                        if(stop.WaitOne(0) || Ending){
                            Log("Stopped by request or session end.");
                            return;
                        }
                        Log("Unexpected exit of "+clock.Id+" (0x"+clock.ExitCode.ToString("X8")+").");
                    }
                }catch(System.ComponentModel.Win32Exception ex){
                    Log("Could not launch widget. Windows error "+ex.NativeErrorCode+".");
                }
                // Recover promptly after a normal run. Bound repeated failures
                // such as a missing display device or an interrupted update.
                if(lifetime.Elapsed.TotalSeconds>=60)delay=1;
                Log("Retry in "+delay+" s.");
                if(stop.WaitOne(delay*1000))return;
                delay=Math.Min(30,delay*2);
                options=Restart;
            }
        }
    }
#else
    public static bool Restarted { get; private set; }
    public static bool Unavailable { get; private set; }
    public static bool Enter(string[] args){
        EventWaitHandle existing;
        if(EventWaitHandle.TryOpenExisting(Key,out existing)){
            using(existing)existing.Set();
            return false;
        }
        if(args.Length>0 && (args[0]==Guarded || args[0]==Restart) &&
           EventWaitHandle.TryOpenExisting(StopName,out existing)){
            existing.Dispose();
            Restarted=args[0]==Restart;
            return true;
        }
        try{
            using(Launch("FoldClockRecovery.exe",Array.IndexOf(args,"--enable-startup")>=0?"--enable-startup":"")){}
            return false;
        }catch(System.ComponentModel.Win32Exception ex){
            // Keep the clock usable if only the companion is missing.
            Log("Recovery unavailable. Windows error "+ex.NativeErrorCode+".");
            Unavailable=true;
            return true;
        }
    }
    // An ordinary WM_CLOSE and a forced termination can both have exit
    // code zero. Only the menu action and a confirmed session end opt out.
    public static void RequestExit(){
        EventWaitHandle stop;
        if(EventWaitHandle.TryOpenExisting(StopName,out stop)){
            using(stop)stop.Set();
        }
    }
#endif
}
