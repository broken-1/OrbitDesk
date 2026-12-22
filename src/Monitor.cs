using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace Orbit {
    enum Mood { Sleep, Busy, Wait, Done, Error }

    class Job {
        public string Id, Name, Status, FileName;
        public long Start, End, Updated;
        public bool Active { get { return Status == "inProgress"; } }
        public Mood Mood {
            get {
                if (Active) return Waiting ? Mood.Wait : Mood.Busy;
                if (Status == "failed") return Mood.Error;
                if (Status == "completed") return Mood.Done;
                return Mood.Sleep;
            }
        }
        public bool Waiting, Asking;
        public bool Stale { get { return Active && !Waiting && Updated>0 && Clock.Now-Updated>=600; } }
        public bool RecentInterrupted { get { return Status=="interrupted" && End>0 && Clock.Now-End<45; } }
        public string Label {
            get {
                if (Status == "idle") return "空闲";
                if (Status == "interrupted") return "已中断";
                return Snapshot.Labels[(int)Mood];
            }
        }
    }

    class Snapshot {
        public static readonly string[] Labels = { "空闲中", "工作中", "等待你", "已完成", "出错了" };
        public Job[] Jobs = new Job[0];
        public bool Connected;
        public int Running { get { return Jobs.Count(j => j.Active); } }
        public Mood Face {
            get {
                if (Jobs.Length == 0 || !Connected) return Mood.Sleep;
                Job item = Jobs[0];
                if (item.Active) return item.Mood;
                long age = Clock.Now - item.End;
                return age < (item.Mood == Mood.Error ? 120 : 30) ? item.Mood : Mood.Sleep;
            }
        }
    }

    static class Clock {
        public static long Now { get { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); } }
    }

    // The OS ships a SQLite reader. Open both Codex indexes strictly read-only.
    sealed class Store : IDisposable {
        [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
        static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
        static extern int sqlite3_close(IntPtr db);
        [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl, CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int bytes,out IntPtr stmt,IntPtr tail);
        [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
        static extern int sqlite3_step(IntPtr stmt);
        [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
        static extern IntPtr sqlite3_column_text16(IntPtr stmt,int index);
        [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
        static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
        static extern int sqlite3_busy_timeout(IntPtr db,int ms);
        IntPtr db;
        public Store(string path) {
            if (sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,1,IntPtr.Zero)!=0) {
                Dispose();
                throw new IOException("无法打开会话索引");
            }
            sqlite3_busy_timeout(db,400);
        }
        public void Dispose() { if(db!=IntPtr.Zero) sqlite3_close(db); db=IntPtr.Zero; }
        public IEnumerable<string[]> Query(string sql,int columns) {
            IntPtr stmt;
            if(sqlite3_prepare16_v2(db,sql,-1,out stmt,IntPtr.Zero)!=0) throw new IOException("索引版本不匹配");
            try {
                int result;
                while((result=sqlite3_step(stmt))==100) {
                    string[] row=new string[columns];
                    for(int i=0;i<columns;i++) row[i]=Marshal.PtrToStringUni(sqlite3_column_text16(stmt,i)) ?? "";
                    yield return row;
                }
                if(result!=101) throw new IOException("会话索引忙");
            } finally { sqlite3_finalize(stmt); }
        }
    }

    sealed class AgentState {
        public readonly bool IsAg;
        public Snapshot Data=new Snapshot();
        public Quota Amount;
        public DateTime LoginStamp;
        public long NextRefresh;
        bool quotaRequestInProgress;
        public bool ManualQuotaRefresh { get; private set; }
        public bool QuotaRefreshFailed { get; private set; }
        public bool QuotaIsStale {
            get { return Amount!=null && (QuotaRefreshFailed || Amount.Windows.Any(m=>!m.Valid)); }
        }
        public int Failures;
        Mood lastMood;
        public double ChangedAt;
        public double CompletedAt=double.NegativeInfinity;
        public bool Exhausted {
            get {
                if(Amount==null || Data.Face!=Mood.Sleep) return false;
                var limits=Amount.Windows.Where(m=>m.Valid).ToList();
                if(!IsAg) return limits.Any(m=>m.Left<=0);
                return limits.Count>0 && limits.GroupBy(m=>m.Group).All(group=>group.Any(m=>m.Left<=0));
            }
        }
        public void Update(Snapshot next,double now) {
            if(next.Face!=lastMood || !Data.Connected) ChangedAt=now;
            lastMood=next.Face;
            if(Data.Connected && Data.Jobs.Any(old=>old.Active &&
                next.Jobs.Any(job=>job.Id==old.Id && job.Status=="completed" && job.End>=old.Start)))
                CompletedAt=now;
            Data=next;
        }
        public AgentState(bool ag) { IsAg=ag; }
        public string Name { get { return IsAg?"Antigravity":"Codex"; } }
        public string Summary {
            get { return Name+" · "+(Data.Connected?Snapshot.Labels[(int)Data.Face]+" "+Data.Running:"未连接"); }
        }
        public void CheckLogin() {
            var stamp=IsAg?Directory.GetLastWriteTimeUtc(Antigravity.DaemonPath)
                :File.GetLastWriteTimeUtc(Path.Combine(Observer.Home,"auth.json"));
            if(stamp==LoginStamp) return;
            LoginStamp=stamp;
            if(!IsAg) {
                Amount=null;
                QuotaRefreshFailed=false;
            }
            NextRefresh=0;
        }
        public bool BeginQuotaRefresh(bool manual) {
            ManualQuotaRefresh|=manual;
            if(quotaRequestInProgress) return false;
            quotaRequestInProgress=true;
            return true;
        }
        public bool EndQuotaRefresh() {
            bool manual=ManualQuotaRefresh;
            ManualQuotaRefresh=false;
            quotaRequestInProgress=false;
            return manual;
        }
        public void ApplyQuotaResult(Quota fresh) {
            bool hasReadings=fresh!=null && fresh.Windows.Count>0;
            QuotaRefreshFailed=!hasReadings && (fresh==null || !fresh.UnavailableForAccount);
            if(!QuotaRefreshFailed || Amount==null || Amount.Windows.Count==0) Amount=fresh;
            NextRefresh=Clock.Now+(hasReadings?120:IsAg?10:30);
            if(hasReadings) {
                foreach(Meter window in fresh.Windows)
                    if(window.Valid && window.Reset>0) NextRefresh=Math.Min(NextRefresh,window.Reset+2);
            }
        }
    }

    class Meter {
        public string Group,Period;
        public int Minutes;
        public string Label {
            get {
                if(Minutes<=0) return string.IsNullOrEmpty(Period)?"额度":Period;
                if(Minutes%1440==0) return Minutes/1440+"d";
                if(Minutes%60==0) return Minutes/60+"h";
                return Minutes+"m";
            }
        }
        public double Left;
        public long Reset;
        public bool Valid { get { return Reset==0 || Reset>Clock.Now; } }
        public string Percent { get { return Left.ToString("0")+"%"; } }
        public string Countdown {
            get {
                long delta=Reset-Clock.Now;
                if(Reset==0) return "重置时间未知";
                if(delta<=0) return "等待更新";
                TimeSpan t=TimeSpan.FromMinutes(Math.Ceiling(delta/60.0));
                if(t.Days>0) return t.Days+" 天 "+t.Hours+" 小时";
                return t.Hours+" 小时 "+t.Minutes+" 分";
            }
        }
    }

    class Quota {
        public readonly List<Meter> Windows=new List<Meter>();
        public long Time;
        public string Plan, Message;
        public bool UnavailableForAccount;
        public static object Get(Map m,string key) { object v; return m!=null && m.TryGetValue(key,out v) ? v : null; }

        public static Quota Parse(Map result,string plan) {
            var limits=Get(result,"rateLimitsByLimitId") as Map;
            var data=Get(limits,"codex") as Map ?? Get(result,"rateLimits") as Map;
            var q=new Quota { Time=Clock.Now, Plan=Convert.ToString(Get(data,"planType") ?? plan) };
            foreach(string name in new[]{"primary","secondary"}) {
                var part=Get(data,name) as Map;
                object used=Get(part,"usedPercent") ?? Get(part,"used_percent");
                if(used==null) continue;
                long reset=Convert.ToInt64(Get(part,"resetsAt") ?? Get(part,"resets_at"));
                q.Windows.Add(new Meter {
                    Minutes=Convert.ToInt32(Get(part,"windowDurationMins") ?? Get(part,"window_minutes")),
                    Left=Math.Max(0,Math.Min(100,100-Convert.ToDouble(used))),
                    Reset=reset>0 && reset<=253402300799 ? reset : 0
                });
            }
            q.Windows.Sort((a,b)=>(a.Minutes>0?a.Minutes:int.MaxValue).CompareTo(b.Minutes>0?b.Minutes:int.MaxValue));
            if(q.Windows.Count==0) q.Message="未返回额度数据";
            return q;
        }
        static string Executable() {
            // Resolve the Store version even when launched outside the Codex terminal.
            foreach(string name in new[]{"ChatGPT","codex"}) {
                foreach(var process in Process.GetProcessesByName(name)) {
                    using(process) {
                        try {
                            string location=process.MainModule.FileName;
                            string candidate=name=="codex"? location : Path.Combine(Path.GetDirectoryName(location),"resources","codex.exe");
                            if(File.Exists(candidate)) return candidate;
                        } catch (System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {}
                    }
                }
            }
            var dirs=(Environment.GetEnvironmentVariable("PATH")??"").Split(';');
            foreach(string folder in dirs) {
                if(!Path.IsPathRooted(folder)) continue;
                string file=Path.Combine(folder,"codex.exe");
                if(File.Exists(file)) return file;
            }
            string root=Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\OpenAI\Codex\bin");
            return Directory.Exists(root) ? Directory.GetFiles(root,"codex.exe",SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
        }
        public static Quota Fetch() {
            string file=Executable();
            if(file==null) return null;
            var start=new ProcessStartInfo(file,"app-server --stdio") {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,
                WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };
            using(var process=Process.Start(start)) {
                try {
                    process.BeginErrorReadLine();
                    var input=process.StandardInput;
                    input.AutoFlush=true;
                    input.WriteLine(@"{""id"":1,""method"":""initialize"",""params"":{""clientInfo"":{""name"":""OrbitDesk"",""version"":"""+AppInfo.Version+@"""}}}");
                    var timer=Stopwatch.StartNew();
                    var parser=new JavaScriptSerializer();
                    string plan="";
                    while(timer.ElapsedMilliseconds<15000) {
                        var line=process.StandardOutput.ReadLineAsync();
                        if(!line.Wait(15000-(int)Math.Min(14999,timer.ElapsedMilliseconds)) || line.Result==null) break;
                        var response=parser.Deserialize<Map>(line.Result);
                        int id=Convert.ToInt32(Get(response,"id"));
                        if(id==1) {
                            input.WriteLine(@"{""method"":""initialized""}");
                            input.WriteLine(@"{""id"":2,""method"":""account/read"",""params"":{""refreshToken"":false}}");
                        }
                        if(id==2) {
                            var info=Get(response,"result") as Map;
                            var account=Get(info,"account") as Map;
                            if(info!=null && account==null)
                                return new Quota { Message="请登录 Codex", UnavailableForAccount=true };
                            if(Convert.ToString(Get(account,"type"))=="apiKey")
                                return new Quota { Message="API 密钥登录无订阅额度", UnavailableForAccount=true };
                            plan=Convert.ToString(Get(account,"planType"));
                            input.WriteLine(@"{""id"":3,""method"":""account/rateLimits/read"",""params"":{}}");
                        }
                        if(id==3) {
                            var result=Get(response,"result") as Map;
                            if(result==null) return new Quota { Plan=plan, Message="额度查询失败 · F5 重试" };
                            return Parse(result,plan);
                        }
                    }
                    return null;
                } finally {
                    try { process.StandardInput.Close(); } catch(IOException) {}
                    if(!process.WaitForExit(1800)) process.Kill();
                }
            }
        }
    }

    static class Antigravity {
        public static readonly string Database=Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gemini","antigravity","conversation_summaries.db");

        static int ParseWindowMinutes(string period) {
            if(string.IsNullOrEmpty(period)) return 0;
            switch(period) {
                case "weekly": return 10080;
                case "daily": return 1440;
                case "hourly": return 60;
                case "five_hour": case "five_hourly": return 300;
            }
            var m=Regex.Match(period,@"^(\d+)\s*([mhdw])$");
            if(!m.Success) return 0;
            int value;
            if(!int.TryParse(m.Groups[1].Value,out value) || value<=0) return 0;
            switch(m.Groups[2].Value) {
                case "m": return value;
                case "h": return value*60;
                case "d": return value*1440;
                case "w": return value*10080;
                default: return 0;
            }
        }
        public static Quota ParseQuota(Map result) {
            var quota=new Quota { Time=Clock.Now };
            var response=Quota.Get(result,"response") as Map ?? result;
            var groups=Quota.Get(response,"groups") as System.Collections.IEnumerable ?? new object[0];
            var groupOrder=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach(var group in groups.OfType<Map>()) {
                string name=Regex.Replace(Convert.ToString(Quota.Get(group,"displayName"))," Models$","");
                if(!groupOrder.ContainsKey(name)) groupOrder[name]=groupOrder.Count;
                var buckets=Quota.Get(group,"buckets") as System.Collections.IEnumerable ?? new object[0];
                foreach(var bucket in buckets.OfType<Map>()) {
                    var fraction=Quota.Get(bucket,"remainingFraction");
                    if(fraction==null) continue;
                    string period=Convert.ToString(Quota.Get(bucket,"window")).Trim().ToLowerInvariant();
                    int minutes=ParseWindowMinutes(period);
                    DateTimeOffset reset;
                    DateTimeOffset.TryParse(Convert.ToString(Quota.Get(bucket,"resetTime")),out reset);
                    quota.Windows.Add(new Meter {
                        Group=name, Period=period, Minutes=minutes,
                        Left=Math.Max(0,Math.Min(100,100*Convert.ToDouble(fraction))),
                        Reset=reset==default(DateTimeOffset)?0:reset.ToUnixTimeSeconds()
                    });
                }
            }
            quota.Windows.Sort((a,b)=>{
                int g=groupOrder[a.Group].CompareTo(groupOrder[b.Group]);
                if(g!=0) return g;
                return (a.Minutes>0?a.Minutes:int.MaxValue).CompareTo(b.Minutes>0?b.Minutes:int.MaxValue);
            });
            if(quota.Windows.Count==0) quota.Message="未返回额度数据";
            return quota;
        }

        public static readonly string DaemonPath=Path.Combine(Path.GetDirectoryName(Database),"daemon");
        public static Quota FetchQuota() {
            var directory=new DirectoryInfo(DaemonPath);
            var parser=new JavaScriptSerializer();
            var servers=new HashSet<int>();
            foreach(var process in Process.GetProcessesByName("language_server")) {
                using(process) {
                    try {
                        if(process.MainModule.FileName.EndsWith(@"\antigravity\resources\bin\language_server.exe",
                            StringComparison.OrdinalIgnoreCase)) servers.Add(process.Id);
                    } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
                }
            }
            if(servers.Count==0 || !directory.Exists) return null;
            foreach(var file in directory.GetFiles("hub_*.json").OrderByDescending(f=>f.LastWriteTimeUtc)) {
                Map hub;
                try { hub=parser.Deserialize<Map>(File.ReadAllText(file.FullName)); }
                catch(IOException) { continue; }
                catch(ArgumentException) { continue; }
                int pid,port;
                if(!int.TryParse(Convert.ToString(Quota.Get(hub,"pid")),out pid) || !servers.Contains(pid)) continue;
                if(!int.TryParse(Convert.ToString(Quota.Get(hub,"httpPort")),out port) || port<1 || port>65535) continue;
                var request=WebRequest.CreateHttp("http://127.0.0.1:"+port+
                    "/exa.language_server_pb.LanguageServerService/RetrieveUserQuotaSummary");
                request.Proxy=null;
                request.AllowAutoRedirect=false;
                request.Timeout=request.ReadWriteTimeout=6000;
                request.Method="POST";
                request.ContentType="application/json";
                request.Headers["Connect-Protocol-Version"]="1";
                request.Headers["X-Codeium-Csrf-Token"]=Convert.ToString(Quota.Get(hub,"csrfToken"));
                request.ContentLength=2;
                try {
                    using(var body=request.GetRequestStream()) body.Write(Encoding.UTF8.GetBytes("{}"),0,2);
                    using(var reply=request.GetResponse())
                    using(var reader=new StreamReader(reply.GetResponseStream())) {
                        var parsed=ParseQuota(parser.Deserialize<Map>(reader.ReadToEnd()));
                        if(parsed!=null && parsed.Windows.Count>0) return parsed;
                    }
                } catch(WebException) { continue; }
                  catch(IOException) { continue; }
                  catch(ArgumentException) { continue; }
            }
            return null;
        }

        // An idle record alone does not tell us whether the task just finished.
        public static void TrackCompletion(Snapshot previous,Snapshot current) {
            foreach(var job in current.Jobs.Where(j=>j.Status=="idle")) {
                var last=previous.Jobs.FirstOrDefault(j=>j.Id==job.Id);
                if(last==null) continue;
                if(last.Active || (last.Status=="completed" && last.Updated==job.Updated)) {
                    job.Status="completed";
                    job.End=last.Active?Clock.Now:last.End;
                }
            }
        }
        // In Antigravity 2.40+ conversation_summaries.status only has IDLE/RUNNING/CANCELING/BUSY.
        // Inspect step metadata after the latest USER_INPUT (14): WAITING is 9,
        // ERROR_MESSAGE is step_type 17, ERROR is status 7, CANCELED/INTERRUPTED are 6/12.
        static readonly Dictionary<string,KeyValuePair<long,string>> finishedCache=
            new Dictionary<string,KeyValuePair<long,string>>();
        static bool WaitingForInput(string summaryPath,string id) {
            Guid conversation;
            if(!Guid.TryParseExact(id,"D",out conversation)) return false;
            string path=Path.Combine(Path.GetDirectoryName(summaryPath),"conversations",id+".db");
            if(!File.Exists(path)) return false;
            const string sql=@"SELECT 1 FROM steps WHERE status=9 AND idx>
                coalesce((SELECT max(idx) FROM steps WHERE step_type=14),-1) LIMIT 1";
            try {
                using(var db=new Store(path)) return db.Query(sql,1).Any();
            } catch(IOException) { return false; }
              catch(UnauthorizedAccessException) { return false; }
        }
        static string FinishedStatus(string summaryPath,string id,long updated) {
            string key=summaryPath+"|"+id;
            lock(finishedCache) {
                KeyValuePair<long,string> cached;
                if(finishedCache.TryGetValue(key,out cached) && cached.Key==updated) return cached.Value;
            }
            Guid conversation;
            if(!Guid.TryParseExact(id,"D",out conversation)) return "idle";
            string path=Path.Combine(Path.GetDirectoryName(summaryPath),"conversations",id+".db");
            if(!File.Exists(path)) return "idle";
            const string sql=@"SELECT step_type,status FROM steps WHERE idx>
                coalesce((SELECT max(idx) FROM steps WHERE step_type=14),-1)
                ORDER BY idx DESC LIMIT 1";
            string result="idle";
            try {
                using(var db=new Store(path)) {
                    var last=db.Query(sql,2).FirstOrDefault();
                    if(last!=null) {
                        int type,st;
                        int.TryParse(last[0],out type);
                        int.TryParse(last[1],out st);
                        if(type==17 || st==7 || st==4) result="failed";
                        else if(st==6 || st==12) result="interrupted";
                    }
                }
            } catch(IOException) { return "idle"; }
              catch(UnauthorizedAccessException) { return "idle"; }
            lock(finishedCache) {
                if(finishedCache.Count>200) finishedCache.Clear();
                finishedCache[key]=new KeyValuePair<long,string>(updated,result);
            }
            return result;
        }
        public static Snapshot Read(string path) {
            const string sql=@"SELECT conversation_id,title,status,not_fully_idle,killed,
                strftime('%s',last_modified_time),strftime('%s',last_user_input_time)
                FROM conversation_summaries WHERE coalesce(nesting_depth,0)=0
                ORDER BY last_modified_time DESC LIMIT 100";
            var jobs=new List<Job>();
            using(var db=new Store(path)) {
                foreach(var row in db.Query(sql,7)) {
                    long updated,start;
                    if(!long.TryParse(row[5],out updated) || Clock.Now-updated>=86400) continue;
                    long.TryParse(row[6],out start);
                    string status=row[2].ToUpperInvariant();
                    bool waiting=status.Contains("WAITING") || status.Contains("APPROVAL") || status.Contains("NEEDS_INPUT");
                    bool running=waiting || status.EndsWith("_RUNNING") || status.EndsWith("_BUSY") ||
                        status.EndsWith("_QUEUED") || row[3]=="1";
                    bool failed=status.Contains("ERROR") || status.Contains("FAILED");
                    bool stopped=row[4]=="1" || status.Contains("CANCEL") || status.Contains("INTERRUPT");
                    string title=Regex.Replace(row[1],@"\s+"," ").Trim();
                    var job=new Job {
                        Id=row[0], Name=title.Length==0?"Antigravity 会话":title,
                        Updated=updated, Start=start, End=updated,
                        Status=stopped?"interrupted":failed?"failed":running?"inProgress":"idle"
                    };
                    job.Waiting=job.Active && waiting;
                    jobs.Add(job);
                }
            }
            // Release the summary read transaction before opening individual step databases.
            foreach(var job in jobs.Where(j=>j.Active && !j.Waiting))
                job.Waiting=WaitingForInput(path,job.Id);
            foreach(var job in jobs.Where(j=>j.Status=="idle"))
                job.Status=FinishedStatus(path,job.Id,job.Updated);
            return new Snapshot { Connected=true, Jobs=jobs.OrderByDescending(j=>j.Waiting)
                .ThenByDescending(j=>j.Active).ThenByDescending(j=>j.Updated).ToArray() };
        }
    }

    class Observer {
        readonly string home;
        public Observer(string root) { home=root; }
        public static string Home { get { return Environment.GetEnvironmentVariable("CODEX_HOME") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"); } }
        static long Number(string s) { long v; return long.TryParse(s,out v)?v:0; }
        class Tail {
            public long Size=-1;
            public bool Waiting, Asking;
        }
        readonly Dictionary<string,Tail> tails=new Dictionary<string,Tail>();
        const string askTool=@"(?:\w+__)?(?:request_user_input(?:_async)?|ask_user)";
        const string inputTool=@"(?:\w+__)?(?:request_user_input(?:_async)?|ask_user|request_permissions)";
        static readonly Regex askCall=new Regex(@"^(?:\w+\.)*"+askTool+"$");
        static readonly Regex waitCall=new Regex(@"^(?:\w+\.)*"+inputTool+"$");
        // Desktop Codex wraps native calls inside exec. Ignore tool names in shell
        // strings, comments and examples, and never evaluate the wrapper code.
        static readonly Regex wrappedTool=new Regex(
            @"//[^\r\n]*|/\*[\s\S]*?\*/|(?<quote>['""\x60])(?:\\[\s\S]|(?!\k<quote>)[^\\])*\k<quote>"+
            @"|(?<ask>\b(?:tools\.)?"+askTool+@"\s*\()"+
            @"|(?<request>\b(?:tools\.)?(?:\w+__)?request_permissions\s*\()"+
            @"|(?<command>\btools\.exec_command\s*\()"+
            @"|(?<elevated>\bsandbox_permissions\s*:\s*['""]require_escalated['""])",
            RegexOptions.None,TimeSpan.FromMilliseconds(50));
        static bool NeedsInput(Map payload,JavaScriptSerializer parser,out bool isQuestion) {
            isQuestion=false;
            string name=Convert.ToString(Quota.Get(payload,"name"));
            if(askCall.IsMatch(name)) { isQuestion=true; return true; }
            if(waitCall.IsMatch(name)) return true;
            if(name=="exec_command" || name=="functions.exec_command") {
                var args=parser.Deserialize<Map>(Convert.ToString(Quota.Get(payload,"arguments")));
                return Convert.ToString(Quota.Get(args,"sandbox_permissions"))=="require_escalated";
            }
            if(name!="exec" && name!="functions.exec") return false;
            string input=Convert.ToString(Quota.Get(payload,"input"));
            if(!input.Contains("request_") && !input.Contains("ask_user") && !input.Contains("require_escalated")) return false;
            bool command=false;
            foreach(Match token in wrappedTool.Matches(input)) {
                if(token.Groups["ask"].Success) { isQuestion=true; return true; }
                if(token.Groups["request"].Success) return true;
                if(token.Groups["command"].Success) command=true;
                if(command && token.Groups["elevated"].Success) return true;
            }
            return false;
        }
        // An async question returns {"accepted":true} immediately. Its actual
        // answer arrives later as a user message keyed by the original call ID.
        static void ApplyReply(Map payload,HashSet<string> pending,JavaScriptSerializer parser) {
            const string tag="<send_user_message_question_reply>";
            var content=Quota.Get(payload,"content") as System.Collections.IEnumerable;
            if(content==null || pending.Count==0 || Convert.ToString(Quota.Get(payload,"role"))!="user") return;
            foreach(var part in content.OfType<Map>()) {
                string text=Convert.ToString(Quota.Get(part,"text")).Trim();
                if(!text.StartsWith(tag,StringComparison.Ordinal)) continue;
                int end=text.IndexOf("</send_user_message_question_reply>",StringComparison.Ordinal);
                if(end<tag.Length) continue;
                var replies=parser.Deserialize<Map[]>(text.Substring(tag.Length,end-tag.Length));
                if(replies==null) continue;
                foreach(var reply in replies) {
                    var key=parser.Deserialize<object[]>(Convert.ToString(Quota.Get(reply,"questionItemId")));
                    if(key!=null && key.Length>=2) pending.Remove(Convert.ToString(key[1]));
                }
            }
        }
        static readonly Regex waitEvent=new Regex(@"^(\w+_approval_request|request_user_input|request_permissions|approval_required|waiting_for_input|waiting_for_approval)$");
        static readonly Regex resolved=new Regex(@"^(user_input_response|approval_response|request_permissions_response|request_user_input_response|exec_command_begin|exec_command_end)$");
        // Only complete records at the end of an active rollout, never saved chat text.
        static void ReadTail(Job j,Tail cache) {
            using(var stream=new FileStream(j.FileName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                long len=stream.Length;
                if(cache.Size==len) return;
                long offset=Math.Max(0,len-384*1024);
                stream.Position=offset;
                var serializer=new JavaScriptSerializer();
                var requests=new HashSet<string>();
                var questions=new HashSet<string>();
                using(var reader=new StreamReader(stream,Encoding.UTF8)) {
                    if(offset!=0) reader.ReadLine();
                    string line;
                    while((line=reader.ReadLine())!=null) {
                        if(line.Length>100000 || !line.EndsWith("}")) continue;
                        string header=line.Substring(0,Math.Min(line.Length,180));
                        if(!header.Contains("event_msg") && !header.Contains("response_item")) continue;
                        try {
                            var row=serializer.Deserialize<Map>(line);
                            var payload=Quota.Get(row,"payload") as Map;
                            string type=Convert.ToString(Quota.Get(payload,"type"));
                            string id=Convert.ToString(Quota.Get(payload,"call_id"));
                            if(waitEvent.IsMatch(type)) requests.Add(id);
                            else if(type=="task_complete" || type=="turn_aborted" || type=="task_started") {
                                requests.Clear(); questions.Clear();
                            } else if(type=="message") {
                                ApplyReply(payload,questions,serializer);
                            } else if(type=="function_call" || type=="custom_tool_call") {
                                bool isQuestion;
                                if(Convert.ToString(Quota.Get(payload,"name"))=="request_user_input_async")
                                    questions.Add(id);
                                else if(NeedsInput(payload,serializer,out isQuestion)) {
                                    if(isQuestion) questions.Add(id);
                                    else requests.Add(id);
                                }
                            } else if(resolved.IsMatch(type) || type=="function_call_output" || type=="custom_tool_call_output") {
                                requests.Remove(id);
                                requests.Remove("");
                                if(questions.Contains(id) && !Regex.IsMatch(Convert.ToString(Quota.Get(payload,"output")),
                                    @"""accepted""\s*:\s*true")) questions.Remove(id);
                            }
                        } catch(ArgumentException) {} catch(InvalidOperationException) {} catch(RegexMatchTimeoutException) {}
                    }
                }
                cache.Waiting=requests.Count>0 || questions.Count>0;
                cache.Asking=questions.Count>0 && requests.Count==0;
                cache.Size=len;
            }
        }
        public Snapshot Read() {
            var jobs=new Dictionary<string,Job>();
            using(var state=new Store(Path.Combine(home,"state_5.sqlite"))) {
                const string sql=@"SELECT id,coalesce(nullif(name,''),substr(title,1,72)),updated_at,rollout_path
                  FROM threads WHERE archived=0 AND coalesce(thread_source,'user') IN ('user','cli','vscode')
                  ORDER BY updated_at DESC LIMIT 64";
                foreach(string[] row in state.Query(sql,4)) {
                    string title=Regex.Replace(row[1],@"\s+"," ").Trim();
                    jobs[row[0]]=new Job { Id=row[0],Name=title.Length>0?title:"Codex 会话", Updated=Number(row[2]), FileName=row[3] };
                }
            }
            using(var history=new Store(Path.Combine(home,"thread_history_1.sqlite"))) {
                // One indexed lookup per thread avoids scanning conversation bodies.
                var ids=jobs.Keys.Where(id=>Regex.IsMatch(id,@"^[a-f0-9-]{36}$")).ToList();
                if(ids.Count==0) return new Snapshot { Connected=true };
                string sql=string.Join(" UNION ALL ",ids.Select(id=>
                    "SELECT * FROM (SELECT thread_id,status,started_at,completed_at FROM thread_turns WHERE thread_id='"
                    +id+"' ORDER BY rollout_ordinal DESC LIMIT 1)"));
                foreach(string[] row in history.Query(sql,4)) {
                    Job j=jobs[row[0]];
                    j.Status=row[1]; j.Start=Number(row[2]); j.End=Number(row[3]);
                    if(j.End==0 && !j.Active) j.End=j.Updated;
                }
            }
            long now=Clock.Now;
            var recent=jobs.Values.Where(j=>j.Status!=null && (j.Active?now-j.Updated<86400:now-j.End<86400))
                .OrderByDescending(j=>j.Updated).ToList();
            foreach(var j in recent.Where((j,i)=>i<3 || j.Active)) {
                if(!File.Exists(j.FileName)) continue;
                Tail tail;
                if(!tails.TryGetValue(j.Id,out tail)) tails[j.Id]=tail=new Tail();
                try {
                    ReadTail(j,tail);
                    j.Waiting=j.Active && tail.Waiting;
                    j.Asking=j.Active && tail.Asking;
                } catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
            foreach(string old in tails.Keys.Except(recent.Select(j=>j.Id)).ToList()) tails.Remove(old);
            var visible=recent.Where(j=>!j.Active || now-j.Updated<1200 || j.Waiting || WriterPresent(j.Id));
            return new Snapshot { Connected=true, Jobs=visible.OrderByDescending(j=>j.Waiting).ThenByDescending(j=>j.Active)
                .ThenByDescending(j=>j.Active ? j.Start : j.End).ToArray() };
        }
        bool WriterPresent(string id) {
            string path=Path.Combine(home,"thread-writer-locks",id+".lock");
            if(!File.Exists(path)) return false;
            try { using(var handle=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None)) return false; }
            catch(IOException) { return true; } catch(UnauthorizedAccessException) { return false; }
        }
    }
}
