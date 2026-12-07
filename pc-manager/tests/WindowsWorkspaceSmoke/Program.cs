using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class Program {
    static readonly string[] OriginalTabs={"dashboard","ethernet","ping","usb","com","scpi","measurement","compare","lan-share"};
    const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Exception dispatcherFailure;

    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int GetClassName(IntPtr window,StringBuilder name,int capacity);

    [STAThread]
    static int Main(string[] args) {
        try {
            Expect(args.Length==1,"Supply the path to the staged PCManager.exe.");
            string exe=Path.GetFullPath(args[0]);
            Expect(File.Exists(exe),"Staged PCManager.exe does not exist.");
            VerifyExecutable(exe);
            VerifyWorkspaces(exe);
            Console.WriteLine("Windows workspace smoke passed.");
            return 0;
        } catch(Exception e) {
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    static void VerifyExecutable(string exe) {
        string folder=Path.GetDirectoryName(exe);
        Expect(!File.Exists(Path.Combine(folder,"ayarlar.json"))&&!File.Exists(Path.Combine(folder,".pcmanager-installed")),
            "Smoke requires a fresh, isolated Portable folder.");
        var start=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=folder};
        using(var process=Process.Start(start)) {
            Expect(process!=null,"The packaged executable did not start.");
            try {
                var clock=Stopwatch.StartNew();
                bool ready=false;
                while(clock.Elapsed<TimeSpan.FromSeconds(25)&&!process.HasExited) {
                    process.Refresh();
                    var window=process.MainWindowHandle;
                    if(window!=IntPtr.Zero) {
                        var name=new StringBuilder(256);
                        GetClassName(window,name,name.Capacity);
                        // Both the application and a fatal native MessageBox use
                        // the title PC Manager. Require the real WPF window class.
                        if(string.Equals(process.MainWindowTitle,"PC Manager",StringComparison.Ordinal)&&
                            name.ToString().StartsWith("HwndWrapper[",StringComparison.Ordinal)&&process.Responding) {
                            ready=true;break;
                        }
                    }
                    Thread.Sleep(100);
                }
                if(!ready&&process.HasExited)throw new InvalidOperationException("Portable exited before a WPF window appeared: "+process.ExitCode);
                Expect(ready,"No responsive PC Manager WPF window appeared within 25 seconds.");
                Console.WriteLine("PASS clean Portable startup ({0} ms)",clock.ElapsedMilliseconds);
                Expect(process.CloseMainWindow()&&process.WaitForExit(7000),"Portable did not close normally.");
                Expect(process.ExitCode==0,"Portable returned a nonzero exit code: "+process.ExitCode);
            } finally {
                if(!process.HasExited){process.Kill();process.WaitForExit(3000);}
            }
        }
    }

    static void VerifyWorkspaces(string exe) {
        var assembly=Assembly.LoadFrom(exe);
        var screenType=assembly.GetType("PCManager.Screen",true);
        var ctor=screenType.GetConstructor(Instance,null,new[]{typeof(bool)},null);
        Expect(ctor!=null,"PC Manager window constructor was not found.");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.DispatcherUnhandledException+=(sender,eventArgs)=>{
            dispatcherFailure=eventArgs.Exception;
            eventArgs.Handled=true; // Leave the WPF pump so this test can report failure.
        };
        Window screen=null;
        try {
            screen=(Window)ctor.Invoke(new object[]{false});
            var loaded=RequiredField(screenType,"workspaceLoaded");
            // The previous check launched the real application with normal startup.
            // Prevent polling and LAN discovery only for this layout-focused pass.
            loaded.SetValue(screen,true);
            screen.ShowActivated=false;
            screen.ShowInTaskbar=false;
            screen.Show();
            Pump(app.Dispatcher);
            loaded.SetValue(screen,false);
            var tabs=(TabControl)RequiredField(screenType,"tabs").GetValue(screen);
            var title=(TextBlock)RequiredField(screenType,"workTitle").GetValue(screen);
            var ensure=screenType.GetMethod("EnsureWorkspace",Instance);
            var open=screenType.GetMethod("OpenWorkspace",Instance);
            Expect(ensure!=null&&open!=null,"The workspace navigation entry points are missing.");
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(TabItem tab in tabs.Items) {
                var item=tab.Tag;
                Expect(item!=null,"Navigation item is missing module metadata.");
                string id=(string)item.GetType().GetProperty("Id",Instance).GetValue(item,null);
                string expectedTitle=(string)item.GetType().GetProperty("Title",Instance).GetValue(item,null);
                Expect(!string.IsNullOrWhiteSpace(id)&&seen.Add(id),"Duplicate/blank workspace id: "+id);
                Expect((bool)ensure.Invoke(screen,new object[]{tab}),"Workspace builder failed: "+id);
                open.Invoke(screen,new object[]{id});
                Pump(app.Dispatcher);
                Expect(ReferenceEquals(tabs.SelectedItem,tab)&&title.Text==expectedTitle,"Navigation did not open expected section: "+id);
                var content=tab.Content as FrameworkElement;
                Expect(content!=null&&ReferenceEquals(tabs.SelectedContent,content),"Selected content is missing: "+id);
                content.UpdateLayout();
                Pump(app.Dispatcher);
                Expect(content.IsVisible&&content.ActualWidth>=50&&content.ActualHeight>=30,"Content did not lay out: "+id);
                int w=(int)Math.Ceiling(content.ActualWidth),h=(int)Math.Ceiling(content.ActualHeight);
                var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
                image.Render(content);
                if(dispatcherFailure!=null)throw new InvalidOperationException("WPF error while rendering "+id,dispatcherFailure);
                Console.WriteLine("PASS workspace {0} ({1}x{2})",id,w,h);
            }
            Expect(OriginalTabs.All(seen.Contains),"Missing built-in workspace(s): "+string.Join(", ",OriginalTabs.Where(x=>!seen.Contains(x))));
        } finally {
            if(screen!=null)screen.Close();
            app.Shutdown();
        }
        if(dispatcherFailure!=null)throw new InvalidOperationException("WPF dispatcher error",dispatcherFailure);
    }

    static FieldInfo RequiredField(Type type,string name) {
        var field=type.GetField(name,Instance);
        Expect(field!=null,"Missing test contract field: "+name);
        return field;
    }
    static void Pump(Dispatcher dispatcher) {
        var frame=new DispatcherFrame();
        dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
        if(dispatcherFailure!=null)throw new InvalidOperationException("WPF dispatcher error",dispatcherFailure);
    }
    static void Expect(bool condition,string message) {
        if(!condition)throw new InvalidOperationException(message);
    }
}
