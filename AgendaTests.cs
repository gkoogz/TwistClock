

#if CHECK_AGENDA
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Windows.Input;
using MouseEventArgs=System.Windows.Forms.MouseEventArgs;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using W=System.Windows;
using KeyEventArgsWin=System.Windows.Forms.KeyEventArgs;
using KeyEventArgs=System.Windows.Input.KeyEventArgs;
using Keyboard=System.Windows.Input.Keyboard;

sealed partial class EventPanel {
    internal void ClickDay(DayOfWeek day){
        var button=dayButtons[Array.IndexOf(week,day)];
        button.RaiseEvent(new W.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }
    internal void ChooseRule(RepeatRule rule){
        var entry=(System.Windows.Controls.MenuItem)repeatChoices.Items[(int)rule];
        entry.RaiseEvent(new W.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        repeatChoices.IsOpen=false;
    }
    internal WeekDays CheckedDays(){
        if(daysRow.Visibility!=W.Visibility.Visible)return WeekDays.None;
        WeekDays result=WeekDays.None;
        for(int i=0;i<week.Length;i++)if(dayButtons[i].IsChecked==true)result|=ClockEvent.DayBit(week[i]);
        return result;
    }
    internal System.Windows.Threading.DispatcherTimer IdleTimer => idle;
    internal System.Windows.Controls.Primitives.Popup CalendarPopup => calendar;
}

sealed partial class Widget {
    int refreshCount,drawCount,sampleCount;
    // Let the real Windows message loop wake the clock at a minute boundary.
    // The test uses an in-memory schedule and a muted notification.
    void RunIdleTest(){
        var area=Screen.PrimaryScreen.WorkingArea;
        Location=new Point(System.Windows.Forms.Cursor.Position.X<area.Left+area.Width/2 ?
            area.Left+area.Width/2 : area.Left+30,area.Top+50);
        live=undulate=parallax=true;
        SetupLens();
        RefreshClock(true);
        var first=calendarStamp;
        var due=first.AddMinutes(1);
        book.Commit(new ClockEvent{Title="Idle test",Lead=ClockEvent.AtStart,Start=due},false);
        refreshCount=drawCount=sampleCount=0;
        var watch=new Timer{Interval=UntilNextMinute(first,DateTime.Now)+2000};
        Console.WriteLine("Idle test started at {0:HH:mm:ss.fff}, timer due in {1} ms",DateTime.Now,timer.Interval);
        watch.Tick+=(s,e)=>{
            watch.Stop();
            try{
                Verify(refreshCount==1 && drawCount==1 && sampleCount==1,
                    $"idle minute: {refreshCount} wake, {drawCount} draw, {sampleCount} desktop sample");
                Verify(calendarStamp==due && !motion.IsRunning && !activeWave.IsRunning &&
                    timer.Interval>55000,"one step at the minute boundary, then back to sleep");
                Verify(book.Items.Single().LastStart==due && notices!=null && notices.IsVisible,
                    "minute wake delivers the scheduled reminder");
            }catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}
            finally{watch.Dispose();Close();}
        };
        watch.Start();
    }
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h,int cmd);
    [DllImport("user32")] static extern IntPtr SendMessage(IntPtr h,int cmd,IntPtr key,IntPtr param);
    [DllImport("user32")] static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32")] static extern bool SetKeyboardState(byte[] state);
    [DllImport("user32")] static extern bool PostMessage(IntPtr h,int cmd,IntPtr key,IntPtr param);
    static void Verify(bool pass,string name){
        Console.WriteLine((pass?"PASS ":"FAIL ")+name);
        if(!pass)throw new InvalidOperationException(name);
    }
    static void Snap(W.Window panel,string label){
        Application.DoEvents();
        // Include the transparent margins around the tooltip's shadow.
        W.FrameworkElement root=panel;
        root.UpdateLayout();
        var b=new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth),(int)Math.Ceiling(root.ActualHeight),
            96,96,System.Windows.Media.PixelFormats.Pbgra32);
        b.Render(root);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(b));
        using(var stream=File.Create(Path.Combine(Application.StartupPath,label+".png")))png.Save(stream);
        Console.WriteLine(label+" @ "+panel.Left+","+panel.Top+" "+b.Width+"x"+b.Height);
    }
    // Compose only the renderer's synthetic studio plate and the test form.
    void Example(){
        RefreshClock(true);
        var plate=Preview.Backdrop(side,0);
        string folder=Application.StartupPath;
        using(var glass=new Bitmap(side,side,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        using(var bubble=Image.FromFile(Path.Combine(folder,"filled.png")))
        using(var picture=new Bitmap(side,ribbon.Bottom+bubble.Height+6)){
            ribbon.Draw(glass,calendarStamp.Hour,calendarStamp.Minute,0,false,false,plate);
            Preview.Composite(glass,plate);
            using(var g=Graphics.FromImage(picture)){
                g.DrawImageUnscaled(glass,0,0);
                for(int i=0;i<side;i++)using(var pen=new Pen(glass.GetPixel(i,side-1)))
                    g.DrawLine(pen,i,side,i,picture.Height);
                g.DrawImageUnscaled(bubble,(int)editor.Left-Left,(int)editor.Top-Top);
            }
            picture.Save(Path.Combine(folder,"event-editor.png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    void WindowKey(Keys key){
        var hwnd=new WindowInteropHelper(editor).Handle;
        PostMessage(hwnd,0x100,(IntPtr)(int)key,(IntPtr)1);
        PostMessage(hwnd,0x101,(IntPtr)(int)key,(IntPtr)1);
        Application.DoEvents();
    }
    void TypeTime(System.Windows.Controls.TextBox field,string text){
        // Exercise the same TextChanged path as typing over a selected time.
        // Assigning the finished time in one step skips partial input.
        editor.Activate();field.Focus();Keyboard.Focus(field);field.SelectAll();
        var hwnd=new WindowInteropHelper(editor).Handle;
        foreach(char c in text){
            SendMessage(hwnd,0x102,(IntPtr)c,(IntPtr)1); // WM_CHAR
            Application.DoEvents();
        }
        Verify(field.Text==text,"type time one character at a time: "+text);
    }
    static System.Windows.Controls.Button FindAction(W.DependencyObject node,string action){
        var b=node as System.Windows.Controls.Button;
        if(b!=null && (object.Equals(b.ToolTip,action)||object.Equals(b.Content,action)))return b;
        for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);i++){
            var child=FindAction(System.Windows.Media.VisualTreeHelper.GetChild(node,i),action);
            if(child!=null)return child;
        }
        return null;
    }
    void UseAction(string action){
        var b=FindAction(editor,action);
        if(b==null)throw new Exception("Missing button "+action);
        b.RaiseEvent(new W.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Application.DoEvents();
    }
    void AtKey(Key key){
        var source=PresentationSourceFrom(editor);
        var args=new KeyEventArgs(Keyboard.PrimaryDevice,source,0,key){RoutedEvent=Keyboard.PreviewKeyDownEvent};
        editor.RaiseEvent(args);
        Application.DoEvents();
    }
    static W.PresentationSource PresentationSourceFrom(W.Window win){return W.PresentationSource.FromVisual(win);}
    Point Locate(int minute){
        double best=double.MaxValue;Point at=Point.Empty;
        for(int i=0;i<ribbon.Hit.Length;i++){
            double v=ribbon.Hit[i];
            if(v<0 || Math.Abs(v-minute)>1.4)continue;
            int x=i%side,y=i/side;
            double score=Math.Abs(v-minute);
            if(x<6||y<6||x>=side-6||y>=side-6)continue;
            foreach(int d in new[]{-5,5,-side*5,side*5})if(Math.Abs(ribbon.Hit[i+d]-v)>40)score+=4;
            if(score<best){best=score;at=new Point(x,y);}
        }
        if(at.IsEmpty)throw new Exception("Cannot reach minute "+minute);
        return at;
    }
    static MouseEventArgs MouseAt(Point p){return new MouseEventArgs(MouseButtons.Left,1,p.X,p.Y,0);}
    void ClickAt(Point p){OnMouseDown(MouseAt(p));OnMouseUp(MouseAt(p));Application.DoEvents();}
    [DllImport("user32",EntryPoint="GetWindowLongW")] static extern int TipStyle(IntPtr h,int index);
    void TipExample(Point p){
        Snap(eventTip,"event-tip");
        var plate=Preview.Backdrop(side,2);
        string folder=Application.StartupPath;
        int x=(int)eventTip.Left-Left,y=(int)eventTip.Top-Top;
        using(var glass=new Bitmap(side,side,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        using(var tip=Image.FromFile(Path.Combine(folder,"event-tip.png")))
        using(var scene=new Bitmap(Math.Max(side,x+tip.Width+8),Math.Max(side,y+tip.Height+8))){
            ribbon.Draw(glass,calendarStamp.Hour,calendarStamp.Minute,0,false,false,plate);
            Preview.Composite(glass,plate);
            using(var g=Graphics.FromImage(scene)){
                g.Clear(glass.GetPixel(0,0));
                g.DrawImageUnscaled(glass,0,0);
                g.DrawImageUnscaled(tip,x,y);
                var hand=System.Windows.Forms.Cursors.Hand;
                hand.Draw(g,new Rectangle(Point.Subtract(p,(Size)hand.HotSpot),hand.Size));
            }
            scene.Save(Path.Combine(folder,"event-hover.png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    void EventTipTests(){
        var oldBook=book;bool tilt=parallax;
        book=new Schedule(null);parallax=false;
        ResizeClock(352);
        // Keep real mouse notifications away from the synthesized hover.
        var area=Screen.PrimaryScreen.WorkingArea;
        Location=new Point(System.Windows.Forms.Cursor.Position.X<area.Left+area.Width/2 ? area.Left+area.Width/2 : area.Left+40,area.Top+40);
        var now=calendarStamp;
        var at=now.AddMinutes(120-now.Minute%30);
        int start=(int)(at-now).TotalMinutes;
        book.Commit(new ClockEvent{Start=at,Title="Design review",Duration=45,Highlight=0x4288F7,Lead=ClockEvent.Silent},false);
        book.Commit(new ClockEvent{Start=now.AddMinutes(730).AddDays(-14),Title="Weekly meeting",
            Repeat=RepeatRule.Weekly,Lead=ClockEvent.Silent},false);
        RefreshClock(true);
        Action<Point> hover=p=>OnMouseMove(new MouseEventArgs(MouseButtons.None,0,p.X,p.Y,0));
        Action dwell=()=>{System.Threading.Thread.Sleep(290);Application.DoEvents();};
        hover(Locate(start+10));
        long due=showTipAt;
        var cursor=Locate(start+26);
        hover(cursor);
        Verify(eventTip==null && due==showTipAt && timer.Interval<=230,"one short hover delay across a moving highlight");
        dwell();
        Verify(eventTip!=null && eventTip.IsVisible && !eventTip.IsActive && !eventTip.IsHitTestVisible &&
            (TipStyle(eventTip.VisibleHandle,-20)&0x08000020)==0x08000020,"tooltip is visible, click-through and non-activating");
        Verify(hoverEvents.Single().Item.Title=="Design review" && hoverEvents[0].At==at,"hover shows correct event and occurrence");
        TipExample(cursor);
        book.Commit(new ClockEvent{Start=at.AddMinutes(42),Title="Call",Lead=ClockEvent.Silent},false);
        RefreshClock(true);
        hover(Locate(start+42));dwell();
        Verify(eventTip.IsVisible && hoverEvents.Count==2,"overlapping events share a tooltip");
        Snap(eventTip,"event-overlap");
        hover(Locate(730));dwell();
        Verify(eventTip.IsVisible && hoverEvents.Single().At==now.AddMinutes(730),"inner ring shows actual weekly occurrence");
        hover(Locate(780));
        Verify(!eventTip.IsVisible,"moving to plain glass hides the tooltip");
        hover(cursor);OnMouseLeave(EventArgs.Empty);dwell();
        Verify(!eventTip.IsVisible,"leaving before the delay cancels the tooltip");
        hover(cursor);dwell();
        OnMouseDown(MouseAt(cursor));
        Verify(!eventTip.IsVisible && selecting,"press dismisses the tooltip and still captures the event");
        OnMouseUp(MouseAt(cursor));Application.DoEvents();
        hover(cursor);dwell();
        Verify(!eventTip.IsVisible && editor!=null && editor.name.Text=="Design review","click opens the hovered event without an extra tooltip");
        WindowKey(Keys.Escape);
        OnMouseLeave(EventArgs.Empty);
        var evening=new DateTime(2026,12,16,23,30,0);
        Verify(EventTip.When(evening,evening,45)=="11:30 PM – 12:15 AM" &&
            EventTip.When(evening,evening.AddMinutes(30),0)=="Tomorrow · 12:00 AM" &&
            EventTip.When(evening.AddMinutes(32),evening,45)=="Yesterday · 11:30 PM – 12:15 AM",
            "overnight ranges and tomorrow's point events");
        timer.Stop();
        var edge=new Point(area.Right-3,area.Bottom-3);
        var overnight=new ClockEvent{Title="Evening catch-up with the entire design team to review the latest changes",
            Start=evening,Duration=45,Repeat=RepeatRule.Daily};
        var night=new Schedule(null);
        night.Commit(overnight,false);
        var tomorrow=evening.Date.AddDays(2);
        var matches=night.Pick(tomorrow,4);
        Verify(matches.Single().At==evening.AddDays(1),"running series uses its actual start before midnight");
        eventTip.Present(matches,tomorrow,edge);
        Snap(eventTip,"event-overnight");
        Verify(eventTip.ActualWidth<=286 && eventTip.Left+eventTip.ActualWidth<=edge.X &&
            eventTip.Top+eventTip.ActualHeight<=edge.Y,"tooltip wraps long titles and flips at screen edges");
        ClearEventTip();
        book=oldBook;parallax=tilt;RefreshClock(true);
    }
    void ToolTests(){
        var fade=new ToolFade();
        fade.Reveal(0);
        Verify(fade.Opacity(0)==0 && Math.Abs(fade.Opacity(.17)-.5)<.001 &&
            fade.Opacity(9.99)==1 && fade.NextFrame(9)==1000 &&
            Math.Abs(fade.Opacity(10.36)-.5)<.001 && fade.Opacity(11)==0,
            "buttons fade in, hold ten seconds, fade out");
        float midway=fade.Opacity(10.36);
        fade.Reveal(10.36);
        Verify(fade.Opacity(10.36)==midway && fade.Opacity(10.6)==1 &&
            fade.Opacity(20.35)==1 && fade.Opacity(21.1)==0,"re-entry reverses fade and renews both buttons");

        var left=ribbon.ToolBounds(1);var right=ribbon.ToolBounds(2);
        var timerPoint=new Point(left.X+10,left.Y+10);
        var plusPoint=new Point(right.X+10,right.Y+10);
        bool tilt=parallax;parallax=false;
        Action<Point> hover=p=>OnMouseMove(new MouseEventArgs(MouseButtons.None,0,p.X,p.Y,0));
        hover(timerPoint);hover(plusPoint);hover(new Point(side/2,side/2));
        Verify(toolFade.Opacity(waveClock.Elapsed.TotalSeconds+1)==0 &&
            ribbon.ToolAt(timerPoint)==0 && ribbon.ToolAt(plusPoint)==0 &&
            layer.Bitmap.GetPixel(timerPoint.X,timerPoint.Y).A==0 &&
            layer.Bitmap.GetPixel(plusPoint.X,plusPoint.Y).A==0,"empty center and hidden controls ignore hover and clicks");
        hover(Locate(720));
        OnMouseLeave(EventArgs.Empty);
        Verify(toolFade.Opacity(waveClock.Elapsed.TotalSeconds+1)==1,"inner ribbon reveals controls with tilt off");
        System.Threading.Thread.Sleep(360);
        RefreshClock();
        Verify(ribbon.ToolAt(timerPoint)==1 && ribbon.ToolAt(plusPoint)==2 &&
            layer.Bitmap.GetPixel(timerPoint.X,timerPoint.Y).A>200 &&
            layer.Bitmap.GetPixel(plusPoint.X,plusPoint.Y).A>200,"both buttons visible and clickable after leaving the glass");
        double now=waveClock.Elapsed.TotalSeconds;
        hover(Locate(100));
        Verify(toolFade.Opacity(now+10)==1,"outer ribbon renews the timeout");
        OnMouseLeave(EventArgs.Empty);
        parallax=tilt;
    }
    void PowerTests(){
        var minute=new DateTime(2026,12,1,12,0,0);
        Verify(UntilNextMinute(minute,minute)==60032 &&
            UntilNextMinute(minute,minute.AddMilliseconds(57890))==2142 &&
            UntilNextMinute(minute,minute.AddMilliseconds(59999))==33 &&
            UntilNextMinute(minute,minute.AddMilliseconds(32))==60000 &&
            UntilNextMinute(minute,minute.AddMinutes(1))==1 &&
            UntilNextMinute(minute,minute.AddSeconds(61))==1,"minute timer accounts for render time and rollover");
        parallax=undulate=true;
        var p=Locate(140);
        OnMouseMove(new MouseEventArgs(MouseButtons.None,0,p.X,p.Y,0));
        Verify(timer.Interval<=16 && ribbon.Following,"pointer wakes a sleeping clock");
        RefreshClock();
        Verify(activeWave.IsRunning,"wave runs during pointer motion");
        ribbon.Follow(1);RefreshClock(true);
        Verify(!activeWave.IsRunning && !ribbon.Following && ribbon.ArcLift>0,
            "a parked pointer holds its tilt without running the wave");
        OnMouseLeave(EventArgs.Empty);
        ribbon.Follow(1);RefreshClock(true);
        var phase=ribbon.WaveSeconds;
        int draws=drawCount;
        RefreshClock();
        Verify(!activeWave.IsRunning && ribbon.ArcLift==0 && drawCount==draws &&
            ribbon.WaveSeconds==phase,"idle refresh does not draw or advance the wave");
        var corner=ribbon.ToolBounds(1);
        var spot=new Point(corner.Left+10,corner.Top+10);
        ribbon.ToolOpacity=0;layer.ComposeTools(ribbon,null,false);
        var clean=layer.Bitmap.GetPixel(spot.X,spot.Y);
        ribbon.ToolOpacity=.5f;layer.ComposeTools(ribbon,null,false);
        var partial=layer.Bitmap.GetPixel(spot.X,spot.Y);
        layer.ComposeTools(ribbon,null,false);
        Verify(partial.A>clean.A && partial==layer.Bitmap.GetPixel(spot.X,spot.Y),
            "cached corner fade never accumulates opacity");
        ribbon.ToolOpacity=0;layer.ComposeTools(ribbon,null,false);
        Verify(layer.Bitmap.GetPixel(spot.X,spot.Y)==clean,"fade restores the underlying glass");
        undulate=false;RefreshClock(true);
    }
    void DragSnapTests(){
        var now=new DateTime(2026,12,23,8,37,0);
        var forward=DragRange(now,10,22);
        var backward=DragRange(now,22,10);
        Verify(forward.Start==now.AddMinutes(8) && forward.Duration==15 &&
            backward.Start==forward.Start && backward.Duration==forward.Duration,
            "8:47 to 8:59 snaps to 8:45 to 9:00 in both directions");
        var across=DragRange(now,1432,1452);
        var reverse=DragRange(now,12,-8);
        Verify(across.Start==now.AddDays(1).AddMinutes(-7) && across.Duration==20 &&
            reverse.Start==across.Start && reverse.Duration==across.Duration,
            "both directions across the tick snap on tomorrow's date");
        var night=DragRange(now.Date.AddHours(23).AddMinutes(47),9,21);
        Verify(night.Start==now.Date.AddDays(1).AddMinutes(-5) && night.Duration==15,
            "midnight drag snaps to 11:55 PM through 12:10 AM");
        Verify(DragRange(now,0,8).Start==now.AddMinutes(3) && DragRange(now,8,9).Duration==5 &&
            DragRange(now,8,7).Duration==5 && DragRange(now,8,1447).Duration==1435,
            "drag starts in the future and stays between five minutes and one day minus five");
        int baseMinute=90-calendarStamp.Minute%5;
        var start=Locate(baseMinute+2);
        var end=Locate(baseMinute+34);
        OnMouseDown(MouseAt(start));OnMouseMove(MouseAt(end));
        var preview=draft;
        Verify(preview.Start==selectionMinute.AddMinutes(baseMinute) && preview.Duration==35,
            "drag preview snaps start and end to wall-clock marks");
        OnMouseUp(MouseAt(end));Application.DoEvents();
        Verify(editor!=null && draft.Start==preview.Start && draft.Duration==preview.Duration,
            "release carries the snapped preview into the editor");
        TypeTime(editor.start,"9:07 am");TypeTime(editor.end,"9:23 am");
        Verify(draft.Start.Minute==7 && draft.Duration==16,"typed overrides retain single-minute precision");
        WindowKey(Keys.Escape);
    }
    void MessageTests(){
        int offset=168-calendarStamp.Minute%5;
        var spot=Locate(offset);
        var pt=(IntPtr)(spot.X|(spot.Y<<16));
        var original=Location;
        SendMessage(Handle,0x201,(IntPtr)1,pt);
        Verify(selecting && Capture && !dragging,"Windows left press captures a time");
        SendMessage(Handle,0x202,IntPtr.Zero,pt);
        Application.DoEvents();
        Verify(editor!=null && draft.Duration==0 && draft.Start==selectionMinute.AddMinutes(offset) &&
            Location==original,"Windows click opens an unsnapped point event");
        WindowKey(Keys.Escape);
        // Only change this isolated test thread's keyboard state.
        var state=new byte[256];
        if(!GetKeyboardState(state))throw new InvalidOperationException("Test keyboard state unavailable");
        try{
            var held=(byte[])state.Clone();held[(int)Keys.ShiftKey]=0x80;
            SetKeyboardState(held);
            OnMouseDown(MouseAt(spot));
            Verify(dragging && !selecting,"Shift starts moving the clock");
        }finally{SetKeyboardState(state);}
        OnMouseMove(MouseAt(spot));
        Verify(!dragging && !Capture && editor==null,"releasing Shift stops moving");
    }
    void ReachTests(){
        int worst=0,worstMinute=0;
        using(var b=new Bitmap(side,side,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
            ribbon.Undulate=true;ribbon.Samples=2;
            for(int step=0;step<16;step++){
                bool[] seen=new bool[1440];
                ribbon.WaveSeconds=step;
                for(int k=0;k<=1;k++){
                    ribbon.TiltX=k==0?12:43;ribbon.TiltY=k==0?-6:0;ribbon.Reveal=k;
                    ribbon.Draw(b,10,28,0);
                    for(int i=0;i<ribbon.Hit.Length;i++){
                        float minute=ribbon.Hit[i];if(minute<0)continue;
                        var p=new Point(i%side,i/side);
                        if(InsideFold(p,k==1)==(k==1))seen[(int)Math.Round(minute)%1440]=true;
                    }
                }
                for(int i=0;i<1440;i++)if(!seen[i]){
                    int dist=1;
                    while(dist<720 && !seen[(i+dist)%1440] && !seen[(i+1440-dist)%1440])dist++;
                    if(dist>worst){worst=dist;worstMinute=i;}
                }
            }
        }
        RefreshClock(true);
        Verify(worst<=1,"16 wave phases, all minutes reachable to within "+worst+" min (worst at "+worstMinute+")");
    }
    void ScaleTests(){
        double worst=0;
        var plate=Preview.Backdrop(side,0);
        int hour=0,half=0,quarter=0,between=0;
        using(var b=new Bitmap(side,side,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        using(var bare=new Bitmap(side,side,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
            ribbon.TiltX=0;ribbon.TiltY=0;ribbon.Undulate=false;
            ribbon.Samples=3;
            // Follow every position between two quarter hours. The dial's
            // precision for event selection stays at one minute.
            for(int k=0;k<15;k++){
                ribbon.Draw(b,10,30+k,0,false,false,plate);
                for(int i=-7;i<=7;i++){
                    int offset=15*i-k;
                    double hit=ribbon.Pick(CrownPoint(offset,20));
                    if(hit<0)throw new Exception("Tick outside glass");
                    double error=Math.Abs(hit-(1440+offset)%1440);
                    worst=Math.Max(worst,Math.Min(error,1440-error));
                }
                if(k!=0)continue;
                ribbon.Draw(bare,10,30,0,false,true,plate);
                // Sample both sides, clear of the fixed notch. Average
                // equal numbers of hour, half-hour and quarter-hour cuts.
                foreach(int sign in new[]{-1,1}){
                    foreach(int step in new[]{0,60}){
                        int h=sign*(30+step),q=sign*(15+step);
                        hour+=ChangedSamples(b,bare,h-2,h+2,17,25);
                        quarter+=ChangedSamples(b,bare,q-2,q+2,17,25);
                        between+=ChangedSamples(b,bare,q+5,q+9,17,25);
                    }
                    int m=sign*60;
                    half+=2*ChangedSamples(b,bare,m-2,m+2,17,25);
                }
            }
        }
        RefreshClock(true);
        Verify(worst<1.0,"225 crown samples match the quarter-hour scale, worst error "+worst.ToString("0.00")+" min");
        Verify(hour>half && half>quarter && quarter>between && quarter>0,
               "engraved area at hour, half, quarter and between: "+hour+", "+half+", "+quarter+", "+between);
    }
    Point CrownPoint(double minutes,double radial){
        double a=minutes*Math.PI/360;
        return new Point((int)((162+(105+radial)*Math.Sin(a))*side/324),
                         (int)((168-(105+radial)*Math.Cos(a))*side/324));
    }
    // Compare only the face of the ribbon. Etched ticks at the rim must
    // never count as part of an hour or its minute suffix.
    int ChangedSamples(Bitmap b,Bitmap reference,int from,int to,int inner=-11,int outer=11){
        int count=0;
        for(int i=from;i<=to;i++)for(int y=inner;y<=outer;y++){
            var pt=CrownPoint(i,y);
            var c=b.GetPixel(pt.X,pt.Y);var p=reference.GetPixel(pt.X,pt.Y);
            if(Math.Abs(c.R-p.R)+Math.Abs(c.G-p.G)+Math.Abs(c.B-p.B)>60)count++;
        }
        return count;
    }
    void NextHourTests(){
        var plate=Preview.Backdrop(side,0);
        int three=int.MaxValue,four=int.MaxValue,suffix=int.MaxValue,moved=0;
        int changedHours=0,below=0,above=int.MaxValue;
        double worst=0;
        using(var bare=new Bitmap(side,side,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        using(var b=new Bitmap(side,side,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
            ribbon.TiltX=0;ribbon.TiltY=0;ribbon.Undulate=false;ribbon.Samples=2;
            ribbon.Draw(bare,3,0,0,false,true,plate);
            for(int minute=0;minute<=60;minute++){
                ribbon.Draw(b,minute==60?4:3,minute%60,0,false,false,plate);
                three=Math.Min(three,ChangedSamples(b,bare,-minute-9,-minute+9));
                four=Math.Min(four,ChangedSamples(b,bare,60-minute-9,60-minute+9));
                if(minute<60)suffix=Math.Min(suffix,ChangedSamples(b,bare,14-minute,36-minute,1,16));
                foreach(int offset in new[]{-minute,60-minute}){
                    double hit=ribbon.Pick(CrownPoint(offset,0));
                    if(hit<0)throw new Exception("Hour outside glass");
                    double d=Math.Abs(hit-offset);
                    worst=Math.Max(worst,Math.Min(d,1440-d));
                }
            }
            // Hold the ribbon at the same angle while :59 is replaced by
            // :00 on the next hour. Stop before the colon, which can begin
            // as close as eight minutes past the narrow numeral 1.
            for(int h=0;h<12;h++){
                ribbon.Draw(bare,h,59,1.0/60,false,false,plate);
                ribbon.Draw(b,h+1,0,0,false,false,plate);
                moved=Math.Max(moved,ChangedSamples(b,bare,-68,-54));
                moved=Math.Max(moved,ChangedSamples(b,bare,-8,6));
            }
            // Render the same pose twice. The difference should be a small
            // engraving above the midline, between the two hour numerals.
            for(int h=0;h<24;h++){
                ribbon.Draw(bare,h,40,0,false,false,plate,showMinutes:false);
                ribbon.Draw(b,h,40,0,false,false,plate);
                changedHours+=ChangedSamples(b,bare,-48,-34)+ChangedSamples(b,bare,12,28);
                above=Math.Min(above,ChangedSamples(b,bare,-33,11,1,16));
                below+=ChangedSamples(b,bare,-33,11,-14,-2);
            }
        }
        RefreshClock(true);
        Verify(three>35 && four>35 && worst<1,"3 and 4 stay engraved and selectable from 3:00 through 4:00, minima "+three+", "+four);
        Verify(suffix>35,"minute digits visible between 3 and 4 for all 60 minutes, minimum "+suffix+" samples");
        Verify(moved==0,"both hour numerals stay fixed at all 12 rollovers, changed samples "+moved);
        Verify(changedHours==0 && below==0 && above>35,"superscript on/off at every hour, changes on numerals "+
               changedHours+", below midline "+below+", minimum raised samples "+above);
    }
    void SolarTests(){
        var zone=TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        var boston=new Sunlight(42.3601,-71.0589);
        var winter=new DateTime(2026,12,16);var summer=new DateTime(2026,6,21);
        foreach(var day in new[]{winter,summer}){
            double first=boston.Crossing(day,false,zone);
            double last=boston.Crossing(day,true,zone);
            Verify(Math.Abs(first-(day==winter?427:307))<1.5 &&
                   Math.Abs(last-(day==winter?972:1224))<1.5,
                   "Boston "+day.ToString("MMM d")+" "+day.AddMinutes(first).ToString("HH:mm:ss")+
                   " to "+day.AddMinutes(last).ToString("HH:mm:ss"));
        }
        var change=new DateTime(2026,3,8);
        var shift=boston.Crossing(change,false,zone)-boston.Crossing(change.AddDays(-1),false,zone);
        Verify(shift>57 && shift<60,"sunrise follows Windows daylight saving change");
        Sunlight parsed;
        Verify(!Sunlight.TryParse("NaN, -70",out parsed) &&
               !Sunlight.TryParse("92, 101",out parsed) &&
               Sunlight.TryParse(site.ToString(),out parsed) && parsed==Sunlight.Default,
               "validates daylight coordinates");
        var daylight=menu.Items.OfType<ToolStripMenuItem>().Single(it=>it.Text=="Daylight");
        var coords=daylight.DropDownItems.OfType<ToolStripTextBox>().Single();
        coords.Text="40.7128, -74.006";
        daylight.DropDownItems[daylight.DropDownItems.Count-1].PerformClick();
        Verify(site.Longitude == -74.006 && site.Latitude==40.7128,"change daylight location");
        daylight.DropDownItems[2].PerformClick();
        Verify(site==Sunlight.Default,"restore original location");
    }
    void StoreTests(){
        var now=new DateTime(2026,12,16,13,0,0);
        string file=Path.Combine(Application.StartupPath,"schedule-"+Guid.NewGuid().ToString("N")+".xml");
        var store=new Schedule(file);
        var item=new ClockEvent{Title="Noon",Notes="Comment",Start=now.AddHours(23),Duration=60,Highlight=0x4288F7};
        store.Commit(item,false);
        store=new Schedule(file);
        Verify(store.Items.Count==1 && store.Items[0].Notes=="Comment" && store.Items[0].Highlight==0x4288F7,"color and notes survive XML reload");
        var noColor=System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(file),"<Highlight>.*?</Highlight>","");
        File.WriteAllText(file,noColor);
        Verify(new Schedule(file).Items.Single().Highlight==Ribbon.DefaultRed,"existing events default to red");
        Verify(store.Pick(now,1380).Count==1 && store.Pick(now.AddMinutes(-1),1381).Count==0,"noon tomorrow at 1 PM");
        Verify(Ribbon.Fade(1381)==0 && Ribbon.Fade(1380)>0 && Ribbon.Fade(1375)<Ribbon.Fade(1370) &&
            Ribbon.Fade(1365)==1,"23-hour fade");
        var start=item.Start;
        try{
            store.Due(start.AddMinutes(-16),start.AddMinutes(-15),alerts=>{throw new InvalidOperationException("popup unavailable");});
            throw new Exception("Expected display failure");
        }catch(InvalidOperationException){}
        Verify(store.Items.Single().LastReminder==default(DateTime) &&
            new Schedule(file).Items.Single().LastReminder==default(DateTime),"failed popup stays eligible for recovery");
        Verify(store.Due(start.AddMinutes(-16),start.AddMinutes(-15)).Single().Advance,"15 minute reminder");
        store=new Schedule(file);
        Verify(store.Due(start.AddMinutes(-16),start.AddMinutes(-15)).Count==0,"advance deduplicated");
        Verify(!store.Due(start.AddMinutes(-1),start).Single().Advance,"start alert");
        var grace=start.AddMinutes(5);
        Verify(new Schedule(file).Due(Schedule.StartingPoint(grace,true),grace).Count==0,
            "recovery never resends delivered start or stale advance");
        var restored=new Schedule(null);
        restored.Commit(new ClockEvent{Title="Boundary",Start=start},false);
        restored.Commit(new ClockEvent{Title="Upcoming",Start=start.AddMinutes(16)},false);
        restored.Commit(new ClockEvent{Title="Too old",Start=start.AddMinutes(-1)},false);
        restored.Commit(new ClockEvent{Title="Silent",Start=start.AddMinutes(1),Lead=ClockEvent.Silent},false);
        Verify(restored.Due(Schedule.StartingPoint(grace,false),grace).Count==0,
            "manual launch respects the time spent intentionally closed");
        var replay=restored.Due(Schedule.StartingPoint(grace,true),grace);
        Verify(replay.Count==2 && replay.Single(n=>n.Advance).Item.Title=="Upcoming" &&
            replay.Single(n=>!n.Advance).Item.Title=="Boundary","recovery covers five minutes and skips silent and expired reminders");
        Verify(store.Pick(start.AddMinutes(30),1).Count==1 && store.Pick(start.AddMinutes(60),0).Count==0,"consumed range");
        store.Commit(item,true);
        item.Start=now;item.Lead=ClockEvent.Silent;
        store.Commit(item,false);
        Verify(store.Due(now.AddMinutes(-1),now).Count==0,"Off suppresses all alerts");
        item.Start=now; item.Lead=-1;item.Repeat=RepeatRule.Daily;
        store.Commit(item,false);
        Verify(store.Due(now.AddMinutes(-16),now.AddMinutes(-15)).Count==0 &&
            !store.Due(now.AddMinutes(-1),now).Single().Advance &&
            !store.Due(now.AddDays(1).AddMinutes(-1),now.AddDays(1)).Single().Advance,"daily without early alerts");
        item.Repeat=RepeatRule.Weekly;
        Verify(item.Next(now.AddDays(1))==now.AddDays(7),"weekly");
        item.Repeat=RepeatRule.Weekdays;
        Verify(item.Next(new DateTime(2026,12,19))==new DateTime(2026,12,21,13,0,0),"weekdays");
        item.Repeat=RepeatRule.Monthly;item.Start=new DateTime(2027,1,31);
        Verify(item.Next(item.Start.AddDays(2))==new DateTime(2027,2,28),"month end");
        item.Repeat=RepeatRule.Yearly;item.Start=new DateTime(2028,2,29);
        Verify(item.Next(item.Start.AddDays(2))==new DateTime(2029,2,28),"leap day");
        File.Delete(file);File.Delete(file+".bak");
    }
    void WeekTests(){
        var monday=new DateTime(2026,12,14,0,5,0);
        var e=new ClockEvent{Start=monday,Repeat=RepeatRule.Weekly,Duration=45,Title="Studio"};
        for(int bits=1;bits<128;bits++){
            e.WeeklyDays=(WeekDays)bits;
            for(int day=-1;day<14;day++){
                bool selected=day>=0 && (bits&(1<<(day%7)))!=0;
                if(selected!=e.FallsOn(monday.AddDays(day)))throw new Exception("Wrong day for mask "+bits);
            }
        }
        Verify(true,"all 127 weekly combinations over two weeks and the start date");
        string file=Path.Combine(Application.StartupPath,"week-"+Guid.NewGuid().ToString("N")+".xml");
        try{
            var schedule=new Schedule(file);
            e.WeeklyDays=null;
            schedule.Commit(e,false);
            var legacy=new Schedule(file).Items.Single();
            Verify(!File.ReadAllText(file).Contains("WeeklyDays") && !legacy.WeeklyDays.HasValue &&
                legacy.Next(monday.AddDays(1))==monday.AddDays(7),"weekly events without day settings follow their original weekday");
            e.WeeklyDays=WeekDays.Mon|WeekDays.Thu|WeekDays.Sat;
            schedule.Commit(e,false);
            schedule=new Schedule(file);
            var saved=schedule.Items.Single();
            Verify(saved.WeeklyDays==e.WeeklyDays && saved.Next(monday.AddDays(1))==monday.AddDays(3)
                && saved.Next(monday.AddDays(5).AddHours(1))==monday.AddDays(7),"custom days reload and wrap to next week");
            Verify(schedule.Due(monday.AddMinutes(-16),monday.AddMinutes(-15)).Single().Advance &&
                !schedule.Due(monday.AddMinutes(-1),monday).Single().Advance &&
                schedule.Due(monday.AddDays(1).AddMinutes(-1),monday.AddDays(1)).Count==0,
                "Sunday advance reminder for Monday and no Tuesday alert");
            saved.Start=monday.Date.AddHours(23).AddMinutes(50);
            schedule.Commit(saved,false);
            Verify(schedule.Pick(monday.Date.AddDays(1),1).Count==1 &&
                schedule.Pick(monday.Date.AddDays(2),1).Count==0,"selected Monday can extend past midnight");
        }finally{File.Delete(file);File.Delete(file+".bak");}
    }
    void PanelExample(string label,float visibility){
        editor.SyncTip(visibility);
        var root=(W.FrameworkElement)editor.Content;
        root.UpdateLayout();
        var image=new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth),(int)Math.Ceiling(root.ActualHeight),
            96,96,System.Windows.Media.PixelFormats.Pbgra32);
        image.Render(root);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        var p=editor.PointToScreen(new W.Point());
        int x=(int)p.X-Left,y=(int)p.Y-Top;
        var plate=Preview.Backdrop(side,0);
        using(var stream=new MemoryStream())
        using(var glass=new Bitmap(side,side,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        using(var picture=new Bitmap(side,Math.Max(side,(int)(y+image.Height)))){
            png.Save(stream);stream.Position=0;
            ribbon.ToolOpacity=visibility;
            ribbon.Draw(glass,10,28,0,false,false,plate);
            Preview.Composite(glass,plate);
            using(var bubble=new Bitmap(stream))
            using(var g=Graphics.FromImage(picture)){
                g.DrawImageUnscaled(glass,0,0);
                for(int j=0;j<side;j++)using(var pen=new Pen(glass.GetPixel(j,side-1)))
                    g.DrawLine(pen,j,side,j,picture.Height);
                g.DrawImageUnscaled(bubble,x,y);
                if(visibility==1){
                    var bounds=ribbon.ToolBounds(editor.Tool);
                    int center=bounds.Left+bounds.Width/2-x;
                    Verify(Math.Abs(y+4-bounds.Bottom)<=1 && bubble.GetPixel(center,5).A>100,
                        "pointer centered below button "+editor.Tool);
                }
            }
            picture.Save(Path.Combine(Application.StartupPath,label+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
        RefreshClock(true);
    }
    void PanelTests(){
        ResizeClock(352);
        Location=new Point(100,40);
        HoverRibbon(Locate(80));System.Threading.Thread.Sleep(400);RefreshClock(true);
        var left=ribbon.ToolBounds(1);var right=ribbon.ToolBounds(2);
        var recurring=new Point(left.Left+14,left.Top+14);var plus=new Point(right.Left+14,right.Top+14);
        int count=book.Items.Count;
        ClickAt(plus);
        var old=editor;
        PanelExample("plus-open",1);
        ClickAt(recurring);
        Verify(!old.IsVisible && editor!=null && editor.Tool==1 && book.Items.Count==count,"plus switches to recurring in one click");
        UseAction("+ New");
        editor.name.Text="Studio time";editor.notes.Text="Practice and review";
        var monday=calendarStamp.Date.AddDays(8-(int)calendarStamp.DayOfWeek);
        editor.date.Text=monday.ToString("MMM d, yyyy",GlassPanel.English);
        editor.start.Text="4:00 PM";editor.end.Text="5:00 PM";
        Verify(editor.CheckedDays()==WeekDays.Mon,"default weekly selection follows the date");
        editor.ClickDay(DayOfWeek.Monday);UseAction("Save event");
        Verify(editor!=null && draft==null && book.Items.Count==count,"empty week stays open without saving");
        foreach(var day in new[]{DayOfWeek.Monday,DayOfWeek.Wednesday,DayOfWeek.Thursday,DayOfWeek.Saturday})editor.ClickDay(day);
        var days=WeekDays.Mon|WeekDays.Wed|WeekDays.Thu|WeekDays.Sat;
        Verify(editor.CheckedDays()==days && draft.WeeklyDays==days,"day controls update the weekly draft");
        PanelExample("weekly-open",1);PanelExample("weekly-faded",0);
        UseAction("Save event");
        var saved=book.Items.Last();
        Verify(editor==null && saved.WeeklyDays==days && saved.Start==monday.AddHours(16),"save selected days");
        ClickAt(recurring);Snap(editor,"day-list");UseAction("Practice and review");
        Verify(editor.CheckedDays()==days,"reopen custom weekly series");
        UseAction("Repeat");editor.ChooseRule(RepeatRule.Daily);Application.DoEvents();
        Verify(editor.CheckedDays()==WeekDays.All,"daily preset selects seven days");
        editor.ClickDay(DayOfWeek.Saturday);editor.ClickDay(DayOfWeek.Sunday);
        Verify(draft.Repeat==RepeatRule.Weekdays && editor.CheckedDays()==WeekDays.Workweek,"Saturday and Sunday separately toggle");
        UseAction("Choose date");Application.DoEvents();
        Verify(editor.CalendarPopup.IsOpen,"calendar interaction stays inside the editor");
        editor.CalendarPopup.IsOpen=false;
        ClickAt(plus);
        Verify(editor!=null && editor.Tool==2 && saved.WeeklyDays==days,"recurring switches to plus and discards unsaved changes");
        ClickAt(Locate(80));
        Verify(editor==null && !selecting && draft==null,"click on glass closes the menu without starting a selection");
        ClickAt(plus);
        using(var other=new Form{ShowInTaskbar=false,Opacity=.01,Size=new Size(50,50)}){
            other.Show();other.Activate();Application.DoEvents();
            // Drain WPF's queued deactivation as well as WinForms messages.
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            Verify(editor==null && book.Items.Count==count+1,"outside window dismisses the draft");
        }
        ClickAt(recurring);
        var timeout=editor.IdleTimer;
        Verify(timeout.Interval==TimeSpan.FromMinutes(5),"panel timeout is five minutes");
        timeout.Interval=TimeSpan.FromMilliseconds(500);
        System.Threading.Thread.Sleep(300);
        AtKey(System.Windows.Input.Key.Down);
        System.Threading.Thread.Sleep(300);Application.DoEvents();
        Verify(editor!=null,"keyboard activity renews timeout");
        System.Threading.Thread.Sleep(350);Application.DoEvents();
        Verify(editor==null && !timeout.IsEnabled,"idle menu closes and releases timer");
    }
    void RunAgendaTests(){
        try{
            timer.Stop();live=false;SetupLens();ResizeClock(416);
            Location=new Point(Screen.PrimaryScreen.WorkingArea.Left+100,40);
            SetTilt(12,-6);undulate=false;RefreshClock(true);
            var startup=menu.Items.OfType<ToolStripMenuItem>().Single(it=>it.Text=="Launch on startup");
            try{
                startup.PerformClick();
                Verify(startup.Checked && LaunchOnStartup(),"startup menu creates working shortcut in test folder");
                startup.PerformClick();
                Verify(!startup.Checked && !File.Exists(StartupFile),"startup menu removes its shortcut");
            }finally{if(LaunchOnStartup())SetLaunchOnStartup(false);}
            ToolTests();PowerTests();SolarTests();StoreTests();WeekTests();ScaleTests();NextHourTests();
            ReachTests();
            DragSnapTests();
            var origin=Location;
            int aligned=70-calendarStamp.Minute%5;
            var a=Locate(aligned+71);var b=Locate(aligned);
            OnMouseDown(MouseAt(a));OnMouseMove(MouseAt(b));
            var snappedStart=selectionMinute.AddMinutes(aligned);
            Verify(selecting && draft.Start==snappedStart && draft.Duration==70 && Location==origin,
                "backward range snaps without moving the clock");
            OnMouseUp(MouseAt(b));
            Application.DoEvents();
            Verify(editor!=null && editor.IsVisible,"editor on release");
            Snap(editor,"editor");
            var wait=System.Diagnostics.Stopwatch.StartNew();
            while(!editor.name.IsKeyboardFocused && wait.ElapsedMilliseconds<400){
                System.Threading.Thread.Sleep(5);Application.DoEvents();
            }
            Verify(editor.name.IsKeyboardFocused,"Name focus");
            editor.name.Text="Design review";editor.notes.Text="Bring the new sketches";
            Verify(draft.Highlight==Ribbon.DefaultRed,"new event red");
            UseAction("Blue");
            Verify(draft.Highlight==0x4288F7,"blue preview");
            WindowKey(Keys.Tab);
            Verify(editor.notes.IsKeyboardFocused,"Tab moves to comments");
            editor.notes.Select(editor.notes.Text.Length,0);
            Snap(editor,"filled");
            Example();
            WindowKey(Keys.Enter);
            Verify(editor==null && book.Items.Single().Title=="Design review" && book.Items[0].Highlight==0x4288F7,"Enter saved color");
            Verify(book.Items[0].Start==snappedStart && book.Items[0].Duration==70,"save retains the snapped range");
            RefreshClock(true);
            ClickAt(Locate(108));
            Verify(editor!=null && editor.name.Text=="Design review","reopen highlight");
            UseAction("Gold");
            editor.name.Text="Draft";WindowKey(Keys.Escape);
            Verify(editor==null && book.Items[0].Title=="Design review" && book.Items[0].Highlight==0x4288F7,"Escape discards title and color edit");
            ClickAt(Locate(108));editor.name.Text="Edited";AtKey(System.Windows.Input.Key.Enter);
            Verify(book.Items.Count==1 && book.Items[0].Title=="Edited","edit once");
            MessageTests();
            foreach(int k in new[]{2,1}){
                var box=ribbon.ToolBounds(k);
                ClickAt(new Point(box.Left+10,box.Top+10));
                Snap(editor,k==2?"future":"recurring");
                if(k==1)UseAction("+ New");
                UseAction(k==1?"Teal":"Purple");
                editor.name.Text=k==1?"Weekly check-in":"Workshop";
                editor.date.Text=calendarStamp.AddDays(5).ToString("MMM d, yyyy",GlassPanel.English);
                if(k==1){
                    int count=book.Items.Count;
                    TypeTime(editor.start,"9");
                    Verify(draft.Start.TimeOfDay==TimeSpan.FromHours(9),"single digit starts a recurring event");
                    TypeTime(editor.start,"9:");
                    UseAction("Save event");
                    Verify(editor!=null && book.Items.Count==count,"incomplete start leaves the series open and unsaved");
                    TypeTime(editor.start,"930");
                    Verify(draft.Start.TimeOfDay==new TimeSpan(9,30,0),"compact time is 9:30");
                    TypeTime(editor.end,"25:77");
                    UseAction("Save event");
                    Verify(editor!=null && book.Items.Count==count,"invalid end is rejected without losing the draft");
                }
                TypeTime(editor.start,"23:40");TypeTime(editor.end,"12:25 am");
                UseAction("Advance reminder");
                if(k==1)UseAction("Off");
                else{
                    editor.minutes.Text="30";Snap(editor,"custom");
                    UseAction("Apply");
                }
                UseAction("Save event");
                var saved=book.Items.Last();
                Verify(editor==null && saved.Highlight==(k==1?0x0DB9B2:0x8E65F2) && saved.Duration==45 && saved.Start.Date==calendarStamp.AddDays(5).Date &&
                    saved.Lead==(k==1?ClockEvent.Silent:30) && saved.Repeat==(k==1?RepeatRule.Weekly:RepeatRule.Once),
                    k==1?"Create series, off and midnight rollover":"Future date, custom reminder and midnight rollover");
                ClickAt(new Point(box.Left+10,box.Top+10));
                if(k==2)UseAction("Upcoming");
                Snap(editor,k==2?"upcoming":"series");
                UseAction("Close  ·  Esc");
                Verify(editor==null && book.Items.Contains(saved),"Close icon leaves events intact");
            }
            ClickAt(Locate(1380));Verify(editor!=null && draft.Start==calendarStamp.AddMinutes(1380),"previous hour rolls forward");
            AtKey(System.Windows.Input.Key.Escape);
            BeginSelection(Locate(36));OnKeyDown(new KeyEventArgsWin(Keys.Escape));
            Verify(!selecting && !Capture && draft==null,"cancel before release");
            Fold(true);reveal=1;foldWatch.Reset();RefreshClock(true);
            ClickAt(Locate(368));
            Verify(editor!=null && draft.Start==calendarStamp.AddMinutes(368),"pick under the crossover");
            WindowKey(Keys.Escape);
            Fold(false,true);RefreshClock(true);
            int before=1430-calendarStamp.Minute%5;
            BeginSelection(Locate(before+1));UpdateSelection(Locate(before+20-1440));
            Verify(draft.Duration==20 && draft.Start==selectionMinute.AddMinutes(before),
                "short drag across the tick snaps into tomorrow");
            CancelSelection();
            Location=new Point(100,Screen.PrimaryScreen.WorkingArea.Bottom-side);
            OpenPanel(2,new ClockEvent{Start=calendarStamp.AddHours(1)});
            Snap(editor,"above");
            Verify(editor.Top+editor.ActualHeight<=Top+ribbon.ToolBounds(2).Top+6,"downward triangle over plus");
            WindowKey(Keys.Escape);
            EventTipTests();
            PanelTests();
            using(var panel=new TestReminderProxy(Bounds)){panel.Test();}
            Console.WriteLine("Agenda tests complete");
        }catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}
        finally{if(editor!=null)editor.Close();Close();}
    }
    class TestReminderProxy:IDisposable{
        ReminderPanel p;
        public TestReminderProxy(Rectangle b){p=new ReminderPanel(b);}
        public void Test(){
            using(var plate=new Form{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,
                ShowInTaskbar=false,Bounds=Screen.PrimaryScreen.Bounds,Opacity=.003,TopMost=true}){
                plate.Show();
                var item=new ClockEvent{Title="Design review",Notes="Bring the new sketches"};
                var now=Schedule.Minute(DateTime.Now);
                p.Push(new List<Notice>{new Notice{Item=item,Advance=true,At=now.AddMinutes(15)}},false);
                Snap(p,"reminder");
                var handle=new WindowInteropHelper(p).Handle;
                bool above=false;
                for(IntPtr h=GetWindow(plate.Handle,3);h!=IntPtr.Zero;h=GetWindow(h,3)){
                    if(h==handle){above=true;break;}
                }
                Verify(p.Topmost && p.IsVisible && above && !p.IsActive,"advance popup above borderless full-screen test window without taking focus");
                p.Close();p=new ReminderPanel(plate.Bounds);
                p.Push(new List<Notice>{new Notice{Item=item,Advance=false,At=now}},false);
                Snap(p,"starting");
                Verify(p.Topmost && p.IsVisible,"start popup");
                using(var wav=ReminderPanel.Tone())
                using(var player=new System.Media.SoundPlayer(wav)){
                    player.Load();Verify(player.IsLoadCompleted && wav.Length>100000,"chime loaded, playback muted for test");
                }
            }
        }
        public void Dispose(){p.Close();}
    }
}
#endif
