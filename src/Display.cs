using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Orbit {
    [Flags]
    enum AgentMode { Clock=0, Codex=1, Antigravity=2, Both=3 }

    sealed class Display : FrameworkElement {
        public AgentState Codex=new AgentState(false), Gravity=new AgentState(true);
        public bool FocusAg,Folded;
        public Point? Pointer;
        public bool Dual { get { return Mode==AgentMode.Both; } }
        public AgentState Current { get { return IsAntigravity?Gravity:Codex; } }
        Snapshot codexSnapshot,gravitySnapshot,combined;
        public Snapshot Data {
            get {
                if(!Dual) return Current.Data;
                if(codexSnapshot!=Codex.Data || gravitySnapshot!=Gravity.Data) {
                    codexSnapshot=Codex.Data;
                    gravitySnapshot=Gravity.Data;
                    combined=new Snapshot {
                        Connected=codexSnapshot.Connected || gravitySnapshot.Connected,
                        Jobs=codexSnapshot.Jobs.Concat(gravitySnapshot.Jobs)
                            .OrderByDescending(j=>j.Waiting).ThenByDescending(j=>j.Active)
                            .ThenByDescending(j=>j.Active?j.Start:j.End).ToArray()
                    };
                }
                return combined;
            }
        }
        static readonly ImageSource CodexLogo=LoadLogo("Codex.png");
        static readonly ImageSource AntigravityLogo=LoadLogo("Antigravity.png");
        static ImageSource LoadLogo(string name) {
            using(var stream=typeof(Display).Assembly.GetManifestResourceStream(name)) {
                if(stream==null) return null;
                var image=System.Windows.Media.Imaging.BitmapFrame.Create(stream,
                    System.Windows.Media.Imaging.BitmapCreateOptions.None,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                image.Freeze();
                return image;
            }
        }
        public AgentMode Mode;
        public const int FirstPage=-1;
        public bool ShowingClock { get { return IsClock || Page==-1; } }
        public const double FirstDot=120;
        public bool IsClock { get { return Mode==AgentMode.Clock; } }
        public bool IsAntigravity { get { return Mode==AgentMode.Antigravity || Dual && FocusAg; } }
        public string Agent { get { return IsClock?"时钟":Dual?"双星":Current.Name; } }
        public Quota Amount { get { return Current.Amount; } }
        public int Page, Tiles, Offset;
        public double Seconds;
        int LocalHour;
        public bool Refreshing { get { return Current.Refreshing; } }
        public string Hint="";
        static readonly string[] Accents={"#B7C8E6","#80EAD7","#FFC46A","#A7ED99","#FF837F"};
        static readonly string[] Light={"#FFFFFF","#FFFFFF","#FFE9AB","#FFFFFF","#FFB097"};
        static readonly string[] Mid={"#EDE7FA","#F7F1FF","#FFBF50","#E6FFF6","#FF6767"};
        static readonly string[] Edge={"#AAA8CB","#BAB8E0","#F08D26","#90CDCF","#CE344B"};
        static readonly string[] Sparks={"#FFB981","#80EFE6","#B59CFF","#FF98CE"};
        static readonly Dictionary<string,SolidColorBrush> palette=new Dictionary<string,SolidColorBrush>();
        static Color C(string s) { return (Color)ColorConverter.ConvertFromString(s); }
        static SolidColorBrush B(string s) {
            SolidColorBrush v;
            if(!palette.TryGetValue(s,out v)) {
                v=new SolidColorBrush(C(s)); v.Freeze(); palette[s]=v;
            }
            return v;
        }
        static LinearGradientBrush Linear(string a,string b,double degrees) {
            return new LinearGradientBrush(B(a).Color,B(b).Color,degrees);
        }
        static RadialGradientBrush Glow(string a,string b) {
            return new RadialGradientBrush(B(a).Color,B(b).Color);
        }
        static Pen Stroke(Brush brush,double size) {
            return new Pen(brush,size){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        }
        static readonly Typeface Regular=new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        static readonly Typeface Bold=new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        static readonly CultureInfo Locale=CultureInfo.GetCultureInfo("zh-CN");
        DrawingContext d;
        double t;
        const string White="#F8F8FF", Gray="#ACB5C8", Ink="#181627";
        void Box(Brush fill,double x,double y,double w,double h,double r,Pen pen=null) {
            d.DrawRoundedRectangle(fill,pen,new Rect(x,y,w,h),r,r);
        }
        void Oval(Brush fill,double x,double y,double rx,double ry) {
            d.DrawEllipse(fill,null,new Point(x,y),rx,ry);
        }
        void Dot(string color,double x,double y,double radius) { Oval(B(color),x,y,radius,radius); }
        void Line(Brush color,double size,double x,double y,double x2,double y2) {
            d.DrawLine(Stroke(color,size),new Point(x,y),new Point(x2,y2));
        }
        void Text(string value,double x,double y,double size,string color=White,bool bold=false,int align=0,double width=0) {
            var f=new FormattedText(value,Locale,FlowDirection.LeftToRight,bold?Bold:Regular,size,B(color),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if(width>0) { f.MaxTextWidth=width; f.MaxLineCount=1; f.Trimming=TextTrimming.CharacterEllipsis; }
            f.TextAlignment=align==0?TextAlignment.Center:align<0?TextAlignment.Left:TextAlignment.Right;
            if(width>0 && align==0) x-=width/2;
            d.DrawText(f,new Point(x,y-f.Height/2));
        }
        void Path(Brush brush,double w,params Point[] pts) {
            var geo=new StreamGeometry();
            using(var c=geo.Open()) {
                c.BeginFigure(pts[0],false,false);
                for(int i=1;i<pts.Length;i++) c.LineTo(pts[i],true,true);
            }
            d.DrawGeometry(null,Stroke(brush,w),geo);
        }
        void Smile(double x,double y,double w,double h,Brush color,double thickness) {
            var geo=new StreamGeometry();
            using(var c=geo.Open()) {
                c.BeginFigure(new Point(x-w,y),false,false);
                c.QuadraticBezierTo(new Point(x,y+h*2),new Point(x+w,y),true,true);
            }
            d.DrawGeometry(null,Stroke(color,thickness),geo);
        }
        void Spark(double x,double y,double size,string color) {
            d.PushTransform(new TranslateTransform(x,y));
            d.PushTransform(new ScaleTransform(size,size));
            d.DrawGeometry(B(color),null,Star);
            d.Pop(); d.Pop();
        }
        static readonly Geometry Star=Geometry.Parse("M0,-1 Q0.12,-0.13 0.85,0 Q0.12,0.13 0,1 Q-0.12,0.13 -0.85,0 Q-0.12,-0.13 0,-1Z");
#if ICON
        double pixel;
        public static DrawingVisual IconVisual(int size) {
            var visual=new DrawingVisual();
            using(var context=visual.RenderOpen()) {
                var display=new Display { d=context, t=1.82, pixel=164.0/size };
                display.Pet(Mood.Busy,82,82-3.1*Math.Sin(display.t*2.15),1);
            }
            return visual;
        }
#endif
        // The front and rear halves share one ellipse so that the orbit passes behind the sphere.
        void OrbitRing(double tilt,double phase,bool front,bool alternate) {
            d.PushTransform(new RotateTransform(tilt));
            double a=front ? 0 : Math.PI;
            var pts=new Point[61];
            double r=alternate ? 74 : 81;
            for(int i=0;i<pts.Length;i++) {
                double angle=a+i*Math.PI/60;
                pts[i]=new Point(Math.Cos(angle)*r,Math.Sin(angle)*19);
            }
            var grad=Linear(alternate?"#FFAE8E":"#67F7F1",alternate?"#FF81CB":"#9C86FF",0);
            grad.GradientStops.Add(new GradientStop(B(alternate?"#FFD3A0":"#6DBDFF").Color,0.49));
#if ICON
            Path(grad,Math.Max(alternate?2.1:2.8,pixel*0.95),pts);
#else
            d.PushOpacity(front ? 0.96 : 0.68);
            Path(grad,alternate?1.9:2.5,pts);
            d.Pop();
            if((Math.Sin(phase)>0)==front) {
                double x=r*Math.Cos(phase),y=19*Math.Sin(phase);
                string color=alternate?"#FFC294":"#93FFFF";
                Oval(Glow(color,"#00000000"),x,y,9,9);
                Dot(color,x,y,3.2);
            }
#endif
            d.Pop();
        }
        void Eye(double x,double y,double h,bool highlight) {
            Box(B(Ink),x-5.8,y-h/2,11.6,h,5.8);
            if(highlight && h>15) Dot("#FFF9FC",x-1.7,y-h/2+4.6,1.45);
        }
        double leanedAt,tilt,stretchDrag;
        public void Lean(Vector delta,double now) {
            leanedAt=now;
            tilt=Math.Max(-13,Math.Min(13,tilt*.55+delta.X*1.8));
            stretchDrag=Math.Max(-.09,Math.Min(.09,stretchDrag*.55+delta.Y*.01));
        }
        static double Bounce(double age) {
            if(age<0 || age>=1) return 0;
            double phase=age*2%1;
            return (age<.5?13:8)*4*phase*(1-phase);
        }
        void Satellites(int count,bool front) {
            for(int n=0;n<count;n++) {
                double a=t*1.85+n*2*Math.PI/count;
                if((Math.Sin(a)>0)!=front) continue;
                double x=76*Math.Cos(a),y=59*Math.Sin(a);
                string color=Sparks[n%Sparks.Length];
                Oval(Glow(color,"#00000000"),x,y,11,11);
                Oval(Linear("#FFFFFF",color,75),x,y,5.8,5.8);
                d.DrawEllipse(null,Stroke(B("#D4E9FF"),1),new Point(x,y),8.8,2.2);
            }
        }
        void NightCap() {
            d.PushTransform(new RotateTransform(-12));
            d.DrawGeometry(Linear("#8C94F7","#464591",65),Stroke(B("#ACAFFA"),1.5),
                Geometry.Parse("M-34,-39 Q-19,-86 17,-74 Q39,-70 46,-49 Q34,-59 27,-54 L33,-38 Z"));
            d.DrawGeometry(Linear("#FFFFFF","#CCCDF9",90),null,
                Geometry.Parse("M-37,-45 Q0,-58 36,-45 Q42,-38 35,-34 Q0,-45 -35,-34 Q-43,-37 -37,-45 Z"));
            Spark(-4,-62,5,"#FFF2AC");
            Dot("#F6F4FF",47,-47,8);
            d.Pop();
        }
        void Pet(Mood state,double x,double y,double scale,AgentState agent=null) {
            int i=(int)state;
            double s=Math.Sin(t*2.15), pulse=(s+1)/2;
            Vector gaze=new Vector();
            if(Pointer.HasValue && Page==0 && (!Dual || (Pointer.Value.X<150)==(x<150))) {
                gaze=Pointer.Value-new Point(x,y);
                gaze*=Math.Min(.16,8/Math.Max(1,gaze.Length));
            }
            double age=agent==null?60:Math.Max(0,Seconds-agent.ChangedAt);
            bool tired=agent!=null && agent.Exhausted;
            bool nearby=Pointer.HasValue && !IsClock && Page==0 &&
                (Pointer.Value-new Point(x,y)).Length<72*scale;
            double sleep=state!=Mood.Sleep?0:tired?1:nearby?0:Math.Min(1,Math.Max(0,(age-30)/2.6));
            double yawn=age>30 && age<32.6 && state==Mood.Sleep && !tired && !nearby
                ? Math.Sin(Math.PI*sleep) : 0;
            bool asleep=sleep>=1;
            double bob=state==Mood.Wait?Math.Abs(Math.Sin(t*3))*-5:s*3.1;
            bool celebrating=agent!=null && Seconds-agent.CompletedAt<1 && (state==Mood.Busy || state==Mood.Done);
            if(celebrating) bob-=Bounce(Seconds-agent.CompletedAt);
            if(tired) bob=20+s;
            else if(nearby && state==Mood.Sleep) bob-=5;
            double drag=Math.Exp(-Math.Max(0,Seconds-leanedAt)*8);
            d.PushTransform(new TranslateTransform(x,y+bob*scale));
            d.PushTransform(new ScaleTransform(scale,scale*(1+stretchDrag*drag)));
            d.PushTransform(new RotateTransform(tilt*drag));
            if(state==Mood.Error) d.PushTransform(new TranslateTransform(Math.Sin(t*39)*Math.Pow(Math.Max(0,Math.Cos(t*2)),12)*3,0));
            int satellites=agent==null?0:Math.Min(4,agent.Data.Running-1);
            if(satellites>0) Satellites(satellites,false);
            // Integrate a one-second acceleration ramp so the orbit phase stays continuous.
            double orbit=agent==null?t:age<1?.2*age+.4*age*age:age-.4;
            double angle=-21+Math.Sin(orbit*1.4)*7;
            double other=28+Math.Cos(orbit*1.5)*6;
            if(state==Mood.Busy) {
                OrbitRing(angle,orbit*2.7,false,false);
                OrbitRing(other,2-orbit*2.12,false,true);
            }
            double stretch=tired?.58:1-.095*sleep+.018*s;
            d.PushTransform(new ScaleTransform(1,stretch));
            var ball=new RadialGradientBrush {
                Center=new Point(.39,.31),GradientOrigin=new Point(.31,.19), RadiusX=.72,RadiusY=.72
            };
            ball.GradientStops.Add(new GradientStop(B(tired?"#E4E6E9":Light[i]).Color,0));
            ball.GradientStops.Add(new GradientStop(B(tired?"#ACB0BA":Mid[i]).Color,.65));
            ball.GradientStops.Add(new GradientStop(B(tired?"#686D79":Edge[i]).Color,.96));
            ball.GradientStops.Add(new GradientStop(B(tired?"#ACB0BA":Mid[i]).Color,1));
#if ICON
            d.DrawEllipse(ball,Stroke(B("#9695BD"),Math.Max(1,pixel*0.75)),new Point(),55,55);
#else
            Oval(ball,0,0,55,55);
#endif
            d.PushTransform(new RotateTransform(-32));
            Oval(Glow("#A8FFFFFF","#00FFFFFF"),0,-39,23,7);
            d.Pop();
            d.PushTransform(new RotateTransform((state==Mood.Wait?-11:state==Mood.Error?9:state==Mood.Sleep?-7:4)+s*3));
            d.PushTransform(new TranslateTransform((Math.Sin(t*1.23)*3+gaze.X)*(1-sleep)-5*sleep,12*sleep+gaze.Y*(1-sleep)));
            var blush=Glow(tired?"#55B0B0BA":state==Mood.Error?"#BEFFB791":"#A8FF91AB","#00FF9DAE");
            Oval(blush,-28,11,11,6); Oval(blush,28,11,11,6);
            double blink=1-Math.Pow(Math.Max(0,Math.Cos(t*1.62)),180);
            if(state==Mood.Busy && age<.75) blink=Math.Min(1,age/.38);
            blink*=1-sleep;
            if(asleep) {
                Smile(-17,0,7,2.3,B(Ink),3); Smile(17,0,7,2.3,B(Ink),3);
                Oval(B("#7A6378"),0,8,2.3,1.9+pulse);
            } else if(state==Mood.Done || celebrating) {
                Smile(-17,1,7,-7,B(Ink),5); Smile(17,1,7,-7,B(Ink),5);
                Smile(0,8,6,5,B(Ink),3);
            } else if(state==Mood.Error) {
                for(int k=-1;k<=1;k+=2) {
                    Line(B(Ink),4.7,k*17-5,-9,k*17+5,2);
                    Line(B(Ink),4.7,k*17-5,2,k*17+5,-9);
                }
                Smile(0,14,5,-3,B(Ink),2.7);
            } else {
                Eye(-17,-4,3+blink*21,true);
                if(state==Mood.Busy && age>.75 && Math.Sin(t*1.45)>.85)
                    Line(B(Ink),6,12,-6,23,-2);
                else Eye(17,-4,3+blink*21,true);
                if(yawn>0) Oval(B(Ink),0,10,2+4*yawn,2+7*yawn);
                else if(state==Mood.Wait) Oval(B(Ink),0,10,3.8,4.3);
                else Smile(0,8,4.1,2.6,B(Ink),2.5);
            }
            d.Pop(); d.Pop(); d.Pop();
            if(state==Mood.Busy) {
                OrbitRing(angle,orbit*2.7,true,false); OrbitRing(other,2-orbit*2.12,true,true);
            } else if(asleep) {
                Text("z",48,-36-s*2,15,"#D4DAFE",true);
                Text("Z",61,-50-s*3,20,"#93A2DF",true);
            } else if(state==Mood.Wait || state==Mood.Error) {
                Dot(Accents[i],49,-41,13+1.2*pulse);
                Text("!",49,-42,20,Ink,true);
            } else if(state==Mood.Done) {
                for(int n=0;n<16;n++) {
                    double a=n*2.4+t*.12, r=72+6*Math.Sin(n+t*3);
                    Spark(r*Math.Cos(a),r*.9*Math.Sin(a),3.6+1.8*Math.Sin(t*4+n),Sparks[n%4]);
                }
            }
            if(state==Mood.Busy && agent!=null && (LocalHour>=23 || LocalHour<6)) NightCap();
            if(satellites>0) Satellites(satellites,true);
            if(state==Mood.Error) d.Pop();
            d.Pop(); d.Pop(); d.Pop();
        }
        static string ColorOf(Meter m,int slot) {
            if(m==null || !m.Valid) return "#778094";
            return m.Left<=10?"#FF7774":m.Left<=30?"#FFC062":slot==0?"#71E8CE":"#BAAAFF";
        }
        void Progress(Meter meter,string color,double x,double y,double width,double height) {
            Box(B("#353B50"),x,y-height/2,width,height,height/2);
            if(meter.Valid && meter.Left>0)
                Box(B(color),x,y-height/2,width*meter.Left/100,height,height/2);
        }
        void Mini(Meter m,int index) {
            double x=Amount.Windows.Count==1?96:index==0?35:155;
            string color=ColorOf(m,index);
            int gap=m.Label.Length<=2?22:36;
            Text(m.Label,x,235,12,Gray,true,-1,gap-2);
            Progress(m,color,x+gap,235,75-gap,5);
            Text(m==null?"—":m.Percent,x+112,235,13,color,true,1);
        }
        sealed class Marquee {
            public double Start,Width;
            public string[] Titles=new string[0];
            public FormattedText[] Lines;
            public Snapshot Snapshot;
            public bool Compact;
            public double? PausedAt;
            public void Pause(bool pause,double now) {
                if(pause==PausedAt.HasValue) return;
                if(pause) PausedAt=now;
                else {
                    Start+=now-PausedAt.Value;
                    PausedAt=null;
                }
            }
        }
        readonly Marquee codexTitles=new Marquee(), gravityTitles=new Marquee();
        public void Hover(Point? p) {
            Pointer=p;
            bool home=p.HasValue && !IsClock && Page==0;
            codexTitles.Pause(home && (Dual?p.Value.X<150:!IsAntigravity),Seconds);
            gravityTitles.Pause(home && (Dual?p.Value.X>=150:IsAntigravity),Seconds);
        }
        void TaskTitle(AgentState agent,double center) {
            var data=agent.Data;
            var strip=agent.IsAg?gravityTitles:codexTitles;
            double width=Dual?106:218, y=Dual?195:209;
            double left=center-width/2;
            double now=strip.PausedAt??Seconds;
            if(strip.Snapshot!=data || strip.Compact!=Dual) {
                strip.Snapshot=data;
                var names=data.Jobs.Take(Math.Max(1,data.Running)).Select(j=>j.Name).ToArray();
                if(strip.Compact!=Dual || !strip.Titles.SequenceEqual(names)) {
                    strip.Compact=Dual;
                    strip.Titles=names;
                    strip.Start=now;
                    strip.Lines=names.Select(name=>new FormattedText(name,Locale,FlowDirection.LeftToRight,
                        Dual?Regular:Bold,Dual?12:13.5,B(White),VisualTreeHelper.GetDpi(this).PixelsPerDip)).ToArray();
                    strip.Width=strip.Lines.Sum(line=>line.Width+36);
                }
            }
            var first=strip.Lines[0];
            if(strip.Lines.Length==1 && first.Width<=width) {
                d.DrawText(first,new Point(center-first.Width/2,y-first.Height/2));
                return;
            }
            double shift=Math.Max(0,now-strip.Start-1)*(Dual?24:31);
            double x=left-shift%strip.Width;
            d.PushClip(new RectangleGeometry(new Rect(left,y-12,width,24)));
            for(int i=0;x<left+width;i=(i+1)%strip.Lines.Length) {
                var line=strip.Lines[i];
                if(x+line.Width>=left) d.DrawText(line,new Point(x,y-line.Height/2));
                x+=line.Width;
                Dot(Accents[(int)data.Face],x+18,y,2.1);
                x+=36;
            }
            d.Pop();
        }
        void Twin(AgentState agent,double x) {
            var data=agent.Data;
            Mood mood=data.Face;
            string accent=Accents[(int)mood];
            double left=x-53;
            if(Pointer.HasValue && (Pointer.Value.X>=150)==agent.IsAg)
                Box(B("#1318DADA"),x-58,39,116,211,14,Stroke(B("#527EE1D9"),1));
            d.DrawImage(agent.IsAg?AntigravityLogo:CodexLogo,new Rect(left,43,16,16));
            Text(agent.Name,left+21,51,13,White,true,-1);
            d.PushOpacity(.16);
            Oval(Glow(accent,"#00000000"),x,111,62,65);
            d.Pop();
            Spark(x-40,82,3.4,agent.IsAg?"#A4F9EF":"#D7B7FF");
            Spark(x+43,137,2.7,"#B9C6EE");
            Oval(Glow("#45A8AEF1","#00ABACED"),x,153,37,4);
            if(agent.IsAg) t+=1.45;
            Pet(mood,x,109,.67,agent);
            t=Seconds;
            string status=agent.Exhausted?"额度耗尽":data.Connected?Snapshot.Labels[(int)mood]:"连接中";
            if(data.Running>1) status+=" · "+data.Running;
            Text(status,x,173,15,accent,true);
            if(data.Jobs.Length>0) TaskTitle(agent,x);
            else Text("暂无任务",x,195,12,Gray);
            var q=agent.Amount;
            if(q==null || q.Windows.Count==0) {
                Text(agent.Refreshing?"刷新中…":"暂无额度",x,232,12,Gray);
                return;
            }
            int rows=Math.Min(2,q.Windows.Count);
            for(int i=0;i<rows;i++) {
                var m=q.Windows[i];
                double y=rows==1?231:221+19*i;
                string color=ColorOf(m,i);
                int gap=m.Label.Length<=2?22:29;
                Text(m.Label,left,y,11.5,Gray,true,-1,gap-2);
                Progress(m,color,left+gap,y,70-gap,4);
                Text(m.Percent,left+106,y,12,color,true,1);
            }
        }
        void Twins() {
            Line(B("#30334A"),1,150,52,150,240);
            Twin(Codex,89);
            Twin(Gravity,211);
        }
        void Dashboard(Mood mood) {
            int i=(int)mood;
            d.PushOpacity(.13);
            Oval(Glow(Accents[i],"#00000000"),150,124,117,95);
            d.Pop();
            for(int n=0;n<12;n++) {
                double x=n%2==0?48+(n*23)%42:253-(n*27)%42;
                double y=73+(n*31)%106;
                d.PushOpacity(.62+.25*Math.Sin(t*2+n));
                if(n%3==0) Spark(x,y,3+n%4,n%2==0?"#A19CE7":"#A0E7F1");
                else Dot("#B9C6EE",x,y,1.12);
                d.Pop();
            }
            bool showTask=Data.Connected && Data.Jobs.Length>0 && mood!=Mood.Sleep;
            Oval(Glow("#2CA8AEF1","#00ABACED"),150,showTask?169:185,52,5);
            Pet(mood,150,showTask ? 114 : 122,showTask ? .86 : .99,Current);
            string label=Current.Exhausted?"额度耗尽":Data.Connected?Snapshot.Labels[i]:"会话未连接";
            if(showTask) TaskTitle(Current,150);
            if(Data.Running>1) label+="  ·  "+Data.Running;
            Text(label,150,showTask?185:202,17,Accents[i],true);
            if(Amount==null || Amount.Windows.Count==0)
                Text(QuotaStatus,150,235,12,Gray);
            else for(int slot=0;slot<Math.Min(2,Amount.Windows.Count);slot++) Mini(Amount.Windows[slot],slot);
        }
        public int QuotaPage;
        static int LimitPages(AgentState agent) {
            return agent.Amount==null?1:Math.Max(1,(agent.Amount.Windows.Count+1)/2);
        }
        public int QuotaPages {
            get { return Dual?Math.Max(LimitPages(Codex),LimitPages(Gravity)):LimitPages(Current); }
        }
        int CardShift { get { return QuotaPages>1?0:9; } }
        void QuotaCard(AgentState agent,double y) {
            Box(B("#171B29"),35,y,230,80,14,Stroke(B("#2A3042"),1));
            d.DrawImage(agent.IsAg?AntigravityLogo:CodexLogo,new Rect(46,y+8,16,16));
            Text(agent.Name,68,y+16,13,White,true,-1);
            var q=agent.Amount;
            if(q==null || q.Windows.Count==0) {
                Text(agent.Refreshing?"正在刷新…":q==null?"查询失败 · F5 重试":q.Message,150,y+51,12,Gray,false,0,206);
                return;
            }
            string sync=agent.Refreshing?"刷新中":"同步 "+DateTimeOffset.FromUnixTimeSeconds(q.Time).LocalDateTime.ToString("HH:mm");
            Text(sync,255,y+16,12.5,"#C4CDE2",true,1);
            int start=Math.Min(QuotaPage,LimitPages(agent)-1)*2;
            int count=Math.Min(2,q.Windows.Count-start);
            for(int i=0;i<count;i++) {
                Meter m=q.Windows[start+i];
                double cy=y+(count==1?51:40+i*23);
                string color=ColorOf(m,i);
                int gap=m.Label.Length<=2?22:38;
                Text(m.Label,46,cy,11.5,White,true,-1,gap-2);
                Progress(m,color,46+gap,cy,87-gap,5);
                Text(m.Percent,171,cy,12.5,color,true,1);
                string reset="—";
                if(m.Valid && m.Reset>0) {
                    var local=DateTimeOffset.FromUnixTimeSeconds(m.Reset).LocalDateTime;
                    string date=local.Date==DateTime.Today?"今天":local.ToString("MM/dd");
                    reset=date+" "+local.ToString("HH:mm");
                }
                Text(reset,255,cy,13,"#EFF3FF",true,1);
            }
        }
        void Arc(double x,double y,double r,double start,double end,Brush color,double width) {
            if(end<=start) return;
            var pts=new Point[81];
            for(int i=0;i<=80;i++) {
                double a=(start+(end-start)*i/80)*Math.PI/180;
                pts[i]=new Point(x+r*Math.Cos(a),y+r*Math.Sin(a));
            }
            Path(color,width,pts);
        }
        string QuotaStatus {
            get {
                if(Refreshing) return "正在刷新…";
                if(Amount==null) return "额度查询失败 · F5 重试";
                if(Amount.Message!=null) return Amount.Message;
                return "账户同步  "+DateTimeOffset.FromUnixTimeSeconds(Amount.Time).LocalDateTime.ToString("HH:mm:ss");
            }
        }
        void Gauge(Meter m,int index) {
            double y=Amount.Windows.Count-QuotaPage*2==1?143:100+86*index;
            var color=ColorOf(m,index);
            Box(B("#171B29"),35,y-38,230,78,15,Stroke(B("#2A3042"),1));
            Arc(83,y+4,31,148,392,B("#373C52"),6);
            if(m!=null && m.Valid) Arc(83,y+4,31,148,148+2.44*m.Left,B(color),6);
            Text(m==null?"—":m.Percent,83,y+6,18,color,true);
            string period=m.Minutes==300?"5 小时":m.Minutes==10080?"本周":m.Minutes==1440?"每日":m.Label;
            string title=string.IsNullOrEmpty(m.Group)?period+"剩余":m.Group+" · "+period;
            Text(title,132,y-17,13.5,White,true,-1,126);
            Text(m==null?"暂无读数":m.Countdown,132,y+3,14,color,true,-1);
            if(m!=null && m.Reset>0 && m.Valid)
                Text(DateTimeOffset.FromUnixTimeSeconds(m.Reset).LocalDateTime.ToString("MM/dd  HH:mm")+" 重置",132,y+23,10.8,Gray,false,-1);
        }
        public int Count {
            get {
                if(Tiles!=0) return Tiles;
                return Data.Jobs.Length>2?4:Math.Max(1,Data.Jobs.Length);
            }
        }
        public int Pages { get { return Math.Max(1,(Data.Jobs.Length+Count-1)/Count); } }
        static string LimitDetail(AgentState source) {
            var q=source.Amount;
            string title=source.Name;
            if(q==null) return title+"\n"+(source.Refreshing?"正在刷新…":"查询失败 · F5 重试");
            if(!string.IsNullOrEmpty(q.Plan)) title+=" · "+q.Plan.ToUpperInvariant();
            if(q.Windows.Count==0) return title+"\n"+q.Message;
            return title+"\n"+string.Join("\n\n",q.Windows.Select(m=>{
                string name=string.IsNullOrEmpty(m.Group)?m.Label:m.Group+" · "+m.Label;
                string reset=m.Valid && m.Reset>0?DateTimeOffset.FromUnixTimeSeconds(m.Reset).LocalDateTime.ToString("MM/dd HH:mm")+" 重置   ·   ":"";
                return name+"   剩余 "+m.Percent+"\n"+reset+m.Countdown;
            }));
        }
        public string Detail(Point p) {
            if(IsClock || Page<0 || Folded) return null;
            if(Page==0) {
                var source=Dual?(p.X<150?Codex:Gravity):Current;
                if(p.Y>=216 && p.Y<=249) return LimitDetail(source);
                if(p.Y<(Dual?179:196) || p.Y>=216 || source.Data.Jobs.Length==0) return null;
                if(!Dual && source.Data.Face==Mood.Sleep) return null;
                var jobs=source.Data.Jobs.Take(Math.Max(1,source.Data.Running));
                return source.Name+"\n"+string.Join("\n\n",jobs.Select(j=>j.Label+"   "+Elapsed(j)+"\n"+j.Name));
            }
            if(p.Y>250) return Dual?"切换页面 · 时钟 / 双星 / 额度 / 任务":"切换页面 · 时钟 / 动态 / 额度 / 任务";
            if(Dual && Page==1 && p.Y>=60+CardShift && p.Y<=228+CardShift) {
                return LimitDetail(p.Y<145+CardShift?Codex:Gravity);
            }
            if(Page==1) return "点击返回星团 · F5 刷新额度";
            if(p.Y<62 || p.Y>228) return Pages>1 ? "滚轮翻页" : null;
            int index=Count==1 ? 0 : p.Y<145 ? 0 : 1;
            if(Count==4) index=index*2+(p.X<150 ? 0 : 1);
            index+=Count*Offset;
            if(index>=Data.Jobs.Length) return null;
            var job=Data.Jobs[index];
            return (Dual?(Gravity.Data.Jobs.Contains(job)?"Antigravity · ":"Codex · "):"")+job.Name+"\n"+job.Label+"  ·  "+Elapsed(job);
        }
        static string Elapsed(Job j) {
            long delta=Math.Max(0,(j.Active?Clock.Now:j.End)-j.Start);
            if(j.Start<=0) return "";
            return delta>=3600 ? (delta/3600)+"h "+(delta/60%60)+"m" : (delta/60)+"m "+(delta%60)+"s";
        }
        void Tasks() {
            int count=Count;
            Offset=Math.Min(Pages-1,Offset);
            if(!Data.Connected || Data.Jobs.Length==0) {
                Pet(Mood.Sleep,150,130,.8);
                Text(Data.Connected?"近 24 小时暂无任务":"正在连接 "+Agent,150,207,14,Gray,true);
                return;
            }
            for(int i=0;i<count;i++) {
                int k=i+Offset*count;
                double w=count==4?111:230,h=count==1?163:78;
                double x=35+(count==4?i%2*119:0),y=63+(count==4?i/2:i)*85;
                if(k>=Data.Jobs.Length) {
                    Box(B("#111522"),x,y,w,h,13,Stroke(B("#262A38"),1));
                    Text("空闲",x+w/2,y+h/2,12,"#697188");
                    continue;
                }
                Job j=Data.Jobs[k];
                string color=Accents[(int)j.Mood];
                var border=B((j.Waiting?"#DE":"#62")+color.Substring(1));
                Box(B("#18"+color.Substring(1)),x,y,w,h,13,Stroke(border,j.Waiting?1.8:1));
                if(Dual) {
                    var icon=Gravity.Data.Jobs.Contains(j)?AntigravityLogo:CodexLogo;
                    if(count==2) d.DrawImage(icon,new Rect(x+79,y+17,16,16));
                    else d.DrawImage(icon,new Rect(x+10,y+9,16,16));
                }
                if(count==1) {
                    Pet(j.Mood,150,y+49,.62);
                    Text(j.Name,150,y+102,14,White,true,0,208);
                    Text(j.Label+"   "+Elapsed(j),150,y+135,14,color,true);
                } else if(count==2) {
                    Pet(j.Mood,x+42,y+40,.42);
                    Text(j.Name,x+(Dual?101:79),y+25,13,White,true,-1,Dual?120:142);
                    Text(j.Label+"   "+Elapsed(j),x+79,y+52,12,color,true,-1);
                } else {
                    if(!Dual) Dot(color,x+14,y+17,3);
                    Text(j.Label,x+(Dual?31:24),y+16,11.5,color,true,-1);
                    Text(j.Name,x+10,y+39,12.5,White,true,-1,w-20);
                    Text(Elapsed(j),x+10,y+61,11,Gray,false,-1);
                }
            }
            Text(Pages==1?"最近 24 小时  ·  "+Data.Jobs.Length+" 个会话":"‹     "+(Offset+1)+" / "+Pages+"     ›",150,243,11.5,Gray);
        }
        void NightSky(DateTime now) {
            d.PushClip(new RectangleGeometry(new Rect(26,26,248,245),25,25));
            for(int i=0;i<62;i++) {
                double x=150+115*Math.Sin(i*43.78+t*.009);
                double y=150+114*Math.Sin(i*11.33+t*.014);
                if(y>114 && y<211 && x>57 && x<243) continue;
                double light=.5+.5*Math.Sin(t*(.7+i%5*.24)+i*21);
                d.PushOpacity(.18+.62*light);
                if(i%7==0) Spark(x,y,1.8+light*2.1,i%2==0?"#BEABFA":"#99EADB");
                else Dot("#D3E0FF",x,y,.55+.5*light);
                d.Pop();
            }
            double elapsed=now.TimeOfDay.TotalSeconds%3600;
            if(elapsed<6) {
                for(int i=0;i<5;i++) {
                    double progress=(elapsed-i*.89)/1.65;
                    if(progress<0 || progress>1) continue;
                    double x=294-302*progress,y=29+i*12+96*progress;
                    d.PushOpacity(Math.Sin(progress*Math.PI));
                    Line(Linear("#D7FAFF","#00A998FF",-18),2,x,y,x+87,y-28);
                    Oval(Glow("#ACB4FCFF","#00AB98FF"),x,y,13,13);
                    Spark(x,y,5,"#FFFFFF");
                    d.Pop();
                }
            }
            d.Pop();
        }
        void ClockFace(DateTime now) {
            Oval(Glow("#443F408B","#003B386D"),150,105,122,83);
            Oval(Glow("#25367F91","#00367F91"),162,204,108,64);
            NightSky(now);
            for(int i=0;i<60;i++) {
                double angle=i*Math.PI/30;
                double dx=Math.Sin(angle),dy=-Math.Cos(angle);
                bool major=i%5==0;
                double radius=major?103:107;
                Line(B(major?"#9FAACC":"#4A506B"),major?2:1.2,
                    150+radius*dx,150+radius*dy,150+110*dx,150+110*dy);
            }
            const string mint="#86EFDC";
            double seconds=now.Second+now.Millisecond/1000.0;
            double phase=seconds*Math.PI/30;
            Arc(150,150,115,-90,-90+seconds*6,Linear("#AB96FF",mint,0),1.6);
            double x=150+115*Math.Sin(phase),y=150-115*Math.Cos(phase);
            Oval(Glow("#AA79E9FF","#0079E9FF"),x,y,12,12);
            Oval(Linear("#FFFFFF",mint,75),x,y,5,5);
            d.PushTransform(new RotateTransform(-28,x,y));
            d.DrawEllipse(null,Stroke(B("#D2FFF9"),1),new Point(x,y),8,2.4);
            d.Pop();

            Spark(99,94,4,"#C1ADFF");
            Spark(203,104,3.5,mint);
            Spark(191,76,2.6,"#E3DAFF");
            Spark(113,74,2,"#98A4D5");
            Pet(now.Minute==0 && now.Second<6?Mood.Done:Mood.Sleep,150,87,.41);
            Text(now.ToString("HH"),102,145,59,White,true);
            Text(now.ToString("mm"),198,145,59,mint,true);
            Dot("#B6BADA",150,137,3.6);
            Dot("#B6BADA",150,156,3.6);
            Text(now.ToString("M 月 d 日   ·   ddd",Locale),150,199,15,"#CFD5EF",true);
            Spark(150,229,4.5,"#B4A6FF");
            Line(B("#505778"),1,122,229,139,229);
            Line(B("#505778"),1,161,229,178,229);
        }
        public void Paint(DrawingContext context) {
            d=context; t=Seconds; LocalHour=DateTime.Now.Hour;
            if(Folded) {
                Mood mood=IsClock?Mood.Sleep:Data.Face;
                if(Dual && (Gravity.Data.Face==Mood.Wait || Codex.Data.Face==Mood.Wait)) mood=Mood.Wait;
                else if(Dual && (Gravity.Data.Running+Codex.Data.Running)>0) mood=Mood.Busy;
                Box(B("#F0121524"),8,8,284,284,112,Stroke(B("#889AAED4"),6));
                var primary=Dual && Gravity.Data.Face==mood?Gravity:Current;
                Pet(mood,150,155,1.65,IsClock?null:primary);
                d=null;
                return;
            }
            for(int i=7;i>0;i--) Box(B("#09000000"),9-i,12-i,282+2*i,279+2*i,39+i);
            Box(Linear("#E8E4DC","#948E88",82),8,8,284,284,39,Stroke(B("#AEA9A2"),1));
            Box(Linear("#FFFCF5","#D3CCC2",67),9,7,282,281,38,Stroke(B("#FFFCF8"),1.2));
            Box(Linear("#888684","#FFFFFB",75),19,18,262,261,30);
            Box(Linear("#181C2A","#080910",83),21,21,258,255,28,Stroke(B("#34343B"),1.5));
            Box(Linear("#151824","#090B13",90),25,25,250,247,25,Stroke(B("#2B2D38"),.7));
            if(IsClock) {
                ClockFace(DateTime.Now);
                if(Hint!="") Text(Hint,150,229,12,White,true);
                d=null;
                return;
            }
            if(ShowingClock) {
                d.PushTransform(new TranslateTransform(15,7));
                d.PushTransform(new ScaleTransform(.9,.9));
                ClockFace(DateTime.Now);
                d.Pop();
                d.Pop();
            } else if(Dual && Page==0) Twins();
            else {
                Mood face=Data.Face;
                string title=Page==0 ? Agent : Page==1 ? "剩余额度" : "并行任务";
                string led=!Data.Connected?"#7E879D":face==Mood.Sleep?"#72E2BF":Accents[(int)face];
                if(Page==0) {
                    d.DrawImage(IsAntigravity?AntigravityLogo:CodexLogo,new Rect(36,34,18,18));
                    Text(title,60,42.5,13.2,White,true,-1);
                } else {
                    Oval(Glow(led,"#00000000"),44,43,7,7);
                    Dot(led,44,43,3.1);
                    Text(title,55,42.5,13.2,White,true,-1);
                }
                Text(DateTime.Now.ToString("HH:mm"),255,42.5,12.7,Gray,true,1);
                if(Page==0) Dashboard(face);
                else if(Page==1 && Dual) {
                    QuotaPage=Math.Min(QuotaPage,QuotaPages-1);
                    QuotaCard(Codex,61+CardShift);
                    QuotaCard(Gravity,147+CardShift);
                    if(QuotaPages>1) Text("‹    "+(QuotaPage+1)+" / "+QuotaPages+"    ›",150,242,11,Gray);
                } else if(Page==1) {
                    bool empty=Amount==null || Amount.Windows.Count==0;
                    if(!empty) {
                        QuotaPage=Math.Min(QuotaPage,QuotaPages-1);
                        int first=QuotaPage*2;
                        for(int i=first;i<Math.Min(first+2,Amount.Windows.Count);i++) Gauge(Amount.Windows[i],i-first);
                    }
                    string plan=Amount==null ? "" : Amount.Plan;
                    if(!Dual && !string.IsNullOrEmpty(plan)) Text(plan.ToUpperInvariant(),150,empty?112:43,11,Gray,true,0,68);
                    string footer=QuotaPages>1?"‹    "+(QuotaPage+1)+" / "+QuotaPages+"    ›":QuotaStatus;
                    Text(footer,150,empty?146:243,12,Gray);
                } else Tasks();
            }
            for(int n=FirstPage;n<3;n++) {
                double x=FirstDot+(n-FirstPage)*20;
                if(n==Page) Box(B("#E4E7FA"),x-6,260,12,4,2);
                else Dot("#565C72",x,262,2.1);
            }
            if(Hint!="") {
                Box(B("#F0262C3F"),42,208,216,38,12);
                Text(Hint,150,227,12.5,White,true,0,203);
            }
            d=null;
        }
        protected override void OnRender(DrawingContext context) {
            context.PushTransform(new ScaleTransform(ActualWidth/300,ActualHeight/300));
            Paint(context);
            context.Pop();
        }
    }
}
