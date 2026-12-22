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
        public bool DualBusy {
            get {
                return Pointer.HasValue || Codex.Data.Face!=Mood.Sleep || Gravity.Data.Face!=Mood.Sleep ||
                    Seconds-Codex.CompletedAt<1 || Seconds-Gravity.CompletedAt<1 ||
                    codexTitles.Scrolling || gravityTitles.Scrolling || Seconds-leanedAt<1;
            }
        }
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
        public string Skin="planet";
        public bool Poster { get { return string.Equals(Skin,"poster",StringComparison.OrdinalIgnoreCase); } }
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
        bool Night { get { return LocalHour>=23 || LocalHour<6; } }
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
        static readonly Typeface Heavy=new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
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
            }
            bool night=Night;
            if(night) NightCap();
            if(asleep) {
                Text("z",night?53:48,-36-s*2,15,"#D4DAFE",true);
                Text("Z",night?67:61,-50-s*3,20,"#93A2DF",true);
            } else if(state==Mood.Wait || state==Mood.Error) {
                double badgeX=night?61:49;
                Dot(Accents[i],badgeX,-41,13+1.2*pulse);
                Text("!",badgeX,-42,20,Ink,true);
            } else if(state==Mood.Done) {
                for(int n=0;n<16;n++) {
                    double a=n*2.4+t*.12, r=72+6*Math.Sin(n+t*3);
                    Spark(r*Math.Cos(a),r*.9*Math.Sin(a),3.6+1.8*Math.Sin(t*4+n),Sparks[n%4]);
                }
            }
            if(satellites>0) Satellites(satellites,true);
            if(state==Mood.Error) d.Pop();
            d.Pop(); d.Pop(); d.Pop();
        }
        string ColorOf(Meter m,int slot) {
            if(m==null || !m.Valid) return "#778094";
            if(Poster) return m.Left<=10?"#F26D4B":m.Left<=30?"#F59B38":slot==0?"#97E85B":"#E06FE8";
            return m.Left<=10?"#FF7774":m.Left<=30?"#FFC062":slot==0?"#71E8CE":"#BAAAFF";
        }
        Brush BarFill(Meter m,int slot) {
            if(m==null || !m.Valid) return B("#778094");
            if(Poster) {
                if(m.Left<=10) return Linear("#E85A3A","#FF8A6B",0);
                if(m.Left<=30) return Linear("#E88B28","#FFC163",0);
                return slot==0?Linear("#7EDB46","#B6F582",0):Linear("#C85CD6","#EC94F2",0);
            }
            if(m.Left<=10) return Linear("#FF5E6B","#FF9A8B",0);
            if(m.Left<=30) return Linear("#FF9F45","#FFD479",0);
            return slot==0?Linear("#56DEC5","#9EF8E8",0):Linear("#9888FF","#D3C5FF",0);
        }
        void Progress(Meter meter,string color,double x,double y,double width,double height,int slot=0) {
            Box(B(Poster?"#252722":"#262C3F"),x,y-height/2,width,height,height/2);
            if(meter!=null && meter.Left>0) {
                double fill=Math.Max(height,width*meter.Left/100);
                Box(BarFill(meter,slot),x,y-height/2,Math.Min(width,fill),height,height/2);
            }
        }
        void Mini(Meter m,int index) {
            double x=Amount.Windows.Count==1?96:index==0?35:155;
            string color=ColorOf(m,index);
            int gap=m.Label.Length<=2?22:36;
            Text(m.Label,x,235,12,Gray,true,-1,gap-2);
            Progress(m,color,x+gap,235,75-gap,5,index);
            Text(m==null?"—":m.Percent,x+112,235,13,color,true,1);
        }
        sealed class Marquee {
            public double Start,Width;
            public string[] Titles=new string[0];
            public FormattedText[] Lines;
            public Snapshot Snapshot;
            public bool Compact,Scrolling;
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
            bool onCodex=Poster?p.HasValue && p.Value.Y<144:p.HasValue && p.Value.X<150;
            codexTitles.Pause(home && (Dual?onCodex:!IsAntigravity),Seconds);
            gravityTitles.Pause(home && (Dual?!onCodex:IsAntigravity),Seconds);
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
                strip.Scrolling=false;
                d.DrawText(first,new Point(center-first.Width/2,y-first.Height/2));
                return;
            }
            strip.Scrolling=true;
            double shift=Math.Max(0,now-strip.Start-1)*(Dual?24:31);
            double x=left-shift%strip.Width;
            var mask=new LinearGradientBrush {
                MappingMode=BrushMappingMode.Absolute,
                StartPoint=new Point(left,0), EndPoint=new Point(left+width,0)
            };
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(0,255,255,255),0));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(255,255,255,255),0.09));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(255,255,255,255),0.91));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(0,255,255,255),1));
            d.PushClip(new RectangleGeometry(new Rect(left,y-12,width,24)));
            d.PushOpacityMask(mask);
            for(int i=0;x<left+width;i=(i+1)%strip.Lines.Length) {
                var line=strip.Lines[i];
                if(x+line.Width>=left) d.DrawText(line,new Point(x,y-line.Height/2));
                x+=line.Width;
                Dot(Accents[(int)data.Face],x+18,y,2.1);
                x+=36;
            }
            d.Pop();
            d.Pop();
        }
        void Twin(AgentState agent,double x) {
            var data=agent.Data;
            Mood mood=data.Face;
            string accent=Accents[(int)mood];
            double left=x-53;
            if(Pointer.HasValue && (Pointer.Value.X>=150)==agent.IsAg)
                Box(Linear("#1825344E","#0D18263B",90),x-58,39,116,211,14,Stroke(Linear("#588BE8E2","#2A6E82B4",90),1));
            d.DrawImage(agent.IsAg?AntigravityLogo:CodexLogo,new Rect(left,43,16,16));
            Text(agent.Name,left+21,51,13,White,true,-1);
            d.PushOpacity(.16);
            Oval(Glow(accent,"#00000000"),x,111,62,65);
            d.Pop();
            Spark(x-40,82,3.4,agent.IsAg?"#A4F9EF":"#D7B7FF");
            Spark(x+43,137,2.7,"#B9C6EE");
            Oval(Glow("#45A8AEF1","#00ABACED"),x,153,37,4);
            if(agent.IsAg) t+=1.45;
            Pet(mood,x,Night?114:109,Night ? .62 : .67,agent);
            t=Seconds;
            string status=agent.Exhausted?"额度耗尽":data.Connected?Snapshot.Labels[(int)mood]:"连接中";
            if(data.Running>1) status+=" · "+data.Running;
            Text(status,x,173,15,accent,true);
            if(data.Jobs.Length>0) TaskTitle(agent,x);
            else { (agent.IsAg?gravityTitles:codexTitles).Scrolling=false; Text("暂无任务",x,195,12,Gray); }
            var q=agent.Amount;
            if(q==null || q.Windows.Count==0) {
                Text(QuotaStatus(agent),x,232,12,Gray,true,0,114);
                return;
            }
            int rows=Math.Min(2,q.Windows.Count);
            for(int i=0;i<rows;i++) {
                var m=q.Windows[i];
                double y=rows==1?231:221+19*i;
                string color=ColorOf(m,i);
                int gap=m.Label.Length<=2?22:29;
                Text(m.Label,left,y,11.5,Gray,true,-1,gap-2);
                Progress(m,color,left+gap,y,70-gap,4.4,i);
                Text(m.Percent,left+106,y,12,color,true,1);
            }
        }
        void PosterInfo(AgentState agent,out string line1,out string line2,out string zh,out string accent,out string line2Color,out int starMode) {
            var data=agent.Data;
            Mood mood=data.Face;
            Job top=data.Jobs.Length>0?data.Jobs[0]:null;
            starMode=0;
            if(!data.Connected) {
                line1="stand"; line2="by."; zh="连接中"; accent="#AEB8C9"; line2Color="#AEB8C9"; return;
            }
            if(mood==Mood.Wait && top!=null && top.Asking) {
                line1="over"; line2="to you."; zh="等你回答"; accent="#E082FF"; line2Color="#E082FF"; return;
            }
            if(mood==Mood.Wait) {
                line1="your"; line2="turn."; zh="等你批准"; accent="#FFA73B"; line2Color="#FFA73B"; return;
            }
            if(mood==Mood.Error || (mood==Mood.Sleep && top!=null && top.RecentInterrupted)) {
                line1="check"; line2="in."; zh=mood==Mood.Error?"出错了":"已中断"; accent="#FF7452"; line2Color="#FF7452"; return;
            }
            if(mood==Mood.Done) {
                line1="all"; line2="set."; zh="已完成"; accent="#9EF060"; line2Color="#9EF060"; starMode=2; return;
            }
            if(mood==Mood.Busy && top!=null && top.Stale) {
                line1="still"; line2="there?"; zh="无新进展"; accent="#F0D890"; line2Color="#F0D890"; return;
            }
            if(mood==Mood.Busy) {
                line1="on"; line2="it."; zh="工作中"; accent="#EC7EF5"; line2Color="#F7F2E6"; starMode=1; return;
            }
            if(agent.Exhausted) {
                line1="out of"; line2="fuel."; zh="额度耗尽"; accent="#FF8A75"; line2Color="#FF8A75"; return;
            }
            line1="stand"; line2="by."; zh="空闲中"; accent="#A9BDD8"; line2Color="#A9BDD8";
        }
        static string PosterDuration(AgentState agent,out string prefix,out string suffix) {
            prefix=""; suffix="";
            var data=agent.Data;
            if(!data.Connected) { suffix="连接中"; return ""; }
            Job top=data.Jobs.Length>0?data.Jobs[0]:null;
            if(top==null) return "";
            long sec=top.Start>0?Math.Max(0,(top.Active?Clock.Now:top.End)-top.Start):0;
            string dur=sec>=3600?(sec/3600)+"h "+(sec/60%60)+"m":sec>=60?(sec/60)+"m":"<1m";
            if(top.Active) { suffix=" so far"; return dur; }
            if(data.Face==Mood.Done) { prefix="took "; return dur; }
            if(data.Face==Mood.Error || top.RecentInterrupted) { suffix=" ago"; return dur; }
            return "";
        }
        void PosterStar(double cx,double cy,double r,string color,bool spin,bool pulse) {
            d.PushTransform(new TranslateTransform(cx,cy));
            if(spin) d.PushTransform(new RotateTransform(t*32));
            else if(pulse) {
                double sc=1+0.055*Math.Sin(t*2.8);
                d.PushTransform(new ScaleTransform(sc,sc));
            }
            var pen=Stroke(B(color),r*0.42);
            for(int i=0;i<4;i++) {
                double a=i*Math.PI/4;
                double dx=r*Math.Cos(a), dy=r*Math.Sin(a);
                d.DrawLine(pen,new Point(-dx,-dy),new Point(dx,dy));
            }
            if(spin || pulse) d.Pop();
            d.Pop();
        }
        void PosterQuotaBadge(AgentState agent,double rightX,double y,double size=13) {
            var q=agent.Amount;
            if(q==null || q.Windows.Count==0) {
                Text(QuotaStatus(agent),rightX,y,12,"#C8C4BA",true,1);
                return;
            }
            int rows=Math.Min(2,q.Windows.Count);
            double x=rightX;
            for(int i=rows-1;i>=0;i--) {
                var m=q.Windows[i];
                string c=ColorOf(m,i);
                var pText=new FormattedText(m.Percent,Locale,FlowDirection.LeftToRight,Bold,size,B(c),
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                x-=pText.Width;
                d.DrawText(pText,new Point(x,y-pText.Height/2));
                var lText=new FormattedText(m.Label,Locale,FlowDirection.LeftToRight,Bold,size-1,B("#D8D4CA"),
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                x-=lText.Width+2.5;
                d.DrawText(lText,new Point(x,y-lText.Height/2));
                if(i>0) x-=8;
            }
        }
        void PosterTaskLine(AgentState agent,double left,double y,double width,string accent,double fontSize) {
            var data=agent.Data;
            var strip=agent.IsAg?gravityTitles:codexTitles;
            if(data.Jobs.Length==0) {
                strip.Scrolling=false;
                Text("暂无任务",left,y,fontSize,"#9F9C92",true,-1);
                return;
            }
            double now=strip.PausedAt??Seconds;
            if(strip.Snapshot!=data || strip.Compact!=Dual) {
                strip.Snapshot=data;
                var names=data.Jobs.Take(Math.Max(1,data.Running)).Select(j=>j.Name).ToArray();
                if(strip.Compact!=Dual || !strip.Titles.SequenceEqual(names)) {
                    strip.Compact=Dual;
                    strip.Titles=names;
                    strip.Start=now;
                    strip.Lines=names.Select(name=>new FormattedText(name,Locale,FlowDirection.LeftToRight,
                        Bold,fontSize,B("#F2ECE0"),VisualTreeHelper.GetDpi(this).PixelsPerDip)).ToArray();
                    strip.Width=strip.Lines.Sum(line=>line.Width+32);
                }
            }
            double blink=0.3+0.7*(Math.Sin(t*4.2)>-0.25?1:0);
            var first=strip.Lines[0];
            if(strip.Lines.Length==1 && first.Width<=width-6) {
                strip.Scrolling=false;
                d.DrawText(first,new Point(left,y-first.Height/2));
                d.PushOpacity(blink);
                Box(B(accent),left+first.Width+3.5,y-fontSize*0.52,2.4,fontSize*1.04,1);
                d.Pop();
                return;
            }
            strip.Scrolling=true;
            double textW=width-8;
            double shift=Math.Max(0,now-strip.Start-1)*26;
            double x=left-shift%strip.Width;
            var mask=new LinearGradientBrush {
                MappingMode=BrushMappingMode.Absolute,
                StartPoint=new Point(left,0), EndPoint=new Point(left+textW,0)
            };
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(0,255,255,255),0));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(255,255,255,255),0.05));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(255,255,255,255),0.93));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(0,255,255,255),1));
            d.PushClip(new RectangleGeometry(new Rect(left,y-11,textW,22)));
            d.PushOpacityMask(mask);
            for(int i=0;x<left+textW;i=(i+1)%strip.Lines.Length) {
                var line=strip.Lines[i];
                if(x+line.Width>=left) d.DrawText(line,new Point(x,y-line.Height/2));
                x+=line.Width;
                Dot(accent,x+16,y,2);
                x+=32;
            }
            d.Pop();
            d.Pop();
            d.PushOpacity(blink);
            Box(B(accent),left+textW+3.5,y-fontSize*0.52,2.4,fontSize*1.04,1);
            d.Pop();
        }
        void PosterText(string value,double x,double y,double size,string color) {
            var f=new FormattedText(value,Locale,FlowDirection.LeftToRight,Heavy,size,B(color),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            d.DrawText(f,new Point(x,y-f.Height/2));
        }
        void PosterSingle(AgentState agent) {
            string line1,line2,zh,accent,line2Color;
            int starMode;
            PosterInfo(agent,out line1,out line2,out zh,out accent,out line2Color,out starMode);
            d.DrawImage(agent.IsAg?AntigravityLogo:CodexLogo,new Rect(35,36,18,18));
            string pre,suf;
            string dur=PosterDuration(agent,out pre,out suf);
            string head=zh;
            if(!string.IsNullOrEmpty(dur)) head+=" · "+dur;
            if(agent.Data.Running>1) head+=" ×"+agent.Data.Running;
            Text(head,57,45,13.8,accent,true,-1,100);
            PosterQuotaBadge(agent,265,45,13);
            double s1=line1.Length>=5?49:56;
            double s2=line2.Length>=6?44:56;
            PosterText(line1,37,106,s1,"#F7F2E6");
            PosterText(line2,37,162,s2,line2Color);
            if(starMode==1) PosterStar(218,162,22,accent,true,false);
            else if(starMode==2) PosterStar(218,104,20,accent,false,true);
            PosterTaskLine(agent,37,225,226,accent,15);
        }
        void PosterRow(AgentState agent,double topY) {
            string line1,line2,zh,accent,line2Color;
            int starMode;
            PosterInfo(agent,out line1,out line2,out zh,out accent,out line2Color,out starMode);
            bool hovered=Pointer.HasValue && ((Pointer.Value.Y>=143)==agent.IsAg) && Pointer.Value.Y>=30 && Pointer.Value.Y<=254;
            Box(Linear(hovered?"#272A25":"#20221E",hovered?"#1F221D":"#191B18",90),29,topY,242,107,14,
                Stroke(Linear(hovered?"#6C7266":"#42463E",hovered?"#4B4F46":"#2E312B",90),hovered?1.3:1));
            d.DrawImage(agent.IsAg?AntigravityLogo:CodexLogo,new Rect(37,topY+9,16,16));
            string nameLabel=agent.IsAg?"Antigravity":"Codex";
            if(agent.Data.Running>1) nameLabel+=" · "+agent.Data.Running;
            Text(nameLabel,57,topY+17,13.5,"#F7F2E6",true,-1,94);
            PosterQuotaBadge(agent,263,topY+17,12.8);
            string full=line1+" "+line2;
            double fsize=full.Length>=11?29:35;
            double gap=fsize*0.25;
            var f1=new FormattedText(line1,Locale,FlowDirection.LeftToRight,Heavy,fsize,B("#F7F2E6"),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var f2=new FormattedText(line2,Locale,FlowDirection.LeftToRight,Heavy,fsize,B(line2Color),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            d.DrawText(f1,new Point(38,topY+54-f1.Height/2));
            d.DrawText(f2,new Point(38+f1.Width+gap,topY+54-f2.Height/2));
            if(starMode>0) PosterStar(246,topY+54,14,accent,starMode==1,starMode==2);
            else Text(zh,263,topY+56,13.5,accent,true,1);
            string pre,suf;
            string dur=PosterDuration(agent,out pre,out suf);
            double taskW=string.IsNullOrEmpty(dur)?224:184;
            PosterTaskLine(agent,38,topY+90,taskW,accent,14);
            if(!string.IsNullOrEmpty(dur)) Text(dur,263,topY+90,12.5,"#CFCBC0",true,1);
        }
        void PosterDual() {
            PosterRow(Codex,31);
            PosterRow(Gravity,144);
        }
        void PosterClock(DateTime now) {
            for(int i=0;i<60;i++) {
                double angle=i*Math.PI/30;
                double dx=Math.Sin(angle),dy=-Math.Cos(angle);
                bool major=i%5==0;
                double radius=major?102:106;
                Line(B(major?"#75786E":"#2E302A"),major?2:1.2,
                    150+radius*dx,150+radius*dy,150+109*dx,150+109*dy);
            }
            double seconds=now.Second+now.Millisecond/1000.0;
            double phase=seconds*Math.PI/30;
            Arc(150,150,114,-90,-90+seconds*6,Linear("#EC7EF5","#9EF060",0),2.2);
            Dot("#9EF060",150+114*Math.Sin(phase),150-114*Math.Cos(phase),4);
            var hh=new FormattedText(now.ToString("HH"),Locale,FlowDirection.LeftToRight,Heavy,62,B("#F7F2E6"),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var mm=new FormattedText(now.ToString("mm"),Locale,FlowDirection.LeftToRight,Heavy,62,B("#9EF060"),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            d.DrawText(hh,new Point(100-hh.Width/2,138-hh.Height/2));
            d.DrawText(mm,new Point(200-mm.Width/2,138-mm.Height/2));
            Dot("#7A7D73",150,130,3.8);
            Dot("#7A7D73",150,150,3.8);
            Text(now.ToString("M 月 d 日  ·  ddd",Locale),150,198,16,"#D4D0C5",true);
            if(now.Minute==0 && now.Second<6) PosterStar(150,80,13,"#9EF060",true,false);
        }
        void Twins() {
            var divider=new LinearGradientBrush {
                MappingMode=BrushMappingMode.Absolute,
                StartPoint=new Point(150,48), EndPoint=new Point(150,244)
            };
            divider.GradientStops.Add(new GradientStop(C("#003A4260"),0));
            divider.GradientStops.Add(new GradientStop(C("#90454E70"),0.2));
            divider.GradientStops.Add(new GradientStop(C("#90454E70"),0.8));
            divider.GradientStops.Add(new GradientStop(C("#003A4260"),1));
            Line(divider,1,150,48,150,244);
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
                Text(QuotaStatus(Current),150,235,12,Gray);
            else for(int slot=0;slot<Math.Min(2,Amount.Windows.Count);slot++) Mini(Amount.Windows[slot],slot);
        }
        public int AgQuotaGroup;
        static List<List<Meter>> QuotaGroups(AgentState agent) {
            var list=new List<List<Meter>>();
            var q=agent.Amount;
            if(q==null || q.Windows.Count==0) return list;
            if(!agent.IsAg) {
                for(int i=0;i<q.Windows.Count;i+=2)
                    list.Add(q.Windows.Skip(i).Take(2).ToList());
                return list;
            }
            var seen=new Dictionary<string,List<Meter>>(StringComparer.OrdinalIgnoreCase);
            foreach(var m in q.Windows) {
                string key=m.Group ?? "";
                List<Meter> bucket;
                if(!seen.TryGetValue(key,out bucket)) {
                    bucket=new List<Meter>();
                    seen[key]=bucket;
                    list.Add(bucket);
                }
                if(bucket.Count<2) bucket.Add(m);
            }
            return list;
        }
        List<Meter> ActiveWindows(AgentState agent) {
            var groups=QuotaGroups(agent);
            if(groups.Count==0) return new List<Meter>();
            int index=agent.IsAg?((AgQuotaGroup%groups.Count)+groups.Count)%groups.Count:0;
            return groups[index];
        }
        public bool CycleQuotaGroup(AgentState agent) {
            var groups=QuotaGroups(agent);
            if(groups.Count<=1) return false;
            AgQuotaGroup=(AgQuotaGroup+1)%groups.Count;
            return true;
        }
        public bool OnQuotaCard(Point p) {
            if(IsClock || Folded || Page!=1) return false;
            if(Dual) return new Rect(35,70,230,80).Contains(p) || new Rect(35,156,230,80).Contains(p);
            return p.X>=35 && p.X<=265 && p.Y>=58 && p.Y<=232;
        }
        public bool ToggleQuotaAt(Point p) {
            if(IsClock || Folded || Page!=1) return false;
            if(Dual) {
                if(!new Rect(35,156,230,80).Contains(p)) return false;
                return CycleQuotaGroup(Gravity);
            }
            if(!IsAntigravity || p.Y<58 || p.Y>232) return false;
            return CycleQuotaGroup(Gravity);
        }
        static string ShortGroup(string group) {
            if(string.IsNullOrWhiteSpace(group)) return "";
            if(group.IndexOf("Claude",StringComparison.OrdinalIgnoreCase)>=0 &&
               group.IndexOf("GPT",StringComparison.OrdinalIgnoreCase)>=0) return "Claude/GPT";
            return System.Text.RegularExpressions.Regex.Replace(group,@"\s+models$","",System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        }
        void QuotaCard(AgentState agent,double y) {
            var groups=QuotaGroups(agent);
            var windows=ActiveWindows(agent);
            bool toggleable=agent.IsAg && groups.Count>1;
            bool hovered=toggleable && Pointer.HasValue && new Rect(35,y,230,80).Contains(Pointer.Value);
            var fill=Poster?(hovered?Linear("#282B26","#1F221E",90):Linear("#21231F","#1A1C19",90))
                :(hovered?Linear("#222940","#171D2F",90):Linear("#1C2134","#141826",90));
            var border=Poster?(hovered?Stroke(B("#73796C"),1.3):Stroke(Linear("#454940","#30332D",90),1))
                :(hovered?Stroke(Linear("#5E96F0E8","#346E88B8",90),1.2):Stroke(Linear("#39425E","#242A3E",90),1));
            Box(fill,35,y,230,80,14,border);
            d.DrawImage(agent.IsAg?AntigravityLogo:CodexLogo,new Rect(46,y+8,16,16));
            string heading=agent.Name;
            if(windows.Count>0 && toggleable) {
                string grp=ShortGroup(windows[0].Group);
                if(!string.IsNullOrEmpty(grp)) heading+=" · "+grp;
            }
            Text(heading,68,y+16,heading.Length>18?12:13.5,Poster?"#F7F2E6":White,true,-1,132);
            if(windows.Count==0) {
                Text(QuotaStatus(agent),150,y+51,13,Poster?"#C8C4BA":Gray,true,0,206);
                return;
            }
            Text(QuotaStatus(agent),256,y+16,12.5,Poster?"#D2CEC4":"#C4CDE2",true,1);
            int count=Math.Min(2,windows.Count);
            for(int i=0;i<count;i++) {
                Meter m=windows[i];
                double cy=y+(count==1?51:41+i*23);
                string color=ColorOf(m,i);
                int gap=m.Label.Length<=2?24:40;
                Text(m.Label,46,cy,13,Poster?"#F7F2E6":White,true,-1,gap-2);
                Progress(m,color,46+gap,cy,84-gap,5.5,i);
                Text(m.Percent,171,cy,13.5,color,true,1);
                string reset="—";
                if(m.Valid && m.Reset>0) {
                    var local=DateTimeOffset.FromUnixTimeSeconds(m.Reset).LocalDateTime;
                    string date=local.Date==DateTime.Today?"今天":local.ToString("MM/dd");
                    reset=date+" "+local.ToString("HH:mm");
                }
                Text(reset,256,cy,13.5,Poster?"#F7F2E6":"#EFF3FF",true,1);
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
        static string QuotaStatus(AgentState agent) {
            if(agent.ManualQuotaRefresh) return "刷新中…";
            var quota=agent.Amount;
            if(quota==null) return agent.QuotaRefreshFailed?"查询失败 · F5 重试":"暂无额度";
            if(quota.Windows.Count==0) return quota.Message ?? "暂无额度";
            string time=DateTimeOffset.FromUnixTimeSeconds(quota.Time).LocalDateTime.ToString("HH:mm");
            return (agent.QuotaIsStale?"上次读数 ":"同步 ")+time;
        }
        void Gauge(Meter m,int index,int total) {
            double y=total==1?143:100+86*index;
            var color=ColorOf(m,index);
            bool hovered=IsAntigravity && QuotaGroups(Current).Count>1 && Pointer.HasValue &&
                new Rect(35,y-38,230,78).Contains(Pointer.Value);
            var fill=Poster?(hovered?Linear("#282B26","#1F221E",90):Linear("#21231F","#1A1C19",90))
                :(hovered?Linear("#222940","#171D2F",90):Linear("#1C2134","#141826",90));
            var border=Poster?(hovered?Stroke(B("#73796C"),1.3):Stroke(Linear("#454940","#30332D",90),1))
                :(hovered?Stroke(Linear("#5E96F0E8","#346E88B8",90),1.2):Stroke(Linear("#39425E","#242A3E",90),1));
            Box(fill,35,y-38,230,78,15,border);
            Arc(83,y+4,31,148,392,B("#373C52"),6);
            if(m!=null) Arc(83,y+4,31,148,148+2.44*m.Left,B(color),6);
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
        static string FormatWindowLine(Meter m,bool includeResetDate) {
            string info;
            if(m.Reset>0 && m.Valid) {
                if(includeResetDate) {
                    var local=DateTimeOffset.FromUnixTimeSeconds(m.Reset).LocalDateTime;
                    string date=local.Date==DateTime.Today?"今天":local.ToString("MM/dd");
                    info=m.Countdown+"（"+date+" "+local.ToString("HH:mm")+"）";
                } else info=m.Countdown+"后重置";
            } else if(m.Reset==0 && m.Left>=99.9) {
                info="满额";
            } else {
                info=m.Countdown;
            }
            return m.Label+"  "+m.Percent+"  ·  "+info;
        }
        string LimitDetail(AgentState source,bool activeOnly) {
            var q=source.Amount;
            string title=source.Name;
            string status=QuotaStatus(source);
            if(q==null) return title+" · "+status;
            if(!string.IsNullOrEmpty(q.Plan)) title+=" · "+q.Plan.ToUpperInvariant();
            if(q.Windows.Count==0) return title+"\n"+status;
            var groups=QuotaGroups(source);
            if(activeOnly && source.IsAg && groups.Count>0) {
                int idx=((AgQuotaGroup%groups.Count)+groups.Count)%groups.Count;
                var active=groups[idx];
                string grp=ShortGroup(active[0].Group);
                string header=string.IsNullOrEmpty(grp)?title:title+" · "+grp;
                var lines=new List<string> { header+"  ("+status+")" };
                foreach(var m in active) lines.Add(FormatWindowLine(m,false));
                return string.Join("\n",lines);
            }
            var result=new List<string> { title+"  ("+status+")" };
            if(source.IsAg && groups.Count>1) {
                foreach(var grpWindows in groups) {
                    string grp=ShortGroup(grpWindows[0].Group);
                    if(!string.IsNullOrEmpty(grp)) result.Add("· "+grp);
                    foreach(var m in grpWindows) result.Add("  "+FormatWindowLine(m,true));
                }
            } else {
                foreach(var m in q.Windows) result.Add(FormatWindowLine(m,!activeOnly));
            }
            return string.Join("\n",result);
        }
        Job WaitingOnDashboard(Point p,AgentState source) {
            if(source.Data.Face!=Mood.Wait) return null;
            if(Poster) {
                if(Dual) {
                    double top=source.IsAg?149:34;
                    return p.Y>=top+28 && p.Y<=top+76?source.Data.Jobs[0]:null;
                }
                return p.Y>=72 && p.Y<=200?source.Data.Jobs[0]:null;
            }
            double center=Dual?(source.IsAg?211:89):150;
            double y=Dual?173:185;
            return Math.Abs(p.X-center)<=50 && Math.Abs(p.Y-y)<=10?source.Data.Jobs[0]:null;
        }
        Rect TaskBounds(int index) {
            int count=Count;
            return new Rect(35+(count==4?index%2*119:0),63+(count==4?index/2:index)*85,
                count==4?111:230,count==1?163:78);
        }
        Job TaskAt(Point p) {
            int count=Count;
            for(int i=0;i<count;i++) {
                int index=i+count*Offset;
                if(index>=Data.Jobs.Length) break;
                if(TaskBounds(i).Contains(p)) return Data.Jobs[index];
            }
            return null;
        }
        public Job ConversationAt(Point p,out AgentState source) {
            source=Current;
            if(IsClock || Folded) return null;
            if(Page==0) {
                if(Dual) source=Poster?(p.Y<144?Codex:Gravity):(p.X<150?Codex:Gravity);
                return WaitingOnDashboard(p,source);
            }
            if(Page!=2) return null;
            Job job=TaskAt(p);
            if(job==null) return null;
            if(Dual) source=Gravity.Data.Jobs.Contains(job)?Gravity:Codex;
            return job;
        }
        public string Detail(Point p) {
            if(IsClock || Page<0 || Folded) return null;
            if(Page==0) {
                var source=Dual?(Poster?(p.Y<144?Codex:Gravity):(p.X<150?Codex:Gravity)):Current;
                if(Poster) {
                    if(Dual) {
                        double ly=source.IsAg?p.Y-149:p.Y-34;
                        if(ly>=0 && ly<=26 && p.X>=150) return LimitDetail(source,false);
                        var wait=WaitingOnDashboard(p,source);
                        if(wait!=null) return (wait.Asking?"需要回答":"等你批准")+" · 点击返回任务\n"+wait.Name;
                        if(ly>=76 && ly<=102 && source.Data.Jobs.Length>0) {
                            var jobs=source.Data.Jobs.Take(Math.Max(1,source.Data.Running));
                            return source.Name+"\n"+string.Join("\n\n",jobs.Select(j=>j.Label+"   "+Elapsed(j)+"\n"+j.Name));
                        }
                        return null;
                    }
                    if(p.Y>=30 && p.Y<=58 && p.X>=145) return LimitDetail(source,false);
                    var waitingSingle=WaitingOnDashboard(p,source);
                    if(waitingSingle!=null) return (waitingSingle.Asking?"需要回答":"等你批准")+" · 点击返回任务\n"+waitingSingle.Name;
                    if(p.Y>=210 && p.Y<=246 && source.Data.Jobs.Length>0) {
                        var jobs=source.Data.Jobs.Take(Math.Max(1,source.Data.Running));
                        return source.Name+"\n"+string.Join("\n\n",jobs.Select(j=>j.Label+"   "+Elapsed(j)+"\n"+j.Name));
                    }
                    return null;
                }
                var waiting=WaitingOnDashboard(p,source);
                if(waiting!=null) return "等待你 · 点击返回任务\n"+waiting.Name;
                if(p.Y>=216 && p.Y<=249) return LimitDetail(source,false);
                if(p.Y<(Dual?179:196) || p.Y>=216 || source.Data.Jobs.Length==0) return null;
                if(!Dual && source.Data.Face==Mood.Sleep) return null;
                var activeJobs=source.Data.Jobs.Take(Math.Max(1,source.Data.Running));
                return source.Name+"\n"+string.Join("\n\n",activeJobs.Select(j=>j.Label+"   "+Elapsed(j)+"\n"+j.Name));
            }
            if(p.Y>250) return Dual?"切换页面 · 时钟 / 双星 / 额度 / 任务":"切换页面 · 时钟 / 动态 / 额度 / 任务";
            if(Dual && Page==1 && p.Y>=70 && p.Y<=236) {
                return LimitDetail(p.Y<153?Codex:Gravity,true);
            }
            if(Page==1) return "F5 刷新额度 · 滚轮切页";
            if(p.Y<62 || p.Y>228) return Pages>1 ? "滚轮翻页" : null;
            var job=TaskAt(p);
            if(job==null) return null;
            bool isAg=Dual?Gravity.Data.Jobs.Contains(job):IsAntigravity;
            string prefix=Dual?(isAg?"Antigravity · ":"Codex · "):"";
            return prefix+job.Name+"\n"+job.Label+"  ·  "+Elapsed(job)+"\n点击打开会话";
        }
        static string Elapsed(Job j) {
            long delta=Math.Max(0,(j.Active?Clock.Now:j.End)-j.Start);
            if(j.Start<=0) return "";
            return delta>=3600 ? (delta/3600)+"h "+(delta/60%60)+"m" : (delta/60)+"m "+(delta%60)+"s";
        }
        static void PosterJobStyle(Job j,out string phrase,out string zh,out string accent,out int starMode) {
            starMode=0;
            if(j.Active && j.Asking) { phrase="over to you."; zh="等你回答"; accent="#E082FF"; return; }
            if(j.Active && j.Waiting) { phrase="your turn."; zh="等你批准"; accent="#FFA73B"; return; }
            if(j.Status=="failed") { phrase="check in."; zh="出错了"; accent="#FF7452"; return; }
            if(j.Status=="interrupted") { phrase="check in."; zh="已中断"; accent="#FF7452"; return; }
            if(j.Status=="completed") { phrase="all set."; zh="已完成"; accent="#9EF060"; starMode=2; return; }
            if(j.Active && j.Stale) { phrase="still there?"; zh="无新进展"; accent="#F0D890"; return; }
            if(j.Active) { phrase="on it."; zh="工作中"; accent="#EC7EF5"; starMode=1; return; }
            phrase="stand by."; zh="空闲"; accent="#A9BDD8";
        }
        void PosterTasks() {
            int count=Count;
            Offset=Math.Min(Pages-1,Offset);
            if(!Data.Connected || Data.Jobs.Length==0) {
                PosterText("stand",52,112,46,"#F7F2E6");
                PosterText("by.",52,158,46,"#A9BDD8");
                Text(Data.Connected?"近 24 小时暂无任务":"正在连接 "+Agent,150,210,13,"#B8B4AA",true);
                return;
            }
            for(int i=0;i<count;i++) {
                int k=i+Offset*count;
                Rect card=TaskBounds(i);
                double w=card.Width,h=card.Height,x=card.X,y=card.Y;
                if(k>=Data.Jobs.Length) {
                    Box(B("#181A17"),x,y,w,h,13,Stroke(B("#31342E"),1));
                    Text("空闲",x+w/2,y+h/2,12.5,"#8A877E",true);
                    continue;
                }
                Job j=Data.Jobs[k];
                string phrase,zh,accent;
                int starMode;
                PosterJobStyle(j,out phrase,out zh,out accent,out starMode);
                bool hovered=Pointer.HasValue && card.Contains(Pointer.Value);
                var fill=Linear(hovered?"#272A25":"#20221E",hovered?"#1F221D":"#191B18",90);
                Brush border=j.Waiting?(Brush)B(accent):hovered?(Brush)B("#6F7569"):Linear("#43473F","#2E312B",90);
                Box(fill,x,y,w,h,13,Stroke(border,j.Waiting?1.6:hovered?1.3:1));
                ImageSource icon=Dual?(Gravity.Data.Jobs.Contains(j)?AntigravityLogo:CodexLogo):null;
                if(count==1) {
                    double hx=x+14;
                    if(icon!=null) { d.DrawImage(icon,new Rect(hx,y+12,17,17)); hx+=23; }
                    else { Dot(accent,hx+4,y+20,3.8); hx+=14; }
                    Text(zh,hx,y+20,14.5,accent,true,-1);
                    Text(Elapsed(j),x+w-14,y+20,13.5,"#D2CEC4",true,1);
                    string[] parts=phrase.Split(new[]{' '},2);
                    double fsize=phrase.Length>=11?30:36;
                    var f1=new FormattedText(parts[0],Locale,FlowDirection.LeftToRight,Heavy,fsize,B("#F7F2E6"),
                        VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    d.DrawText(f1,new Point(x+14,y+74-f1.Height/2));
                    if(parts.Length>1) {
                        var f2=new FormattedText(parts[1],Locale,FlowDirection.LeftToRight,Heavy,fsize,
                            B(starMode==1?"#F7F2E6":accent),VisualTreeHelper.GetDpi(this).PixelsPerDip);
                        d.DrawText(f2,new Point(x+14+f1.Width+fsize*0.25,y+74-f2.Height/2));
                    }
                    if(starMode>0) PosterStar(x+w-28,y+75,14.5,accent,starMode==1,starMode==2);
                    Text(j.Name,x+14,y+132,15.5,"#F7F2E6",true,-1,w-34);
                    Box(B(accent),x+w-16,y+124,2.6,16,1);
                } else if(count==2) {
                    Box(B(accent),x+10,y+15,3.8,h-30,1.9);
                    double tx=x+22;
                    if(icon!=null) { d.DrawImage(icon,new Rect(tx,y+16,16,16)); tx+=21; }
                    double titleW=x+w-tx-(starMode>0?32:12);
                    Text(j.Name,tx,y+24,14.5,"#F7F2E6",true,-1,titleW);
                    if(starMode>0) PosterStar(x+w-20,y+24,8.5,accent,starMode==1,starMode==2);
                    var pf=new FormattedText(phrase,Locale,FlowDirection.LeftToRight,Heavy,15,B(accent),
                        VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    d.DrawText(pf,new Point(x+22,y+55-pf.Height/2));
                    Text(zh,x+22+pf.Width+7,y+55,13.5,"#DDD9CE",true,-1);
                    Text(Elapsed(j),x+w-12,y+55,13,"#CFCBC0",true,1);
                } else {
                    double hx=x+10;
                    if(icon!=null) { d.DrawImage(icon,new Rect(hx,y+9,15,15)); hx+=20; }
                    else { Dot(accent,hx+3,y+17,3.2); hx+=11; }
                    Text(zh,hx,y+17,13,accent,true,-1);
                    Text(j.Name,x+10,y+40,13.5,"#F7F2E6",true,-1,w-20);
                    Text(Elapsed(j),x+10,y+62,12,"#C8C4BA",true,-1);
                }
            }
            Text(Pages==1?"最近 24 小时  ·  "+Data.Jobs.Length+" 个会话":"‹     "+(Offset+1)+" / "+Pages+"     ›",150,243,13,"#CFCBC0",true);
        }
        void Tasks() {
            if(Poster) { PosterTasks(); return; }
            int count=Count;
            Offset=Math.Min(Pages-1,Offset);
            if(!Data.Connected || Data.Jobs.Length==0) {
                Pet(Mood.Sleep,150,130,.8);
                Text(Data.Connected?"近 24 小时暂无任务":"正在连接 "+Agent,150,207,14,Gray,true);
                return;
            }
            for(int i=0;i<count;i++) {
                int k=i+Offset*count;
                Rect card=TaskBounds(i);
                double w=card.Width,h=card.Height,x=card.X,y=card.Y;
                if(k>=Data.Jobs.Length) {
                    Box(B("#111522"),x,y,w,h,13,Stroke(B("#262A38"),1));
                    Text("空闲",x+w/2,y+h/2,12,"#697188");
                    continue;
                }
                Job j=Data.Jobs[k];
                string color=Accents[(int)j.Mood];
                bool hovered=Pointer.HasValue && card.Contains(Pointer.Value);
                var border=B((j.Waiting?"#EE":hovered?"#BA":"#66")+color.Substring(1));
                var fill=Linear((hovered?"#2A":"#1E")+color.Substring(1),(hovered?"#16":"#0E")+color.Substring(1),90);
                Box(fill,x,y,w,h,13,Stroke(border,j.Waiting?1.8:hovered?1.4:1));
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
                var primary=Dual && Gravity.Data.Face==mood?Gravity:Current;
                if(Poster) {
                    Box(B("#F6161815"),8,8,284,284,112,Stroke(B("#8C8E86"),10));
                    string l1,l2,zh,ac,l2c; int sm;
                    PosterInfo(primary,out l1,out l2,out zh,out ac,out l2c,out sm);
                    if(IsClock) Dot("#9EF060",150,150,28);
                    else if(sm>0) PosterStar(150,150,58,ac,sm==1,sm==2);
                    else if(mood==Mood.Wait || mood==Mood.Error) {
                        Dot(ac,150,150,62);
                        Text("!",150,150,86,"#141513",true);
                    } else Dot(ac,150,150,34);
                    d=null;
                    return;
                }
                Box(B("#F0121524"),8,8,284,284,112,Stroke(B("#889AAED4"),6));
                Pet(mood,150,155,1.65,IsClock?null:primary);
                d=null;
                return;
            }
            for(int i=7;i>0;i--) Box(B("#09000000"),9-i,12-i,282+2*i,279+2*i,39+i);
            if(Poster) {
                Box(Linear("#747670","#444642",82),8,8,284,284,39,Stroke(B("#8C8E87"),1));
                Box(Linear("#8B8D86","#5B5D58",67),9,7,282,281,38,Stroke(B("#AAACA5"),1.1));
                Box(Linear("#3D3F3B","#858780",75),19,18,262,261,30);
                Box(Linear("#1A1C19","#111310",90),21,21,258,255,28,Stroke(B("#343732"),1.3));
                Box(Linear("#181A17","#111310",90),24,24,252,249,25,Stroke(Linear("#3A3E37","#232621",90),.9));
            } else {
                Box(Linear("#E8E4DC","#948E88",82),8,8,284,284,39,Stroke(B("#AEA9A2"),1));
                Box(Linear("#FFFCF5","#D3CCC2",67),9,7,282,281,38,Stroke(B("#FFFCF8"),1.2));
                Box(Linear("#888684","#FFFFFB",75),19,18,262,261,30);
                Box(Linear("#181C2A","#080910",83),21,21,258,255,28,Stroke(B("#34343B"),1.5));
                Box(Linear("#161B2B","#090B14",90),25,25,250,247,25,Stroke(Linear("#383E54","#222532",90),.8));
                d.PushClip(new RectangleGeometry(new Rect(25,25,250,247),25,25));
                Oval(Glow("#1A6C7CFF","#00000000"),150,22,135,34);
                d.Pop();
            }
            if(IsClock) {
                if(Poster) PosterClock(DateTime.Now);
                else ClockFace(DateTime.Now);
                if(Hint!="") Text(Hint,150,229,12,White,true);
                d=null;
                return;
            }
            if(ShowingClock) {
                d.PushTransform(new TranslateTransform(15,7));
                d.PushTransform(new ScaleTransform(.9,.9));
                if(Poster) PosterClock(DateTime.Now);
                else ClockFace(DateTime.Now);
                d.Pop();
                d.Pop();
            } else if(Poster && Page==0) {
                if(Dual) PosterDual();
                else PosterSingle(Current);
            } else if(Dual && Page==0) Twins();
            else {
                Mood face=Data.Face;
                string title=Page==0 ? Agent : Page==1 ? "剩余额度" : "并行任务";
                string led=!Data.Connected?"#7E879D":Poster?(face==Mood.Sleep?"#9EF060":face==Mood.Busy?"#EC7EF5":face==Mood.Wait?"#FFA73B":face==Mood.Done?"#9EF060":"#FF7452")
                    :(face==Mood.Sleep?"#72E2BF":Accents[(int)face]);
                if(Page==0) {
                    d.DrawImage(IsAntigravity?AntigravityLogo:CodexLogo,new Rect(36,34,18,18));
                    Text(title,60,42.5,13.2,White,true,-1);
                } else {
                    Oval(Glow(led,"#00000000"),44,43,7,7);
                    Dot(led,44,43,3.5);
                    Text(title,56,42.5,Poster?14.5:13.2,Poster?"#F7F2E6":White,true,-1);
                }
                Text(DateTime.Now.ToString("HH:mm"),256,42.5,Poster?14:12.7,Poster?"#CFCBC0":Gray,true,1);
                if(Page==0) Dashboard(face);
                else if(Page==1 && Dual) {
                    QuotaCard(Codex,70);
                    QuotaCard(Gravity,156);
                } else if(Page==1) {
                    var windows=ActiveWindows(Current);
                    bool empty=windows.Count==0;
                    for(int i=0;i<windows.Count;i++) Gauge(windows[i],i,windows.Count);
                    string plan=Amount==null ? "" : Amount.Plan;
                    if(!Dual && !string.IsNullOrEmpty(plan)) Text(plan.ToUpperInvariant(),150,empty?112:43,11,Gray,true,0,68);
                    Text(QuotaStatus(Current),150,empty?146:243,12,Gray);
                } else Tasks();
            }
            for(int n=FirstPage;n<3;n++) {
                double x=FirstDot+(n-FirstPage)*20;
                if(n==Page) {
                    Oval(Glow("#48A9B8FF","#00000000"),x,262,11,5.5);
                    Box(Linear("#FFFFFF","#CDD6FF",0),x-6,260,12,4,2);
                }
                else Dot("#565C72",x,262,2.1);
            }
            bool quotaRefreshing=Dual ? Codex.ManualQuotaRefresh || Gravity.ManualQuotaRefresh : Current.ManualQuotaRefresh;
            if(Page!=1 && quotaRefreshing)
                Text("额度刷新中…",257,260,10.5,Gray,true,1);
            if(Hint!="") {
                Box(Linear("#F4232A40","#F4161B2B",90),42,208,216,38,12,Stroke(B("#58758DB8"),1));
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
