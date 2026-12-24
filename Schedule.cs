using System;
using System.IO;
using System.Xml.Serialization;
using System.Collections.Generic;
using System.Linq;

public enum RepeatRule { Once, Daily, Weekdays, Weekly, Monthly, Yearly }
[Flags]
public enum WeekDays {
    None=0, Mon=1, Tue=2, Wed=4, Thu=8, Fri=16, Sat=32, Sun=64,
    Workweek=Mon|Tue|Wed|Thu|Fri, All=Workweek|Sat|Sun
}
public sealed class ClockEvent {
    public const int AtStart=-1, Silent=-2;
    public string Id=Guid.NewGuid().ToString("N");
    public string Title="", Notes="";
    public DateTime Start;
    public int Duration, Lead=15;
    public int Highlight=Ribbon.DefaultRed;
    public RepeatRule Repeat;
    // A missing selection preserves existing weekly events and follows
    // the start date until the user explicitly picks days.
    public WeekDays? WeeklyDays;
    public bool ShouldSerializeWeeklyDays(){return Repeat==RepeatRule.Weekly && WeeklyDays.HasValue;}
    public DateTime LastReminder, LastStart;

    public ClockEvent Copy(){return (ClockEvent)MemberwiseClone();}
    public static WeekDays DayBit(DayOfWeek day){
        return (WeekDays)(1<<(((int)day+6)%7));
    }
    public WeekDays DaysFor(DateTime start){
        switch(Repeat){
            case RepeatRule.Daily:return WeekDays.All;
            case RepeatRule.Weekdays:return WeekDays.Workweek;
            case RepeatRule.Weekly:return WeeklyDays??DayBit(start.DayOfWeek);
            default:return WeekDays.None;
        }
    }
    public bool FallsOn(DateTime day){
        var anchor=Start.Date;
        if(day<anchor)return false;
        switch(Repeat){
            case RepeatRule.Daily:
            case RepeatRule.Weekdays:
            case RepeatRule.Weekly:return (DaysFor(anchor)&DayBit(day.DayOfWeek))!=0;
            case RepeatRule.Monthly:
            case RepeatRule.Yearly:return (Repeat!=RepeatRule.Yearly || day.Month==anchor.Month) &&
                day.Day==Math.Min(anchor.Day,DateTime.DaysInMonth(day.Year,day.Month));
            default:return day==anchor;
        }
    }
    public IEnumerable<DateTime> Between(DateTime first,DateTime last){
        if(Repeat==RepeatRule.Once){
            if(Start>=first && Start<=last)yield return Start;
            yield break;
        }
        for(DateTime d=first.Date;d<=last.Date;d=d.AddDays(1)){
            var stamp=d+Start.TimeOfDay;
            if(stamp>=first && stamp<=last && FallsOn(d))yield return stamp;
        }
    }
    public DateTime Next(DateTime now){
        var from=now.AddMinutes(-Duration);
        if(Repeat==RepeatRule.Once)return Start;
        if(from<Start)from=Start;
        return Between(from,from.AddDays(367)).FirstOrDefault();
    }
}

sealed class Notice {
    public ClockEvent Item;
    public DateTime At;
    public bool Advance;
}

sealed class Schedule {
    readonly string file;
    static readonly XmlSerializer codec=new XmlSerializer(typeof(List<ClockEvent>));
    public List<ClockEvent> Items {get;private set;}=new List<ClockEvent>();
    public string Error;
    public static DateTime Minute(DateTime time){
        return new DateTime(time.Year,time.Month,time.Day,time.Hour,time.Minute,0);
    }
    public Schedule(string path){
        file=path;
        if(file==null || !File.Exists(file))return;
        try{
            using(var data=File.OpenRead(file))Items=(List<ClockEvent>)codec.Deserialize(data);
        }catch(Exception ex){
            Error="Could not read your events. The original file is untouched. "+ex.GetBaseException().Message;
        }
    }
    void Write(List<ClockEvent> list){
        if(Error!=null)throw new IOException(Error);
        if(file==null)return;
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp=file+".new";
        using(var data=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){
            codec.Serialize(data,list);data.Flush(true);
        }
        if(File.Exists(file))File.Replace(tmp,file,file+".bak");else File.Move(tmp,file);
    }
    public void Commit(ClockEvent item,bool delete){
        var list=Items.Where(e=>e.Id!=item.Id).ToList();
        if(!delete){
            if(item.Repeat==RepeatRule.Weekly && item.WeeklyDays==WeekDays.None)
                throw new InvalidOperationException("Select at least one day.");
            var old=Items.Find(e=>e.Id==item.Id);
            if(old==null || old.Start!=item.Start || old.Repeat!=item.Repeat)
                item.LastReminder=item.LastStart=default(DateTime);
            else{
                // The alarm may have fired while this copy was being edited.
                item.LastStart=old.LastStart;
                item.LastReminder=old.Lead==item.Lead?old.LastReminder:default(DateTime);
            }
            list.Add(item.Copy());
        }
        Write(list);
        Items=list;
    }
    public IEnumerable<ClockEvent> Upcoming(DateTime now,bool repeating){
        return Items.Where(e=>repeating?e.Repeat!=RepeatRule.Once:
                    e.Repeat==RepeatRule.Once && e.Start.AddMinutes(e.Duration)>=now)
            .OrderBy(e=>e.Next(now));
    }
    public void Paint(Ribbon ring,DateTime now,ClockEvent draft,bool selecting){
        ring.ClearCalendar();
        foreach(var e in Items){
            if(draft!=null && draft.Id==e.Id)continue;
            foreach(var start in e.Between(now.AddMinutes(1-e.Duration),now.AddMinutes(1380))){
                int first=(int)(start-now).TotalMinutes;
                int last=first+e.Duration;
                ring.Mark(Math.Max(0,first),last,1,false,e.Highlight);
            }
        }
        if(draft!=null){
            int a=(int)(draft.Start-now).TotalMinutes;
            // A drag just before the tick may round up onto the next turn.
            if(selecting && a>=1440)a-=1440;
            if(a<1440 && a+draft.Duration>=0){
                ring.Mark(Math.Max(0,a),a+draft.Duration,1,true,draft.Highlight);
                if(a+draft.Duration>=1440)ring.Mark(a-1440,a+draft.Duration-1440,1,true,draft.Highlight);
            }
        }
    }
    // Keep the date of the visible occurrence for hover. Editing still opens
    // the original series, whose start may have been many months ago.
    public List<(ClockEvent Item,DateTime At)> Pick(DateTime now,int minute){
        var list=new List<(ClockEvent Item,DateTime At)>();
        if(minute>1380)return list;
        foreach(var e in Items){
            foreach(var stamp in e.Between(now.AddMinutes(1-e.Duration),now.AddMinutes(1380))){
                int m=(int)(stamp-now).TotalMinutes;
                if(minute>=m-4 && minute<=m+e.Duration+4){ list.Add((e,stamp));break; }
            }
        }
        return list;
    }
    const int GraceMinutes=5;
    public static DateTime StartingPoint(DateTime now,bool recovering){
        // Due's lower bound is exclusive. A fresh manual launch only
        // includes this minute, recovery also covers the prior five.
        return Minute(now).AddMinutes(-1-(recovering?GraceMinutes:0));
    }
    public List<Notice> Due(DateTime previous,DateTime now,Action<List<Notice>> display=null){
        var result=new List<Notice>();
        if(previous>=now)return result;
        var earliest=StartingPoint(now,true);
        if(previous<earliest)previous=earliest;
        foreach(var e in Items){
            if(e.Lead==ClockEvent.Silent)continue;
            for(int pass=0;pass<2;pass++){
                int lead=pass==0?e.Lead:0;
                if(pass==0 && lead<=0)continue;
                foreach(var stamp in e.Between(previous.AddMinutes(1+lead),now.AddMinutes(lead))){
                    if(lead>0){
                        if(stamp<=now || e.LastReminder>=stamp)continue;
                    }else{
                        if(e.LastStart>=stamp)continue;
                    }
                    result.Add(new Notice{Item=e,At=stamp,Advance=lead>0});
                }
            }
        }
        // A crash or exception before the popup appears leaves it eligible
        // for recovery. Keep advance and start acknowledgements independent.
        if(result.Count>0){
            display?.Invoke(result);
            foreach(var alert in result){
                if(alert.Advance)alert.Item.LastReminder=alert.At;
                else alert.Item.LastStart=alert.At;
            }
            Write(Items);
        }
        return result;
    }
}
