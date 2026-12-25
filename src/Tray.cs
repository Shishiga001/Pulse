using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

namespace Pulse {
 internal partial class MainUI {
    const string ActivationName=@"Local\PulseGame.Show.1";
    static EventWaitHandle activateWindow;
    Forms.NotifyIcon trayIcon;
    Forms.ContextMenuStrip trayMenu;
    Forms.ToolStripItem stopItem;
    System.Drawing.Icon iconFile;
    void HideToTray(){
        try{
            if(trayIcon==null){
                trayMenu=new Forms.ContextMenuStrip();
                trayMenu.Items.Add("Открыть Pulse",null,delegate{RestoreWindow();});
                stopItem=trayMenu.Items.Add("Остановить режим",null,delegate{
                    if(Busy&&!stopping&&!recovery&&stop!=null)StartOrStop();
                });
                trayMenu.Items.Add(new Forms.ToolStripSeparator());
                trayMenu.Items.Add("Выйти из Pulse и вернуть настройки",null,delegate{
                    w.Dispatcher.BeginInvoke(new Action(delegate{w.Close();}));
                });
                iconFile=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                if(iconFile==null)throw new IOException();
                trayIcon=new Forms.NotifyIcon{Icon=iconFile,ContextMenuStrip=trayMenu};
                trayIcon.MouseClick+=delegate(object sender,Forms.MouseEventArgs e){
                    if(e.Button==Forms.MouseButtons.Left)RestoreWindow();
                };
            }
            RefreshTray();trayIcon.Visible=true;
            w.Hide();
        }catch{
            DisposeTray();
            Message("Не удалось создать значок Pulse. Используй обычное сворачивание.");
        }
    }
    void RefreshTray(){
        stopItem.Enabled=Busy&&!stopping&&!recovery&&stop!=null;
        string action=Busy&&!running&&!stopping&&!recovery?"Отменить подготовку":"Остановить режим";
        if(stopItem.Text!=action)stopItem.Text=action;
        string state="Pulse  ·  "+T("State").Text;
        if(trayIcon.Text!=state)trayIcon.Text=state;
    }
    void RestoreWindow(){
        if(!w.IsVisible)w.Show();
        w.WindowState=WindowState.Normal;w.Activate();
        SetForegroundWindow(new WindowInteropHelper(w).Handle);
        if(trayIcon!=null)trayIcon.Visible=false;
    }
    void DisposeTray(){
        if(trayIcon!=null){trayIcon.Visible=false;trayIcon.Dispose();trayIcon=null;}
        if(trayMenu!=null){trayMenu.Dispose();trayMenu=null;}
        if(iconFile!=null){iconFile.Dispose();iconFile=null;}
    }
 }
}
