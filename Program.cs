using System;
using System.IO;
using System.Threading;
using System.Windows;
namespace QingLuYin;

internal static class Program
{
    internal static string DataRoot {get;}=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QingLuYin");
    public static void Log(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Store.Root);
            File.AppendAllText(Path.Combine(Store.Root,"errors.log"),DateTime.Now.ToString("s")+" "+ex+Environment.NewLine);
        }catch{}
    }
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length==1 && args[0]=="--expire")
        {
            try{Store.CleanupLoop();}catch(Exception e){Log(e);}return;
        }
        // A hidden tray window has no Process.MainWindowHandle. Signal the UI thread instead.
        using var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QingLuYin.Show.v1");
        using var mutex=new Mutex(true,@"Local\QingLuYin.Desktop.v1",out bool first);
        if(!first)
        {
            show.Set();
            return;
        }
        try
        {
            Directory.CreateDirectory(Store.Root);
            try{Store.Sweep(recover:true);}catch(Exception ex){Log(ex);}
            var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            app.DispatcherUnhandledException+=(_,e)=>{
                Log(e.Exception);e.Handled=true;
                MessageBox.Show("操作未完成。"+e.Exception.GetBaseException().Message,"轻录音",MessageBoxButton.OK,MessageBoxImage.Warning);
            };
            var recorder=new RecorderWindow();
            app.MainWindow=recorder;
            app.Startup+=(_,_)=>recorder.StartInTray();
            var listener=ThreadPool.RegisterWaitForSingleObject(show,
                (_,_)=>app.Dispatcher.InvokeAsync(recorder.RestoreWindow),null,Timeout.Infinite,false);
            try{app.Run();}
            finally{listener.Unregister(null);}
            try{Store.QueueCleanup();}catch(Exception e){Log(e);}
        }
        catch(Exception ex){Log(ex);MessageBox.Show("启动失败。"+ex.GetBaseException().Message,"轻录音");}
        finally {mutex.ReleaseMutex();}
    }
}
