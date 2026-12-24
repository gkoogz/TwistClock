using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;

sealed partial class Widget : Form
{
#if CHECK_AGENDA
    const string Key=@"Local\FoldClock.AgendaTest";
    static readonly string PathToPrefs=Path.Combine(Application.StartupPath,"agenda-test-position.txt");
#else
#if CHECK_ORDER
    const string Key=@"Local\FoldClock.OrderTest";
    static readonly string PathToPrefs=Path.Combine(Application.StartupPath,"order-test.txt");
    [DllImport("user32",EntryPoint="GetWindowLongW")] static extern int GetStyle(IntPtr handle,int index);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h,int cmd);
    static void Probe(Widget widget,Form plate){
        var t=new Timer{Interval=240};
        int stage=0;
        int[] commands={0,2,1,2,0,1};
        t.Tick+=(o,e)=>{
            if(stage!=0){
                int command=commands[stage-1];
                var expected=(Placement)widget.order.DropDownItems[command].Tag;
                bool pinned=(GetStyle(widget.Handle,-20)&8)!=0;
                bool front=false;
                for(IntPtr h=GetWindow(plate.Handle,3);h!=IntPtr.Zero;h=GetWindow(h,3)){
                    if(h==widget.Handle){front=true;break;}
                }
                bool saved=File.ReadAllLines(PathToPrefs)[3]==((int)expected).ToString();
                bool ok=pinned==(expected==Placement.Topmost) && front==(expected!=Placement.Bottom) && saved;
                Console.WriteLine("{0}: topmost={1}, ahead of test plate={2}, saved={3}, pass={4}",expected,pinned,front,saved,ok);
                if(!ok)Environment.ExitCode=1;
            }
            if(stage==commands.Length){
                t.Stop();
                if(!widget.parallax)widget.tracking.PerformClick();
                widget.SetTilt(12,-6);
                bool moved=true,opens=false;
                for(int i=0;i<8;i++){
                    double x=120*Math.Cos(i*Math.PI/4),y=i==2?102:120*Math.Sin(i*Math.PI/4);
                    widget.OnMouseMove(new MouseEventArgs(MouseButtons.None,0,
                        (int)((162+x)*widget.side/324),(int)((168+y)*widget.side/324),0));
                    if(i==2){
                        opens=widget.openFold;
                        widget.Fold(false,true);
                        continue;
                    }
                    moved &= !widget.openFold;
                    widget.ribbon.Follow(1);
                    widget.RefreshClock();
                    moved &= widget.ribbon.LiftAt(x,y)>10 && widget.ribbon.LiftAt(-x,-y)<-10 &&
                        widget.ribbon.ArcLift>1.5f;
                }
                widget.OnMouseMove(new MouseEventArgs(MouseButtons.None,0,widget.side*2/3,widget.side/2,0));
                widget.ribbon.Follow(1);
                widget.RefreshClock();
                bool inner=widget.ribbon.LiftAt(54,0)>0 && widget.ribbon.ArcLift==0;
                widget.OnMouseLeave(EventArgs.Empty);
                widget.ribbon.Follow(1);
                widget.RefreshClock();
                bool settled=!widget.ribbon.Following && widget.ribbon.ArcLift==0 &&
                    widget.ribbon.LiftAt(120,0)==0 && widget.ribbon.LiftAt(0,120)==0;
                widget.tracking.PerformClick();
                bool off=File.ReadAllLines(PathToPrefs)[7]=="0";
                widget.tracking.PerformClick();
                Console.WriteLine("Outer lift={0}, inner tilt only={1}, settled={2}, off saved={3}, crossover opens={4}",moved,inner,settled,off,opens);
                if(!moved || !inner || !settled || !off || !opens)Environment.ExitCode=1;
                if(!widget.undulate)widget.waveItem.PerformClick();
                widget.waveItem.PerformClick();
                bool still=!widget.ribbon.Undulate && File.ReadAllLines(PathToPrefs)[8]=="0";
                widget.waveItem.PerformClick();
                widget.OnMouseMove(new MouseEventArgs(MouseButtons.None,0,widget.side/6,widget.side/2,0));
                widget.RefreshClock();
                bool waving=widget.ribbon.Undulate && widget.activeWave.IsRunning &&
                    File.ReadAllLines(PathToPrefs)[8]=="1";
                Console.WriteLine("Wave disabled={0}, restored={1}",still,waving);
                if(!still || !waving)Environment.ExitCode=1;
                widget.Close();return;
            }
            int testTilt=stage%4;
            ((ToolStripMenuItem)widget.menu.Items[1]).DropDownItems[testTilt].PerformClick();
            int[] expectedAngles={0,12,39,61};
            if(widget.ribbon.TiltX!=expectedAngles[testTilt] || File.ReadAllLines(PathToPrefs)[5]!=expectedAngles[testTilt].ToString())Environment.ExitCode=1;
            widget.order.DropDownItems[commands[stage++]].PerformClick();
        };
        t.Start();
    }
#else
#if CHECK_LENS
    const string Key=@"Local\FoldClock.LensTest";
    static readonly string PathToPrefs=Path.Combine(Application.StartupPath,"lens-test-position.txt");
#else
    const string Key=Recovery.Key;
    static readonly string PathToPrefs=Path.Combine(Recovery.Folder,"position.txt");
#endif
#endif
#endif
    readonly Timer timer=new Timer();
    Sunlight site=Sunlight.Default;
#if CHECK_AGENDA || CHECK_LENS || CHECK_ORDER
    static readonly string SunFile=null;
#else
    static readonly string SunFile=Path.Combine(Path.GetDirectoryName(PathToPrefs),"sunlight.txt");
#endif
    readonly Stopwatch motion=new Stopwatch();
    readonly Stopwatch waveClock=Stopwatch.StartNew();
    readonly Stopwatch activeWave=new Stopwatch();
    readonly ToolFade toolFade=new ToolFade();
    Point? lastHover;
    readonly int[] sizes={240,272,304,352,416,512,640,768};
    int side=304;
    Surface layer;
    Ribbon ribbon;
    bool dragging, tilting, playing, live=true;
    int tiltX=12,tiltY=-6,startX,startY;
    bool parallax=true,undulate=true;
    readonly Stopwatch pointerTimer=Stopwatch.StartNew();
    ToolStripMenuItem tracking,waveItem;
    Backdrop backdrop;
    readonly Stopwatch sampling=Stopwatch.StartNew();
    Point grab;
    DateTime previous;
    int startHour,startMinute;
    enum Placement { Normal=0, Topmost=1, Bottom=2 }
    Placement placement;
    ToolStripMenuItem preview, order, lens;
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    RegisteredWaitHandle listener;
    [STAThread]
    static void Main(string[] args)
    {
#if CHECK_AGENDA || CHECK_LENS || CHECK_ORDER
        Run(args);
#else
        if(!Recovery.Enter(args))return;
        // Let the monitor recover a failed UI thread instead of leaving
        // Windows Forms sitting at an exception prompt with its timer stopped.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        try{Run(args);}
        catch(Exception ex){
            var cause=ex.GetBaseException();
            Recovery.Log("Widget failure: "+cause.GetType().FullName+" at "+cause.TargetSite);
            Environment.ExitCode=1;
        }
#endif
    }
    static void Run(string[] args)
    {
        Native.SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool created;
        using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,Key,out created)){
            if(!created){ signal.Set(); return; }
            using(var widget=new Widget()){
                if(Array.IndexOf(args,"--enable-startup")>=0)SetLaunchOnStartup(true);
                widget.Shown+=(o,e)=>widget.Listen(signal);
                if(Recovery.Unavailable)widget.Shown+=(o,e)=>widget.Report(
                    "Automatic recovery is unavailable. Keep FoldClockRecovery.exe beside FoldClock.exe.");
#if CHECK_AGENDA
                widget.Shown+=(o,e)=>widget.BeginInvoke(Array.IndexOf(args,"--idle")>=0 ?
                    (Action)widget.RunIdleTest : (Action)widget.RunAgendaTests);
#endif
#if CHECK_LENS
                using(var plate=new Form{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,
                        ShowInTaskbar=false,Bounds=widget.Bounds,BackColor=Color.FromArgb(35,62,95)}){
                    plate.Show();plate.Refresh();Console.WriteLine("Test swatch="+plate.Bounds);
                    int stage=0;
                    var stop=new Timer{Interval=950};
                    stop.Tick+=(o,e)=>{
                        if(++stage==1){
                            plate.BackColor=Color.FromArgb(159,196,208);
                            plate.Refresh();
                            // Live refraction resumes on the next pointer move.
                            widget.OnMouseMove(new MouseEventArgs(MouseButtons.None,0,widget.side/6+1,widget.side/2,0));
                        }
                        else {stop.Stop();widget.Close();}
                    };
                    widget.Shown+=(o,e)=>{
                        // Place a tooltip over the test swatch, inside the
                        // sampling area. The lens must still see a solid color.
                        var p=new Point(widget.side/6,widget.side/2);
                        int minute=widget.MinuteAt(p);
                        if(minute<0){Environment.ExitCode=1;widget.Close();return;}
                        var stamp=widget.calendarStamp;
                        widget.book.Commit(new ClockEvent{Title="Lens test",Lead=ClockEvent.Silent,
                            Start=stamp.AddMinutes(minute-18),Duration=36},false);
                        widget.RefreshClock(true);
                        widget.OnMouseMove(new MouseEventArgs(MouseButtons.None,0,p.X,p.Y,0));
                        stop.Start();
                    };
#endif
#if CHECK_ORDER
                using(var plate=new Form{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,
                    ShowInTaskbar=false,Bounds=new Rectangle(widget.Left,widget.Top,120,96),BackColor=Color.FromArgb(48,78,110)}){
                    plate.Show();Probe(widget,plate);
                    Application.Run(widget);
                }
#else
                Application.Run(widget);
#endif
#if CHECK_LENS
                }
#endif
            }
        }
    }
    void Listen(EventWaitHandle signal)
    {
        listener=ThreadPool.RegisterWaitForSingleObject(signal,(o,timeout)=>{
            try{BeginInvoke((Action)(()=>{
                if(placement==Placement.Bottom) menu.Show(Cursor.Position);
                else {BringToFront();Activate();}
            }));}
            catch(InvalidOperationException){}
        },null,-1,false);
    }
    protected override CreateParams CreateParams {
        get { var p=base.CreateParams; p.ExStyle|=0x80000|0x80; return p; }
    }
    public Widget()
    {
        Text="Fold Clock";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;
        KeyPreview=true;
        LoadSchedule();
        Cursor=Cursors.Hand;
        var area=Screen.PrimaryScreen.WorkingArea;
        var pos=new Point(area.Right-side-28,area.Top+28);
        try{
            var prefs=File.ReadAllLines(PathToPrefs);
            int x,y,w;
            if(prefs.Length>=4 && int.TryParse(prefs[0],out x) && int.TryParse(prefs[1],out y)
                && int.TryParse(prefs[2],out w) && Array.IndexOf(sizes,w)>=0){
                pos=new Point(x,y); side=w;
                placement=prefs[3]=="1" ? Placement.Topmost : prefs[3]=="2" ? Placement.Bottom : Placement.Normal;
                TopMost=placement==Placement.Topmost;
                live=prefs.Length<5 || prefs[4]=="1";
                parallax=prefs.Length<8 || prefs[7]=="1";
                undulate=prefs.Length<9 || prefs[8]=="1";
                int tx,ty;
                if(prefs.Length>=7 && int.TryParse(prefs[5],out tx) && int.TryParse(prefs[6],out ty)){
                    tiltX=Limit(tx,65); tiltY=Limit(ty,48);
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        Bounds=new Rectangle(Constrain(pos,side),new Size(side,side));
        timer.Tick+=(o,e)=>RefreshClock();
        preview=new ToolStripMenuItem("Preview 24 hours",null,(o,e)=>TogglePreview());
        order=new ToolStripMenuItem("Window order");
        AddPlacement("Always on top",Placement.Topmost);
        AddPlacement("Normal",Placement.Normal);
        AddPlacement("Always on bottom",Placement.Bottom);
        menu.Items.Add(order);
        var view=new ToolStripMenuItem("Viewing angle");
        view.DropDownItems.Add("Face-on",null,(o,e)=>SetTilt(0,0));
        view.DropDownItems.Add("Gentle tilt",null,(o,e)=>SetTilt(12,-6));
        view.DropDownItems.Add("Oblique",null,(o,e)=>SetTilt(39,-14));
        view.DropDownItems.Add("Side view",null,(o,e)=>SetTilt(61,0));
        view.DropDownItems.Add(new ToolStripSeparator());
        tracking=new ToolStripMenuItem("Tilt and lift on hover",null,(o,e)=>{
            parallax=!parallax; ribbon.ResetPointer(); Save(); RefreshClock(true);
        });
        view.DropDownItems.Add(tracking);
        view.DropDownItems.Add(new ToolStripMenuItem("Ctrl + drag to tilt freely"){Enabled=false});
        view.DropDownItems.Add(new ToolStripMenuItem("Shift + drag to move"){Enabled=false});
        view.DropDownOpening+=(o,e)=>{
            tracking.Checked=parallax;
            ((ToolStripMenuItem)view.DropDownItems[0]).Checked=tiltX==0 && tiltY==0;
            ((ToolStripMenuItem)view.DropDownItems[1]).Checked=tiltX==12 && tiltY==-6;
            ((ToolStripMenuItem)view.DropDownItems[2]).Checked=tiltX==39 && tiltY==-14;
            ((ToolStripMenuItem)view.DropDownItems[3]).Checked=tiltX==61 && tiltY==0;
        };
        menu.Items.Add(view);
        menu.Items.Add(preview);
        var scale=new ToolStripMenuItem("Size");
        foreach(int n in sizes){
            var item=new ToolStripMenuItem(n+" px",null,(o,e)=>ResizeClock(n));
            scale.DropDownItems.Add(item);
        }
        menu.Items.Add(scale);

        lens=new ToolStripMenuItem("Live refraction",null,(o,e)=>{
            live=!live;
            SetupLens();
            RefreshClock(true);
            Save();
        });
        menu.Items.Add(lens);
        waveItem=new ToolStripMenuItem("Undulate during interaction",null,(o,e)=>{
            undulate=!undulate;
            RefreshClock(true);
            Save();
        });
        menu.Items.Add(waveItem);
        menu.Items.Add(DaylightMenu());
        var launch=new ToolStripMenuItem("Launch on startup");
        launch.Click+=(o,e)=>{
            try{
                SetLaunchOnStartup(!LaunchOnStartup());
                launch.Checked=LaunchOnStartup();
            }catch(Exception error){Report("Couldn't update the startup shortcut. "+error.GetBaseException().Message);}
        };
        menu.Items.Add(launch);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit Fold Clock",null,(o,e)=>{
            Recovery.RequestExit();
            Close();
        });
        menu.Opening+=(o,e)=>{
            ClearEventTip();
            if(editor!=null || selecting){e.Cancel=true;return;}
            try{launch.Checked=LaunchOnStartup();}catch(Exception){launch.Checked=false;}
            preview.Text=playing ? "Return to current time" : "Preview 24 hours";
            foreach(ToolStripMenuItem item in order.DropDownItems)
                item.Checked=(Placement)item.Tag==placement;
            lens.Checked=live;
            waveItem.Checked=undulate;
            for(int i=0;i<sizes.Length;i++) ((ToolStripMenuItem)scale.DropDownItems[i]).Checked=side==sizes[i];
        };
        ContextMenuStrip=menu;
    }
#if CHECK_AGENDA || CHECK_LENS || CHECK_ORDER || CHECK_RECOVERY
    static readonly string StartupFile=Path.Combine(Application.StartupPath,"test-"+Guid.NewGuid().ToString("N")+".lnk");
#else
    static readonly string StartupFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"Fold Clock.lnk");
#endif
    static string ShortcutTarget(bool create){
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        try{
            dynamic shortcut=shell.CreateShortcut(StartupFile);
            try{
                if(create){
                    shortcut.TargetPath=Application.ExecutablePath;
                    shortcut.WorkingDirectory=Application.StartupPath;
                    shortcut.Description="Fold Clock";
                    shortcut.IconLocation=Application.ExecutablePath+",0";
                    shortcut.Save();
                }
                return (string)shortcut.TargetPath;
            }finally{Marshal.FinalReleaseComObject(shortcut);}
        }finally{Marshal.FinalReleaseComObject(shell);}
    }
    static bool LaunchOnStartup(){
        return File.Exists(StartupFile) && string.Equals(ShortcutTarget(false),
            Application.ExecutablePath,StringComparison.OrdinalIgnoreCase);
    }
    static void SetLaunchOnStartup(bool enabled){
        bool ours=LaunchOnStartup();
        if(ours==enabled)return;
        if(!enabled){File.Delete(StartupFile);return;}
        if(File.Exists(StartupFile))throw new IOException("A different shortcut already uses "+StartupFile);
        Directory.CreateDirectory(Path.GetDirectoryName(StartupFile));
        ShortcutTarget(true);
        if(!LaunchOnStartup())throw new IOException("Windows did not save the shortcut.");
    }
    ToolStripMenuItem DaylightMenu(){
        if(SunFile!=null && File.Exists(SunFile)){
            try{Sunlight.TryParse(File.ReadAllText(SunFile),out site);}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        var daylight=new ToolStripMenuItem("Daylight");
        var hours=daylight.DropDownItems.Add("");
        hours.Enabled=false;
        daylight.DropDownItems.Add(new ToolStripSeparator());
        var home=new ToolStripMenuItem(Sunlight.DefaultCity);
        daylight.DropDownItems.Add(home);
        var label=daylight.DropDownItems.Add("Latitude, longitude");
        label.Enabled=false;
        var coordinates=new ToolStripTextBox{AutoSize=false,Width=190,ToolTipText="Decimal degrees. Use a minus sign for south or west."};
        daylight.DropDownItems.Add(coordinates);
        Action<Sunlight> change=value=>{
            try{
                if(SunFile!=null){
                    Directory.CreateDirectory(Path.GetDirectoryName(SunFile));
                    File.WriteAllText(SunFile,value.ToString());
                }
                site=value;menu.Close();RefreshClock(true);
            }catch(Exception ex){Report(ex.Message);}
        };
        Action apply=()=>{
            Sunlight value;
            if(Sunlight.TryParse(coordinates.Text,out value))change(value);
            else Report("Enter latitude and longitude in decimal degrees, for example "+Sunlight.Default+".");
        };
        coordinates.KeyDown+=(o,e)=>{
            if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;apply();}
        };
        home.Click+=(o,e)=>change(Sunlight.Default);
        daylight.DropDownItems.Add("Apply coordinates",null,(o,e)=>apply());
        daylight.DropDownOpening+=(o,e)=>{
            var date=DateTime.Today;
            double rise=site.Crossing(date,false,TimeZoneInfo.Local),set=site.Crossing(date,true,TimeZoneInfo.Local);
            Func<double,string> format=m=>date.AddMinutes(Math.Round(m)).ToString("h:mm tt",GlassPanel.English);
            hours.Text=rise>1440?"Polar night":set>1440?"Midnight sun":
                "Sunrise "+format(rise)+"   ·   Sunset "+format(set);
            home.Checked=site==Sunlight.Default;
            coordinates.Text=site.ToString();
        };
        return daylight;
    }
    static int Limit(int value,int limit){return Math.Max(-limit,Math.Min(limit,value));}
    void SetTilt(int x,int y){
        ribbon.ResetPointer();tiltX=x;tiltY=y;RefreshClock(true);Save();
    }
    void TrackPointer(MouseEventArgs e=null){
        if(ribbon==null)return;
        if(!ribbon.Following)pointerTimer.Restart();
        if(e==null)ribbon.Release();else ribbon.PointAt(e.X,e.Y);
        if(ribbon.Following && timer.Enabled && timer.Interval>16)timer.Interval=16;
    }
    void HoverRibbon(Point p){
        // Layered-window redraws can repeat a mouse move at the same pixel.
        // Only a new position on the actual glass renews the timeout.
        if(lastHover==p)return;
        lastHover=p;
        if(ribbon.Pick(p)<0)return;
        toolFade.Reveal(waveClock.Elapsed.TotalSeconds);
        if(ribbon.ToolOpacity<1)Wake();
    }
    protected override void OnMouseLeave(EventArgs e){
        base.OnMouseLeave(e);
        lastHover=null;
        ClearEventTip();
        if(!dragging && !tilting && !selecting){
            TrackPointer();
            if(ribbon!=null)ribbon.HotTool=0;
            if(!InsideFold(PointToClient(Cursor.Position),true))Fold(false);
            Wake();
        }
    }
    void AddPlacement(string label,Placement value){
        var option=new ToolStripMenuItem(label){Tag=value};
        option.Click+=(o,e)=>{
            placement=value;
            ApplyOrder();
            Save();
        };
        order.DropDownItems.Add(option);
    }
    void ApplyOrder(){
        if(placement==Placement.Topmost) Native.SetWindowPos(Handle,IntPtr.Zero,0,0,0,0,0x0013);
        TopMost=placement==Placement.Topmost;
        IntPtr target=placement==Placement.Bottom ? new IntPtr(1) :
                      placement==Placement.Topmost ? new IntPtr(-1) : IntPtr.Zero;
        Native.SetWindowPos(Handle,target,0,0,0,0,0x0013);
    }
    protected override void OnShown(EventArgs e){
        base.OnShown(e);
        ApplyOrder();
    }
    static Point Constrain(Point p,int width)
    {
        Rectangle area=Screen.FromRectangle(new Rectangle(p,new Size(width,width))).WorkingArea;
        return new Point(Math.Max(area.Left,Math.Min(area.Right-width,p.X)),
            Math.Max(area.Top,Math.Min(area.Bottom-width,p.Y)));
    }
    void Save()
    {
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(PathToPrefs));
            File.WriteAllLines(PathToPrefs,new[]{Left.ToString(),Top.ToString(),side.ToString(),((int)placement).ToString(),live?"1":"0",tiltX.ToString(),tiltY.ToString(),parallax?"1":"0",undulate?"1":"0"});
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ResizeClock(side);
    }
    void ResizeClock(int next)
    {
        if(layer!=null && next==side) return;
        ClearEventTip();
        if(selecting)CancelSelection();
        if(editor!=null)editor.Close();
        Fold(false,true);
        var center=new Point(Left+(side-next)/2,Top+(side-next)/2);
        bool initial=layer==null;
        if(layer!=null) layer.Dispose();
        side=next;
        layer=new Surface(side);
        ribbon=new Ribbon(side);
        lastHover=null;
        Bounds=new Rectangle(Constrain(center,side),new Size(side,side));
        SetupLens();
        RefreshClock(true);
        if(!initial) Save();
    }
    void SetupLens(){
        if(backdrop!=null){ backdrop.Dispose();backdrop=null; }
        if(live) backdrop=new Backdrop(side,Handle);
    }
    void TogglePreview()
    {
        playing=!playing;
        if(playing){
            var now=DateTime.Now;
            startHour=now.Hour; startMinute=now.Minute;
            motion.Restart();
        } else motion.Reset();
        RefreshClock(true);
    }
    void RefreshClock(bool force=false)
    {
        timer.Stop();
#if CHECK_AGENDA
        refreshCount++;
#endif
        DateTime now=DateTime.Now;
        DateTime stamp=Schedule.Minute(now);
        bool changed=stamp!=Schedule.Minute(previous);
        bool redraw=force || changed || dirty;
        dirty=false;
        if(changed)CheckAlarms(stamp);
        if(playing && motion.Elapsed.TotalSeconds>=24*1.5) {
            motion.Reset(); playing=false; redraw=true;
        }
        bool interacting=ribbon.Following || foldWatch.IsRunning || dragging || tilting || selecting;
        if(interacting && !playing && changed && stamp==Schedule.Minute(previous).AddMinutes(1) && now.Second<2){
            motion.Restart();
        }
        previous=now;
        int hour=now.Hour, minutes=now.Minute;
        double progress=0;
        if(motion.IsRunning){
            double seconds=motion.Elapsed.TotalSeconds;
            if(playing){
                hour=(startHour+(int)(seconds/1.5))%24;
                minutes=startMinute;
                progress=(seconds%1.5-.30)/1.06;
            }else if(seconds<.66){
                progress=seconds/.66;
            }else motion.Reset();
            progress=Math.Max(0,Math.Min(1,progress));
            progress=progress*progress*progress*(10+progress*(6*progress-15));
            if(!playing)progress=motion.IsRunning?(progress-1)/60:0;
            redraw=true;
        }
        if(ribbon.Following){
            ribbon.Follow(pointerTimer.Elapsed.TotalSeconds);
            pointerTimer.Restart();
            redraw=true;
        }
        if(openFold && !selecting && (!InsideFold(PointToClient(Cursor.Position),true) ||
            (!lastHover.HasValue && !foldWatch.IsRunning)))Fold(false);
        if(selecting && (GetAsyncKeyState(27)&0x8000)!=0)CancelSelection();
        bool unfolding=StepFold();
        redraw|=unfolding;
        bool moving=ribbon.Following || unfolding;
        // Pause at the current phase instead of jumping to a new pose after
        // an idle minute. A parked pointer keeps its tilt without animating.
        if(undulate && (playing || moving || dragging || tilting || selecting)){
            activeWave.Start();
            redraw=true;
        }else activeWave.Stop();
        if(backdrop!=null && editor==null && !menu.Visible &&
           (force || changed || (redraw && sampling.ElapsedMilliseconds>=(dragging ? 32 : 240)))){
            sampling.Restart();
#if CHECK_AGENDA
            sampleCount++;
#endif
            backdrop.Update(Location,eventTip?.VisibleHandle??IntPtr.Zero);
        }
        double secondsNow=waveClock.Elapsed.TotalSeconds;
        float opacity=toolFade.Opacity(secondsNow);
        bool fade=opacity!=ribbon.ToolOpacity;
        if(fade){
            ribbon.ToolOpacity=opacity;
            if(opacity==0)ribbon.HotTool=0;
        }
        if(redraw){
            ribbon.Undulate=undulate;
            ribbon.WaveSeconds=activeWave.Elapsed.TotalSeconds;
            ribbon.Reveal=reveal;
            ribbon.TiltX=(float)(tiltX+(43-tiltX)*reveal);
            ribbon.TiltY=(float)(tiltY*(1-reveal));
            ribbon.Samples=tilting || dragging || moving || motion.IsRunning ? (side<=416 ? 2 : 1) : (side<=352 ? 4 : side<=512 ? 3 : 2);
            if(playing){ribbon.ClearCalendar();calendarDirty=true;}
            else if(changed || calendarDirty || stamp!=calendarStamp || force){
                book.Paint(ribbon,stamp,draft,selecting);calendarStamp=stamp;calendarDirty=false;
            }
            double displayed=hour+minutes/60.0+progress;
            int day=(playing && hour<startHour?1:0)+(int)Math.Floor(displayed/24);
            ribbon.SetDate(stamp.Date.AddDays(day),site);
            ribbon.Draw(layer.Bitmap,hour,minutes,progress,playing,false,backdrop?.Image,drawTools:false);
#if CHECK_AGENDA
            drawCount++;
#endif
            if(selecting && draft!=null)ShowSelection(layer.Bitmap);
        }
        if(redraw || fade){
            layer.ComposeTools(ribbon,backdrop?.Image,redraw);
            layer.Show(Handle,Location);
            if(editor!=null){
                editor.TrackRim(ribbon.Bottom);
                editor.SyncTip(ribbon.ToolOpacity);
            }
        }
        // Always schedule against the actual next minute, including when a
        // slow render or a popup crossed the boundary. No idle polling.
        int delay=motion.IsRunning || moving ? 16 : selecting || dragging ? 32 : int.MaxValue;
        delay=Math.Min(delay,toolFade.NextFrame(secondsNow));
        delay=Math.Min(delay,UpdateEventTip());
        timer.Interval=Math.Min(delay,UntilNextMinute(stamp,DateTime.Now));
        timer.Start();
    }
    static int UntilNextMinute(DateTime shown,DateTime now){
        // WinForms timers can fire slightly early relative to the wall clock.
        // Aim two common Windows timer ticks past the edge to avoid a second
        // wake. Recalculate from the wall minute each time so there is no drift.
        const int slackMs=32;
        double remaining=(shown.AddMinutes(1)-now).TotalMilliseconds;
        if(remaining<=0)return 1;
        return (int)Math.Min(60000+slackMs,Math.Ceiling(remaining)+slackMs);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        ClearEventTip();
        if(editor!=null){
            int old=editor.Tool;
            int hit=e.Button==MouseButtons.Left?ribbon.ToolAt(e.Location):0;
            editor.Close();
            if(Capture)Capture=false;
            if(hit!=0 && hit!=old)BeginSelection(e.Location);
            return;
        }
        HoverRibbon(e.Location);
        if(e.Button==MouseButtons.Left){
            if(playing)TogglePreview();
            grab=e.Location;
            dragging=(ModifierKeys&Keys.Shift)!=0;
            tilting=!dragging && (ModifierKeys&Keys.Control)!=0;
            if(!tilting && !dragging){BeginSelection(e.Location);return;}
            TrackPointer();
            Fold(false);
            startX=tiltX;startY=tiltY;
            Capture=true;
        }else {TrackPointer();if(selecting)CancelSelection();}
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if(selecting){UpdateSelection(e.Location);return;}
        if(!tilting && !dragging && !menu.Visible && e.Button==MouseButtons.None){
            HoverRibbon(e.Location);
            int hot=ribbon.ToolAt(e.Location);
            if(ribbon.HotTool!=hot){ribbon.HotTool=hot;Wake();}
            if(editor!=null)return;
            int wait=UpdateEventTip();
            if(timer.Enabled && timer.Interval>wait)timer.Interval=wait;
            Fold(!playing && InsideFold(e.Location,openFold));
            if(parallax)TrackPointer(hot==0 && !openFold?e:null);
        }
        if(tilting){
            tiltX=Limit(startX+(grab.Y-e.Y)*150/side,65);
            tiltY=Limit(startY+(e.X-grab.X)*150/side,48);
            RefreshClock(true);
        }
        if(dragging){
            if((ModifierKeys&Keys.Shift)==0){Capture=false;return;}
            Location=Point.Subtract(Cursor.Position,new Size(grab));
            if(live && sampling.ElapsedMilliseconds>=32) RefreshClock();
        }
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if(selecting && !Capture)CancelSelection();
        if(tilting && !Capture){tilting=false;Save();RefreshClock(true);}
        if(dragging && !Capture){
            dragging=false; Location=Constrain(Location,side); Save(); RefreshClock(true);
        }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(e.Button==MouseButtons.Left){
            if(selecting)FinishSelection(e.Location);
            else Capture=false;
        }
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if(selecting || editor!=null)return;
        int index=Array.IndexOf(sizes,side)+Math.Sign(e.Delta);
        if(index>=0 && index<sizes.Length) ResizeClock(sizes[index]);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(e.KeyCode==Keys.Escape && playing) TogglePreview();
        base.OnKeyDown(e);
        if(e.KeyCode==Keys.Escape && selecting)CancelSelection();
    }
    protected override void WndProc(ref Message m)
    {
#if CHECK_RECOVERY
        // These messages exist only in the isolated recovery test build.
        if(m.Msg==0x8051){((ToolStripMenuItem)menu.Items[menu.Items.Count-1]).PerformClick();return;}
        if(m.Msg==0x8052){BeginInvoke((Action)(()=>{throw new InvalidOperationException("Test failure");}));return;}
#endif
        if(m.Msg==0x16 && m.WParam!=IntPtr.Zero)Recovery.RequestExit(); // WM_ENDSESSION
        // Keep the editor active until OnMouseDown can distinguish a switch
        // from an outside click on the ring.
        if(m.Msg==0x21 && editor!=null){m.Result=new IntPtr(3);return;}
        if(placement==Placement.Bottom){
            // Let the ribbon take mouse input without activating or raising it.
            if(m.Msg==0x21){ m.Result=new IntPtr(3); return; }
            if(m.Msg==0x46 && m.LParam!=IntPtr.Zero){
                var wp=(Native.Position)Marshal.PtrToStructure(m.LParam,typeof(Native.Position));
                if((wp.flags&4)==0){
                    wp.after=new IntPtr(1);
                    wp.flags|=0x10;
                    Marshal.StructureToPtr(wp,m.LParam,false);
                }
            }
        }
        base.WndProc(ref m);
        if(layer!=null && !IsDisposed && (m.Msg==0x1e || m.Msg==0x7e || (m.Msg==0x218 && m.WParam.ToInt64()==18))){
            Location=Constrain(Location,side);
            if(!playing) motion.Reset();
            RefreshClock(true);
        }
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if(listener!=null) listener.Unregister(null);
        lastHover=null;
        if(eventTip!=null)eventTip.Close();
        if(editor!=null)editor.Close();
        if(notices!=null)notices.Close();
        timer.Dispose(); menu.Dispose();
        if(backdrop!=null) backdrop.Dispose();
        if(layer!=null){layer.Dispose();layer=null;}
        base.OnFormClosed(e);
    }
}

// The desktop compositor receives just the ribbon and its translucent shadow.
// Fully transparent pixels, including the open center, pass clicks through.
sealed class Surface : IDisposable
{
    readonly IntPtr dc, handle, previous, pixels;
    byte[] underTools;
    bool toolsDrawn;
    public readonly Bitmap Bitmap;
    public Surface(int size)
    {
        dc=Native.CreateCompatibleDC(IntPtr.Zero);
        var header=new Native.Header {length=40,width=size,height=-size,planes=1,bits=32};
        handle=Native.CreateDIBSection(dc,ref header,0,out pixels,IntPtr.Zero,0);
        if(handle==IntPtr.Zero) throw new Win32Exception();
        previous=Native.SelectObject(dc,handle);
        Bitmap=new Bitmap(size,size,4*size,PixelFormat.Format32bppPArgb,pixels);
    }
    // Fading the corner controls only needs the top strip of the last
    // frame. Avoid a new desktop capture and 3D render for each fade step.
    public void ComposeTools(Ribbon ribbon,uint[] source,bool fresh){
        if(!fresh && toolsDrawn)Marshal.Copy(underTools,0,pixels,underTools.Length);
        bool visible=ribbon.ToolOpacity>0;
        if(visible){
            if(underTools==null)underTools=new byte[4*Bitmap.Width*(ribbon.ToolBounds(1).Bottom+2)];
            if(fresh || !toolsDrawn)Marshal.Copy(pixels,underTools,0,underTools.Length);
            ribbon.DrawTools(Bitmap,source);
        }
        toolsDrawn=visible;
    }
    public void Show(IntPtr window,Point pos)
    {
        var size=Bitmap.Size;
        var start=Point.Empty;
        var blend=new Native.Blend{opacity=255,alpha=1};
        if(!Native.UpdateLayeredWindow(window,IntPtr.Zero,ref pos,ref size,dc,ref start,0,ref blend,2))
            throw new Win32Exception();
    }
    public void Dispose()
    {
        Bitmap.Dispose();
        Native.SelectObject(dc,previous);
        Native.DeleteObject(handle);
        Native.DeleteDC(dc);
    }
}
static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Header { public int length,width,height; public short planes,bits; public int compression,bytes,x,y,colors,important; }
    [StructLayout(LayoutKind.Sequential)]
    public struct Blend { public byte op,flags,opacity,alpha; }
    [StructLayout(LayoutKind.Sequential)]
    public struct Position{public IntPtr window,after;public int x,y,width,height;public uint flags;}
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("user32")] public static extern bool SetProcessDPIAware();
    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32",SetLastError=true)] public static extern IntPtr CreateDIBSection(IntPtr dc,ref Header hdr,uint usage,out IntPtr pixels,IntPtr section,uint offset);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32",SetLastError=true)] public static extern bool UpdateLayeredWindow(IntPtr window,IntPtr screen,ref Point pos,ref Size size,IntPtr source,ref Point start,uint key,ref Blend blend,uint flags);
}


// A hidden 1:1 local magnifier only reads the bounds of the clock. Exclude the
// clock from this input so successive frames cannot refract their own output.
sealed class Backdrop : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int left,top,right,bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct Header {public int width,height;public Guid format;public int stride,offset;public UIntPtr bytes;}
    delegate bool Magnified(IntPtr h,IntPtr input,Header source,IntPtr output,Header dest,Rect all,Rect clip,IntPtr dirty);
    [DllImport("Magnification")] static extern bool MagInitialize();
    [DllImport("Magnification")] static extern bool MagUninitialize();
    [DllImport("Magnification")] static extern bool MagSetWindowFilterList(IntPtr h,int mode,int n,IntPtr[] windows);
    [DllImport("Magnification")] static extern bool MagSetWindowSource(IntPtr h,Rect r);
    [DllImport("Magnification")] static extern bool MagSetImageScalingCallback(IntPtr h,Magnified callback);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex,string cls,string title,int style,int x,int y,int w,int height,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    readonly IntPtr host,mag,clock;
    readonly int n;
    readonly bool ready,initialized;
    bool valid,changed,sampled;
    readonly Magnified callback;
    readonly uint[] image;
    public uint[] Image => valid ? image : null;
    public Backdrop(int side,IntPtr window){
        n=side;clock=window; image=new uint[n*n];
        callback=Sample;
        initialized=MagInitialize();
        if(!initialized)return;
        host=CreateWindowEx(0x800a0,"Static","",unchecked((int)0x80000000),0,0,n,n,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        mag=CreateWindowEx(0,"Magnifier","",0x50000000,0,0,n,n,host,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        ready=mag!=IntPtr.Zero && MagSetImageScalingCallback(mag,callback);
#if CHECK_LENS
        Console.WriteLine("Magnifier ready={0}",ready);
#endif
    }
    unsafe bool Sample(IntPtr h,IntPtr input,Header source,IntPtr output,Header dest,Rect all,Rect clip,IntPtr dirty){
#if CHECK_LENS
        Console.WriteLine("Source size={0}x{1}, format={2}",source.width,source.height,source.format);
#endif
        if(input==IntPtr.Zero || source.width!=n || source.height!=n || source.stride<n*4)return false;
        // Preserve the sharp source for the clear cuts. Only the frosted
        // coating uses the renderer's low-pass filtered copy.
        for(int y=0,i=0;y<n;y++){
            uint* row=(uint*)((byte*)input+source.offset+y*source.stride);
            for(int x=0;x<n;x++,i++){
                uint rgb=row[x]&0xffffff;
                if(image[i]!=rgb)changed=true;
                image[i]=rgb;
            }
        }
        changed|=!valid;
        valid=true;sampled=true;
        return true;
    }
    public bool Update(Point pos,IntPtr tip){
        if(!ready)return false;
        var rect=new Rect{left=pos.X,top=pos.Y,right=pos.X+n,bottom=pos.Y+n};
        // Reapply after the layered window becomes visible and after moves.
        sampled=false;
        // The glass must continue sampling the desktop behind a visible tooltip.
        var excluded=tip==IntPtr.Zero ? new[]{clock} : new[]{clock,tip};
        bool success=MagSetWindowFilterList(mag,0,excluded.Length,excluded) && MagSetWindowSource(mag,rect);
        if(!success || !sampled){
            changed=valid; valid=false;
            Array.Clear(image,0,image.Length);
        }
#if CHECK_LENS

        int first=0,second=0;
        foreach(uint pixel in image){
            if(pixel==0x233e5f)first++;
            if(pixel==0x9fc4d0)second++;
        }
        Console.WriteLine("Source={0} valid={1} changed={2}, blue test={3}, pale test={4} of {5}, tooltip={6}",success,valid,changed,first,second,n*n,tip!=IntPtr.Zero);
#endif
        bool redraw=changed;
        changed=false;
        return redraw;
    }
    public void Dispose(){
        if(mag!=IntPtr.Zero){MagSetImageScalingCallback(mag,null);DestroyWindow(mag);}
        if(host!=IntPtr.Zero)DestroyWindow(host);
        if(initialized)MagUninitialize();
        Array.Clear(image,0,image.Length);
    }
}
