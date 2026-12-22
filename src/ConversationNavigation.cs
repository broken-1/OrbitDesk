using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace Orbit {
    // Antigravity exposes its local conversation links in the sidebar. Only
    // invoke existing links there, never open a loopback URL in a browser.
    static class ConversationNavigation {
        static readonly Condition sidebarNames=new OrCondition(
            new PropertyCondition(AutomationElement.NameProperty,"Sidebar"),
            new PropertyCondition(AutomationElement.NameProperty,"侧边栏"));
        static readonly Condition hyperlinks=new PropertyCondition(
            AutomationElement.ControlTypeProperty,ControlType.Hyperlink);
        static readonly Condition documents=new PropertyCondition(
            AutomationElement.ControlTypeProperty,ControlType.Document);

        internal static bool Matches(string value,Guid target) {
            Uri url;
            return Uri.TryCreate(value,UriKind.Absolute,out url) && url.Scheme=="http" &&
                url.Host=="127.0.0.1" && url.UserInfo.Length==0 &&
                string.Equals(url.AbsolutePath,"/c/"+target.ToString("D"),StringComparison.OrdinalIgnoreCase);
        }

        static string Address(AutomationElement element) {
            return element.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string;
        }

        public static bool OpenAntigravity(string id,CancellationToken cancel) {
            Guid target;
            if(!Guid.TryParseExact(id,"D",out target)) return false;
            // The renderer may still be starting after reopening a tray window.
            var timer=Stopwatch.StartNew();
            bool invoked=false;
            while(timer.ElapsedMilliseconds<5000 && !cancel.IsCancellationRequested) {
                try {
                    IntPtr handle=AgentWindows.Find(true);
                    if(handle!=IntPtr.Zero) {
                        var window=AutomationElement.FromHandle(handle);
                        foreach(AutomationElement doc in window.FindAll(TreeScope.Descendants,documents)) {
                            if(Matches(Address(doc),target)) return true;
                        }
                        if(!invoked) {
                            var sidebar=window.FindFirst(TreeScope.Descendants,sidebarNames);
                            if(sidebar!=null) {
                                foreach(AutomationElement link in sidebar.FindAll(TreeScope.Descendants,hyperlinks)) {
                                    if(!Matches(Address(link),target)) continue;
                                    object pattern;
                                    if(!link.TryGetCurrentPattern(InvokePattern.Pattern,out pattern)) continue;
                                    if(cancel.IsCancellationRequested) return false;
                                    ((InvokePattern)pattern).Invoke();
                                    invoked=true;
                                    break;
                                }
                            }
                        }
                    }
                } catch(ElementNotAvailableException) {
                    // Electron can replace the accessibility tree during navigation.
                } catch(COMException) {
                } catch(InvalidOperationException) {
                } catch(ArgumentException) {
                } catch(UnauthorizedAccessException) { return false; }
                if(cancel.WaitHandle.WaitOne(240)) return false;
            }
            return false;
        }
    }
}
