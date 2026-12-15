using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
        public Preferences() { Size=288; Pinned=true; EdgeHide=true; }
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
        bool closed, scanning, moving;
        long lastFrame;
        readonly DispatcherTimer idle=new DispatcherTimer { Interval=TimeSpan.FromSeconds(10) };
        Point origin,lastDrag;
        ContextMenu menu;
        readonly ToolTip details=new ToolTip { MaxWidth=420, FontSize=13 };

        public Widget(EventWaitHandle signal) {
            wake=signal;
            Title="星团 · "+view.Agent;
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
                view.PauseTitles(true);
            };
            MouseLeave+=(o,e)=> {
                view.PauseTitles(false);
                ScheduleFold();
            };
            foldTimer.Tick+=(o,e)=> {
                foldTimer.Stop();
                if(IsVisible && !IsMouseOver && !IsMouseCaptured && !moving && (menu==null || !menu.IsOpen)) Fold();
            };
            view.ToolTip=details;
            ToolTipService.SetInitialShowDelay(view,650);
            view.ToolTipOpening+=(o,e)=> {
                Point p=Mouse.GetPosition(view);
                string text=view.Detail(new Point(p.X*300/Width,p.Y*300/Height));
                e.Handled=text==null;
                details.Content=new TextBlock { Text=text, TextWrapping=TextWrapping.Wrap, MaxWidth=380 };
            };
            Width=Height=Math.Max(200,Math.Min(520,settings.Size));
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
                int ms=view.Folded?200:view.IsClock || view.Dual && view.Page==0?40:view.Page==1?850:view.Page==2 && view.Count==4?480:
                    view.Data.Face==Mood.Sleep ? 95:39;
                if(elapsed.ElapsedMilliseconds-lastFrame>=ms) Render();
            };
            IsVisibleChanged+=(o,e)=> { if(IsVisible) frame.Start(); else frame.Stop(); };
            poll.Interval=TimeSpan.FromSeconds(1.5);
            poll.Tick+=(o,e)=>Tick();
            resetHint.Interval=TimeSpan.FromSeconds(1.6);
            resetHint.Tick+=(o,e)=> { resetHint.Stop(); view.Hint=""; Render(); };
            Loaded+=(o,e)=>{ Snap(); Tick(); poll.Start(); frame.Start(); };
            Closed+=(o,e)=> {
                closed=true;
                listener.Unregister(null);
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
            if(edge.HasValue && !view.Folded && settings.EdgeHide) foldTimer.Start();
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
                view.Pointer=new Point(pointer.X*300/Width,pointer.Y*300/Height);
            } else view.Pointer=null;
            view.InvalidateVisual();
        }
        void Message(string text) {
            view.Hint=text;
            resetHint.Stop(); resetHint.Start();
            Render();
        }
        void SelectAgent(AgentMode mode) {
            if(view.Mode==mode) return;
            view.Mode=mode;
            view.FocusAg=mode==AgentMode.Antigravity;
            if(mode!=AgentMode.Both && mode!=AgentMode.Codex) view.Codex=new AgentState(false);
            if(mode!=AgentMode.Both && mode!=AgentMode.Antigravity) view.Gravity=new AgentState(true);
            Topmost=!view.IsClock && settings.Pinned;
            Title="星团 · "+view.Agent;
            if(menu!=null) menu.IsOpen=false;
            SwitchTo(0);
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
                RefreshAgent(view.Codex);
                RefreshAgent(view.Gravity);
            } else RefreshAgent(view.Current);
        }
        async void RefreshAgent(AgentState agent) {
            if(agent.Refreshing) return;
            agent.CheckLogin();
            var stamp=agent.LoginStamp;
            agent.Refreshing=true;
            Quota fresh=null;
            try { fresh=await Task.Run(()=>agent.IsAg?Antigravity.FetchQuota():Quota.Fetch()); } catch(Exception) {}
            agent.Refreshing=false;
            if(closed || (agent!=view.Codex && agent!=view.Gravity)) return;
            agent.CheckLogin();
            if(stamp!=agent.LoginStamp) {
                RefreshAgent(agent);
                return;
            }
            agent.Amount=fresh;
            int retry=agent.IsAg?10:30;
            agent.NextRefresh=Clock.Now+(fresh==null || fresh.Windows.Count==0 ? retry : 120);
            if(fresh!=null) {
                foreach(Meter window in fresh.Windows)
                    if(window.Valid && window.Reset>0) agent.NextRefresh=Math.Min(agent.NextRefresh,window.Reset+2);
            }
            Render();
        }
        void ResetIdle() {
            idle.Stop();
            if(!closed && view.Page!=0 && (menu==null || !menu.IsOpen))
                idle.Start();
        }
        void SwitchTo(int page) {
            details.IsOpen=false;
            view.Page=page;
            view.Hint="";
            view.Offset=0;
            view.QuotaPage=0;
            ResetIdle();
            Render();
        }
        void Switch(int direction) {
            if(view.IsClock) return;
            if(view.Page==2 && view.Offset+direction>=0 && view.Offset+direction<view.Pages) {
                view.Offset+=direction; Render();
            } else if(view.Page==1 && view.QuotaPage+direction>=0 && view.QuotaPage+direction<view.QuotaPages) {
                view.QuotaPage+=direction;
                Render();
            }
            else SwitchTo((view.Page+direction+3)%3);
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
            if(y<60 && x>228) { OpenMenu(); return; }
            if(view.IsClock) return;
            if(y>250 && Math.Abs(x-150)<=36) { SwitchTo(x<140?0:x<160?1:2); return; }
            if(view.Dual && view.Page==0) {
                view.FocusAg=x>=150;
                if(y>=211) SwitchTo(1);
                else if(y>=157) SwitchTo(2);
                else OpenAgent();
                return;
            }
            if(view.Dual && y<60 && x<213) {
                view.FocusAg=!view.FocusAg;
                SwitchTo(view.Page);
                return;
            }
            if(y>228 && ((view.Page==2 && view.Pages>1) || (view.Page==1 && view.QuotaPages>1))) { Switch(x<150?-1:1); return; }
            if(view.Page==0 && y>218) { SwitchTo(1); return; }
            if(view.Page==0) OpenAgent();
            else SwitchTo(0);
        }
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr handle);
        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll")]
        static extern bool ShowWindowAsync(IntPtr handle,int command);

        void OpenAgent() {
            details.IsOpen=false;
            IntPtr handle=AgentWindows.Find(view.IsAntigravity);
            if(handle!=IntPtr.Zero) {
                if(IsIconic(handle)) ShowWindowAsync(handle,9);
                if(SetForegroundWindow(handle)) return;
            }
            if(view.IsAntigravity) {
                string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs","antigravity","Antigravity.exe");
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute=true }); }
                catch(System.ComponentModel.Win32Exception) { Message("无法打开 Antigravity"); }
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
        void OpenMenu() {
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
                menu.Items.Add(ActionItem("刷新额度     F5",()=>{ Reveal(); SwitchTo(1); Refresh(); }));
                menu.Items.Add(new Separator());
            }
            var sizes=new MenuItem { Header="大小  ·  Ctrl + 滚轮" };
            foreach(int size in new[]{210,250,288,340,420}) {
                int n=size;
                sizes.Items.Add(ActionItem(n+" × "+n,()=>Resize(n),(view.Folded?expanded.Width:Width)==n));
            }
            menu.Items.Add(sizes);
            if(!view.IsClock) {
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
            foreach(string name in new[]{"Antigravity","ChatGPT","Codex"}) {
                bool isAg=name=="Antigravity";
                if(filter.HasValue && filter.Value!=isAg) continue;
                foreach(var process in Process.GetProcessesByName(name)) {
                    using(process) {
                        try {
                            if(name=="Codex" && process.MainWindowHandle==IntPtr.Zero) continue;
                            if(name=="ChatGPT" && process.MainModule.FileName.IndexOf(@"OpenAI.Codex_",
                                StringComparison.OrdinalIgnoreCase)<0) continue;
                            agents[process.Id]=isAg;
                        } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
                    }
                }
            }
            IntPtr result=IntPtr.Zero;
            AgentMode found=AgentMode.Clock;
            if(agents.Count>0) EnumWindows((hwnd,context)=>{
                int id;
                GetWindowThreadProcessId(hwnd,out id);
                if(!agents.ContainsKey(id) || !IsWindowVisible(hwnd) || GetWindowTextLength(hwnd)==0) return true;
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
