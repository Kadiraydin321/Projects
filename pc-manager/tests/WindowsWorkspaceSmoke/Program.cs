using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Collections;
using System.Globalization;
using System.Threading.Tasks;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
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
            Expect(args.Length==1||args.Length==2,"Supply the path to the staged PCManager.exe.");
            string exe=Path.GetFullPath(args[0]);
            Expect(File.Exists(exe),"Staged PCManager.exe does not exist.");
            VerifyRuntimeCheck(exe);
            VerifyExecutable(exe);
            VerifyWorkspaces(exe,args.Length==2?args[1]:null);
            Console.WriteLine("Windows workspace smoke passed.");
            return 0;
        } catch(Exception e) {
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    static void VerifyRuntimeCheck(string exe) {
        using(var probe=Process.Start(new ProcessStartInfo(exe,"--runtime-check"){
            UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)})){
            Expect(probe!=null,"The runtime probe did not start.");
            try{
                Expect(probe.WaitForExit(8000)&&probe.ExitCode==0,"The installed modern 4.x Framework must pass without showing a window.");
            } finally {
                if(!probe.HasExited){probe.Kill();probe.WaitForExit(1000);}
            }
        }
        var assembly=Assembly.LoadFrom(exe);
        PortableExecutableKinds flags; ImageFileMachine machine;
        assembly.ManifestModule.GetPEKind(out flags,out machine);
        Expect(machine==ImageFileMachine.I386&&(flags&PortableExecutableKinds.ILOnly)!=0&&
            (flags&PortableExecutableKinds.Preferred32Bit)==0,
            "Windows payload must be pure managed PE32 with no 32-bit preference.");
        if(Environment.Is64BitProcess)Expect((flags&PortableExecutableKinds.Required32Bit)==0,
            "The universal package must not force 32-bit execution on x64.");
        var target=(System.Runtime.Versioning.TargetFrameworkAttribute)Attribute.GetCustomAttribute(
            assembly,typeof(System.Runtime.Versioning.TargetFrameworkAttribute));
        Expect(target!=null&&target.FrameworkName==".NETFramework,Version=v4.7.2","Portable must compile against the 4.7.2 API baseline.");
        var runtime=assembly.GetType("PCManager.RuntimeCompatibility",true);
        var view=runtime.GetMethod("RuntimeRegistryView",BindingFlags.Static|BindingFlags.NonPublic);
        Expect((Microsoft.Win32.RegistryView)view.Invoke(null,new object[]{false})==Microsoft.Win32.RegistryView.Registry32&&
               (Microsoft.Win32.RegistryView)view.Invoke(null,new object[]{true})==Microsoft.Win32.RegistryView.Registry64,
               "The Framework preflight must use the native OS registry view.");
        var classify=runtime.GetMethod("Classify",BindingFlags.Static|BindingFlags.NonPublic);
        var releases=new object[]{null,394802,461308,461807,461808,461814,528040,533320,"4.8.1",-1};
        var expected=new[]{3,3,3,3,0,0,0,0,4,4};
        for(int i=0;i<releases.Length;i++)
            Expect((int)classify.Invoke(null,new object[]{releases[i]})==expected[i],"Unexpected .NET Release decision: "+releases[i]);
        var old=runtime.GetMethod("OlderWindows10",BindingFlags.Static|BindingFlags.NonPublic);
        Expect((bool)old.Invoke(null,new object[]{new Version(10,0,10240)})&&
            (bool)old.Invoke(null,new object[]{new Version(10,0,10586)})&&
            !(bool)old.Invoke(null,new object[]{new Version(10,0,14393)}),"Legacy Windows versions must receive the appropriate guidance.");
        Console.WriteLine("PASS .NET 4.7.2 target, registry thresholds and real current Windows preflight.");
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
                        // the title Müdür. Require the real WPF window class.
                        if(string.Equals(process.MainWindowTitle,"Müdür",StringComparison.Ordinal)&&
                            name.ToString().StartsWith("HwndWrapper[",StringComparison.Ordinal)&&process.Responding) {
                            ready=true;break;
                        }
                    }
                    Thread.Sleep(100);
                }
                if(!ready&&process.HasExited)throw new InvalidOperationException("Portable exited before a WPF window appeared: "+process.ExitCode);
                Expect(ready,"No responsive Müdür WPF window appeared within 25 seconds.");
                Console.WriteLine("PASS clean Portable startup ({0} ms)",clock.ElapsedMilliseconds);
                Expect(process.CloseMainWindow()&&process.WaitForExit(7000),"Portable did not close normally.");
                Expect(process.ExitCode==0,"Portable returned a nonzero exit code: "+process.ExitCode);
            } finally {
                if(!process.HasExited){process.Kill();process.WaitForExit(3000);}
            }
        }
    }

    static void VerifyWorkspaces(string exe,string screenshot) {
        var assembly=Assembly.LoadFrom(exe);
        var screenType=assembly.GetType("PCManager.Screen",true);
        var ctor=screenType.GetConstructor(Instance,null,new[]{typeof(bool)},null);
        Expect(ctor!=null,"Müdür window constructor was not found.");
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
            VerifyWorkspaceAccordion(screen,screenType,tabs,open);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            string allScreens=null;
            if(screenshot!=null){
                allScreens=Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(screenshot),"all-screen-preview")).FullName;
                screen.Width=1250;screen.Height=840;Pump(app.Dispatcher);
            }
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
                if(allScreens!=null){
                    SaveScreen((FrameworkElement)screen.Content,allScreens,seen.Count.ToString("D2")+"-"+id);
                    if(id=="vna-cal"||id=="rf-calculator"||id=="touchstone"){
                        var sections=Visuals(content).OfType<TabControl>().FirstOrDefault();
                        if(sections!=null){
                            int previous=sections.SelectedIndex;
                            for(int i=0;i<sections.Items.Count;i++){
                                sections.SelectedIndex=i;Pump(app.Dispatcher);
                                SaveScreen((FrameworkElement)screen.Content,allScreens,seen.Count.ToString("D2")+"-"+id+"-"+(i+1));
                            }
                            sections.SelectedIndex=previous;
                        }
                    }
                }
            }
            var priorContext=SynchronizationContext.Current;
            try {
                // Model a WPF click; directly invoking a delegate after an idle
                // pump otherwise resumes its async continuation on the pool.
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(screen.Dispatcher));
                var samples=new List<BitmapSource>();
                Action<string> capture=screenshot==null?(Action<string>)null:name=>{
                    var shot=Capture((FrameworkElement)screen.Content);
                    samples.Add(shot);
                    if(allScreens!=null)SaveScreen((FrameworkElement)screen.Content,allScreens,"Ornek-"+name);
                    Console.WriteLine("SAMPLE PANEL "+name+" "+shot.PixelWidth+" "+shot.PixelHeight);
                };
                if(allScreens!=null)CapturePrnDialog(screen,allScreens,Path.GetDirectoryName(exe));
                // The PNG tests require a usable chart canvas even without a screenshot.
                screen.Width=1250;screen.Height=850;Pump(screen.Dispatcher);
                VerifyDashboardUsage(screen,tabs,open);
                VerifyInventorySearch(screen,tabs,open);
                VerifyStorageActions(screen,tabs,open,Path.GetDirectoryName(exe));
                VerifyFolderTemplates(screen,screenType,tabs,open,Path.GetDirectoryName(exe),capture);
                VerifyMeasurement(screen,screenType,tabs,open,capture,Path.GetDirectoryName(exe));
                VerifyAreaPalette(screen,screenType,tabs,capture,Path.GetDirectoryName(exe));
                VerifyMeasurementLineMode(screen,screenType,tabs,Path.GetDirectoryName(exe));
                VerifyTouchstone(screen,screenType,tabs,open,Path.GetDirectoryName(exe),capture);
                VerifyPrnConversion(screen,tabs,Path.GetDirectoryName(exe));
                VerifyRfTools(screen,tabs,open);
                open.Invoke(screen,new object[]{"lan-share"});Pump(screen.Dispatcher);
                var receivePath=(TextBox)RequiredField(screenType,"lanFolderPath").GetValue(screen);
                Expect(receivePath.Text==Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "LAN file reception must display the Windows desktop as its default destination.");
                VerifyCableLoss(screen,screenType,tabs,open,Path.GetDirectoryName(exe),capture,screenshot);
                VerifyToolPaths(screenType.Assembly,Path.GetDirectoryName(exe));
                VerifyDeviceMac(screen,tabs,open,capture);
                VerifyDeviceEditor(screen,tabs,screenshot);
                open.Invoke(screen,new object[]{"compare"});Pump(screen.Dispatcher);
                if(capture!=null)capture("Karsilastirma");
                VerifyFileComparison(screen,screenType,Path.GetDirectoryName(exe));
                if(capture!=null){capture("Hex");SavePanels(samples.ToArray(),screenshot);}
                open.Invoke(screen,new object[]{"measurement"});Pump(screen.Dispatcher);
                VerifyLargeMeasurement(screen,screenType,tabs,Path.GetDirectoryName(exe));
            } finally { SynchronizationContext.SetSynchronizationContext(priorContext); }
            Expect(OriginalTabs.All(seen.Contains),"Missing built-in workspace(s): "+string.Join(", ",OriginalTabs.Where(x=>!seen.Contains(x))));
        } finally {
            if(screen!=null)screen.Close();
            app.Shutdown();
        }
        if(dispatcherFailure!=null)throw new InvalidOperationException("WPF dispatcher error",dispatcherFailure);
    }

    static void VerifyFileComparison(Window screen,Type screenType,string folder){
        var groups=(TabControl)RequiredField(screenType,"cmpTabs").GetValue(screen);
        var views=(TabControl)RequiredField(screenType,"viewTabs").GetValue(screen);
        var a=(TextBox)RequiredField(screenType,"fileA").GetValue(screen);
        var b=(TextBox)RequiredField(screenType,"fileB").GetValue(screen);
        var compare=screenType.GetMethod("CompareFiles",Instance);
        var hex=(DataGrid)RequiredField(screenType,"hexGrid").GetValue(screen);
        var lines=(DataGrid)RequiredField(screenType,"textGrid").GetValue(screen);
        var cursor=(TextBox)RequiredField(screenType,"hexOffset").GetValue(screen);
        groups.SelectedIndex=1;Pump(screen.Dispatcher);

        a.Text=Path.Combine(folder,"Referans.txt");
        b.Text=Path.Combine(folder,"Karsi.txt");
        var original=Enumerable.Range(0,95).Select(i=>"line-"+i).ToArray();
        File.WriteAllLines(a.Text,original);
        File.WriteAllLines(b.Text,original.Take(30).Concat(Enumerable.Range(0,40).Select(i=>"insert-"+i)).Concat(original.Skip(30)));
        Task pending=(Task)compare.Invoke(screen,null);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"text diff alignment");pending.GetAwaiter().GetResult();
        Expect(views.SelectedIndex==0&&lines.Items.Count==135,"All reference and inserted lines must stay visible.");
        var row=lines.Items[70];
        Expect(Equals(row.GetType().GetProperty("LineA").GetValue(row,null),"31")&&
            Equals(row.GetType().GetProperty("LineB").GetValue(row,null),"71")&&
            Equals(row.GetType().GetProperty("Flag").GetValue(row,null),"="),
            "A long insertion must not misalign the following matching text.");
        var moveLine=(Button)RequiredField(screenType,"textForward").GetValue(screen);
        moveLine.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        row=lines.SelectedItem;
        Expect(row!=null&&Equals(row.GetType().GetProperty("Flag").GetValue(row,null),"+"),"Next line difference should select the inserted line.");

        a.Text=Path.Combine(folder,"Referans.bin");b.Text=Path.Combine(folder,"Karsi.bin");
        var bytes=new byte[19000];
        File.WriteAllBytes(a.Text,new byte[18999]);
        bytes[5]=65;bytes[9001]=66;bytes[9002]=67;bytes[18020]=68;
        File.WriteAllBytes(b.Text,bytes);
        pending=(Task)compare.Invoke(screen,null);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"binary byte comparison");pending.GetAwaiter().GetResult();
        var result=RequiredField(screenType,"compareFileResult").GetValue(screen);
        Pump(screen.Dispatcher);
        var inputs=(Expander)RequiredField(screenType,"fileInputs").GetValue(screen);
        Expect(!inputs.IsExpanded&&hex.ActualHeight>=105,"File inputs must yield enough room to view the Hex grid.");
        Expect(views.SelectedIndex==1&&(long)RequiredField(result.GetType(),"Differences").GetValue(result)==5&&
            (long)RequiredField(result.GetType(),"DifferenceRuns").GetValue(result)==4,"Exact byte and range totals must appear.");
        var first=(Button)RequiredField(screenType,"hexFirst").GetValue(screen);
        var next=(Button)RequiredField(screenType,"hexForward").GetValue(screen);
        var previous=(Button)RequiredField(screenType,"hexBack").GetValue(screen);
        first.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>cursor.Text=="0x5","first byte difference");
        next.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>cursor.Text=="0x2329","cross-page next byte difference");
        row=hex.SelectedItem;
        Expect(row!=null&&((string)row.GetType().GetProperty("AsciiB").GetValue(row,null)).Contains("BC"),
            "Selected hex row must show the ASCII for both changed bytes.");
        previous.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>cursor.Text=="0x5","cross-page previous byte difference");
        VerifyHexHighlight(screen,screenType,hex);
        VerifyHexBytePick(screen,screenType,hex,cursor);
        var last=(Button)RequiredField(screenType,"hexLast").GetValue(screen);
        last.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>cursor.Text=="0x4A37","last byte difference");
        var info=(TextBlock)RequiredField(screenType,"hexSelectionStatus").GetValue(screen);
        Expect(info.Text.Contains("A: Eksik")&&info.Text.Contains("B: 00"),"Inspecting the tail must distinguish an absent byte from zero.");
        var page=(TextBlock)RequiredField(screenType,"hexMsg").GetValue(screen);
        Expect(page.Text.StartsWith("Sayfa 3 / 3",StringComparison.Ordinal),"Last page must show its number and the total.");
        var copy=(Button)RequiredField(screenType,"hexCopy").GetValue(screen);
        Expect(copy.IsEnabled,"A selected byte must be copyable.");
        copy.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Expect(Clipboard.GetText()==info.Text,"Copied details must match the selected address and both values.");
        first.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>cursor.Text=="0x5","first byte after last");
        var theme=(ComboBox)RequiredField(screenType,"theme").GetValue(screen);
        int originalTheme=theme.SelectedIndex;
        theme.SelectedIndex=1-originalTheme;Pump(screen.Dispatcher);
        VerifyHexHighlight(screen,screenType,hex);
        theme.SelectedIndex=originalTheme;Pump(screen.Dispatcher);

        var beyond=screenType.Assembly.GetType("PCManager.BeyondCompare",true);
        var args=beyond.GetMethod("LaunchArguments",BindingFlags.Static|BindingFlags.NonPublic);
        string firstPath=Path.Combine(folder,"A space.bin"),secondPath=Path.Combine(folder,"B space.bin");
        string pair="\""+firstPath+"\" \""+secondPath+"\"";
        Expect(Equals(args.Invoke(null,new object[]{firstPath,secondPath,true}),pair+" /fv=\"Hex Compare\" /ro"),
            "Fallback must open both paths in read-only Hex Compare.");
        Expect(Equals(args.Invoke(null,new object[]{firstPath,secondPath,false}),pair),"Folder compare launch must stay unchanged.");
        var policy=screenType.GetMethod("CanTryHexBeyond",BindingFlags.Static|BindingFlags.NonPublic);
        Expect((bool)policy.Invoke(null,new object[]{new IOException()})&&
            !(bool)policy.Invoke(null,new object[]{new OperationCanceledException()})&&
            !(bool)policy.Invoke(null,new object[]{new FileNotFoundException()}),
            "Only an eligible Hex read failure should attempt an automatic handoff.");
        Expect(((Button)RequiredField(screenType,"hexBeyond").GetValue(screen)).IsEnabled,
            "A completed file pair should offer a manual Hex Compare handoff.");
        Console.WriteLine("PASS native text alignment, hex navigation, both themes and read-only handoff arguments");
    }

    static void VerifyHexBytePick(Window screen,Type screenType,DataGrid hex,TextBox cursor){
        var first=hex.Items[0];hex.ScrollIntoView(first);hex.UpdateLayout();Pump(screen.Dispatcher);
        var row=(DataGridRow)hex.ItemContainerGenerator.ContainerFromItem(first);
        var cell=Visuals(row).OfType<TextBlock>().Last(c=>c.GetType().Name=="HexByteText");
        var marked=cell.Inlines.OfType<Run>().Where(r=>r.FontWeight==FontWeights.Bold).ToArray();
        foreach(var run in marked){
            Rect from=run.ContentStart.GetCharacterRect(LogicalDirection.Forward);
            Rect until=run.ContentStart.GetPositionAtOffset(1).GetCharacterRect(LogicalDirection.Backward);
            var point=new Point((from.X+until.X)/2,(from.Top+from.Bottom)/2);
            int index=(int)cell.GetType().GetMethod("ByteAtPoint",Instance).Invoke(cell,new object[]{point});
            Expect(index==5,"Mouse coordinates over both Hex and ASCII must map to the same exact byte.");
            var picked=(Delegate)cell.GetType().GetProperty("BytePicked",Instance).GetValue(cell,null);
            picked.DynamicInvoke(first,index);
            var info=(TextBlock)RequiredField(screenType,"hexSelectionStatus").GetValue(screen);
            Expect(cursor.Text=="0x5"&&info.Text.Contains("A: 00")&&info.Text.Contains("B: 41"),"Clicking a byte must inspect both values.");
        }
    }

    static void VerifyHexHighlight(Window screen,Type screenType,DataGrid hex){
        var firstRow=hex.Items[0];hex.ScrollIntoView(firstRow);hex.UpdateLayout();Pump(screen.Dispatcher);
        var row=(DataGridRow)hex.ItemContainerGenerator.ContainerFromItem(firstRow);
        Expect(row!=null,"First Hex row must be rendered.");
        var highlighter=screenType.Assembly.GetType("PCManager.HexByteText",true);
        var cells=Visuals(row).OfType<TextBlock>().Where(c=>c.GetType()==highlighter).ToArray();
        Expect(cells.Length==2,"Both byte columns must render in the Hex grid.");
        foreach(var c in cells){
            var marked=c.Inlines.OfType<Run>().Where(r=>r.FontWeight==FontWeights.Bold).ToArray();
            Expect(marked.Length==2&&marked[0].Text.Trim().Length==2&&marked[1].Text.Length==1&&
                marked.All(r=>Equals(r.Foreground,screen.FindResource("HexDiffInk"))&&Equals(r.Background,screen.FindResource("HexDiffSurface"))),
                "Only changed Hex bytes and their ASCII counterparts must use the difference palette.");
            Expect(c.Inlines.OfType<Run>().Any(r=>r.FontWeight!=FontWeights.Bold&&r.Background==null),
                "Unchanged bytes must not be painted red.");
        }
        var sample=(TextBlock)Activator.CreateInstance(highlighter,Instance,null,new object[]{true},CultureInfo.InvariantCulture);
        var rowProp=(DependencyProperty)highlighter.GetField("RowProperty",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        var model=Activator.CreateInstance(firstRow.GetType());
        model.GetType().GetProperty("Marks").SetValue(model,"^",null);
        sample.SetValue(rowProp,model);
        Expect(sample.Inlines.OfType<Run>().Any(r=>r.FontWeight==FontWeights.Bold&&r.Text=="--"),
            "Missing byte must be rendered as a highlighted placeholder.");
    }

    static void VerifyWorkspaceAccordion(Window screen,Type screenType,TabControl tabs,MethodInfo open) {
        var groups=(Dictionary<string,Expander>)RequiredField(screenType,"workspaceGroups").GetValue(screen);
        var titles=new[]{"Bilgisayar","Ağ ve Cihazlar","RF ve Ölçüm","Dosyalar"};
        Expect(groups.Count==titles.Length&&titles.All(groups.ContainsKey),"Four Turkish workspace categories must exist.");
        var links=groups.Values.SelectMany(g=>((StackPanel)g.Content).Children.Cast<Button>()).ToArray();
        Expect(links.Length==16&&links.Length==tabs.Items.Count&&links.Select(l=>l.Tag).Distinct().Count()==links.Length,
            "Every workspace must appear in exactly one category.");
        Expect(groups[titles[0]].IsExpanded&&groups.Values.Count(g=>g.IsExpanded)==1,"Only the first category should open at startup.");
        var network=groups[titles[1]];
        var header=Visuals(network).OfType<ToggleButton>().FirstOrDefault();
        Expect(header!=null&&header.Focusable&&header.IsTabStop,"The category header must accept keyboard focus.");
        header.SetCurrentValue(ToggleButton.IsCheckedProperty,true);
        Pump(screen.Dispatcher);
        Expect(network.IsExpanded&&groups[titles[0]].IsExpanded&&groups.Values.Count(g=>g.IsExpanded)==2,"Opening a category must leave other open groups alone.");
        var networkLink=((StackPanel)network.Content).Children.Cast<Button>().First();
        Expect(networkLink.IsVisible&&networkLink.IsTabStop,"Expanded links must be visible and keyboard accessible.");
        networkLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,networkLink));
        Pump(screen.Dispatcher);
        Expect(ReferenceEquals(networkLink.Tag,tabs.SelectedItem),"A workspace link did not select its page.");
        header.SetCurrentValue(ToggleButton.IsCheckedProperty,false);
        Pump(screen.Dispatcher);
        Expect(!networkLink.IsVisible&&groups[titles[0]].IsExpanded&&ReferenceEquals(networkLink.Tag,tabs.SelectedItem),
            "Closing a category must hide its links without changing the active page.");
        open.Invoke(screen,new object[]{"ethernet"});
        Pump(screen.Dispatcher);
        Expect(network.IsExpanded&&networkLink.IsVisible&&groups[titles[0]].IsExpanded,"Opening a hidden page must reveal its category, even for the active page.");
        Console.WriteLine("PASS keyboard-ready accordion (4 categories, 16 pages)");
    }

    static IEnumerable<DependencyObject> Visuals(DependencyObject root) {
        yield return root;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var child in Visuals(VisualTreeHelper.GetChild(root,i)))yield return child;
    }

    static void VerifyDeviceMac(Window screen,TabControl tabs,MethodInfo open,Action<string> capture){
        open.Invoke(screen,new object[]{"ping"});Pump(screen.Dispatcher);
        var page=(FrameworkElement)tabs.SelectedContent;
        var grid=Visuals(page).OfType<DataGrid>().Single();
        var rowType=screen.GetType().Assembly.GetType("PCManager.Device",true);
        Func<string,string,object> sample=(expected,actual)=>{
            var row=Activator.CreateInstance(rowType);
            var known=!string.IsNullOrEmpty(expected);
            rowType.GetProperty("Name").SetValue(row,known?"Örnek analizör":"Örnek test bilgisayarı",null);
            rowType.GetProperty("Address").SetValue(row,known?"192.0.2.10":"192.0.2.11",null);
            rowType.GetProperty("Mac").SetValue(row,expected,null);
            rowType.GetProperty("ObservedMac").SetValue(row,actual,null);
            return row;
        };
        const string observed="02:11:22:33:44:55";
        var match=sample("021122334455",observed);
        var unconfigured=sample("",observed);
        var previous=grid.ItemsSource;
        try{
            grid.ItemsSource=new[]{match,unconfigured};Pump(screen.Dispatcher);
            var expected=(DataGridTextColumn)grid.Columns.Single(c=>Equals(c.Header,"Beklenen MAC"));
            var actual=(DataGridTextColumn)grid.Columns.Single(c=>Equals(c.Header,"Ağdaki MAC"));
            Func<DataGridTextColumn,object,string> cell=(column,row)=>{
                grid.ScrollIntoView(row,column);grid.UpdateLayout();Pump(screen.Dispatcher);
                var text=column.GetCellContent(row) as TextBlock;
                Expect(text!=null,"A MAC cell did not render.");
                return text.Text;
            };
            Expect(cell(expected,match)==observed&&cell(actual,match)==observed+" · Eşleşti",
                "The matching MAC should stay visible with colon formatting.");
            Expect(cell(expected,unconfigured)==""&&cell(actual,unconfigured)==observed,
                "With no expected MAC, only the detected value should appear.");
            if(capture!=null){
                grid.ScrollIntoView(match,grid.Columns[0]);grid.UpdateLayout();Pump(screen.Dispatcher);
                capture("Cihaz-Izleme");
            }
            Console.WriteLine("PASS native device MAC cells: formatted observed address with and without an expected value");
        }finally{grid.ItemsSource=previous;}
    }

    static void VerifyDeviceEditor(Window screen,TabControl tabs,string screenshot){
        var screenType=screen.GetType();
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var config=RequiredField(screenType,"cfg").GetValue(screen);
        var rows=(System.Collections.IList)config.GetType().GetProperty("Devices").GetValue(config,null);
        var runner=RequiredField(screenType,"pingRun").GetValue(screen);
        Func<bool> running=()=> (bool)runner.GetType().GetProperty("Running",flags).GetValue(runner,null);
        var navigate=screenType.GetMethod("OpenWorkspace",flags);
        // This fresh staged Portable has no saved devices, so this does not send traffic.
        Expect(rows.Count==0&&running(),"Opening Device Monitoring should start unpaused polling.");
        navigate.Invoke(screen,new object[]{"dashboard"});Pump(screen.Dispatcher);
        Expect(!running(),"Leaving Device Monitoring must stop polling.");
        navigate.Invoke(screen,new object[]{"ping"});Pump(screen.Dispatcher);
        Expect(running(),"Returning to Device Monitoring should resume only when unpaused.");
        config.GetType().GetProperty("PingPaused").SetValue(config,true,null);
        screenType.GetMethod("ApplyPingRunState",flags).Invoke(screen,null);
        navigate.Invoke(screen,new object[]{"dashboard"});Pump(screen.Dispatcher);
        navigate.Invoke(screen,new object[]{"ping"});Pump(screen.Dispatcher);
        Expect(!running(),"A paused runner must not start on reentry.");
        var rowType=screenType.Assembly.GetType("PCManager.Device",true);
        Func<string,string,object> add=(label,ip)=>{
            var r=Activator.CreateInstance(rowType);
            rowType.GetProperty("Name").SetValue(r,label,null);rowType.GetProperty("Address").SetValue(r,ip,null);
            rowType.GetProperty("Mac").SetValue(r,"02:11:22:33:44:55",null);rows.Add(r);return r;
        };
        var edited=add("Örnek analizör","192.0.2.10");
        var other=add("Örnek test bilgisayarı","192.0.2.11");
        rowType.GetProperty("IsChecked").SetValue(edited,true,null);
        rowType.GetProperty("ObservedMac").SetValue(edited,"02:11:22:33:44:55",null);
        Action refresh=()=>screenType.GetMethod("RefreshDevices",flags).Invoke(screen,null);
        refresh();Pump(screen.Dispatcher);
        var page=(FrameworkElement)tabs.SelectedContent;
        var grid=Visuals(page).OfType<DataGrid>().Single();
        Func<DependencyObject,string,Button> button=(parent,label)=>Visuals(parent).OfType<Button>().Single(b=>Equals(b.Content,label));
        Func<DependencyObject,string,TextBox> field=(parent,label)=>Visuals(parent).OfType<TextBox>().Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)==label);
        Action<Button> click=b=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Exception failure=null;
        Action<Window,string> capture=(window,file)=>{
            if(screenshot==null)return;
            var dir=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(screenshot)),"device-preview");
            Directory.CreateDirectory(dir);
            var panel=(FrameworkElement)window.Content;
            panel.SetValue(Control.BackgroundProperty,window.Background);
            SavePanels(new[]{Capture(panel)},Path.Combine(dir,file+".png"));
        };
        Action<Button,Action<Window>> dialog=(open,check)=>{
            screen.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                var window=screen.OwnedWindows.Cast<Window>().SingleOrDefault(w=>w.IsVisible);
                try{Expect(window!=null,"Device form failed to open.");window.UpdateLayout();check(window);}
                catch(Exception e){failure=e;}
                finally{if(window!=null&&window.IsVisible)window.Close();}
            }));
            click(open);
            if(failure!=null)throw failure;
        };
        try{
            dialog(button(page,"+ Cihaz ekle"),window=>{
                var macEditor=Visuals(window).OfType<Expander>().Single(e=>Equals(e.Header,"MAC şablonlarını düzenle"));
                macEditor.IsExpanded=true;window.UpdateLayout();
                field(window,"Yeni MAC şablon adı").Text="Tezgâh cihazları";
                field(window,"MAC deseni").Text="02:11:22:33:xx:xx";
                click(button(window,"MAC şablonunu kaydet"));
                macEditor.IsExpanded=false;window.UpdateLayout();
                field(window,"MAC baytı 5").Text="44";field(window,"MAC baytı 6").Text="57";
                var name=field(window,"Cihaz adı (isteğe bağlı)");
                var address=field(window,"IPv4 adresi");
                name.Text="Örnek kalibrasyon cihazı";address.Text="192.0.2.20";
                capture(window,"01-Cihaz-Ekle-MAC-Sablonu");
                click(button(window,"Cihazı ekle"));
                var latest=rows[rows.Count-1];
                Expect((string)rowType.GetProperty("ExpectedMacDisplay").GetValue(latest,null)=="02:11:22:33:44:57",
                    "Adding with a MAC template must store the composed address.");
                rows.Remove(latest);refresh();
            });
            grid.SelectedItem=edited;Pump(screen.Dispatcher);
            var edit=button(page,"Düzenle");
            Expect(edit.IsEnabled,"The selected device cannot be edited.");
            dialog(edit,window=>{
                var name=field(window,"Cihaz adı (isteğe bağlı)");
                var address=field(window,"IPv4 adresi");
                var mac=field(window,"MAC adresi (isteğe bağlı)");
                Expect(name.Text=="Örnek analizör"&&address.Text=="192.0.2.10"&&mac.Text=="02:11:22:33:44:55","Missing prefilled device data.");
                capture(window,"02-Cihazi-Duzenle");
                name.Text="Güncellenen analizör";address.Text="192.0.2.11";
                click(button(window,"Değişiklikleri kaydet"));
                Expect(window.IsVisible,"Duplicate IPv4 must be rejected.");
                address.Text="192.0.2.12";mac.Text="02:11:22:33:44:56";
                click(button(window,"Değişiklikleri kaydet"));
                Expect(!window.IsVisible,"Valid edit did not save.");
            });
            Expect(rows.Contains(edited)&&rows.Contains(other)&&(bool)rowType.GetProperty("IsChecked").GetValue(edited,null)&&
                (string)rowType.GetProperty("Address").GetValue(edited,null)=="192.0.2.12"&&
                (string)rowType.GetProperty("ExpectedMacDisplay").GetValue(edited,null)=="02:11:22:33:44:56"&&
                rowType.GetProperty("ObservedMac").GetValue(edited,null)==null,
                "Edit must retain the row/checkbox and clear observed results for a changed IP.");
            var saved=File.ReadAllText(Path.Combine(Path.GetDirectoryName(screenType.Assembly.Location),"ayarlar.json"));
            Expect(saved.Contains("192.0.2.12")&&saved.Contains("02:11:22:33:xx:xx")&&!saved.Contains("192.0.2.10"),"Edit and MAC template were not persisted.");
            Console.WriteLine("PASS native device editing, MAC template, IPv4 collision, checked state and persistence");
        }finally{rows.Remove(edited);rows.Remove(other);refresh();}
    }

    static void VerifyToolPaths(Assembly assembly,string folder){
        const BindingFlags Static=BindingFlags.NonPublic|BindingFlags.Static;
        var server=assembly.GetType("PCManager.HtraServer",true);
        var gate=server.GetMethod("ShouldStart",Static);
        Expect(Equals(gate.Invoke(null,new object[]{true,"Harogic","","5025"}),true),"HTRA should start only on an armed local default.");
        Expect(Equals(gate.Invoke(null,new object[]{true,"Harogic","127.0.0.1","5025"}),true),"Explicit local HTRA endpoint should be eligible.");
        Expect(Equals(gate.Invoke(null,new object[]{false,"Harogic","","5025"}),false),"Default unarmed Harogic should not start HTRA.");
        Expect(Equals(gate.Invoke(null,new object[]{true,"Keysight","","5025"}),false),"Other vendors should not start HTRA.");
        Expect(Equals(gate.Invoke(null,new object[]{true,"Harogic","192.168.1.10","5025"}),false),"Remote endpoint should not start local HTRA.");
        Expect(Equals(gate.Invoke(null,new object[]{true,"Harogic","127.0.0.1","5030"}),false),"Custom port should not start default HTRA.");
        var exe=server.GetMethod("ImageExecutable",Static);
        Expect(Equals(exe.Invoke(null,new object[]{"\"C:\\Program Files\\HTRA Server\\vendor.exe\" -service"}),@"C:\Program Files\HTRA Server\vendor.exe"),"Quoted Windows service path.");
        Expect(Equals(exe.Invoke(null,new object[]{@"C:\HTRA_Server\bin\vendor.exe /service"}),@"C:\HTRA_Server\bin\vendor.exe"),"Bare Windows service path.");
        Expect(exe.Invoke(null,new object[]{@"\\server\share\vendor.exe"})==null,"Remote service path must not be cached.");
        var cache=assembly.GetType("PCManager.ToolPathCache",true);
        var read=cache.GetMethod("Read",Static);var save=cache.GetMethod("Save",Static);
        var root=Path.Combine(folder,Guid.NewGuid().ToString("N"));
        try{
            Expect(read.Invoke(null,new object[]{"one",root})==null,"Fresh path cache must be empty.");
            save.Invoke(null,new object[]{"one",@"C:\HTRA_Server",root});
            save.Invoke(null,new object[]{"two",@"C:\Beyond Compare 4\BCompare.exe",root});
            Expect(Equals(read.Invoke(null,new object[]{"one",root}),@"C:\HTRA_Server"),"HTRA directory must persist independently.");
            Expect(Equals(read.Invoke(null,new object[]{"two",root}),@"C:\Beyond Compare 4\BCompare.exe"),"Beyond compare file must persist independently.");
            save.Invoke(null,new object[]{"one",@"D:\HTRA_Server",root});
            Expect(Equals(read.Invoke(null,new object[]{"one",root}),@"D:\HTRA_Server"),"Stale cache directory must be replaceable.");
        }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
        Console.WriteLine("PASS HTRA service scope and path cache, including Beyond Compare paths");
    }
    static void VerifyCableLoss(Window screen,Type screenType,TabControl tabs,MethodInfo open,string folder,Action<string> capture,string screenshot){
        open.Invoke(screen,new object[]{"touchstone"});Pump(screen.Dispatcher);
        var plotSwitch=screenType.GetMethod("SelectMeasurementPlot",Instance);
        Expect(plotSwitch!=null,"Combined plot routing is missing.");
        plotSwitch.Invoke(screen,new object[]{true});Pump(screen.Dispatcher);
        var page=(FrameworkElement)tabs.SelectedContent;
        Expect(Visuals(page).OfType<TabItem>().Any(t=>Equals(t.Header,"Kayıp grafiği")&&t.IsSelected)&&
            !Visuals(page).OfType<Button>().Any(x=>Equals(x.Content,"Cihazla ölç…")),
            "The loss graph must share the plotting page but not host live measurement.");
        var import=(Func<string,Task>)RequiredField(screenType,"cableLossImport").GetValue(screen);
        Expect(import!=null,"Cable loss import callback missing.");
        string path=Path.Combine(folder,"Sentetik-kablo-kaybi.xml");
        File.WriteAllText(path,"<Kablo_Kaybı><Kayıp8>-12.375081</Kayıp8><Frekans2>1100</Frekans2>"+
            "<Frekans8>900.25</Frekans8><Kayıp2>-14.5</Kayıp2></Kablo_Kaybı>",new UTF8Encoding(false));
        var pending=import(path);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"cable loss XML import");
        pending.GetAwaiter().GetResult();
        var table=Visuals(page).OfType<DataGrid>().Single();
        Expect(table.Items.Count==2,"Two numbered cable loss points must load.");
        var first=table.Items[0];
        Expect(Equals(first.GetType().GetProperty("Mhz",Instance).GetValue(first,null),"900,25")&&
            Equals(first.GetType().GetProperty("Db",Instance).GetValue(first,null),"-12,375081"),
            "Cable loss numeric sign/precision or index pairing was lost.");
        var analysis=Visuals(page).OfType<Expander>().Single(x=>Equals(x.Header,"İncele ve dışa aktar"));
        Expect(!analysis.IsExpanded,"Additional tools must not clutter the initial cable plot.");
        analysis.IsExpanded=true;Pump(screen.Dispatcher);
        var stats=PlotControl<TextBlock>(page,"Kayıp grafiği özeti");
        Expect(stats.Text.Contains("-14,5 dB @ 1100 MHz")&&stats.Text.Contains("-12,375081 dB @ 900,25 MHz"),
            "File plot summary must use measured signed extrema.");
        Visuals(analysis).OfType<Button>().Single(b=>Equals(b.Content,"En düşüğe git")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(table.SelectedIndex==1,"Jump to minimum must select its actual table row.");
        analysis.IsExpanded=false;Pump(screen.Dispatcher);
        var chart=(FrameworkElement)Visuals(page).Single(x=>x.GetType().Name=="CableLossChart");
        chart.UpdateLayout();Pump(screen.Dispatcher);
        var render=new RenderTargetBitmap((int)Math.Ceiling(chart.ActualWidth),(int)Math.Ceiling(chart.ActualHeight),96,96,PixelFormats.Pbgra32);
        render.Render(chart);
        var plot=(Rect)RequiredField(chart.GetType(),"plot").GetValue(chart);
        Expect(!plot.IsEmpty,"Native cable loss chart failed to draw its plot.");
        if(capture!=null)capture("Kablo-Kaybi");
        string truncated=Path.Combine(folder,"Sentetik-eksik.xml");
        File.WriteAllText(truncated,"<Kablo_Kaybı><Frekans0>800</Frekans0>");
        pending=import(truncated);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"invalid cable loss XML");
        pending.GetAwaiter().GetResult();
        Expect(table.Items.Count==2&&ReferenceEquals(table.Items[0],first),"Invalid XML must not clear the previous plot.");
        Console.WriteLine("PASS XML cable loss import, numbered matching, native graph and malformed-file recovery");
        var config=RequiredField(screenType,"cfg").GetValue(screen);
        var paused=config.GetType().GetProperty("LiveCableAutoPaused");
        paused.SetValue(config,true,null); // UI test must never probe the runner's network.
        open.Invoke(screen,new object[]{"cable-loss"});Pump(screen.Dispatcher);
        var livePage=(FrameworkElement)tabs.SelectedContent;
        Expect(!Visuals(livePage).OfType<DataGrid>().Any(),"The live acquisition page must not duplicate the file graph grid.");
        Exception workflowError=null;
        Action<Window,string> captureCable=(window,name)=>{
            if(screenshot==null)return;
            var dir=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(screenshot)),"cable-preview");
            Directory.CreateDirectory(dir);
            var panel=(FrameworkElement)window.Content;
            panel.SetValue(System.Windows.Controls.Control.BackgroundProperty,window.Background);
            SavePanels(new[]{Capture(panel)},Path.Combine(dir,name+".png"));
        };
        screen.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            var dialog=screen.OwnedWindows.Cast<Window>().SingleOrDefault(w=>w.IsVisible);
            try{
                Expect(dialog!=null&&dialog.Title=="Kablo kaybı ölçümü","Cable acquisition dialog missing.");
                dialog.UpdateLayout();
                var buttons=Visuals(dialog).OfType<Button>().ToArray();
                var begin=buttons.Single(b=>Equals(b.Content,"Referansı ölç"));
                Expect(!begin.IsEnabled,"Measurement should not start without verified devices.");
                Expect(!Visuals(dialog).OfType<TextBox>().Any(t=>t.IsVisible),"Settings should not clutter the main workflow.");
                captureCable(dialog,"01-Kablo-Kaybi-Olcum");
                var setup=buttons.Single(b=>Equals(b.Content,"Cihaz bağlantısı…"));
                Exception nestedError=null;
                dialog.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var child=dialog.OwnedWindows.Cast<Window>().SingleOrDefault(w=>w.IsVisible);
                    try{
                        Expect(child!=null&&child.Title=="Cihaz bağlantısı","Connection modal missing.");
                        child.UpdateLayout();
                        Expect(Visuals(child).OfType<ComboBox>().Count()==4,"Separate optional brand/model fields missing.");
                        Expect(Visuals(child).OfType<System.Windows.Shapes.Ellipse>().Count()>=2,"Missing connection LEDs.");
                        var actions=Visuals(child).OfType<Button>().ToArray();
                        Expect(actions.Any(b=>Equals(b.Content,"Bağlan")&&b.IsEnabled),"Disconnected mode cannot reconnect.");
                        Expect(actions.Any(b=>Equals(b.Content,"Otomatik bul")&&b.IsEnabled),"Automatic discovery unavailable.");
                        captureCable(child,"02-Kablo-Kaybi-Baglanti");
                        foreach(var detail in Visuals(child).OfType<Expander>().ToArray())detail.IsExpanded=true;
                        child.UpdateLayout();
                        Expect(Visuals(child).OfType<TextBlock>().Any(t=>t.Text.Contains("Maks. RF giriş")),"Missing analyzer rating label.");
                        Expect(Visuals(child).OfType<Button>().Any(b=>Equals(b.Content,"Çıkış sınırını oku")&&!b.IsEnabled),"Unverified source must not be queried.");
                    }catch(Exception e){nestedError=e;}
                    finally{if(child!=null)child.Close();}
                }));
                setup.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(nestedError!=null)throw nestedError;
                dialog.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var child=dialog.OwnedWindows.Cast<Window>().SingleOrDefault(w=>w.IsVisible);
                    try{
                        Expect(child!=null&&child.Title=="Ölçüm ayarları","Settings modal missing.");
                        child.UpdateLayout();
                        captureCable(child,"03-Kablo-Kaybi-Ayarlar");
                        var amp=Visuals(child).OfType<TextBox>().Single(tb=>
                            System.Windows.Automation.AutomationProperties.GetName(tb)=="RF genliği (dBm)");
                        var z=Visuals(child).OfType<ComboBox>().Single(cb=>
                            System.Windows.Automation.AutomationProperties.GetName(cb)=="Hat empedansı");
                        Expect(Visuals(child).OfType<TextBox>().Count(tb=>tb.IsVisible)==5&&amp.Text=="-20"&&Equals(z.SelectedItem,"50 Ω"),
                            "RF controls or conservative defaults missing.");
                        var quality=Visuals(child).OfType<ComboBox>().Single(cb=>
                            System.Windows.Automation.AutomationProperties.GetName(cb)=="Ölçüm kalitesi");
                        Expect(quality.Items.Count==3&&quality.SelectedIndex==1,"Default to three-reading quality mode.");
                        amp.Text="+12,75";child.UpdateLayout();
                        var safe=Visuals(child).OfType<TextBox>().Single(tb=>
                            System.Windows.Automation.AutomationProperties.GetName(tb)=="Düzeneğin güvenli jeneratör sınırı (dBm)");
                        Expect(safe.IsVisible&&safe.Text=="","Positive RF setup confirmation missing.");
                        amp.Text="-20";child.UpdateLayout();
                        Expect(!safe.IsVisible,"Negative level must not require fixture input.");
                        z.SelectedIndex=1;child.UpdateLayout();
                        var matched=Visuals(child).OfType<CheckBox>().Single(cb=>Equals(cb.Content,"75 Ω hattın fiziksel uyumunu kontrol ettim."));
                        Expect(Equals(z.SelectedItem,"75 Ω")&&matched.IsVisible&&matched.IsChecked==false,
                            "75 ohm needs an explicit physical match confirmation.");
                        matched.IsChecked=true;z.SelectedIndex=0;z.SelectedIndex=1;
                        Expect(matched.IsChecked==false,"Changing impedance must clear the matching confirmation.");
                        z.SelectedIndex=0;
                        var rbw=Visuals(child).OfType<TextBox>().Single(tb=>tb.Text=="10000");
                        var done=Visuals(child).OfType<Button>().Single(b=>Equals(b.Content,"Tamam"));
                        rbw.Text="yanlış";done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Expect(child.IsVisible&&Visuals(child).OfType<TextBlock>().Any(t=>t.Text.Contains("RBW alanına sayı gir.")),
                            "Invalid RBW must keep the modal open and show its error.");
                        rbw.Text="10000";done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Expect(!child.IsVisible,"Valid settings did not close.");
                    }catch(Exception e){nestedError=e;}
                    finally{if(child!=null&&child.IsVisible)child.Close();}
                }));
                buttons.Single(b=>Equals(b.Content,"Ölçüm ayarları…")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(nestedError!=null)throw nestedError;
                var output=Visuals(dialog).OfType<Expander>().Single(v=>Equals(v.Header,"Sonuç ve dışa aktarma"));
                Expect(output.Visibility==Visibility.Collapsed,"Results must remain hidden before measurement.");
                if(screenshot!=null){
                    // Preview only: stage the real controls with illustrative results.
                    // The test never connects instruments or enables RF.
                    output.Visibility=Visibility.Visible;output.IsExpanded=true;dialog.UpdateLayout();Pump(dialog.Dispatcher);
                    Action<string,string> sampleText=(id,value)=>{
                        var t=Visuals(dialog).OfType<TextBlock>().Single(v=>System.Windows.Automation.AutomationProperties.GetAutomationId(v)==id);
                        t.Text=value;t.Visibility=Visibility.Visible;
                    };
                    sampleText("CableLinkSummary","Bağlantı: İki cihaz hazır.");
                    sampleText("CableStageTitle","Ölçüm tamamlandı");
                    sampleText("CableStageGuide","Sonucu grafikte incele veya dosya olarak kaydet.");
                    sampleText("CableMeasurementStatus","5 nokta doğrulandı. · Örnek veri");
                    sampleText("CableResultSummary","En düşük kayıp: 1,18 dB @ 1000 MHz   |   En yüksek: 1,34 dB @ 1100 MHz\n"+
                        "En dar sinyal payı: 33,2 dB @ 1100 MHz   |   En büyük okuma yayılımı: 0,12 dB\nÖlçüm sonrası referans kontrolü yapılmadı.");
                    sampleText("CableArchiveStatus",@"Otomatik kaydedildi: C:\Müdür\Kablo Kayıpları\Kablo Kaybı - 2026-12-09 17-30-10-001.xml");
                    begin.Content="Kabloyu yeniden ölç";begin.IsEnabled=true;
                    foreach(var action in Visuals(output).OfType<Button>().ToArray())action.IsEnabled=true;
                    Expect(Visuals(output).OfType<Button>().Any(v=>Equals(v.Content,"Kayıt klasörünü aç")&&v.IsEnabled),
                        "Result preview must show its archive folder action.");
                    captureCable(dialog,"04-Kablo-Kaybi-Sonuc");
                }
            }catch(Exception e){workflowError=e;}
            finally{if(dialog!=null)dialog.Close();}
        }));
        Visuals(livePage).OfType<Button>().Single(x=>Equals(x.Content,"Cihazla ölç…")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        paused.SetValue(config,false,null);
        if(workflowError!=null)throw workflowError;
        open.Invoke(screen,new object[]{"touchstone"});Pump(screen.Dispatcher);
        plotSwitch.Invoke(screen,new object[]{true});Pump(screen.Dispatcher);
        Expect(ReferenceEquals(page,tabs.SelectedContent),"Plot routing must return to the existing loss workspace.");
        Console.WriteLine("PASS native cable acquisition dialog, brand/model, LEDs, paused reconnection and sweep controls");

        var direction=Visuals(page).OfType<ComboBox>().Single(c=>
            System.Windows.Automation.AutomationProperties.GetName(c)=="İletim yönü");
        Expect(direction.Visibility==Visibility.Collapsed,"XML should not show a port direction.");
        string pair=Path.Combine(folder,"Ornek-iletim.s2p");
        File.WriteAllText(pair,"# GHz S DB R 50\n1 -11 0 -2 0 -9 0 -15 0\n2 -12 0 -3 0 -8 0 -13 0\n");
        pending=import(pair);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"cable screen two-port import");
        pending.GetAwaiter().GetResult();
        Expect(direction.IsVisible&&direction.SelectedIndex==0&&Equals(table.Columns[2].Header,"S21 (dB)")&&
            CableCell(table.Items[0],"Db")=="-2"&&CableCell(table.Items[1],"Mhz")=="2000",
            "Cable screen should default to signed S21 with frequency in MHz.");
        table.SelectedIndex=1;
        direction.SelectedIndex=1;
        Pump(screen.Dispatcher);
        Expect(Equals(table.Columns[2].Header,"S12 (dB)")&&CableCell(table.Items[0],"Db")=="-9"&&table.SelectedIndex==1,
            "Changing port direction should show S12 and retain the measured frequency.");
        string one=Path.Combine(folder,"Ornek-yansima.s1p");
        File.WriteAllText(one,"# MHz S MA R 50\n1000 0.1 0\n1025 0 0\n1050 0.01 0\n");
        pending=import(one);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"cable screen one-port import");
        pending.GetAwaiter().GetResult();
        chart.UpdateLayout();Pump(screen.Dispatcher);render.Render(chart);
        Expect(direction.Visibility==Visibility.Collapsed&&Equals(table.Columns[2].Header,"S11 (dB)")&&
            CableCell(table.Items[1],"Db")=="−∞"&&
            System.Windows.Automation.AutomationProperties.GetName(chart).Contains("Yansıma"),
            "Single-port S11 must not be labelled cable transmission loss; its zero magnitude must remain visible in the table.");
        Console.WriteLine("PASS cable screen S21/S12 transmission, MHz selection, S11 reflection and infinite-value gap");
        SetPlotRange(page,"1025,000 MHz","1025.000 mhz",screen.Dispatcher);
        Expect(table.Items.Count==1&&CableCell(table.Items[0],"Mhz")=="1025"&&CableCell(table.Items[0],"Db")=="−∞",
            "Cable range must include the exact boundary without fabricating a dB number.");
        SetPlotRange(page,"1100","1200",screen.Dispatcher);
        Expect(table.Items.Count==0,"Cable range without samples must be empty.");
        ClearPlotRange(page,screen.Dispatcher);
        Expect(table.Items.Count==3,"Clearing cable range must restore the original file.");
        VerifyRfZoom(page,chart,table,screen.Dispatcher);


    }

    static void VerifyDashboardUsage(Window screen,TabControl tabs,MethodInfo open){
        open.Invoke(screen,new object[]{"dashboard"});Pump(screen.Dispatcher);
        var page=(FrameworkElement)tabs.SelectedContent;
        var visuals=Visuals(page).ToArray();
        var cpu=PlotControl<TextBlock>(page,"İşlemci anlık kullanım yüzdesi");
        var ram=PlotControl<TextBlock>(page,"Bellek anlık kullanım yüzdesi");
        Expect(cpu.IsVisible&&ram.IsVisible&&visuals.OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text=="Yerel depolama"),
            "Dashboard should show current CPU/RAM usage and local storage.");
        // This harness deliberately never starts the production timer. CPU percentage
        // needs two counter samples; explicitly take both without background discovery.
        var refresh=screen.GetType().GetMethod("RefreshDashboard",Instance);
        for(int i=0;i<3&&!IsUsagePercentage(cpu.Text);i++){
            Thread.Sleep(100);
            var measure=(Task)refresh.Invoke(screen,null);
            WaitFor(screen.Dispatcher,()=>measure.IsCompleted,"explicit Dashboard sample");
            measure.GetAwaiter().GetResult();
        }
        WaitFor(screen.Dispatcher,()=>IsUsagePercentage(cpu.Text)&&IsUsagePercentage(ram.Text),"live Dashboard percentages");
        Expect(!visuals.Any(x=>x.GetType().Name=="DashTrend")&&!visuals.OfType<Button>().Any(b=>{
            string name=System.Windows.Automation.AutomationProperties.GetName(b);
            return (name!=null&&name.StartsWith("Kaynak grafiğini",StringComparison.Ordinal))||name=="Grafiği tam ekran aç";
        }),"Dashboard should not have CPU/RAM history, zoom or full-screen controls.");
        Console.WriteLine("PASS dashboard live CPU/RAM, retained storage and no usage graphs.");
    }
    static bool IsUsagePercentage(string label){
        double percent;
        return label.StartsWith("%",StringComparison.Ordinal)&&double.TryParse(label.Substring(1),
            NumberStyles.Number,CultureInfo.GetCultureInfo("tr-TR"),out percent)&&percent>=0&&percent<=100;
    }
    static Window EnterPlotFullscreen(FrameworkElement page,params FrameworkElement[] charts){
        var entry=PlotControl<Button>(page,"Grafiği tam ekran aç");
        var owner=Window.GetWindow(page);
        entry.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(owner.Dispatcher,()=>Window.GetWindow(charts[0])!=null&&Window.GetWindow(charts[0])!=owner&&charts[0].ActualWidth>100,
            "full-screen plot layout");
        var child=Window.GetWindow(charts[0]);
        Expect(child.Owner==owner&&child.WindowState==WindowState.Maximized&&child.WindowStyle==WindowStyle.None&&
            charts.All(c=>Window.GetWindow(c)==child&&c.IsVisible),"Full screen should host the same live plot(s) in a maximized window.");
        return child;
    }

    static void ExitPlotFullscreen(Window full,bool escape){
        var owner=full.Owner;
        var exit=PlotControl<Button>(full,"Tam ekrandan çık");
        if(escape){
            var key=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(exit),Environment.TickCount,System.Windows.Input.Key.Escape);
            key.RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent;
            exit.RaiseEvent(key);
            Expect(key.Handled,"Escape must be handled by the full-screen window.");
        }else exit.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(owner.Dispatcher);
        Expect(!full.IsVisible,"The full-screen window did not close.");
    }

    static void VerifyRfZoom(FrameworkElement page,FrameworkElement graph,DataGrid grid,Dispatcher dispatcher){
        var viewport=RequiredField(graph.GetType(),"Viewport").GetValue(graph);
        var type=viewport.GetType();
        var min=type.GetProperty("Min",Instance);var max=type.GetProperty("Max",Instance);
        var zoom=type.GetProperty("IsZoomed",Instance);
        var plus=PlotControl<Button>(page,"Grafiği yakınlaştır");
        var fit=PlotControl<Button>(page,"Yakınlaştırmayı sıfırla");
        double span=(double)max.GetValue(viewport,null)-(double)min.GetValue(viewport,null);
        int rows=grid.Items.Count,selected=grid.SelectedIndex;
        Expect(span>0&&plus.IsEnabled&&!fit.IsEnabled,"RF chart starts fitted with zoom available.");
        plus.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(dispatcher);
        Expect((bool)zoom.GetValue(viewport,null)&&fit.IsEnabled&&
            (double)max.GetValue(viewport,null)-(double)min.GetValue(viewport,null)<span&&
            grid.Items.Count==rows&&grid.SelectedIndex==selected,"RF zoom must change only the viewport.");
        fit.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(dispatcher);
        Expect(!(bool)zoom.GetValue(viewport,null)&&!fit.IsEnabled&&grid.Items.Count==rows,"RF fit action restores the view.");
        VerifyIntegerAxis(graph);
        var rect=(Rect)RequiredField(graph.GetType(),"plot").GetValue(graph);
        Expect(!rect.IsEmpty,"RF plot must have a visible hit area.");
        bool cable=graph.GetType().Name=="CableLossChart";
        var layer=RequiredField(graph.GetType(),cable?"layer":"cachedDrawing");
        var previous=layer.GetValue(graph);
        var hover=graph.GetType().GetMethod(cable?"UpdateHover":"RenderHover",Instance);
        var index=RequiredField(graph.GetType(),cable?"hoverIndex":"hovered");
        for(int i=1;i<20;i++)
            hover.Invoke(graph,new object[]{new Point(rect.Left+rect.Width*i/20,rect.Top+rect.Height/2)});
        Expect((int)index.GetValue(graph)>=0&&previous!=null&&ReferenceEquals(previous,layer.GetValue(graph))&&
            grid.SelectedIndex==selected,"RF hover must leave cached base graphics and table selection unchanged.");
        var yMin=type.GetProperty("Low",Instance);
        ZoomMiddleRectangle(graph,rect);
        Pump(dispatcher);
        Expect((bool)zoom.GetValue(viewport,null)&&yMin.GetValue(viewport,null)!=null&&
            Math.Abs((double)max.GetValue(viewport,null)-(double)min.GetValue(viewport,null)-span*.5)<span*1e-8,
            "RF rectangle zoom must crop both axes and retain its frequency bounds.");
        PlotControl<Button>(page,"Grafiği uzaklaştır").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(dispatcher);
        Expect(!(bool)zoom.GetValue(viewport,null)&&yMin.GetValue(viewport,null)==null,
            "RF undo restores the exact previous viewport.");
        var parent=graph.Parent;
        var child=EnterPlotFullscreen(page,graph);
        PlotControl<Button>(child,"Grafiği yakınlaştır").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(dispatcher);
        Expect((bool)zoom.GetValue(viewport,null),"Full-screen RF zoom updates the original viewport.");
        ExitPlotFullscreen(child,graph.GetType().Name=="TouchstoneChart");
        Expect(graph.Parent==parent&&(bool)zoom.GetValue(viewport,null)&&grid.SelectedIndex==selected&&grid.Items.Count==rows,
            "Leaving full-screen RF restores the live chart without resetting the view or table.");
        fit.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(dispatcher);
        Console.WriteLine("PASS "+graph.GetType().Name+" zoom, fit, stable hover layer and full-screen return.");

    }

    static void ZoomMiddleRectangle(FrameworkElement chart,Rect plot){
        chart.GetType().GetMethod("ZoomToRectangle",Instance).Invoke(chart,new object[]{
            new Rect(plot.Left+plot.Width*.25,plot.Top+plot.Height*.25,plot.Width*.5,plot.Height*.5)});
    }

    static void VerifyIntegerAxis(FrameworkElement chart){
        var axis=RequiredField(chart.GetType(),"yAxis").GetValue(chart);
        var count=(int)RequiredField(axis.GetType(),"Count").GetValue(axis);
        Expect(count>=2&&count<=28,"Y axis must produce a bounded set of labels: "+chart.GetType().Name);
        var label=axis.GetType().GetMethod("Label",Instance);
        var seen=new HashSet<long>();
        for(int i=0;i<count;i++){
            long number;
            Expect(long.TryParse((string)label.Invoke(axis,new object[]{i,CultureInfo.GetCultureInfo("tr-TR")}),out number)&&seen.Add(number),
                "Y axis labels must be distinct integers: "+chart.GetType().Name);
        }
    }

    static string CableCell(object row,string name){
        return (string)row.GetType().GetProperty(name,Instance).GetValue(row,null);
    }

    static void VerifyTouchstone(Window screen,Type screenType,TabControl tabs,MethodInfo open,string folder,Action<string> capture) {
        open.Invoke(screen,new object[]{"touchstone"});Pump(screen.Dispatcher);
        screenType.GetMethod("SelectMeasurementPlot",Instance).Invoke(screen,new object[]{false});Pump(screen.Dispatcher);
        var page=(FrameworkElement)tabs.SelectedContent;
        Expect(Visuals(page).OfType<TabItem>().Any(t=>Equals(t.Header,"S-parametreleri")&&t.IsSelected),
            "S-parametreleri must use the combined plot workspace.");
        var import=(Func<string,Task>)RequiredField(screenType,"touchstoneImport").GetValue(screen);
        Expect(import!=null,"Touchstone file-picker callback missing.");
        string path=Path.Combine(folder,"Sentetik-iki-port.s2p");
        // Touchstone 1.x pair order is S11, S21, S12, S22. Positive S21 tests gain.
        File.WriteAllText(path,"# MHz S DB R 50\r\n1000 -12 10 3 20 -35 -30 -18 40\r\n1025 -11 11 6 30 -34 -31 -17 41\r\n");
        var pending=import(path);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"two-port Touchstone import");
        pending.GetAwaiter().GetResult();
        var grid=Visuals(page).OfType<DataGrid>().Single();
        var picker=Visuals(page).OfType<ComboBox>().Single(c=>
            System.Windows.Automation.AutomationProperties.GetName(c)=="S parametresi");
        var metric=Visuals(page).OfType<ComboBox>().Single(c=>
            System.Windows.Automation.AutomationProperties.GetName(c)=="Grafik ölçüsü");
        var chart=Visuals(page).Single(x=>x.GetType().Name=="TouchstoneChart");
        string[] names={"S11","S21","S12","S22"}, magnitudes={"-12","3","-35","-18"}, phases={"10","20","-30","40"};
        Expect(grid.Items.Count==2&&picker.Items.Count==4,"Two-port import must provide two samples and four parameters.");
        for(int i=0;i<names.Length;i++){
            picker.SelectedItem=picker.Items.Cast<object>().Single(item=>item.ToString()==names[i]);
            Pump(screen.Dispatcher);
            var row=grid.Items[0];
            var actual=row.GetType();
            Expect(Equals(actual.GetProperty("Magnitude",Instance).GetValue(row,null),magnitudes[i])&&
                Equals(actual.GetProperty("Phase",Instance).GetValue(row,null),phases[i]),names[i]+" magnitude/phase mapping is wrong.");
            Expect(Equals(grid.Columns[1].Header,names[i]+" (dB)")&&
                System.Windows.Automation.AutomationProperties.GetName(chart).StartsWith(names[i]+" ",StringComparison.Ordinal),
                names[i]+" must be used by both table and native plot.");
            var mode=i==0||i==3?Visibility.Visible:Visibility.Collapsed;
            Expect(grid.Columns[3].Visibility==mode&&grid.Columns[4].Visibility==mode,
                "VSWR and return loss controls are reflection-only.");
        }
        metric.SelectedIndex=1;Pump(screen.Dispatcher);
        Expect(System.Windows.Automation.AutomationProperties.GetName(chart)=="S22 faz grafiği","Phase selection must update the native plot.");
        var view=(FrameworkElement)chart;
        view.UpdateLayout();Pump(screen.Dispatcher);
        var render=new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth),(int)Math.Ceiling(view.ActualHeight),96,96,PixelFormats.Pbgra32);
        render.Render(view);

        if(capture!=null){
            string preview=Path.Combine(folder,"Ornek-ag-analizoru.s2p");
            var values=new StringBuilder("# MHz S DB R 50\r\n");
            for(int i=0;i<=120;i++){
                values.Append(Number(1000+25*i)).Append(' ').Append(Number(-15+2.1*Math.Sin(i*0.21)))
                    .Append(" 15 ").Append(Number(-0.9-i*.016+0.23*Math.Sin(i*.31))).Append(' ')
                    .Append(Number(-i*2.1)).Append(" -38 -20 -17 14\r\n");
            }
            File.WriteAllText(preview,values.ToString());
            pending=import(preview);
            WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"Touchstone screenshot sample import");
            pending.GetAwaiter().GetResult();
            picker.SelectedItem=picker.Items.Cast<object>().Single(item=>item.ToString()=="S21");
            metric.SelectedIndex=0;Pump(screen.Dispatcher);
            Expect(grid.Items.Count==121,"Screenshot fixture must contain 121 measured frequencies.");
            capture("Touchstone");
        }
        string prior=Path.Combine(folder,"Sentetik-tek-port.s1p");
        File.WriteAllText(prior,"# MHz S DB R 50\r\n1000 -10 0\r\n1025 -11 0\r\n");
        pending=import(prior);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"single-port compatibility");
        pending.GetAwaiter().GetResult();
        Expect(picker.Items.Count==1&&picker.SelectedItem.ToString()=="S11"&&grid.Items.Count==2,
            "The single-port S11 reader must still work.");
        Console.WriteLine("PASS Touchstone import and native S11, S21, S12, S22 magnitude/phase plots; .s1p remains compatible");
        SetPlotRange(page,"1000,1 MHz","1025 MHz",screen.Dispatcher);
        Expect(grid.Items.Count==1&&CableCell(grid.Items[0],"Frequency")=="1025",
            "Touchstone range must support decimal comma and include the upper endpoint.");
        SetPlotRange(page,"1200","1000",screen.Dispatcher);
        Expect(grid.Items.Count==1,"An invalid Touchstone range must preserve the current selection.");
        ClearPlotRange(page,screen.Dispatcher);
        Expect(grid.Items.Count==2,"Clearing Touchstone range must restore the source series.");
        VerifyRfZoom(page,view,grid,screen.Dispatcher);

    }

    static void VerifyPrnConversion(Window screen,TabControl tabs,string folder){
        var page=(FrameworkElement)tabs.SelectedContent;
        Expect(Visuals(page).OfType<Button>().Any(b=>Equals(b.Content,"PRN → S2P…")),
            "The converter should be reachable from Touchstone.");
        var type=screen.GetType().Assembly.GetType("PCManager.PrnConvertDialog",true);
        var dialog=(Window)type.GetConstructor(Instance,null,new[]{typeof(Window)},null).Invoke(new object[]{screen});
        try{
            var load=type.GetMethod("LoadAsync",Instance);
            var save=type.GetMethod("SaveAsync",Instance);
            string file=Path.Combine(folder,"Ornek-PRN.prn");
            string dest=Path.Combine(folder,"Donusturulen-PRN.s2p");
            File.WriteAllText(file,"Frequency (Hz);S11;S21;S12;S22;S11 Phase\n1000000000;-12;-2;-8;-17;34\n");
            var task=(Task<bool>)load.Invoke(dialog,new object[]{file});
            WaitFor(screen.Dispatcher,()=>task.IsCompleted,"PRN column recognition");
            Expect(task.GetAwaiter().GetResult(),"Native PRN dialog could not read the example.");
            task=(Task<bool>)save.Invoke(dialog,new object[]{dest,false});
            WaitFor(screen.Dispatcher,()=>task.IsCompleted,"PRN conversion");
            Expect(task.GetAwaiter().GetResult()&&File.ReadAllLines(dest).SequenceEqual(new[]{
                "# MHz S DB R 50","1000 -12 34 -2 0 -8 0 -17 0"}),
                "The converted S2P must preserve measured gains and included phase, and default only absent phases to 0.");
            File.WriteAllText(file,"Frequency (Hz);S11;S21;S12;S22\n1000000000;-12;-2;;-17\n");
            task=(Task<bool>)load.Invoke(dialog,new object[]{file});
            WaitFor(screen.Dispatcher,()=>task.IsCompleted,"corrupted PRN header recognition");
            Expect(task.GetAwaiter().GetResult(),"Corrupted fixture must reach cell-level validation.");
            string denied=Path.Combine(folder,"Bozuk-PRN.s2p");
            task=(Task<bool>)save.Invoke(dialog,new object[]{denied,false});
            WaitFor(screen.Dispatcher,()=>task.IsCompleted,"corrupted PRN rejection");
            var notice=(TextBlock)RequiredField(type,"status").GetValue(dialog);
            Expect(!task.GetAwaiter().GetResult()&&!File.Exists(denied)&&notice.Text.Contains("Veri bozuk"),
                "Missing measured data must show Veri bozuk and create no S2P.");
            Console.WriteLine("PASS native PRN mapping and output, missing phases 0 and corrupt measured value rejected");
        }finally{dialog.Close();}
        Expect(Visuals(page).OfType<Button>().Any(b=>Equals(b.Content,"PRN çiz…")),"Direct PRN plotting action is missing.");
        var viewer=(Window)type.GetConstructor(Instance,null,new[]{typeof(Window),typeof(bool),typeof(string)},null)
            .Invoke(new object[]{screen,true,null});
        try{
            string traced=Path.Combine(folder,"PRN-tek-iz.prn");
            File.WriteAllText(traced,"Frequency (MHz);S21 (dB)\n1000;-2\n1025;-3\n");
            var loaded=(Task<bool>)type.GetMethod("LoadAsync",Instance).Invoke(viewer,new object[]{traced});
            WaitFor(screen.Dispatcher,()=>loaded.IsCompleted,"direct PRN columns");
            Expect(loaded.GetAwaiter().GetResult(),"Single trace should load.");
            var plotted=(Task<bool>)type.GetMethod("PlotAsync",Instance).Invoke(viewer,null);
            WaitFor(screen.Dispatcher,()=>plotted.IsCompleted,"direct PRN prepared plot");
            Expect(plotted.GetAwaiter().GetResult()&&type.GetProperty("PlotResult",Instance).GetValue(viewer,null)!=null&&
                type.GetProperty("OutputPath",Instance).GetValue(viewer,null)==null,"Direct plot must not require writing S2P.");
        }finally{viewer.Close();}
    }

    static void VerifyMeasurement(Window screen,Type screenType,TabControl tabs,MethodInfo open,Action<string> capture,string folder) {
        open.Invoke(screen,new object[]{"measurement"});Pump(screen.Dispatcher);
        var page=(FrameworkElement)tabs.SelectedContent;
        var export=(Func<string,Task<bool>>)RequiredField(screenType,"measurementExport").GetValue(screen);
        string empty=Path.Combine(folder,"Olcum-yok.png");
        Expect(export!=null&&!export(empty).GetAwaiter().GetResult()&&!File.Exists(empty),
            "An empty chart must not write a PNG.");
        string path=Path.Combine(folder,"Sentetik-olcum.xlsx");
        CreateWorkbook(path);
        var import=(Func<string,Task>)RequiredField(screenType,"measurementImport").GetValue(screen);
        Expect(import!=null,"Measurement file-picker callback missing.");
        Task pending=import(path);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"Excel import");
        pending.GetAwaiter().GetResult();
        var card=Visuals(page).Single(x=>x.GetType().Name=="AppliedSettingsCard");
        var fields=(TextBlock[])RequiredField(card.GetType(),"values").GetValue(card);
        string[] expected={"1000 MHz","-12 dBm","2,5 us","200 us"};
        var charts=Visuals(page).Where(x=>x.GetType().Name=="MeasurementChart").ToArray();
        Expect(charts.Length==3,"PA, width and PRI charts were not all built.");
        WaitFor(screen.Dispatcher,()=>Series(charts[0]).Count==2,"PA chart");
        var freq=Visuals(page).OfType<TextBox>().Single(c=>
            System.Windows.Automation.AutomationProperties.GetName(c)=="Frekans (MHz)");
        var selectAll=Visuals(page).OfType<Button>().Single(b=>Equals(b.Content,"Tüm frekanslar"));
        var go=Visuals(page).OfType<Button>().Single(b=>
            System.Windows.Automation.AutomationProperties.GetName(b)=="Yazılan frekansa git");
        Expect(freq.Text==""&&Equals(selectAll.Tag,"primary")&&FrameBound(charts[0],"From")==1000&&FrameBound(charts[0],"To")==4000&&
            RequiredField(Series(charts[0])[0].GetType(),"Sweep").GetValue(Series(charts[0])[0])!=null,
            "First import must show the whole frequency sweep before any picker action.");
        Expect(FirstValue(charts[0],0)==-20&&FirstValue(charts[0],1)==-21,"PA chart must use J and K measured amplitudes.");

        var filterToggle=PlotControl<Button>(page,"Ölçüm filtreleri");
        var settingsToggle=PlotControl<Button>(page,"Uygulanan test ayarları");
        var rangeBox=PlotControl<TextBox>(page,"Başlangıç frekansı (MHz)");
        var chart=(FrameworkElement)charts[0];
        var original=Data(chart);
        double graphHeight=chart.ActualHeight;
        Expect(graphHeight>=260&&!rangeBox.IsVisible&&!((FrameworkElement)card).IsVisible,
            "The chart needs a tall default viewport, with secondary controls tucked away.");
        var drawingField=RequiredField(chart.GetType(),"frameDrawing");
        var originalDrawing=drawingField.GetValue(chart);
        filterToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        Expect(rangeBox.IsVisible&&ReferenceEquals(original,Data(chart))&&
            ReferenceEquals(originalDrawing,drawingField.GetValue(chart))&&Math.Abs(chart.ActualHeight-graphHeight)<1,
            "Opening filters must not resize the plot or rebuild the cached chart.");
        if(capture!=null)capture("Olcum-Filtreleri");
        filterToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        freq.Text="1000";go.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>!ReferenceEquals(original,Data(chart))&&
            RequiredField(Series(chart)[0].GetType(),"Sweep").GetValue(Series(chart)[0])==null,"explicit first frequency");
        Expect(expected.SequenceEqual(fields.Select(f=>f.Text)),"Applied settings are not the expected B:E values: "+string.Join(", ",fields.Select(f=>f.Text)));
        original=Data(chart);
        settingsToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        Expect(((FrameworkElement)card).IsVisible&&ReferenceEquals(original,Data(chart)),"Opening test settings must not replot the data.");
        if(capture!=null)capture("Olcum-Tek-Frekans");
        settingsToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        Expect(!rangeBox.IsVisible&&!((FrameworkElement)card).IsVisible&&Math.Abs(chart.ActualHeight-graphHeight)<1,
            "Closing controls must restore the original chart area.");
        Console.WriteLine("PASS measurement workspace: separate filter/settings drawers, stable plotted data and restored canvas");
        var cancelImport=Visuals(page).OfType<Button>().Single(b=>Equals(b.Content,"Okumayı iptal et"));
        var priorFrame=Data(chart);
        var cancelPending=import(path);
        Expect(cancelImport.IsVisible,"The active Excel import must offer a cancel action.");
        cancelImport.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>cancelPending.IsCompleted,"canceled Excel import");
        cancelPending.GetAwaiter().GetResult();
        Expect(!cancelImport.IsVisible&&ReferenceEquals(priorFrame,Data(chart)),
            "Canceling Excel import must leave the existing chart and hide the cancellation action.");
        object prior=Data(charts[0]);
        freq.Text="10";Pump(screen.Dispatcher);
        Expect(Visuals(page).OfType<Button>().Count(b=>Equals(b.Tag,"frequency-suggestion"))==4,
            "Typing a partial frequency must show matching samples.");
        go.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Expect(ReferenceEquals(prior,Data(charts[0])),"An ambiguous prefix must not change the plot.");

        freq.Text="10";freq.Text="1010";
        go.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Expect(ReferenceEquals(prior,Data(charts[0])),"A missing frequency must not change the plot.");

        freq.Text="40";
        var enter=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(freq),Environment.TickCount,System.Windows.Input.Key.Enter);
        enter.RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent;
        freq.RaiseEvent(enter);
        WaitFor(screen.Dispatcher,()=>freq.Text=="4000"&&fields[0].Text=="4000 MHz","unique typed frequency selection");
        Expect(enter.Handled,"Enter should apply the typed frequency.");

        prior=Data(charts[0]);
        selectAll.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>!ReferenceEquals(prior,Data(charts[0]))&&Series(charts[0]).Count==2,"PA sweep");
        Expect(freq.Text==""&&Equals(selectAll.Tag,"primary"),"The all-frequency button should clear the input and be selected.");
        var sweep=RequiredField(Series(charts[0])[0].GetType(),"Sweep").GetValue(Series(charts[0])[0]);
        var track=(Array)RequiredField(sweep.GetType(),"Tracks").GetValue(sweep);
        Expect(track.Length==2&&((Array)track.GetValue(0)).Length==120,"PA sweep did not retain both repeat tracks across 121 frequencies.");
        if(capture!=null)capture("PA-Karsilastirmasi");
        string exportPA=Path.Combine(folder,"Sentetik-PA.png");
        VerifyMeasurementPng(export,exportPA,screen.Dispatcher);
        File.WriteAllText(exportPA,"Overwrite fixture");
        VerifyMeasurementPng(export,exportPA,screen.Dispatcher);
        var difference=Visuals(page).OfType<Button>().Single(b=>Equals(b.Content,"PA farkı"));
        difference.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>Series(charts[0]).Count==1&&Equals(difference.Tag,"primary"),"PA difference sweep");
        Expect(FirstValue(charts[0],0)==1&&freq.Text=="","The difference must be signed PA 1 minus PA 2 at every frequency.");
        chart.GetType().GetMethod("SnapshotDrawing",Instance).Invoke(chart,null);
        VerifyIntegerAxis(chart);
        var frame=Data(chart);
        var maxDelta=RequiredField(frame.GetType(),"DifferenceMax").GetValue(frame);
        var minDelta=RequiredField(frame.GetType(),"DifferenceMin").GetValue(frame);
        Expect((double)RequiredField(maxDelta.GetType(),"Value").GetValue(maxDelta)>2&&
            (double)RequiredField(minDelta.GetType(),"Value").GetValue(minDelta)<0&&
            (double)RequiredField(maxDelta.GetType(),"Frequency").GetValue(maxDelta)>=1000,
            "PA difference must display measured high and low values with their frequency.");
        if(capture!=null)capture("PA-Farki");
        chart.GetType().GetMethod("SnapshotDrawing",Instance).Invoke(chart,null);
        VerifyMeasurementPng(export,Path.Combine(folder,"Sentetik-PA-Farki.png"),screen.Dispatcher);
        var container=chart.Parent;
        var child=EnterPlotFullscreen(page,chart);
        var actual=(FrameworkElement)child.Content;
        Expect(chart.ActualWidth>actual.ActualWidth*.85,"Full-screen PA chart must use the available width.");
        PlotControl<Button>(child,"Grafiği yakınlaştır").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(screen.Dispatcher);
        var zoomed=chart.GetType().GetProperty("Zoomed",Instance);
        Expect((bool)zoomed.GetValue(chart,null),"The existing PA zoom control works in full screen.");
        chart.GetType().GetMethod("SnapshotDrawing",Instance).Invoke(chart,null);
        VerifyMeasurementPng(export,Path.Combine(folder,"Sentetik-PA-TamEkran.png"),screen.Dispatcher);
        ExitPlotFullscreen(child,true);
        Expect(chart.Parent==container&&Window.GetWindow(chart)==screen&&(bool)zoomed.GetValue(chart,null)&&
            ReferenceEquals(frame,Data(chart)),"Returning from PA full screen keeps the active data and zoom.");
        Console.WriteLine("PASS PA full-screen sizing, zoom, PNG and Escape.");
        var signToggle=Visuals(page).OfType<Button>().Single(b=>Equals(b.Content,"Mutlak farkı göster"));
        signToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>!ReferenceEquals(frame,Data(chart))&&Series(chart).Count==1&&
            (bool)RequiredField(Data(chart).GetType(),"HasAbsoluteDifference").GetValue(Data(chart)),"absolute PA difference sweep");
        var absoluteFrame=Data(chart);
        var absoluteMin=RequiredField(absoluteFrame.GetType(),"DifferenceMin").GetValue(absoluteFrame);
        Expect((double)RequiredField(absoluteMin.GetType(),"Value").GetValue(absoluteMin)>=0&&
            (bool)zoomed.GetValue(chart,null)&&Equals(signToggle.Content,"İşaretli farkı göster"),
            "Absolute difference must preserve the horizontal zoom and fold negative values.");
        chart.GetType().GetMethod("SnapshotDrawing",Instance).Invoke(chart,null);
        VerifyMeasurementPng(export,Path.Combine(folder,"Sentetik-Mutlak-PA-Farki.png"),screen.Dispatcher);
        signToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>!ReferenceEquals(absoluteFrame,Data(chart))&&Series(chart).Count==1&&
            !(bool)RequiredField(Data(chart).GetType(),"HasAbsoluteDifference").GetValue(Data(chart)),"restored signed PA difference sweep");
        Expect(Equals(signToggle.Content,"Mutlak farkı göster")&&
            (bool)zoomed.GetValue(chart,null),"One click restores the signed view on the same data.");


        var compare=Visuals(page).OfType<Button>().Single(b=>Equals(b.Content,"PA karşılaştırması"));
        compare.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>Series(charts[0]).Count==2&&Equals(compare.Tag,"primary"),"return to PA comparison");
        Console.WriteLine("PASS PA difference button, signed value, PNG and return to both channels");
        freq.Text="1000 MHz";
        go.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Expect(freq.Text=="1000"&&fields[0].Text=="1000 MHz","Exact MHz input did not select the requested frequency.");
        var pulse=Visuals(page).OfType<Button>().Single(b=>Equals(b.Content,"Darbe ölçümleri"));
        pulse.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>Series(charts[1]).Count==1&&Series(charts[2]).Count==1,"Pulse Width and PRI charts");
        Expect(FirstValue(charts[1],0)==2.25&&FirstValue(charts[2],0)==201.25,"Pulse Width/PRI must use measured G/I rather than applied D/E.");
        if(capture!=null)capture("Darbe-Olcumleri");
        VerifyMeasurementPng(export,Path.Combine(folder,"Sentetik-Darbe.png"),screen.Dispatcher);
        string badTarget=Path.Combine(folder,"Grafik-olmayan-dosya.txt");
        File.WriteAllText(badTarget,"Keep");
        var denied=export(badTarget);
        WaitFor(screen.Dispatcher,()=>denied.IsCompleted,"non-PNG target rejection");
        Expect(!denied.GetAwaiter().GetResult()&&File.ReadAllText(badTarget)=="Keep",
            "The PNG action must not replace a different file type.");
        Console.WriteLine("PASS measurement PNG export for PA and Pulse Width/PRI, approved replacement and empty/invalid targets");
        string invalid=Path.Combine(folder,"Gecersiz-ornek.xlsx");
        File.WriteAllText(invalid,"Not a workbook");
        object priorWidth=Data(charts[1]);
        Task rejected=import(invalid);
        WaitFor(screen.Dispatcher,()=>rejected.IsCompleted,"invalid workbook");
        rejected.GetAwaiter().GetResult();
        Expect(ReferenceEquals(priorWidth,Data(charts[1]))&&expected.SequenceEqual(fields.Select(f=>f.Text)),
            "A rejected workbook cleared the previous measurement.");
        var filterPanel=PlotControl<ScrollViewer>(page,"DTK filtre paneli");
        string second=Path.Combine(folder,"Sentetik-ikinci-olcum.xlsx");
        CreateWorkbook(second,6,twoAreas:true,antennaColumn:true);
        Task secondLoad=import(second);
        WaitFor(screen.Dispatcher,()=>secondLoad.IsCompleted,"second Excel import");
        secondLoad.GetAwaiter().GetResult();
        WaitFor(screen.Dispatcher,()=>Series(chart).Count==2,"second Excel PA chart");
        var secondFrame=Data(chart);
        var beforeOpenHeight=chart.ActualHeight;
        Expect(!filterPanel.IsVisible,"The filter should still be closed after the second import.");
        filterToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        Expect(filterPanel.IsVisible&&filterPanel.ActualWidth>100&&filterPanel.ActualHeight>45&&
            rangeBox.ActualWidth>40&&ReferenceEquals(secondFrame,Data(chart))&&
            Math.Abs(chart.ActualHeight-beforeOpenHeight)<1,"The second workbook must reopen a usable overlay without redrawing.");
        Task thirdLoad=import(path);
        WaitFor(screen.Dispatcher,()=>thirdLoad.IsCompleted,"third Excel import");
        thirdLoad.GetAwaiter().GetResult();
        Pump(screen.Dispatcher);
        Expect(filterPanel.IsVisible&&filterPanel.ActualWidth>100&&filterPanel.ActualHeight>45,
            "Switching back to an Excel without Q must not collapse an open filter panel.");
        filterToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        Expect(!filterPanel.IsVisible,"Filters must still close after repeated imports.");
        Console.WriteLine("PASS measurement import, exact PA and applied values, full sweep, Pulse Width and PRI, preserved chart on rejected file");
    }

    static void VerifyFolderTemplates(Window screen,Type screenType,TabControl tabs,MethodInfo open,string temp,Action<string> capture){
        string store=Path.Combine((string)RequiredField(screenType,"dataFolder").GetValue(screen),"folder-templates.json");
        if(File.Exists(store)){Console.WriteLine("Skipping template fixture: a real store already exists.");return;}
        string folder=Directory.CreateDirectory(Path.Combine(temp,"Synthetic-template-"+Guid.NewGuid().ToString("N"))).FullName;
        try{
            File.WriteAllText(store,"[{\"Name\":\"Kurulum Paketi A\",\"Entries\":[{\"Relative\":\"cihaz.ini\",\"Bytes\":2048},{\"Relative\":\"kalibrasyon.bin\",\"Bytes\":65536},{\"Relative\":\"Notlar.txt\",\"Bytes\":0}]},{\"Name\":\"Saha Paketi B\",\"Entries\":[{\"Relative\":\"Ek.log\",\"Bytes\":512}]}]");
            File.WriteAllBytes(Path.Combine(folder,"cihaz.ini"),new byte[2304]);
            File.WriteAllBytes(Path.Combine(folder,"Ek.log"),new byte[512]);
            File.WriteAllBytes(Path.Combine(folder,"Notlar.txt"),new byte[0]);
            // The navigation sweep already opened this page before the fixture existed.
            var route=tabs.Items.Cast<TabItem>().Single(x=>Equals(x.Tag.GetType().GetProperty("Id",Instance).GetValue(x.Tag,null),"folder-templates"));
            route.Content=null;
            var ensure=screenType.GetMethod("EnsureWorkspace",Instance);
            Expect((bool)ensure.Invoke(screen,new object[]{route}),"Reload folder template fixture workspace.");
            open.Invoke(screen,new object[]{"folder-templates"});Pump(screen.Dispatcher);
            var page=(FrameworkElement)tabs.SelectedContent;
            var picker=PlotControl<ComboBox>(page,"Kayıtlı klasör şablonu");
            WaitFor(screen.Dispatcher,()=>picker.Items.Count==2&&picker.SelectedIndex==0,"multiple local folder templates");
            PlotControl<TextBox>(page,"Kontrol edilecek klasör").Text=folder;
            Visuals(page).OfType<Button>().Single(x=>Equals(x.Content,"Karşılaştır")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var grid=PlotControl<DataGrid>(page,"Şablon karşılaştırma sonuçları");
            WaitFor(screen.Dispatcher,()=>grid.Items.Count==4,"template compare results");
            Expect(grid.Items.Cast<object>().Any(row=>Equals(row.GetType().GetProperty("Difference").GetValue(row,null),"+256")),
                "Native template result must show the exact signed byte difference.");
            var only=Visuals(page).OfType<CheckBox>().Single(x=>Equals(x.Content,"Sadece farkları göster"));
            only.IsChecked=true;Pump(screen.Dispatcher);
            Expect(grid.Items.Count==3,"Differences filter must hide only rows that match.");
            only.IsChecked=false;Pump(screen.Dispatcher);
            if(capture!=null)capture("Klasor-Sablonlari");
            Console.WriteLine("PASS native saved template selection, byte delta and difference filter");
        }finally{File.Delete(store);Directory.Delete(folder,true);}
    }

    static void VerifyStorageActions(Window screen,TabControl tabs,MethodInfo open,string folder){
        string source=Path.Combine(folder,"Sentetik-Klasor-Boyutu");
        string child=Directory.CreateDirectory(Path.Combine(source,"Alt klasör")).FullName;
        File.WriteAllText(Path.Combine(child,"ornek.txt"),"Windows smoke fixture");
        open.Invoke(screen,new object[]{"storage-scan"});Pump(screen.Dispatcher);
        var page=(FrameworkElement)tabs.SelectedContent;
        var path=PlotControl<TextBox>(page,"İncelenecek yerel klasör");
        var grid=PlotControl<DataGrid>(page,"Klasör boyutu alt klasörler");
        var actions=new[]{"Seçili öğeyi aç","Seçili öğeyi kopyala","Seçili öğeyi sil"}
            .Select(label=>PlotControl<Button>(page,label)).ToArray();
        Expect(actions.All(b=>!b.IsEnabled),"File actions must not start without a selection.");
        path.Text=source;
        var start=Visuals(page).OfType<Button>().Single(b=>Equals(b.Content,"Tara"));
        start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitFor(screen.Dispatcher,()=>grid.Items.Count>0,"folder size fixture scan");
        grid.SelectedIndex=0;Pump(screen.Dispatcher);
        Expect(actions.All(b=>b.IsEnabled),"Existing selected item should enable Open, Copy and Delete.");
        actions[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitFor(screen.Dispatcher,()=>{
            try{return Clipboard.GetFileDropList().Cast<string>().SequenceEqual(new[]{child},StringComparer.OrdinalIgnoreCase);}
            catch(System.Runtime.InteropServices.ExternalException){return false;}
        },"Windows file clipboard for the selected synthetic folder");
        WaitFor(screen.Dispatcher,()=>path.IsEnabled,"copy action finished");
        path.Text=folder;Pump(screen.Dispatcher);
        Expect(actions.All(b=>!b.IsEnabled)&&File.Exists(Path.Combine(child,"ornek.txt")),
            "An edited scan path must invalidate actions on stale rows, without touching them.");
        Console.WriteLine("PASS native storage actions require a current selection");
    }

    static void VerifyInventorySearch(Window screen,TabControl tabs,MethodInfo open){
        open.Invoke(screen,new object[]{"inventory"});Pump(screen.Dispatcher);
        var page=(FrameworkElement)tabs.SelectedContent;
        var grid=PlotControl<DataGrid>(page,"Windows ve donanım envanteri");
        var categories=PlotControl<ComboBox>(page,"Envanter bölümü");
        var search=PlotControl<TextBox>(page,"Envanterde ara");
        var expected=new[]{"Tüm bölümler","Windows","Bilgisayar ve BIOS","Bellek","Fiziksel diskler","Ağ bağdaştırıcıları","Kurulu uygulamalar"};
        Expect(expected.All(label=>categories.Items.Contains(label)),"Inventory section filter needs the expanded categories.");
        WaitFor(screen.Dispatcher,()=>grid.Items.Count>0,"basic inventory before WMI");
        categories.SelectedItem="Windows";search.Text="Mimari";Pump(screen.Dispatcher);
        Expect(grid.Items.Count==1&&(string)grid.Items[0].GetType().GetProperty("Item").GetValue(grid.Items[0],null)=="Mimari",
            "Category and search should jointly filter the inventory.");
        search.Text="kesinlikle-yok-08521";Pump(screen.Dispatcher);
        Expect(grid.Items.Count==0,"The inventory filter must show an empty result for an absent value.");
        search.Clear();categories.SelectedIndex=0;
    }

    static void VerifyRfTools(Window screen,TabControl tabs,MethodInfo open){
        open.Invoke(screen,new object[]{"rf-calculator"});Pump(screen.Dispatcher);
        var page=(FrameworkElement)tabs.SelectedContent;
        var tools=Visuals(page).OfType<TabControl>().Single();
        Func<string,string> calculate=header=>{
            tools.SelectedItem=tools.Items.Cast<TabItem>().Single(x=>Equals(x.Header,header));
            Pump(screen.Dispatcher);
            var layout=(FrameworkElement)tools.SelectedContent;
            var run=Visuals(layout).OfType<Button>().Single(x=>Equals(x.Content,"Hesapla"));
            run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return PlotControl<TextBox>(layout,"Hesaplama sonucu").Text;
        };
        var cable=calculate("Kablo kaybı");
        Expect(cable.Contains("Kablo kaybı: 7,69")&&cable.Contains("dBm")&&cable.Contains("50 Ω"),
            "Native cable loss calculator must show the SUCOFLEX default result.");
        var space=calculate("Serbest uzay kaybı");
        Expect(space.Contains("Serbest uzay kaybı: 32,447")&&space.Contains("net kayıp: 32,447"),
            "Native FSPL calculator must show the default direct and net loss.");
        Expect(calculate("Darbe ve güç").Contains("Açık kalma oranı (duty cycle): %10"),"The pulse calculator must use the default PRI durations.");
        var pulse=(FrameworkElement)tools.SelectedContent;
        var power=PlotControl<TextBox>(pulse,"Darbe gücü (dBm)");
        power.Text="0";
        Expect(calculate("Darbe ve güç").Contains("Çevrim ortalaması: -10 dBm"),"Native pulse average power must be computed over the cycle.");
        var repeat=PlotControl<ComboBox>(pulse,"Darbe tekrar bilgisi");
        repeat.SelectedIndex=1;PlotControl<TextBox>(pulse,"Darbe tekrar değeri").Text="10000";
        Expect(calculate("Darbe ve güç").Contains("Açık kalma oranı (duty cycle): %10"),"Native PRF mode must match the equivalent PRI mode.");
        var length=calculate("Dalga boyu ve faz");
        Expect(length.Contains("Kabloda çeyrek dalga boyu:")&&length.Contains("Faz gecikmesi:"),"Native electrical length calculator must show wavelength and phase.");
        Console.WriteLine("PASS native RF cable loss, free-space, pulse power and electrical length tools");
    }

    static void VerifyMeasurementLineMode(Window screen,Type screenType,TabControl tabs,string folder){
        var page=(FrameworkElement)tabs.SelectedContent;
        var import=(Func<string,Task>)RequiredField(screenType,"measurementImport").GetValue(screen);
        var chart=Visuals(page).First(x=>x.GetType().Name=="MeasurementChart");
        var delta=Visuals(page).OfType<Button>().Single(x=>Equals(x.Content,"PA farkı"));
        string single=Path.Combine(folder,"Sentetik-Tek-Hat.xlsx");
        CreateWorkbook(single,2,false,true);
        var task=import(single);
        WaitFor(screen.Dispatcher,()=>task.IsCompleted,"single-line workbook");
        task.GetAwaiter().GetResult();
        WaitFor(screen.Dispatcher,()=>Series(chart).Count==1,"single visible channel");
        Expect(FirstValue(chart,0)==-20&&!delta.IsEnabled&&delta.Visibility==Visibility.Collapsed&&
            Visuals(page).OfType<Button>().Any(x=>Equals(x.Content,"PA 1")&&x.IsVisible),
            "A -100 dB placeholder must switch the UI to PA1 without a difference action.");
        string dual=Path.Combine(folder,"Sentetik-Cift-Hat.xlsx");
        CreateWorkbook(dual);
        task=import(dual);
        WaitFor(screen.Dispatcher,()=>task.IsCompleted,"dual-line workbook");
        task.GetAwaiter().GetResult();
        WaitFor(screen.Dispatcher,()=>Series(chart).Count==2,"dual channels restored");
        Expect(delta.Visibility==Visibility.Visible&&delta.IsEnabled,"Loading a measured PA2 must reenable the difference action.");
        Console.WriteLine("PASS native automatic PA1 single-line and PA comparison modes");
    }

    static void VerifyAreaPalette(Window screen,Type screenType,TabControl tabs,Action<string> capture,string folder){
        var page=(FrameworkElement)tabs.SelectedContent;
        var import=(Func<string,Task>)RequiredField(screenType,"measurementImport").GetValue(screen);
        var export=(Func<string,Task<bool>>)RequiredField(screenType,"measurementExport").GetValue(screen);
        string path=Path.Combine(folder,"Iki-Dinamik-Alan.xlsx");
        CreateWorkbook(path,4,true);
        var pending=import(path);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"multi-area workbook");
        pending.GetAwaiter().GetResult();
        Visuals(page).OfType<Button>().Single(x=>Equals(x.Content,"Tüm alanları seç")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Visuals(page).OfType<Button>().Single(x=>Equals(x.Content,"Tüm frekanslar")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var chart=(FrameworkElement)Visuals(page).First(x=>x.GetType().Name=="MeasurementChart");
        WaitFor(screen.Dispatcher,()=>Series(chart).Count==4,"two areas and two PA channels");
        var theme=(ComboBox)RequiredField(screenType,"theme").GetValue(screen);
        int prior=theme.SelectedIndex;
        try{
            foreach(int mode in new[]{0,1}){
                theme.SelectedIndex=mode;Pump(screen.Dispatcher);
                chart.UpdateLayout();
                Expect(chart.IsVisible&&chart.ActualWidth>=140&&chart.ActualHeight>=135,
                    "Multi-area chart must be visible: "+chart.ActualWidth+"x"+chart.ActualHeight+" / "+chart.IsVisible);
                // Capture the current vector in this synthetic window, which
                // deliberately runs without activation. The real PNG below
                // still goes through the normal cached/off-thread export.
                chart.GetType().GetMethod("SnapshotDrawing",Instance).Invoke(chart,null);
                var call=chart.GetType().GetMethod("TryExportPlot",Instance);
                var args=new object[]{null};
                Expect((bool)call.Invoke(chart,args),"Current frozen chart is exportable.");
                var keys=(Array)RequiredField(args[0].GetType(),"Keys").GetValue(args[0]);
                var colors=new HashSet<Color>();
                var pairs=new HashSet<string>();
                foreach(var key in keys){
                    var type=key.GetType();
                    colors.Add((Color)RequiredField(type,"Color").GetValue(key));
                    pairs.Add((string)RequiredField(type,"Area").GetValue(key)+" / "+(string)RequiredField(type,"Channel").GetValue(key));
                }
                Expect(colors.Count==4&&pairs.Count==4,"Two dynamic areas must have four distinct PA colors in each theme.");
                string outPath=Path.Combine(folder,"Iki-Alan-"+mode+".png");
                var bitmap=VerifyMeasurementPng(export,outPath,screen.Dispatcher);
                Expect(bitmap.PixelHeight>chart.ActualHeight*2,"Multi-area export must have space for its standalone color key.");
            }
            if(capture!=null){
                theme.SelectedIndex=0;Pump(screen.Dispatcher);
                PlotControl<Button>(page,"Ölçüm filtreleri").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
                capture("Olcum-Dinamik-Alanlar");
            }
        }finally{theme.SelectedIndex=prior;Pump(screen.Dispatcher);}
        Console.WriteLine("PASS four distinct PA colors and a standalone PNG area key in both themes.");
    }
    static void VerifyPngBackground(Type screenType,Dispatcher dispatcher){
        var type=screenType.Assembly.GetType("PCManager.MeasurementPng",true);
        var run=type.GetMethod("RunSta",BindingFlags.Static|BindingFlags.NonPublic);
        int ui=Thread.CurrentThread.ManagedThreadId,worker=ui;ApartmentState apartment=ApartmentState.Unknown;
        using(var started=new ManualResetEventSlim())
        using(var release=new ManualResetEventSlim()){
            Action simulateSlowEncoder=delegate{
                worker=Thread.CurrentThread.ManagedThreadId;apartment=Thread.CurrentThread.GetApartmentState();
                started.Set();
                if(!release.Wait(6000))throw new TimeoutException("worker fixture timed out");
            };
            var pending=(Task)run.Invoke(null,new object[]{simulateSlowEncoder,CancellationToken.None});
            try{
                WaitFor(dispatcher,()=>started.IsSet,"background PNG worker starts");
                bool input=false;
                dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>input=true));
                Pump(dispatcher);
                Expect(worker!=ui&&apartment==ApartmentState.STA&&input&&!pending.IsCompleted,
                    "PNG rendering must use its own STA and not block the UI dispatcher.");
            }finally{release.Set();}
            WaitFor(dispatcher,()=>pending.IsCompleted,"background PNG worker releases");
            pending.GetAwaiter().GetResult();
        }
        Console.WriteLine("PASS PNG worker runs on a separate STA while the UI dispatches input.");
    }
    static BitmapSource VerifyMeasurementPng(Func<string,Task<bool>> export,string path,Dispatcher dispatcher){
        Task<bool> saved=export(path);
        WaitFor(dispatcher,()=>saved.IsCompleted,"measurement PNG export");
        Expect(saved.GetAwaiter().GetResult()&&File.Exists(path)&&new FileInfo(path).Length>=1500,
            "The exported measurement PNG is missing or empty.");
        using(var file=File.OpenRead(path)){
            var image=new PngBitmapDecoder(file,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];
            Expect(image.PixelWidth>=300&&image.PixelWidth<=3200&&image.PixelHeight>=135&&image.PixelHeight<=2000,
                "The exported PNG dimensions are outside the supported range.");
            return image;
        }
    }

    // Keep the small screenshot fixture separate from this bench-scale test.
    static void VerifyLargeMeasurement(Window screen,Type screenType,TabControl tabs,string folder) {
        const int repeats=120, frequencies=121;
        var page=(FrameworkElement)tabs.SelectedContent;
        string path=Path.Combine(folder,"Sentetik-buyuk-olcum.xlsx");
        CreateWorkbook(path,repeats);
        var chart=(FrameworkElement)Visuals(page).First(x=>x.GetType().Name=="MeasurementChart");
        // Use a desktop-sized viewport; the default small CI work area can
        // show only the background when the measurement controls are expanded.
        screen.Width=1050;
        screen.Height=780;
        Pump(screen.Dispatcher);
        var plot=RequiredField(chart.GetType(),"plot");
        var drawing=RequiredField(chart.GetType(),"frameDrawing");
        var pa=Visuals(page).OfType<Button>().Single(b=>Equals(b.Content,"PA karşılaştırması"));
        var all=Visuals(page).OfType<Button>().Single(b=>Equals(b.Content,"Tüm frekanslar"));
        var freq=Visuals(page).OfType<TextBox>().Single(c=>
            System.Windows.Automation.AutomationProperties.GetName(c)=="Frekans (MHz)");
        var go=Visuals(page).OfType<Button>().Single(b=>
            System.Windows.Automation.AutomationProperties.GetName(b)=="Yazılan frekansa git");
        pa.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(screen.Dispatcher);
        var import=(Func<string,Task>)RequiredField(screenType,"measurementImport").GetValue(screen);
        var clock=Stopwatch.StartNew();
        Task pending=import(path);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"bench Excel import");
        pending.GetAwaiter().GetResult();
        long imported=clock.ElapsedMilliseconds;
        WaitFor(screen.Dispatcher,()=>drawing.GetValue(chart)!=null&&Series(chart).Count==2,
            "first full sweep after the large import");
        long firstSweep=clock.ElapsedMilliseconds;
        Expect(freq.Text==""&&Equals(all.Tag,"primary")&&
            RequiredField(Series(chart)[0].GetType(),"Sweep").GetValue(Series(chart)[0])!=null,
            "The large import must show all frequencies first.");
        // Fix the graph viewport for timing: the settings card has different
        // heights in single-frequency and full-sweep mode.
        chart.Width=chart.ActualWidth;
        chart.Height=Math.Max(176,chart.ActualHeight);
        Pump(screen.Dispatcher);
        var timings=new List<long>{firstSweep};
        var bitmapField=RequiredField(chart.GetType(),"screenBitmap");
        WaitFor(screen.Dispatcher,()=>drawing.GetValue(chart)!=null&&bitmapField.GetValue(chart)!=null,"full sweep at fixed chart size");
        object firstFrame=Data(chart),firstDrawing=drawing.GetValue(chart),firstBitmap=bitmapField.GetValue(chart);
        object initialSweep=Data(chart);
        freq.Text="1000";go.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>!ReferenceEquals(initialSweep,Data(chart))&&drawing.GetValue(chart)!=null,
            "explicit first frequency after default sweep");
        for(int trial=0;trial<3;trial++){
            object prior=Data(chart);
            clock.Restart();
            all.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            // frameDrawing is populated by OnRender, not by the data preparation task.
            WaitFor(screen.Dispatcher,()=>!ReferenceEquals(prior,Data(chart))&&drawing.GetValue(chart)!=null&&
                Series(chart).Count==2&&RequiredField(Series(chart)[0].GetType(),"Sweep").GetValue(Series(chart)[0])!=null,
                "bench full sweep through WPF render");
            timings.Add(clock.ElapsedMilliseconds);
            var bounds=(Rect)plot.GetValue(chart);
            Expect(!bounds.IsEmpty,"Benchmark needs the measured plot, not only the chart background: "+chart.RenderSize);
            Expect(ReferenceEquals(firstFrame,Data(chart))&&ReferenceEquals(firstDrawing,drawing.GetValue(chart))&&
                firstBitmap!=null&&ReferenceEquals(firstBitmap,bitmapField.GetValue(chart)),
                "Repeated full sweep reuse: frame="+ReferenceEquals(firstFrame,Data(chart))+
                ", drawing="+ReferenceEquals(firstDrawing,drawing.GetValue(chart))+", viewport="+chart.RenderSize);
            foreach(var series in Series(chart)){
                var sweep=RequiredField(series.GetType(),"Sweep").GetValue(series);
                var tracks=(Array)RequiredField(sweep.GetType(),"Tracks").GetValue(sweep);
                Expect(tracks.Length==repeats&&tracks.Cast<Array>().All(t=>t.Length==frequencies-1),
                    "The large native plot did not retain all 120 tracks for a PA channel.");
            }
            prior=Data(chart);
            freq.Text="1000";
            go.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            WaitFor(screen.Dispatcher,()=>!ReferenceEquals(prior,Data(chart))&&drawing.GetValue(chart)!=null&&
                Series(chart).Count==2&&RequiredField(Series(chart)[0].GetType(),"Sweep").GetValue(Series(chart)[0])==null,
                "bench return to one frequency");
        }
        all.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>ReferenceEquals(firstDrawing,drawing.GetValue(chart)),"retained sweep rendering");
        chart.GetType().GetMethod("RefreshAppearance",Instance).Invoke(chart,null);
        WaitFor(screen.Dispatcher,()=>drawing.GetValue(chart)!=null&&!ReferenceEquals(firstDrawing,drawing.GetValue(chart)),
            "appearance change rebuilds retained sweep drawing");
        Expect(ReferenceEquals(firstFrame,Data(chart)),"Changing appearance should preserve measurement data.");
        var beforeResize=drawing.GetValue(chart);
        chart.Width-=24;
        WaitFor(screen.Dispatcher,()=>drawing.GetValue(chart)!=null&&!ReferenceEquals(beforeResize,drawing.GetValue(chart)),
            "different viewport rebuilds retained sweep drawing");
        var pa2=Visuals(page).OfType<CheckBox>().Single(c=>Equals(c.Content,"PA 2"));
        pa2.IsChecked=false;
        WaitFor(screen.Dispatcher,()=>Series(chart).Count==1&&drawing.GetValue(chart)!=null,"PA 1-only selection invalidates the cached sweep");
        pa2.IsChecked=true;
        WaitFor(screen.Dispatcher,()=>Series(chart).Count==2&&drawing.GetValue(chart)!=null,"Restoring PA 2");
        Expect(!ReferenceEquals(firstFrame,Data(chart)),"Changed channel filters should not reuse the wrong prepared frame.");
        // A rapid filter burst must render the last selection, not an obsolete frame.
        for(int i=0;i<40;i++)pa2.IsChecked=i%2==0;
        pa2.IsChecked=true;
        WaitFor(screen.Dispatcher,()=>Series(chart).Count==2&&drawing.GetValue(chart)!=null,"latest PA filter after burst");
        Thread.Sleep(100);Pump(screen.Dispatcher);
        Expect(Series(chart).Count==2,"An obsolete PA result replaced the latest filter.");
        Console.WriteLine("PASS rapid filter replacement leaves the latest PA frame visible.");
        Console.WriteLine("PASS native PA benchmark {0} rows: import {1} ms; first sweep {2} ms; warm sweeps {3} ms",
            repeats*frequencies,imported,timings[0],string.Join(", ",timings.Skip(1)));
        VerifyMeasurementRange(screen,page,chart);
        string densePath=Path.Combine(folder,"Sentetik-yogun-olcum.xlsx");
        int denseRepeats=Environment.Is64BitProcess?1250:780;
        CreateWorkbook(densePath,denseRepeats);
        pending=import(densePath);
        WaitFor(screen.Dispatcher,()=>pending.IsCompleted,"dense Excel import");
        pending.GetAwaiter().GetResult();
        all.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var raster=RequiredField(chart.GetType(),"screenBitmap");
        var hovered=RequiredField(chart.GetType(),"hover");
        var queue=chart.GetType().GetMethod("QueueHover",Instance);
        WaitFor(screen.Dispatcher,()=>Series(chart).Count==2&&raster.GetValue(chart)!=null&&
            (bool)Data(chart).GetType().GetProperty("CompactDisplay",Instance).GetValue(Data(chart),null),
            "dense PA view with a frozen screen image");
        var saved=raster.GetValue(chart);
        var savedVector=drawing.GetValue(chart);
        Expect(HasConnectedGeometry((Drawing)savedVector),"Dense native PA must contain a connected curve, not only dots.");

        Rect area=(Rect)plot.GetValue(chart);
        var y=area.Top+area.Height/2;
        for(int i=0;i<600;i++){
            double x=area.Left+area.Width*(i/599.0);
            queue.Invoke(chart,new object[]{new Point(x,y)});
        }
        WaitFor(screen.Dispatcher,()=>Equals(hovered.GetValue(chart),4000.0),"redraw uses latest coalesced pointer");
        Expect(ReferenceEquals(saved,raster.GetValue(chart))&&ReferenceEquals(savedVector,drawing.GetValue(chart)),
            "Mouse movement must not replace the plot vector or screen bitmap.");
        queue.Invoke(chart,new object[]{new Point(0,0)});
        Expect(hovered.GetValue(chart)==null,"Leaving the plot must clear the hover overlay.");
        var export=(Func<string,Task<bool>>)RequiredField(screenType,"measurementExport").GetValue(screen);
        VerifyMeasurementPng(export,Path.Combine(folder,"Sentetik-yogun-PA.png"),screen.Dispatcher);
        VerifyPngBackground(screenType,screen.Dispatcher);
        string canceledPng=Path.Combine(folder,"Iptal.png");
        File.WriteAllText(canceledPng,"Existing image should not be replaced");
        var cancelled=export(canceledPng);
        var cancel=Visuals(page).OfType<Button>().Single(b=>Equals(b.Content,"PNG’yi iptal et"));
        Expect(cancel.IsVisible,"PNG cancel action must be visible while saving.");
        cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        WaitFor(screen.Dispatcher,()=>cancelled.IsCompleted,"PNG export cancellation");
        Expect(!cancelled.GetAwaiter().GetResult()&&!cancel.IsVisible&&
            File.ReadAllText(canceledPng)=="Existing image should not be replaced","Canceling PNG export must preserve an existing target.");

        var zin=PlotControl<Button>(page,"Grafiği yakınlaştır");
        var zout=PlotControl<Button>(page,"Grafiği uzaklaştır");
        var resetZoom=PlotControl<Button>(page,"Yakınlaştırmayı sıfırla");
        object beforeZoom=Data(chart);
        var viewMin=RequiredField(chart.GetType(),"viewMin");var viewMax=RequiredField(chart.GetType(),"viewMax");
        zin.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        double band=(double)viewMax.GetValue(chart)-(double)viewMin.GetValue(chart);
        Expect(band<3000&&resetZoom.IsEnabled&&ReferenceEquals(beforeZoom,Data(chart)),
            "Zoom must narrow the x viewport without changing the displayed source data.");
        zout.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        Expect(viewMin.GetValue(chart)==null,"Zooming out to the full band must reset the viewport.");
        zin.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        resetZoom.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        Expect(viewMin.GetValue(chart)==null&&!resetZoom.IsEnabled,"Fit action restores full sweep.");
        var snapshot=chart.GetType().GetMethod("SnapshotDrawing",Instance);
        var pendingDraw=RequiredField(chart.GetType(),"pendingDrawing");
        WaitFor(screen.Dispatcher,()=>drawing.GetValue(chart)!=null,"fitted dense chart before cancellation test");
        var originalDenseDrawing=drawing.GetValue(chart);
        zin.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        snapshot.Invoke(chart,null);
        Expect(pendingDraw.GetValue(chart)!=null&&drawing.GetValue(chart)==null,
            "A dense zoom must queue background drawing without synchronously blocking this dispatcher.");
        resetZoom.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        WaitFor(screen.Dispatcher,()=>drawing.GetValue(chart)!=null&&pendingDraw.GetValue(chart)==null,"fit after queued dense zoom");
        Expect(ReferenceEquals(originalDenseDrawing,drawing.GetValue(chart)),
            "An obsolete dense zoom must not overwrite the restored cached drawing.");
        var beforeRect=(Rect)RequiredField(chart.GetType(),"plot").GetValue(chart);
        ZoomMiddleRectangle(chart,beforeRect);Pump(screen.Dispatcher);
        var viewLow=RequiredField(chart.GetType(),"viewLow");
        Expect(viewMin.GetValue(chart)!=null&&viewLow.GetValue(chart)!=null&&ReferenceEquals(beforeZoom,Data(chart)),
            "Measurement rectangle must crop both axes without changing data.");
        zin.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        zout.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        Expect(viewLow.GetValue(chart)!=null,"Undo after button zoom must recover the rectangle Y range.");
        zout.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Pump(screen.Dispatcher);
        Expect(viewLow.GetValue(chart)==null&&viewMin.GetValue(chart)==null,"Undo rectangle restores full measurement view.");
        SetPlotRange(page,"1000","1050",screen.Dispatcher);
        WaitFor(screen.Dispatcher,()=>FrameBound(chart,"From")==1000&&FrameBound(chart,"To")==1050&&
            !(bool)Data(chart).GetType().GetProperty("CompactDisplay",Instance).GetValue(Data(chart),null),
            "narrow band restores exact PA display");
        foreach(var series in Series(chart)){
            var sweep=RequiredField(series.GetType(),"Sweep").GetValue(series);
            Expect(((Array)RequiredField(sweep.GetType(),"Tracks").GetValue(sweep)).Length==denseRepeats,
                "Narrowing the view must restore every PA repeat.");
        }
        Console.WriteLine("PASS dense graph: {0} rows, coalesced pointer, unchanged cached plot, PNG and exact narrow band.",
            denseRepeats*frequencies);
    }

    static bool HasConnectedGeometry(Drawing drawing){
        var group=drawing as DrawingGroup;
        if(group!=null)return group.Children.Any(HasConnectedGeometry);
        var item=drawing as GeometryDrawing;
        return item!=null&&item.Pen!=null&&item.Geometry is StreamGeometry&&!item.Geometry.IsEmpty();
    }

    static T PlotControl<T>(FrameworkElement page,string name) where T:FrameworkElement {
        return Visuals(page).OfType<T>().Single(c=>System.Windows.Automation.AutomationProperties.GetName(c)==name);
    }
    static void SetPlotRange(FrameworkElement page,string start,string end,Dispatcher dispatcher){
        PlotControl<TextBox>(page,"Başlangıç frekansı (MHz)").Text=start;
        PlotControl<TextBox>(page,"Bitiş frekansı (MHz)").Text=end;
        PlotControl<Button>(page,"Frekans aralığını uygula").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(dispatcher);
    }
    static void ClearPlotRange(FrameworkElement page,Dispatcher dispatcher){
        PlotControl<Button>(page,"Frekans aralığını temizle").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(dispatcher);
    }
    static double FrameBound(DependencyObject chart,string key){
        var frame=Data(chart);
        return (double)RequiredField(frame.GetType(),key).GetValue(frame);
    }
    static void VerifyMeasurementRange(Window screen,FrameworkElement page,FrameworkElement chart){
        SetPlotRange(page,"1025","1075",screen.Dispatcher);
        WaitFor(screen.Dispatcher,()=>FrameBound(chart,"From")==1025&&FrameBound(chart,"To")==1075,"bounded PA plot");
        foreach(var series in Series(chart)){
            var sweep=RequiredField(series.GetType(),"Sweep").GetValue(series);
            var tracks=(Array)RequiredField(sweep.GetType(),"Tracks").GetValue(sweep);
            Expect(tracks.Length==120&&tracks.Cast<Array>().All(t=>t.Length==2),
                "Range must retain all repeats but restrict PA edges to the requested band.");
        }
        SetPlotRange(page,"1075","1025",screen.Dispatcher);
        Expect(FrameBound(chart,"From")==1025&&FrameBound(chart,"To")==1075,"Invalid range cannot replace PA output.");
        var pulse=Visuals(page).OfType<Button>().Single(b=>Equals(b.Content,"Darbe ölçümleri"));
        pulse.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var charts=Visuals(page).Where(x=>x.GetType().Name=="MeasurementChart").ToArray();
        WaitFor(screen.Dispatcher,()=>charts.Skip(1).All(c=>FrameBound(c,"From")==1025&&FrameBound(c,"To")==1075),"bounded Pulse Width/PRI");
        ClearPlotRange(page,screen.Dispatcher);
        WaitFor(screen.Dispatcher,()=>charts.Skip(1).All(c=>FrameBound(c,"From")==1000&&FrameBound(c,"To")==4000),"cleared Pulse Width/PRI range");
        Console.WriteLine("PASS inclusive MHz range on all RF and Excel views, invalid/empty handling and clear");
    }

    static object Data(DependencyObject chart){return RequiredField(chart.GetType(),"data").GetValue(chart);}
    static IList Series(DependencyObject chart){
        object frame=Data(chart);return (IList)RequiredField(frame.GetType(),"Series").GetValue(frame);
    }
    static double FirstValue(DependencyObject chart,int index) {
        object series=Series(chart)[index];
        var request=RequiredField(series.GetType(),"Request").GetValue(series);
        object group=RequiredField(request.GetType(),"Group").GetValue(request);
        var points=(IList)RequiredField(group.GetType(),"Points").GetValue(group);
        var first=(int)RequiredField(series.GetType(),"First").GetValue(series);
        return (double)request.GetType().GetMethod("Read",Instance).Invoke(request,new[]{points[first]});
    }
    static void WaitFor(Dispatcher dispatcher,Func<bool> condition,string label) {
        var clock=Stopwatch.StartNew();
        while(!condition()) {
            Expect(clock.Elapsed<TimeSpan.FromSeconds(12),"Timed out: "+label);
            Pump(dispatcher);Thread.Sleep(10);
        }
        Pump(dispatcher);
    }
    static BitmapSource Capture(FrameworkElement page) {
        page.UpdateLayout();
        Pump(page.Dispatcher);
        int width=(int)Math.Ceiling(page.ActualWidth), height=(int)Math.Ceiling(page.ActualHeight);
        var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        var drawing=new DrawingVisual();
        using(var db=drawing.RenderOpen()) {
            var bounds=new Rect(0,0,width,height);
            db.DrawRectangle(Brushes.White,null,bounds);
            db.DrawRectangle(new VisualBrush(page){Stretch=Stretch.None,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top},null,bounds);
        }
        image.Render(drawing);return image;
    }
    static void SaveScreen(FrameworkElement element,string folder,string name) {
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Capture(element)));
        using(var stream=File.Create(Path.Combine(folder,name+".png")))encoder.Save(stream);
    }
    static void CapturePrnDialog(Window screen,string folder,string temp){
        var type=screen.GetType().Assembly.GetType("PCManager.PrnConvertDialog",true);
        var dialog=(Window)type.GetConstructor(Instance,null,new[]{typeof(Window),typeof(bool),typeof(string)},null)
            .Invoke(new object[]{screen,true,null});
        try{
            string prn=Path.Combine(temp,"Ornek-S21.prn");
            File.WriteAllText(prn,"Frequency (MHz);S21 (dB)\n1000;-2\n1025;-2.4\n1050;-2.8\n1075;-2.1\n1100;-2.2\n");
            dialog.ShowActivated=false;dialog.Show();Pump(screen.Dispatcher);
            var task=(Task<bool>)type.GetMethod("LoadAsync",Instance).Invoke(dialog,new object[]{prn});
            WaitFor(screen.Dispatcher,()=>task.IsCompleted,"PRN screenshot fixture");
            Expect(task.GetAwaiter().GetResult(),"PRN fixture could not be mapped.");
            SaveScreen((FrameworkElement)dialog.Content,folder,"PRN-Sutun-Esleme");
            var plot=(Task<bool>)type.GetMethod("PlotAsync",Instance).Invoke(dialog,null);
            WaitFor(screen.Dispatcher,()=>plot.IsCompleted,"PRN screenshot data");
            Expect(plot.GetAwaiter().GetResult(),"The PRN screenshot fixture did not produce a graph.");
            var result=type.GetProperty("PlotResult",Instance).GetValue(dialog,null);
            var sweep=RequiredField(result.GetType(),"Sweep").GetValue(result);
            var chartType=screen.GetType().Assembly.GetType("PCManager.TouchstoneChart",true);
            var chart=(FrameworkElement)Activator.CreateInstance(chartType,true);
            var parameter=screen.GetType().Assembly.GetType("PCManager.TouchstoneReader+Parameter",true);
            chartType.GetMethod("SetSweep",Instance).Invoke(chart,new object[]{sweep,false});
            chartType.GetMethod("SetMetric",Instance).Invoke(chart,new object[]{Enum.Parse(parameter,"S21"),false});
            var wrapper=new Border{Padding=new Thickness(18),Child=chart,Background=Brushes.White};
            var graphWindow=new Window{Owner=screen,ShowActivated=false,ShowInTaskbar=false,Title="PRN grafiği • Örnek S21",
                Width=915,Height=505,Content=wrapper};
            foreach(var dictionary in screen.Resources.MergedDictionaries)graphWindow.Resources.MergedDictionaries.Add(dictionary);
            try{graphWindow.Show();Pump(screen.Dispatcher);SaveScreen(wrapper,folder,"PRN-Okunan-S21-Grafigi");}
            finally{graphWindow.Close();}
        }finally{dialog.Close();}
    }
    static void SavePanels(BitmapSource[] panels,string path) {
        const int gap=12;
        int width=panels.Max(p=>p.PixelWidth),height=panels.Sum(p=>p.PixelHeight)+gap*(panels.Length-1);
        var drawing=new DrawingVisual();
        using(var db=drawing.RenderOpen()){
            db.DrawRectangle(Brushes.Gainsboro,null,new Rect(0,0,width,height));
            int y=0;
            foreach(var panel in panels){
                db.DrawImage(panel,new Rect(0,y,panel.PixelWidth,panel.PixelHeight));
                y+=panel.PixelHeight+gap;
            }
        }
        var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);image.Render(drawing);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))encoder.Save(stream);
        Expect(new FileInfo(path).Length>4000,"Native screenshot appears empty.");
        Console.WriteLine("PASS native synthetic measurement PNG: "+Path.GetFileName(path));
    }
    static string Number(double n){return n.ToString("0.######",CultureInfo.InvariantCulture);}
    static string Cell(string column,int row,string value,bool text){
        string address=column+row.ToString(CultureInfo.InvariantCulture);
        return text?"<c r='"+address+"' t='inlineStr'><is><t>"+value+"</t></is></c>":"<c r='"+address+"'><v>"+value+"</v></c>";
    }
    static void ZipText(ZipArchive zip,string name,string value){
        using(var writer=new StreamWriter(zip.CreateEntry(name).Open(),new UTF8Encoding(false)))writer.Write(value);
    }
    static void CreateWorkbook(string path,int repeats=2,bool twoAreas=false,bool placeholderPa2=false,bool antennaColumn=false){
        using(var fs=File.Create(path))
        using(var zip=new ZipArchive(fs,ZipArchiveMode.Create)){
            ZipText(zip,"[Content_Types].xml","<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Override PartName='/xl/workbook.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml'/><Override PartName='/xl/worksheets/sheet1.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml'/></Types>");
            const string rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
            const string relNs="http://schemas.openxmlformats.org/package/2006/relationships";
            const string sheetNs="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            ZipText(zip,"_rels/.rels","<Relationships xmlns='"+relNs+"'><Relationship Id='r1' Type='"+rel+"officeDocument' Target='xl/workbook.xml'/></Relationships>");
            ZipText(zip,"xl/workbook.xml","<workbook xmlns='"+sheetNs+"' xmlns:r='"+rel.TrimEnd('/')+"'><sheets><sheet name='Sentetik ölçüm' sheetId='1' r:id='r1'/></sheets></workbook>");
            ZipText(zip,"xl/_rels/workbook.xml.rels","<Relationships xmlns='"+relNs+"'><Relationship Id='r1' Type='"+rel+"worksheet' Target='worksheets/sheet1.xml'/></Relationships>");
            string[] columns={"B","C","D","E","F","G","I","J","K","V"};
            string[] headings={"Frekans (MHz)","Genlik (dBm)","Pulse Width (us)","PRI (us)","Frekans","Pulse Width (us)","PRI (us)","PA 1","PA 2","Dinamik alan"};
            var xml=new StringBuilder("<worksheet xmlns='"+sheetNs+"'><sheetData><row r='1'>");
            for(int i=0;i<columns.Length;i++)xml.Append(Cell(columns[i],1,headings[i],true));
            if(antennaColumn)xml.Append(Cell("Q",1,"Anten",true));
            xml.Append("</row>");
            int row=1;
            for(int frequency=1000;frequency<=4000;frequency+=25)for(int repeat=0;repeat<repeats;repeat++){
                row++;int bin=(frequency-1000)/25;
                xml.Append("<row r='").Append(row).Append("'>");
                bool areaB=twoAreas&&repeat>=repeats/2;
                double offset=areaB?4:0;
                string[] values={Number(frequency),"-12","2.5","200",Number(frequency-0.02),
                    Number(2.25+repeat*.11+Math.Sin(bin*.11)*.021),Number(201.25+repeat*.45+Math.Sin(bin*.14)*.2),
                    Number(-20-repeat*.1+Math.Sin(bin*.17)*1.1+offset),placeholderPa2?"-100":Number(-21-repeat*.2+Math.Sin(bin*.13)*.8+offset),areaB?"Sentetik Alan B":"Sentetik Alan A"};
                for(int i=0;i<columns.Length;i++)xml.Append(Cell(columns[i],row,values[i],i==9));
                if(antennaColumn)xml.Append(Cell("Q",row,Number(1+repeat%6),false));
                xml.Append("</row>");
            }
            ZipText(zip,"xl/worksheets/sheet1.xml",xml.Append("</sheetData></worksheet>").ToString());
        }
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
