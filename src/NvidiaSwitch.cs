using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace Pulse {
    // Use the NVIDIA App's own switch. Do not terminate the overlay or the container.
    internal static class NvidiaSwitch {
        internal static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"NVIDIA Corporation\NVIDIA App\CEF");
        internal static readonly string AppPath=Path.Combine(Folder,"NVIDIA App.exe");
        internal static readonly string OverlayPath=Path.Combine(Folder,"NVIDIA Overlay.exe");
        static readonly int CurrentSession=Process.GetCurrentProcess().SessionId;
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int cmd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        static Process Find(string path,bool needWindow){
            foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path))){
                try{
                    if(p.SessionId==CurrentSession && String.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase) &&
                        (!needWindow||p.MainWindowHandle!=IntPtr.Zero))return p;
                }catch{}
                p.Dispose();
            }
            return null;
        }
        internal static bool Active(){
#if TEST
            return true;
#else
            using(var item=Find(OverlayPath,false))return item!=null;
#endif
        }
        static bool Named(AutomationElement item,params string[] options){
            return options.Contains(item.Current.Name,StringComparer.OrdinalIgnoreCase);
        }
        static TogglePattern Switch(AutomationElement root,ref bool settings,ref bool features,ref string page){
            var items=root.FindAll(TreeScope.Descendants,Condition.TrueCondition);
            AutomationElement tab=null,settingsButton=null;
            string label=null;
            foreach(AutomationElement item in items){
                var current=item.Current;
                if(current.ControlType==ControlType.Button && current.ClassName.Contains("sidebar-item-button")){
                    if(current.ClassName.Contains(" selected")&&page==null)page=current.Name;
                    if(Named(item,"Настройки","Settings"))settingsButton=item;
                }
                if(current.ControlType==ControlType.TabItem && Named(item,"Функции","Features"))tab=item;
                if(current.AutomationId=="preferences.featureReadiness.share.header")label=current.Name;
                if(current.ControlType!=ControlType.Button || !current.IsEnabled || !current.AutomationId.EndsWith("-button") ||
                    !current.ClassName.Contains("mdc-switch") || !Named(item,"Оверлей NVIDIA","NVIDIA Overlay",label??"__unknown__"))continue;
                object pattern;
                if(item.TryGetCurrentPattern(TogglePattern.Pattern,out pattern))return (TogglePattern)pattern;
            }
            if(!settings && settingsButton!=null && !settingsButton.Current.ClassName.Contains(" selected")){
                ((InvokePattern)settingsButton.GetCurrentPattern(InvokePattern.Pattern)).Invoke();settings=true;
            }else if(!features && tab!=null){
                var sel=(SelectionItemPattern)tab.GetCurrentPattern(SelectionItemPattern.Pattern);
                if(!sel.Current.IsSelected)sel.Select();
                features=true;
            }
            return null;
        }
        static void Back(AutomationElement root,string page){
            if(String.IsNullOrEmpty(page))return;
            foreach(AutomationElement e in root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,page))){
                if(e.Current.ControlType==ControlType.Button && e.Current.ClassName.Contains("sidebar-item-button")){
                    ((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke();return;
                }
            }
        }
        // Persist ownership before toggling. A crash mid-switch therefore leaves a recoverable session.
        internal static bool Set(bool enable,Action beforeToggle,Func<bool> cancel){
#if TEST
            if(cancel())return false;
            beforeToggle();
            return true;
#else
            if(!File.Exists(AppPath))return false;
            Process window=null,own=null;
            AutomationElement root=null;
            string page=null;
            bool settings=false,features=false,clicked=false;
            int attempts=0;long seen=-1,lastClick=-1,lastNav=0;
            try {
                window=Find(AppPath,true);
                if(window==null){
                    using(var existing=Find(AppPath,false)){
                        if(existing==null)
                            own=Process.Start(new ProcessStartInfo(AppPath,"--force-renderer-accessibility"){
                                UseShellExecute=false,WindowStyle=ProcessWindowStyle.Minimized,WorkingDirectory=Folder});
                    }
                }
                var wait=Stopwatch.StartNew();
                while(wait.ElapsedMilliseconds<14500){
                    if(cancel()&&!clicked)return false;
                    if(window!=null&&window.HasExited){window.Dispose();window=null;root=null;}
                    if(window==null)window=Find(AppPath,true);
                    if(wait.ElapsedMilliseconds-lastNav>3200 && seen<0){
                        root=null;settings=false;features=false;lastNav=wait.ElapsedMilliseconds;
                    }
                    if(window!=null&&root==null){
                        if(own!=null && window.Id==own.Id && !IsIconic(window.MainWindowHandle))ShowWindowAsync(window.MainWindowHandle,7);
                        root=AutomationElement.FromHandle(window.MainWindowHandle);
                    }
                    try {
                        if(root!=null){
                            var toggle=Switch(root,ref settings,ref features,ref page);
                            if(toggle!=null){
                                if(seen<0)seen=wait.ElapsedMilliseconds;
                                var state=toggle.Current.ToggleState;
                                if(state==(enable?ToggleState.On:ToggleState.Off)){
                                    if(Active()==enable){
                                        Thread.Sleep(350);
                                        if(Active()==enable)return true;
                                    }
                                }else if(state!=ToggleState.Indeterminate && wait.ElapsedMilliseconds-seen>=550 && attempts<2 && (!clicked||wait.ElapsedMilliseconds-lastClick>5000)){
                                    if(cancel())return false;
                                    if(!clicked)beforeToggle();clicked=true;attempts++;lastClick=wait.ElapsedMilliseconds;
                                    toggle.Toggle();
                                }
                            }
                        }
                    }catch(ElementNotAvailableException){root=null;}
                    Thread.Sleep(220);
                }
                Session.Log("NVIDIA App — таймаут. Попыток "+attempts+", окно "+(window!=null)+", переключатель "+(seen>=0));
            }catch(Exception e){Session.Log("NVIDIA App — "+e.GetBaseException().Message);}
            finally {
                try{
                    if(own!=null && !own.HasExited && (window==null||own.Id==window.Id)){
                        own.Refresh();own.CloseMainWindow();own.WaitForExit(2200);
                    }else if(root!=null&&settings)Back(root,page);
                }catch{}
                if(own!=null)own.Dispose();
                if(window!=null)window.Dispose();
            }
            return false;
#endif
        }
    }
}

