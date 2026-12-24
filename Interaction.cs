

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;

sealed partial class Widget {
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    Schedule book;
    EventPanel editor;
    ReminderPanel notices;
    DateTime checkedAt,calendarStamp,selectionMinute;
    ClockEvent draft;
    bool calendarDirty=true,dirty,openFold,selecting,extended;
    double reveal,foldFrom;
    readonly Stopwatch foldWatch=new Stopwatch();
    int anchorMinute,lastMinute;
    List<ClockEvent> picked;
    EventTip eventTip;
    List<(ClockEvent Item,DateTime At)> hoverEvents;
    DateTime hoverStamp;
    int hoverMinute=-1;
    long showTipAt;
    int MinuteAt(Point p){
        double hit=ribbon.Pick(p);
        return hit<0 ? -1 : Math.Min(1439,(int)Math.Round(hit));
    }
    void ClearEventTip(){
        hoverMinute=-1;
        hoverEvents=null;
        if(eventTip?.IsVisible==true)eventTip.Hide();
    }
    // Check the rendered hit map on new frames as well as mouse moves.
    // Unfolding or advancing the clock can change the event under a still pointer.
    int UpdateEventTip(){
        const int idle=int.MaxValue;
        if(!lastHover.HasValue || playing || dragging || tilting || selecting ||
           editor!=null || menu.Visible || book.Items.Count==0){
            ClearEventTip();
            return idle;
        }
        var p=lastHover.Value;
        int minute=ribbon.ToolAt(p)==0 ? MinuteAt(p) : -1;
        if(minute<0){ClearEventTip();return idle;}
        if(hoverMinute!=minute || hoverStamp!=calendarStamp){
            var matches=book.Pick(calendarStamp,minute);
            // Moving along the same span must not restart the dwell delay.
            if(hoverEvents==null || hoverStamp.Date!=calendarStamp.Date || !hoverEvents.SequenceEqual(matches)){
                ClearEventTip();
                hoverEvents=matches;
                showTipAt=waveClock.ElapsedMilliseconds+230;
            }
            hoverMinute=minute;
            hoverStamp=calendarStamp;
        }
        if(hoverEvents.Count==0)return idle;
        long wait=showTipAt-waveClock.ElapsedMilliseconds;
        if(wait>0)return (int)wait;
        if(eventTip==null)eventTip=new EventTip();
        eventTip.Present(hoverEvents,calendarStamp,PointToScreen(p));
        return idle;
    }
    void LoadSchedule(){
#if CHECK_ORDER || CHECK_LENS || CHECK_AGENDA
        book=new Schedule(null);
#else
        book=new Schedule(Path.Combine(Path.GetDirectoryName(PathToPrefs),"events.xml"));
#endif
        checkedAt=Schedule.StartingPoint(DateTime.Now,Recovery.Restarted);
    }
    void CheckAlarms(DateTime stamp){
        try{
            if(book.Error!=null && !reported){reported=true;Report(book.Error);}
            book.Due(checkedAt,stamp,due=>{
                if(notices==null){
                    notices=new ReminderPanel(Bounds);
                    notices.Closed+=(o,e)=>notices=null;
                }
#if CHECK_RECOVERY || CHECK_AGENDA
                notices.Push(due,false);
#if CHECK_RECOVERY
                Recovery.Log("Test popup visible="+notices.IsVisible+", count="+due.Count);
#endif
#else
                notices.Push(due);
#endif
            });
            checkedAt=stamp;
        }catch(Exception ex){Report(ex.GetBaseException().Message);}
    }
    bool reported;
    void Report(string error){
        BeginInvoke((Action)(()=>MessageBox.Show(error,"Fold Clock",MessageBoxButtons.OK,MessageBoxIcon.Warning)));
    }
    void Wake(){
        dirty=true;
        if(timer.Enabled && timer.Interval>16)timer.Interval=16;
    }
    bool InsideFold(Point p,bool holding){
        if(holding)return Math.Abs(p.X-side*.5)<side*.30 && p.Y>=side*.5 && p.Y<side;
        if(ribbon==null || ribbon.Pick(p)<0)return false;
        return Math.Abs(p.X-side*.5)<side*.224 && p.Y>=side*.677;
    }
    void Fold(bool value,bool reset=false){
        if(reset){openFold=false;reveal=0;foldWatch.Reset();return;}
        if(value==openFold)return;
        openFold=value;foldFrom=reveal;foldWatch.Restart();Wake();
    }
    bool StepFold(){
        if(!foldWatch.IsRunning)return false;
        double t=Math.Min(1,foldWatch.Elapsed.TotalSeconds/.46);
        double f=t*t*t*(10+t*(6*t-15));
        reveal=foldFrom+((openFold?1:0)-foldFrom)*f;
        if(t==1)foldWatch.Reset();
        return true;
    }
    void PreviewEvent(ClockEvent value){
        draft=value;
        calendarDirty=true;
        Wake();
    }
    void OpenPanel(int tool,ClockEvent item,List<ClockEvent> choices=null){
        if(editor!=null || IsDisposed)return;
        ClearEventTip();
        Fold(false);
        TrackPointer();
        ribbon.HotTool=0;
        editor=new EventPanel(book,Bounds,tool,ribbon.Bottom,ribbon.ToolBounds(tool),PreviewEvent);
        editor.SyncTip(ribbon.ToolOpacity);
        editor.Closed+=(o,e)=>{
            editor=null;
            if(!IsDisposed && !Disposing){
                PreviewEvent(null);
                // Include an alert set for this very minute. The occurrence
                // markers prevent a previous notification being sent again.
                var now=Schedule.Minute(DateTime.Now);
                checkedAt=now.AddMinutes(-1);
                CheckAlarms(now);
                RefreshClock(true);
            }
        };
        if(choices!=null || tool==1)editor.ListEvents(tool==1,choices);
        else editor.Edit(item);
    }
    void BeginSelection(Point p){
        ClearEventTip();
        int tool=ribbon.ToolAt(p);
        if(tool>0){
            if(Capture)Capture=false;
            OpenPanel(tool,new ClockEvent{Start=Schedule.Minute(DateTime.Now).AddHours(1)});
            return;
        }
        int minute=MinuteAt(p);
        if(minute<0)return;
        selectionMinute=calendarStamp;
        anchorMinute=lastMinute=minute;
        picked=book.Pick(selectionMinute,anchorMinute).ConvertAll(match=>match.Item);
        selecting=true;extended=false;grab=p;
        Capture=true;
        if(placement!=Placement.Bottom)Focus();
        // Hold the view during selection so the lower lane stays accessible.
        if(openFold)foldWatch.Reset();
        PreviewEvent(new ClockEvent{Start=selectionMinute.AddMinutes(anchorMinute)});
        RefreshClock();
    }
    static DateTime NearestFive(DateTime time){
        int remainder=time.Minute%5;
        return time.AddMinutes(remainder<=2 ? -remainder : 5-remainder);
    }
    static (DateTime Start,int Duration) DragRange(DateTime origin,int anchor,int current){
        // Keep the two ends on the same timeline across the current-time tick.
        // Round wall-clock times only after resolving which day they belong to.
        int first=Math.Min(anchor,current);
        if(first<0)first+=1440;
        var from=origin.AddMinutes(first);
        var start=NearestFive(from);
        var end=NearestFive(from.AddMinutes(Math.Abs(current-anchor)));
        if(start<origin)start=start.AddMinutes(5);
        // Even a short drag selects one interval. Leave the pressed end
        // anchored on backward drags unless that would start in the past.
        if(end==start && current<anchor && start.AddMinutes(-5)>=origin)
            start=start.AddMinutes(-5);
        int duration=(int)(end-start).TotalMinutes;
        return (start,Math.Max(5,Math.Min(1435,duration)));
    }
    void UpdateSelection(Point p){
        if(!selecting || (!extended && Math.Abs(p.X-grab.X)+Math.Abs(p.Y-grab.Y)<4))return;
        extended=true;
        int prev=(lastMinute%1440+1440)%1440;
        if(!openFold && prev>=240 && prev<=480 && InsideFold(p,false))Fold(true);
        // Prefer the same turn of glass through the overlap. Captured mouse
        // moves can land in the open center or in a shadow between strands.
        int r=Math.Max(6,side/18);
        double best=double.MaxValue;
        int value=prev;
        for(int y=Math.Max(0,p.Y-r);y<=Math.Min(side-1,p.Y+r);y++){
            for(int x=Math.Max(0,p.X-r);x<=Math.Min(side-1,p.X+r);x++){
                double hit=ribbon.Pick(new Point(x,y));
                if(hit<0)continue;
                int m=Math.Min(1439,(int)Math.Round(hit));
                double diff=Math.Abs(m-prev);
                if(diff>720)diff=1440-diff;
                // Neighbouring laps are 12 hours apart at the crossing.
                // Hold the last position when the pointer passes through
                // the other strand until the original lap emerges again.
                if(diff>270)continue;
                double cost=(x-p.X)*(x-p.X)+(y-p.Y)*(y-p.Y)+diff*diff*.008;
                if(cost<best){best=cost;value=m;}
            }
        }
        // A short drag across the current tick continues into tomorrow.
        int delta=value-prev;
        if(delta>720)delta-=1440;
        if(delta< -720)delta+=1440;
        int next=lastMinute+delta;
        if(Math.Abs(next-anchorMinute)>1439)return;
        // Track the raw pointer so rounding never accumulates across moves.
        lastMinute=next;
        var range=DragRange(selectionMinute,anchorMinute,next);
        if(draft.Start==range.Start && draft.Duration==range.Duration)return;
        PreviewEvent(new ClockEvent{Start=range.Start,Duration=range.Duration});
    }
    void FinishSelection(Point p){
        if(!selecting)return;
        UpdateSelection(p);
        selecting=false;
        var item=draft;
        var matches=picked;
        picked=null;
        Capture=false;
        if(!extended && matches.Count>0){
            if(matches.Count==1)OpenPanel(0,matches[0]);
            else OpenPanel(0,null,matches);
        }else OpenPanel(0,item);
    }
    void CancelSelection(){
        selecting=false;picked=null;Capture=false;
        PreviewEvent(null);Fold(false);TrackPointer();
    }
    void ShowSelection(Bitmap b){
        var first=draft.Start;
        var last=first.AddMinutes(draft.Duration);
        string text=(first.Date>selectionMinute.Date?"Tomorrow  ":"")+first.ToString("h:mm tt",GlassPanel.English);
        if(last!=first)text+=" – "+last.ToString("h:mm tt",GlassPanel.English)+(first.Date<last.Date?" +1":"");
        using(var g=Graphics.FromImage(b))
        using(var f=new Font("Segoe UI",Math.Max(10,Math.Min(16,side/30)),FontStyle.Bold,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(Color.FromArgb(237,249,250,255)))
        using(var ink=new SolidBrush(Color.FromArgb(49,60,80)))
        using(var outline=new Pen(Color.FromArgb(220,255,152,157),1.5f))
        using(var shape=new GraphicsPath()){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float w=Math.Min(side-6,g.MeasureString(text,f).Width+38),h=f.Height+14,y=side*.49f,x=(side-w)/2;
            shape.AddArc(x,y,h,h,90,180);shape.AddArc(x+w-h,y,h,h,-90,180);shape.CloseFigure();
            g.FillPath(brush,shape);g.DrawPath(outline,shape);
            using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                g.DrawString(text,f,ink,new RectangleF(x,y,w,h),format);
        }
    }
}
