using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Orbit {
    class Preferences {
        public double X {get;set;}
        public double Y {get;set;}
        public bool EdgeHide {get;set;}
        public bool Pinned {get;set;}
        public int Size {get;set;}
        public int Tiles {get;set;}
        public bool Positioned {get;set;}
        public string Skin {get;set;}
        public Preferences() { Size=288; Pinned=true; EdgeHide=true; Skin="planet"; }
        static readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OrbitDesk");
        static readonly string file=Path.Combine(folder,"settings.json");
        public static Preferences Load() {
            try { return new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(file)) ?? new Preferences(); }
            catch(Exception) { return new Preferences(); }
        }
        public void Save() {
            try {
                Directory.CreateDirectory(folder);
                File.WriteAllText(file+".tmp",new JavaScriptSerializer().Serialize(this));
                if(File.Exists(file)) File.Replace(file+".tmp",file,null);
                else File.Move(file+".tmp",file);
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }
    class Widget : Window {
        readonly Preferences settings=Preferences.Load();
        readonly Display view=new Display();
        readonly Observer reader=new Observer(Observer.Home);
        readonly Forms.NotifyIcon tray=new Forms.NotifyIcon();
        readonly Stopwatch elapsed=Stopwatch.StartNew();
        readonly DispatcherTimer frame=new DispatcherTimer(DispatcherPriority.Background);
        readonly DispatcherTimer poll=new DispatcherTimer();
        readonly DispatcherTimer resetHint=new DispatcherTimer();
        readonly EventWaitHandle wake;
        RegisteredWaitHandle listener;
        bool closed, scanning, moving, checkingUpdate;
        long lastFrame;
        readonly DispatcherTimer idle=new DispatcherTimer { Interval=TimeSpan.FromSeconds(10) };
        Point origin,lastDrag;
        ContextMenu menu;
        readonly System.Windows.Controls.Primitives.Popup details=new System.Windows.Controls.Primitives.Popup {
            AllowsTransparency=true, StaysOpen=true, Focusable=false
        };
        readonly TextBlock detailText=new TextBlock {
            TextWrapping=TextWrapping.Wrap, Foreground=new SolidColorBrush(Color.FromRgb(236,240,252)), FontSize=12.5,
            LineHeight=19, MaxWidth=280, FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI")
        };
        readonly ScrollViewer detailScroll=new ScrollViewer {
            MaxHeight=300, VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled
        };
        readonly DispatcherTimer hoverTimer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(100) };
        int hoverTicks;
        string hoverKey,pendingKey;
        int pendingTicks;
        void CloseDetail() {
            details.IsOpen=false;
            hoverTicks=0;
            hoverKey=pendingKey=null;
            pendingTicks=0;
        }
        void CheckHover() {
            if(!IsVisible || moving || IsMouseCaptured || view.Folded || (menu!=null && menu.IsOpen)) {
                CloseDetail();
                hoverTimer.Stop();
                return;
            }
            if(!IsMouseOver) {
                if(details.IsOpen && details.Child.IsMouseOver) {
                    hoverTicks=0;
                    return;
                }
                if(++hoverTicks<3 && details.IsOpen) return;
                CloseDetail();
                hoverTimer.Stop();
                ScheduleFold();
                ResetIdle();
                return;
            }
            if(details.IsOpen && view.Page!=0 && !idle.IsEnabled) ResetIdle();
            Point pos=Mouse.GetPosition(view);
            var point=new Point(pos.X*300/Width,pos.Y*300/Height);
            string text=view.Detail(point);
            if(string.IsNullOrEmpty(text)) {
                if(details.IsOpen && view.Page==0 && point.Y>215 && ++hoverTicks<4) return;
                CloseDetail();
                return;
            }
            string key=text.Split('\n')[0]+(point.Y>=216 && view.Page==0?"-limit":"");
            if(details.IsOpen && view.Page==0 && key!=hoverKey && point.Y>=216) {
                if(pendingKey!=key) { pendingKey=key; pendingTicks=0; }
                if(++pendingTicks<3) return;
            }
            pendingKey=null;
            if(key!=hoverKey) {
                hoverKey=key;
                hoverTicks=0;
                detailScroll.ScrollToTop();
            }
            if(!details.IsOpen && ++hoverTicks<4) return;
            hoverTicks=0;
            if(detailText.Text!=text) detailText.Text=text;
            if(!details.IsOpen) {
                details.Placement=view.Page==0?System.Windows.Controls.Primitives.PlacementMode.Bottom:
                    System.Windows.Controls.Primitives.PlacementMode.Right;
                details.IsOpen=true;
            }
        }

        public Widget(EventWaitHandle signal) {
            wake=signal;
            Title="星团 "+AppInfo.Tag+" · "+view.Agent;
            WindowStyle=WindowStyle.None;
            AllowsTransparency=true;
            Background=Brushes.Transparent;
            ResizeMode=ResizeMode.NoResize;
            ShowInTaskbar=false;
            ShowActivated=false;
            Topmost=!view.IsClock && settings.Pinned;
            UseLayoutRounding=true;
            Content=view;
            idle.Tick+=(o,e)=> {
                idle.Stop();
                SwitchTo(0);
            };
            PreviewMouseDown+=(o,e)=>ResetIdle();
            PreviewMouseWheel+=(o,e)=>ResetIdle();
            PreviewKeyDown+=(o,e)=>ResetIdle();
            PreviewMouseMove+=(o,e)=>ResetIdle();
            MouseEnter+=(o,e)=> {
                Expand();
                hoverTimer.Start();
            };
            MouseLeave+=(o,e)=> {
                view.Hover(null);
                ScheduleFold();
            };
            foldTimer.Tick+=(o,e)=> {
                foldTimer.Stop();
                if(IsVisible && !IsMouseOver && !IsMouseCaptured && !moving && !checkingUpdate &&
                    string.IsNullOrEmpty(view.Hint) && (menu==null || !menu.IsOpen)) Fold();
            };
            details.PlacementTarget=view;
            detailScroll.Content=detailText;
            details.Child=new Border {
                Margin=new Thickness(6),
                Background=new LinearGradientBrush(Color.FromArgb(244,27,32,50),Color.FromArgb(244,17,21,34),90),
                BorderBrush=new SolidColorBrush(Color.FromRgb(75,89,120)),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),
                Padding=new Thickness(12,9,12,9),Child=detailScroll
            };
            details.Child.MouseEnter+=(o,e)=>{ foldTimer.Stop(); idle.Stop(); };
            hoverTimer.Tick+=(o,e)=>CheckHover();
            PreviewMouseMove+=(o,e)=>{ if(!hoverTimer.IsEnabled) hoverTimer.Start(); };
            PreviewMouseDown+=(o,e)=>CloseDetail();
            Width=Height=Math.Max(200,Math.Min(520,settings.Size));
            view.Skin=string.IsNullOrEmpty(settings.Skin)?"planet":settings.Skin;
            view.Tiles=new[]{0,1,2,4}.Contains(settings.Tiles)?settings.Tiles:0;
            Rect desktop=new Rect(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,SystemParameters.VirtualScreenHeight);
            if(settings.Positioned && desktop.Contains(new Point(settings.X+Width/2,settings.Y+Height/2))) {
                Left=settings.X; Top=settings.Y;
            } else Place();
            tray.Icon=Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
            tray.Text=Title;
            tray.Visible=true;
            tray.MouseClick+=(o,e)=>Dispatcher.BeginInvoke(new Action(()=>{
                if(e.Button==Forms.MouseButtons.Right) OpenMenu();
                else if(e.Button==Forms.MouseButtons.Left) { if(IsVisible) Hide(); else Reveal(); }
            }));
            listener=ThreadPool.RegisterWaitForSingleObject(wake,(o,b)=>Dispatcher.BeginInvoke(new Action(Reveal)),null,-1,false);
            frame.Interval=TimeSpan.FromMilliseconds(40);
            frame.Tick+=(o,e)=> {
                int ms=view.Folded?200:view.ShowingClock?40:view.Dual && view.Page==0?(view.DualBusy?40:95):
                    view.Page==1?(IsMouseOver?80:850):view.Page==2 && view.Count==4?(IsMouseOver?80:480):view.Data.Face==Mood.Sleep?95:39;
                if(elapsed.ElapsedMilliseconds-lastFrame>=ms) Render();
            };
            IsVisibleChanged+=(o,e)=> { if(IsVisible) frame.Start(); else frame.Stop(); };
            poll.Interval=TimeSpan.FromSeconds(1.5);
            poll.Tick+=(o,e)=>Tick();
            resetHint.Interval=TimeSpan.FromSeconds(2.2);
            resetHint.Tick+=(o,e)=> { resetHint.Stop(); view.Hint=""; Render(); ScheduleFold(); };
            Loaded+=(o,e)=>{ Snap(); Tick(); poll.Start(); frame.Start(); };
            Closed+=(o,e)=> {
                closed=true;
                if(navigation!=null) navigation.Cancel();
                listener.Unregister(null);
                hoverTimer.Stop(); CloseDetail();
                foldTimer.Stop(); poll.Stop(); frame.Stop(); resetHint.Stop(); idle.Stop();
                tray.Visible=false; tray.Dispose();
                Save();
            };
            LocationChanged+=(o,e)=> {
                if(!moving) return;
                var position=new Point(Left,Top);
                view.Lean(position-lastDrag,elapsed.Elapsed.TotalSeconds);
                lastDrag=position;
                Render();
            };
            MouseRightButtonUp+=(o,e)=>OpenMenu();
            MouseWheel+=(o,e)=> {
                if((Keyboard.Modifiers & ModifierKeys.Control)!=0) Resize((int)Width+(e.Delta>0?20:-20));
                else Switch(e.Delta>0?-1:1);
            };
            KeyDown+=(o,e)=> {
                if(e.Key==Key.Escape) SwitchTo(0);
                if(e.Key==Key.Left) Switch(-1);
                if(e.Key==Key.Right || e.Key==Key.Space) Switch(1);
                if(e.Key==Key.F5) Refresh();
            };
        }
        readonly DispatcherTimer foldTimer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(900) };
        Rect expanded;
        Dock? edge;
        Rect WorkArea() {
            var monitor=Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            var source=PresentationSource.FromVisual(this);
            if(source==null) return SystemParameters.WorkArea;
            var bounds=monitor.WorkingArea;
            return Rect.Transform(new Rect(bounds.X,bounds.Y,bounds.Width,bounds.Height),
                source.CompositionTarget.TransformFromDevice);
        }
        void ScheduleFold() {
            foldTimer.Stop();
            if(edge.HasValue && !view.Folded && settings.EdgeHide && !checkingUpdate && string.IsNullOrEmpty(view.Hint))
                foldTimer.Start();
        }
        void Snap() {
            edge=null;
            foldTimer.Stop();
            if(!settings.EdgeHide) return;
            var area=WorkArea();
            double[] distances={Left-area.Left,Top-area.Top,area.Right-Left-Width,area.Bottom-Top-Height};
            if(distances.Min()>12) return;
            edge=(Dock)Array.IndexOf(distances,distances.Min());
            Left=Math.Max(area.Left,Math.Min(Left,area.Right-Width));
            Top=Math.Max(area.Top,Math.Min(Top,area.Bottom-Height));
            if(edge==Dock.Left) Left=area.Left;
            if(edge==Dock.Right) Left=area.Right-Width;
            if(edge==Dock.Top) Top=area.Top;
            if(edge==Dock.Bottom) Top=area.Bottom-Height;
            ScheduleFold();
        }
        void Fold() {
            if(!edge.HasValue || view.Folded || !settings.EdgeHide) return;
            expanded=new Rect(Left,Top,Width,Height);
            view.Folded=true;
            Width=Height=48;
            Left=edge==Dock.Left?expanded.Left:edge==Dock.Right?expanded.Right-Width:expanded.Left+(expanded.Width-Width)/2;
            Top=edge==Dock.Top?expanded.Top:edge==Dock.Bottom?expanded.Bottom-Height:expanded.Top+(expanded.Height-Height)/2;
            Render();
        }
        void Expand() {
            foldTimer.Stop();
            if(!view.Folded) return;
            view.Folded=false;
            Width=Height=expanded.Width;
            Left=expanded.Left;
            Top=expanded.Top;
            Render();
        }
        void Place() {
            Left=SystemParameters.WorkArea.Right-Width-20;
            Top=SystemParameters.WorkArea.Bottom-Height-20;
        }
        void Save() {
            settings.X=view.Folded?expanded.Left:Left;
            settings.Y=view.Folded?expanded.Top:Top;
            settings.Positioned=true;
            settings.Size=(int)(view.Folded?expanded.Width:Width);
            settings.Tiles=view.Tiles;
            settings.Skin=view.Skin;
            settings.Save();
        }
        void Resize(int size) {
            size=Math.Max(200,Math.Min(520,size));
            Expand();
            double diff=Width-size;
            Left+=diff/2; Top+=diff/2;
            Width=Height=size;
            if(edge==Dock.Left) Left-=diff/2;
            if(edge==Dock.Right) Left+=diff/2;
            if(edge==Dock.Top) Top-=diff/2;
            if(edge==Dock.Bottom) Top+=diff/2;
            var rect=WorkArea();
            if(rect.Contains(new Point(Left+Width/2,Top+Height/2))) {
                Left=Math.Max(rect.Left,Math.Min(rect.Right-Width,Left));
                Top=Math.Max(rect.Top,Math.Min(rect.Bottom-Height,Top));
            }
            Snap();
            Save();
        }
        void Reveal() {
            if(closed) return;
            Expand();
            Show();
            Activate();
            ScheduleFold();
            Render();
        }
        void Render() {
            lastFrame=elapsed.ElapsedMilliseconds;
            view.Seconds=elapsed.Elapsed.TotalSeconds;
            if(IsMouseOver && !view.Folded) {
                Point pointer=Mouse.GetPosition(this);
                view.Hover(new Point(pointer.X*300/Width,pointer.Y*300/Height));
            } else view.Hover(null);
            view.InvalidateVisual();
        }
        void Message(string text) {
            foldTimer.Stop();
            view.Hint=text;
            resetHint.Stop(); resetHint.Start();
            Render();
        }
        void SelectAgent(AgentMode mode) {
            if(view.Mode==mode) return;
            bool clockTransition=view.Mode==AgentMode.Clock || mode==AgentMode.Clock;
            view.Mode=mode;
            view.FocusAg=mode==AgentMode.Antigravity;
            if(mode!=AgentMode.Both && mode!=AgentMode.Codex) view.Codex=new AgentState(false);
            if(mode!=AgentMode.Both && mode!=AgentMode.Antigravity) view.Gravity=new AgentState(true);
            Title="星团 "+AppInfo.Tag+" · "+view.Agent;
            if(clockTransition) {
                if(menu!=null) menu.IsOpen=false;
                SwitchTo(0);
            } else {
                CloseDetail();
                view.Offset=Math.Min(view.Offset,view.Pages-1);
                Topmost=!view.ShowingClock && settings.Pinned;
                Render();
            }
        }
        async Task ReadAgent(AgentState agent) {
            agent.CheckLogin();
            if(Clock.Now>=agent.NextRefresh) RefreshAgent(agent);
            try {
                var snapshot=await Task.Run(()=>agent.IsAg?Antigravity.Read(Antigravity.Database):reader.Read());
                if(agent.IsAg) Antigravity.TrackCompletion(agent.Data,snapshot);
                agent.Update(snapshot,elapsed.Elapsed.TotalSeconds);
                agent.Failures=0;
            } catch(Exception) {
                if(++agent.Failures>=3) agent.Data=new Snapshot();
            }
        }
        async void Tick() {
            if(closed || scanning) return;
            scanning=true;
            try {
                var mode=await Task.Run(()=>AgentWindows.Current());
                if(closed) return;
                SelectAgent(mode);
                if(view.IsClock) {
                    tray.Text="星团 · 时钟";
                    return;
                }
                if(view.Dual) await Task.WhenAll(ReadAgent(view.Codex),ReadAgent(view.Gravity));
                else await ReadAgent(view.Current);
                if(closed) return;
                view.Offset=Math.Min(view.Offset,view.Pages-1);
                tray.Text=view.Dual?view.Codex.Summary+"  |  "+view.Gravity.Summary:view.Current.Summary;
            } catch(Exception) {
                if(!closed) tray.Text="星团 · 正在重新连接";
            } finally { scanning=false; }
            Render();
        }
        void Refresh() {
            if(view.IsClock) return;
            if(view.Dual) {
                RefreshAgent(view.Codex,true);
                RefreshAgent(view.Gravity,true);
            } else RefreshAgent(view.Current,true);
        }
        async void RefreshAgent(AgentState agent,bool manual=false) {
            agent.CheckLogin();
            bool started=agent.BeginQuotaRefresh(manual);
            if(manual) Render();
            if(!started) return;
            var stamp=agent.LoginStamp;
            Quota fresh=null;
            try { fresh=await Task.Run(()=>agent.IsAg?Antigravity.FetchQuota():Quota.Fetch()); } catch(Exception) {}
            manual=agent.EndQuotaRefresh();
            if(closed || (agent!=view.Codex && agent!=view.Gravity)) return;
            agent.CheckLogin();
            if(stamp!=agent.LoginStamp) {
                RefreshAgent(agent,manual);
                return;
            }
            agent.ApplyQuotaResult(fresh);
            Render();
        }
        void ResetIdle() {
            idle.Stop();
            if(!closed && view.Page!=0 && (menu==null || !menu.IsOpen))
                idle.Start();
        }
        void SwitchTo(int page) {
            CloseDetail();
            view.Page=page;
            Topmost=!view.ShowingClock && settings.Pinned;
            view.Hint="";
            view.Offset=0;
            ResetIdle();
            Render();
        }
        void Switch(int direction) {
            if(view.IsClock) return;
            CloseDetail();
            if(view.Page==2 && view.Offset+direction>=0 && view.Offset+direction<view.Pages) {
                view.Offset+=direction; Render();
            } else {
                int next=view.Page+direction;
                SwitchTo(next<Display.FirstPage?2:next>2?Display.FirstPage:next);
            }
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
            base.OnMouseLeftButtonDown(e);
            moving=false; origin=e.GetPosition(this);
            CaptureMouse();
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            if(!IsMouseCaptured || moving || e.LeftButton!=MouseButtonState.Pressed) return;
            if((e.GetPosition(this)-origin).Length<4) return;
            lastDrag=new Point(Left,Top);
            moving=true;
            ReleaseMouseCapture();
            foldTimer.Stop();
            try { if(Mouse.LeftButton==MouseButtonState.Pressed) DragMove(); }
            finally { moving=false; }
            Snap();
            ResetIdle();
            Save();
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) {
            base.OnMouseLeftButtonUp(e);
            if(!IsMouseCaptured) return;
            ReleaseMouseCapture();
            if(moving) return;
            var p=e.GetPosition(this);
            double x=p.X*300/ActualWidth, y=p.Y*300/ActualHeight;
            if(view.IsClock) return;
            if(y>250 && Math.Abs(x-150)<=40) {
                int slot=(int)Math.Floor((x-Display.FirstDot+10)/20);
                SwitchTo(Math.Max(Display.FirstPage,Math.Min(2,Display.FirstPage+slot)));
                return;
            }
            if(view.ShowingClock) { SwitchTo(0); return; }
            AgentState source;
            var task=view.ConversationAt(new Point(x,y),out source);
            if(task!=null) {
                OpenAgent(source,task);
                return;
            }
            if(view.Poster && view.Page==0) {
                if(view.Dual) {
                    var sourceAgent=y>=144?view.Gravity:view.Codex;
                    view.FocusAg=sourceAgent.IsAg;
                    double ly=sourceAgent.IsAg?y-148:y-33;
                    if(ly<=26 && x>=150) SwitchTo(1);
                    else if(ly>=78) SwitchTo(2);
                    else OpenAgent(sourceAgent);
                } else {
                    if(y<=58 && x>=145) SwitchTo(1);
                    else if(y>=210 && y<=248) SwitchTo(2);
                    else OpenAgent(view.Current);
                }
                return;
            }
            if(view.Dual && view.Page==0) {
                view.FocusAg=x>=150;
                if(y>=211) SwitchTo(1);
                else if(y>=157) SwitchTo(2);
                else OpenAgent(view.Current);
                return;
            }
            if(view.ToggleQuotaAt(new Point(x,y))) { Render(); return; }
            if(view.OnQuotaCard(new Point(x,y))) return;
            if(y>228 && view.Page==2 && view.Pages>1) { Switch(x<150?-1:1); return; }
            if(view.Page==0 && y>218) { SwitchTo(1); return; }
            if(view.Page==0) OpenAgent(view.Current);
            else SwitchTo(0);
        }
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr handle);
        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll")]
        static extern bool ShowWindowAsync(IntPtr handle,int command);

        internal static string CodexThreadLink(string id) {
            Guid thread;
            return Guid.TryParseExact(id,"D",out thread)?"codex://threads/"+thread.ToString("D"):null;
        }
        static string FindAntigravityExecutable() {
            foreach(var process in Process.GetProcessesByName("Antigravity")) {
                using(process) {
                    try {
                        string file=process.MainModule.FileName;
                        if(!string.IsNullOrEmpty(file) && File.Exists(file)) return file;
                    } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
                }
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs","antigravity","Antigravity.exe");
        }
        CancellationTokenSource navigation;
        async void OpenAgent(AgentState source,Job target=null) {
            details.IsOpen=false;
            if(navigation!=null) navigation.Cancel();
            if(target!=null && !source.IsAg) {
                string link=CodexThreadLink(target.Id);
                if(link!=null) {
                    try {
                        Process.Start(new ProcessStartInfo(link) { UseShellExecute=true });
                        return;
                    } catch(System.ComponentModel.Win32Exception) {}
                }
            }
            IntPtr handle=AgentWindows.Find(source.IsAg);
            if(handle!=IntPtr.Zero) {
                if(IsIconic(handle)) ShowWindowAsync(handle,9);
                bool activated=SetForegroundWindow(handle);
                if(activated && (target==null || !source.IsAg)) return;
            }
            if(source.IsAg) {
                if(handle==IntPtr.Zero || target==null) {
                    string path=FindAntigravityExecutable();
                    try { Process.Start(new ProcessStartInfo(path) { UseShellExecute=true }); }
                    catch(System.ComponentModel.Win32Exception) { Message("无法打开 Antigravity"); return; }
                }
                if(target==null) return;
                using(var request=new CancellationTokenSource()) {
                    navigation=request;
                    bool opened=await Task.Run(()=>ConversationNavigation.OpenAntigravity(target.Id,request.Token));
                    if(navigation==request) navigation=null;
                    if(!closed && !opened && !request.IsCancellationRequested) Message("请展开反重力侧边栏后重试");
                }
                return;
            }
            try {
                Process.Start(new ProcessStartInfo("codex://") { UseShellExecute=true });
            } catch(System.ComponentModel.Win32Exception) {
                Message("无法启动 Codex，请检查安装");
            }
        }
        static MenuItem ActionItem(string title,Action action,bool selected=false) {
            var item=new MenuItem { Header=title,IsChecked=selected };
            item.Click+=(o,e)=>action();
            return item;
        }
        const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string StartupName="OrbitDesk";
        static readonly string StartupCommand="\""+Forms.Application.ExecutablePath+"\"";

        static bool StartsAtLogin() {
            using(var key=Registry.CurrentUser.OpenSubKey(RunKey)) {
                return key!=null && string.Equals(key.GetValue(StartupName) as string,
                    StartupCommand,StringComparison.OrdinalIgnoreCase);
            }
        }
        static void SetStartAtLogin(bool enabled) {
            using(var key=Registry.CurrentUser.CreateSubKey(RunKey)) {
                if(enabled) key.SetValue(StartupName,StartupCommand,RegistryValueKind.String);
                else if(StartsAtLogin()) key.DeleteValue(StartupName,false);
            }
        }
        MenuItem StartupItem() {
            bool enabled;
            try { enabled=StartsAtLogin(); }
            catch(Exception) { return new MenuItem { Header="开机自启（无法读取）",IsEnabled=false }; }
            return ActionItem("开机自启",()=>{
                try { SetStartAtLogin(!enabled); }
                catch(Exception) { Reveal(); Message("无法更改开机自启设置"); }
            },enabled);
        }
        static bool ParseVersion(string raw,out Version parsed) {
            parsed=null;
            if(string.IsNullOrWhiteSpace(raw)) return false;
            string clean=raw.Trim().TrimStart('v','V').Split('-')[0];
            Version v;
            if(!Version.TryParse(clean,out v)) return false;
            parsed=new Version(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision));
            return true;
        }
        static string FetchLatestTag() {
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var request=WebRequest.CreateHttp(AppInfo.LatestReleaseApi);
            request.UserAgent="OrbitDesk/"+AppInfo.Version;
            request.Timeout=request.ReadWriteTimeout=5000;
            using(var reply=request.GetResponse())
            using(var reader=new StreamReader(reply.GetResponseStream())) {
                var data=new JavaScriptSerializer().Deserialize<System.Collections.Generic.Dictionary<string,object>>(reader.ReadToEnd());
                return Convert.ToString(Quota.Get(data,"tag_name"));
            }
        }
        async void CheckUpdate() {
            if(checkingUpdate) return;
            checkingUpdate=true;
            Reveal();
            Message("检查更新中…");
            string latest=null;
            try { latest=await Task.Run(()=>FetchLatestTag()); } catch(Exception) {}
            checkingUpdate=false;
            if(closed) return;
            Version current,remote;
            if(string.IsNullOrWhiteSpace(latest) || !ParseVersion(AppInfo.Version,out current) || !ParseVersion(latest,out remote)) {
                Message("检查更新失败");
                return;
            }
            if(remote>current) Message("发现新版本 "+latest);
            else Message("已是最新版 "+AppInfo.Tag);
        }
        void OpenMenu() {
            CloseDetail();
            if(menu!=null && menu.IsOpen) return;
            menu=new ContextMenu { FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=13,
                Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint };
            if(!IsVisible) menu.Items.Add(ActionItem("显示小方块",Reveal));
            if(!view.IsClock) {
                var cards=new MenuItem { Header="并行任务" };
                foreach(int number in new[]{0,1,2,4}) {
                    int count=number;
                    cards.Items.Add(ActionItem(count==0?"自动分格":count+" 格",()=>{
                        view.Tiles=count; Reveal(); SwitchTo(2); Save();
                    },view.Tiles==count));
                }
                menu.Items.Add(cards);
                menu.Items.Add(ActionItem("刷新额度     F5",()=>{ Reveal(); Refresh(); }));
                menu.Items.Add(new Separator());
            }
            var sizes=new MenuItem { Header="大小  ·  Ctrl + 滚轮" };
            foreach(int size in new[]{210,250,288,340,420}) {
                int n=size;
                sizes.Items.Add(ActionItem(n+" × "+n,()=>Resize(n),(view.Folded?expanded.Width:Width)==n));
            }
            menu.Items.Add(sizes);
            var skins=new MenuItem { Header="皮肤" };
            skins.Items.Add(ActionItem("星团经典",()=>{ view.Skin="planet"; Save(); Render(); },!view.Poster));
            skins.Items.Add(ActionItem("极简大字",()=>{ view.Skin="poster"; Save(); Render(); },view.Poster));
            menu.Items.Add(skins);
            if(!view.ShowingClock) {
                menu.Items.Add(ActionItem("窗口置顶",()=>{
                    settings.Pinned=!settings.Pinned;
                    Topmost=settings.Pinned;
                    Save();
                },settings.Pinned));
            }
            menu.Items.Add(ActionItem("贴边隐藏",()=>{
                Expand();
                settings.EdgeHide=!settings.EdgeHide;
                Snap();
                Save();
            },settings.EdgeHide));
            menu.Items.Add(StartupItem());
            if(IsVisible) menu.Items.Add(ActionItem("收起到托盘",Hide));
            menu.Items.Add(new Separator());
            var versionMenu=new MenuItem { Header="版本  "+AppInfo.Tag };
            versionMenu.Items.Add(ActionItem("复制版本与路径",()=>{
                try {
                    Clipboard.SetText("星团 OrbitDesk "+AppInfo.Tag+"\r\n"+Forms.Application.ExecutablePath);
                    Reveal(); Message("已复制 "+AppInfo.Tag);
                } catch(Exception) { Reveal(); Message("复制失败"); }
            }));
            versionMenu.Items.Add(ActionItem("检查更新",CheckUpdate));
            versionMenu.Items.Add(ActionItem("打开发布页",()=>{
                try { Process.Start(new ProcessStartInfo(AppInfo.ReleasesUrl) { UseShellExecute=true }); }
                catch(System.ComponentModel.Win32Exception) { Reveal(); Message("无法打开浏览器"); }
            }));
            menu.Items.Add(versionMenu);
            menu.Items.Add(ActionItem("退出星团",Close));
            idle.Stop();
            menu.Closed+=(o,e)=>{ ResetIdle(); ScheduleFold(); };
            menu.IsOpen=true;
        }
    }
    static class AgentWindows {
        delegate bool Visit(IntPtr hwnd,IntPtr context);
        [DllImport("user32.dll")]
        static extern bool EnumWindows(Visit visit,IntPtr context);
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int id);
        [DllImport("user32.dll")]
        static extern int GetWindowTextLength(IntPtr hwnd);

        // Windows enumerates top-level windows in Z order, even after focus moves to the widget.
        static IntPtr First(bool? filter,out AgentMode mode) {
            var agents=new System.Collections.Generic.Dictionary<int,bool>();
            AgentMode found=AgentMode.Clock;
            foreach(string name in new[]{"Antigravity","ChatGPT","Codex"}) {
                bool isAg=name=="Antigravity";
                if(filter.HasValue && filter.Value!=isAg) continue;
                foreach(var process in Process.GetProcessesByName(name)) {
                    using(process) {
                        try {
                            if(name=="Codex" && process.MainWindowHandle==IntPtr.Zero) continue;
                            // Closing Antigravity's last window can leave the desktop client in the tray.
                            // Keep Find() tied to actual windows so clicking the planet can reopen it.
                            if(isAg && !process.HasExited) found|=AgentMode.Antigravity;
                            if(name=="ChatGPT") {
                                string path=process.MainModule.FileName;
                                if(path.IndexOf(@"\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)<0) continue;
                                // The packaged desktop app can keep working after its last window closes.
                                found|=AgentMode.Codex;
                            }
                            agents[process.Id]=isAg;
                        } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
                    }
                }
            }
            IntPtr result=IntPtr.Zero;
            if(agents.Count>0) EnumWindows((hwnd,context)=>{
                int id;
                GetWindowThreadProcessId(hwnd,out id);
                if(!agents.ContainsKey(id) || !IsWindowVisible(hwnd)) return true;
                if(GetWindowTextLength(hwnd)==0) return true;
                found|=agents[id]?AgentMode.Antigravity:AgentMode.Codex;
                result=hwnd;
                return !filter.HasValue && found!=AgentMode.Both;
            },IntPtr.Zero);
            mode=found;
            return result;
        }
        public static AgentMode Current() {
            AgentMode mode;
            First(null,out mode);
            return mode;
        }
        public static IntPtr Find(bool antigravity) {
            AgentMode mode;
            return First(antigravity,out mode);
        }
    }

    static class Program {
        [STAThread]
        public static void Main() {
            bool owner;
            using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\OrbitDesk.Show.1",out owner)) {
                if(!owner) { wake.Set(); return; }
                var app=new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
                app.Run(new Widget(wake));
            }
        }
    }
}
