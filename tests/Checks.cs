using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using D = System.Drawing;
using Forms = System.Windows.Forms;
using Path = System.IO.Path;

namespace ScreenGrab {
    internal static class Checks {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowStation(string name,int flags,int access,IntPtr security);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetProcessWindowStation(IntPtr station);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,int flags,int access,IntPtr security);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(IntPtr desktop);
        static void Is(bool condition,string name) { if (!condition) throw new Exception(name); Console.WriteLine("PASS  " + name); }
        static bool Native(bool ok) { if (!ok) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); return true; }
        static IEnumerable<T> Tree<T>(DependencyObject node) where T : DependencyObject {
            if (node is T) yield return (T)node;
            for (int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                foreach (var child in Tree<T>(VisualTreeHelper.GetChild(node,i))) yield return child;
        }
        static void Click(Button button) { button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        static void Pump(int ms = 50) {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start(); Dispatcher.PushFrame(frame);
        }
        static void Fixture(string path) {
            using (var bmp = new D.Bitmap(320,180))
            using (var g = D.Graphics.FromImage(bmp)) { g.Clear(D.Color.Navy); g.FillRectangle(D.Brushes.Coral,0,0,160,90); bmp.Save(path,ImageFormat.Png); }
        }
        static byte[] Pixel(BitmapSource image,int x,int y) {
            var bgra = new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
            var pixel = new byte[4]; bgra.CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0); return pixel;
        }
        static int Main(string[] args) {
            // Use an invisible Windows station with its own desktop and clipboard. The UI
            // and clipboard checks never need to interact with the user's open windows.
            string run = Guid.NewGuid().ToString("N");
            string tmp = Path.Combine(Path.GetTempPath(),"ScreenGrab-check-" + run);
            try {
                if (args.Contains("--capture-ui") || args.Contains("--preview-ui")) return RunSta(tmp,args[0]);
                var station = CreateWindowStation(null,1,0x02000000,IntPtr.Zero);
                Native(station != IntPtr.Zero);
                Native(SetProcessWindowStation(station));
                var desktop = CreateDesktop("Default",IntPtr.Zero,IntPtr.Zero,0,0x000F01FF,IntPtr.Zero);
                Native(desktop != IntPtr.Zero && SetThreadDesktop(desktop));
                return RunSta(tmp,"--isolated");
            } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally {
                if (Directory.Exists(tmp)) Directory.Delete(tmp,true);
            }
        }
        static int RunSta(string tmp,string mode) {
            Exception failed = null;
            var thread = new Thread(delegate() {
                try {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; UI.LoadTheme(app);
                    using (var controller = new Controller(app,tmp)) {
                        if (mode == "--capture-ui") { CaptureWorkflows(app,controller); return; }
                        if (mode == "--preview-ui") { PreviewGestures(app,controller,tmp); return; }
                        var files = controller.Files;
                        var item = files.NewCapture(false); Fixture(item.Path);
                        var image = item.Image();
                        Is(files.Recent().Single().Path == item.Path && image.PixelWidth == 320,"saved screenshot appears in library");
                        string stage = null;
                        controller.Transfer(item,data => { stage = data.GetFileDropList()[0]; return DragDropEffects.None; });
                        Is(File.Exists(item.Path) && !File.Exists(stage),"cancelled transfer preserves the original");
                        string exported = Path.Combine(tmp,"export.png");
                        controller.Transfer(item,data => { stage = data.GetFileDropList()[0]; File.Copy(stage,exported); return DragDropEffects.Copy; });
                        Is(File.Exists(stage) && File.Exists(exported) && !File.Exists(item.Path),"accepted transfer survives removal of original");
                        files.ClearTransfer(stage); Fixture(item.Path);
                        var p = new Preview(controller,item,Forms.Screen.PrimaryScreen); p.Show(); Pump();
                        Is(p.ContextMenu.Items.OfType<MenuItem>().Select(m => m.Header.ToString()).SequenceEqual(
                            new[] {"Open markup","Copy","Copy and Delete","Save as…","Delete"}),"preview exposes all requested actions");
                        var menu = p.ContextMenu.Items.OfType<MenuItem>().ToDictionary(m => (string)m.Header);
                        menu["Copy"].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        Is(Clipboard.ContainsImage() && File.Exists(item.Path),"Copy leaves a pasteable image and retains capture");
                        menu["Copy and Delete"].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        Is(Clipboard.GetImage().PixelWidth == 320 && !File.Exists(item.Path),"Copy and Delete preserves clipboard pixels");
                        p.Close(); Fixture(item.Path);
                        controller.Open(item); Pump();
                        var editor = app.Windows.OfType<Editor>().Single();
                        var canvas = Tree<Canvas>(editor).First(c => c.Width == 320);
                        var mark = new Rectangle { Width = 40,Height = 40,Fill = Brushes.Lime };
                        Canvas.SetLeft(mark,20); Canvas.SetTop(mark,20); canvas.Children.Add(mark); editor.UpdateLayout();
                        var marked = editor.Flatten();
                        Is(Pixel(marked,25,25)[1] == 255 && Pixel(marked,250,125)[0] == 128,"markup renders over source at original pixel coordinates");
                        Click(Tree<Button>(editor).Single(b => Equals(b.Content,"Undo"))); editor.UpdateLayout();
                        Is(Pixel(editor.Flatten(),25,25)[1] != 255,"undo removes annotation");
                        Click(Tree<Button>(editor).Single(b => Equals(b.Content,"Redo"))); editor.UpdateLayout();
                        Click(Tree<Button>(editor).Single(b => Equals(b.Content,"Done"))); Pump();
                        Is(Pixel(item.Image(),25,25)[1] == 255,"Done persists markup to the original capture");
                        controller.Open(item); Pump(); editor = app.Windows.OfType<Editor>().Single();
                        Click(Tree<Button>(editor).First(b => Equals(b.Content,"Delete")));
                        Is(!File.Exists(item.Path) && !app.Windows.OfType<Editor>().Any(),"editor Delete removes capture and closes editor");
                        Is(Desktop.Between(new D.Point(200,40),new D.Point(80,100)) == new D.Rectangle(80,40,120,60),"reverse drag selects exact region");
                        Is(Video.OutputSize(new D.Size(3840,2160)) == new D.Size(1920,1080) &&
                            Video.OutputSize(new D.Size(501,371)) == new D.Size(500,370),"video sizing supports 4K and odd selected regions");
                        var movie = files.NewCapture(true);
                        EncodeFixture(movie.Path);
                        var probe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Probe.exe");
                        using (var child = Process.Start(new ProcessStartInfo(probe,"\"" + movie.Path + "\"") { UseShellExecute = false })) {
                            child.WaitForExit(); Is(child.ExitCode == 0,"Windows decodes the complete MP4 with expected frames");
                        }
                        var mvMenu = controller.Menu(movie);
                        mvMenu.Items.OfType<MenuItem>().Single(m => Equals(m.Header,"Copy and Delete")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        string copied = Clipboard.GetFileDropList()[0];
                        Is(!File.Exists(movie.Path) && File.Exists(copied),"recording file remains pasteable after Copy and Delete");
                        Directory.SetCreationTimeUtc(Path.GetDirectoryName(copied),DateTime.UtcNow.AddDays(-2));
                        files.PruneTransfers();
                        Is(File.Exists(copied),"cleanup retains the active clipboard file");
                        Clipboard.Clear(); files.PruneTransfers();
                        Is(!File.Exists(copied),"cleanup releases an expired transfer after the clipboard changes");
                        var studio = new Studio(controller); studio.Refresh(); studio.Show(); Pump();
                        var shot = new RenderTargetBitmap((int)studio.ActualWidth,(int)studio.ActualHeight,96,96,PixelFormats.Pbgra32);
                        shot.Render(studio);
                        Files.SavePng(shot,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"studio-check.png"));
                        studio.AllowClose = true; studio.Close();
                    }
                    app.Shutdown();
                } catch (Exception ex) { failed = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
            if (failed != null) throw new Exception("Verification failed",failed);
            return 0;
        }
        static void EncodeFixture(string path) {
            using (var frame = new D.Bitmap(320,180,System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            using (var g = D.Graphics.FromImage(frame)) {
                var enc = Video.Open(path,frame.Size);
                try {
                    for (int i=0;i<24;i++) {
                        g.Clear(D.Color.Black);
                        g.FillRectangle(i<12 ? D.Brushes.LightGray : D.Brushes.White,0,0,320,90);
                        Video.Write(enc,frame,i*TimeSpan.TicksPerSecond/24,TimeSpan.TicksPerSecond/24);
                    }
                } finally { Video.Close(enc); }
            }
        }
        static void CaptureWorkflows(Application app,Controller controller) {
            controller.Start(); Pump();
            var studio = app.Windows.OfType<Studio>().Single();
            var buttons = Tree<Button>(studio).ToList();
            Click(buttons.Single(b => Equals(b.Content,"Take screenshot")));
            Pump(800);
            var preview = app.Windows.OfType<Preview>().Single();
            Is(!studio.IsVisible && preview.Item.Image().PixelWidth == Forms.SystemInformation.VirtualScreen.Width,"launcher captures full desktop into floating preview");
            preview.ContextMenu.Items.OfType<MenuItem>().Single(m => Equals(m.Header,"Delete")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Is(!File.Exists(preview.Item.Path) && !app.Windows.OfType<Preview>().Any(),"preview Delete removes original and dismisses thumbnail");
            controller.ShowStudio();
            Select(controller,false); Pump(900);
            preview = app.Windows.OfType<Preview>().Single();
            Is(preview.Item.Image().PixelWidth == 221 && preview.Item.Image().PixelHeight == 127,"selected-area screenshot matches dragged rectangle");
            foreach (bool region in new[] {true,false}) {
                controller.ShowStudio();
                if (region) Select(controller,true); else controller.Begin(true,false);
                Pump(1800);
                var bar = app.Windows.OfType<RecordingBar>().Single();
                Click(Tree<Button>(bar).Single());
                for (int i=0; i<75 && app.Windows.OfType<RecordingBar>().Any(); i++) Pump(100);
                preview = app.Windows.OfType<Preview>().Single();
                var target = Video.OutputSize(region ? new D.Size(221,127) : Forms.SystemInformation.VirtualScreen.Size);
                Is(preview.Item.Video && preview.Item.Image().PixelWidth == target.Width && preview.Item.Image().PixelHeight == target.Height &&
                    new FileInfo(preview.Item.Path).Length > 800,(region ? "selected area" : "full desktop") + " records via stop control to MP4");
                controller.Open(preview.Item); Pump(450);
                var viewer = app.Windows.OfType<Editor>().Single();
                Click(Tree<Button>(viewer).Single(b => Equals(b.Content,"Delete")));
                Is(!File.Exists(preview.Item.Path) && !app.Windows.OfType<Editor>().Any(),"recording viewer releases and deletes MP4");
            }
            studio.AllowClose = true; studio.Close();
        }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wparam,IntPtr lparam);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(D.Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,int flag);
        [DllImport("user32.dll")] static extern void mouse_event(int flags,int x,int y,int data,UIntPtr extra);
        static D.Point OnWindow(Window w,Point local) {
            var p = w.PointToScreen(local); var point = new D.Point((int)p.X,(int)p.Y);
            if (GetAncestor(WindowFromPoint(point),2) != new System.Windows.Interop.WindowInteropHelper(w).Handle)
                throw new Exception("A test window is obscured. Mouse input was cancelled.");
            return point;
        }
        static void PreviewGestures(Application app,Controller c,string tmp) {
            var before = Forms.Cursor.Position;
            try {
                var item = c.Files.NewCapture(false); Fixture(item.Path);
                var monitor = Forms.Screen.FromPoint(before);
                c.ShowPreview(item,monitor); Pump();
                var preview = app.Windows.OfType<Preview>().Single();
                Forms.Cursor.Position = OnWindow(preview,new Point(110,64)); Pump();
                mouse_event(8,0,0,0,UIntPtr.Zero); mouse_event(16,0,0,0,UIntPtr.Zero); Pump(200);
                Is(preview.ContextMenu.IsOpen,"physical right-click on thumbnail opens preview menu");
                preview.ContextMenu.IsOpen = false; Pump();
                Forms.Cursor.Position = OnWindow(preview,new Point(110,64));
                mouse_event(2,0,0,0,UIntPtr.Zero); mouse_event(4,0,0,0,UIntPtr.Zero); Pump(250);
                var editor = app.Windows.OfType<Editor>().Single();
                Is(!app.Windows.OfType<Preview>().Any(),"physical single click opens markup and dismisses preview");
                editor.Close();
                c.ShowPreview(item,monitor); Pump(); preview = app.Windows.OfType<Preview>().Single();
                var target = new Window { Title = "ScreenGrab drop test", Width = 220,Height = 150,
                    WindowStyle = WindowStyle.None,Topmost = true,AllowDrop = true,Background = UI.Panel,
                    Content = UI.Text("ScreenGrab drop test",16,UI.White,true) };
                target.Loaded += delegate { UI.Corner(target,monitor,true); };
                string dest = Path.Combine(tmp,"dropped.png");
                target.DragOver += delegate(object sender, DragEventArgs e) {
                    e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true;
                };
                target.Drop += delegate(object sender, DragEventArgs e) {
                    var paths = (string[])e.Data.GetData(DataFormats.FileDrop); File.Copy(paths.Single(),dest);
                    e.Effects = DragDropEffects.Copy; e.Handled = true;
                };
                target.Show(); Pump(150);
                var a = OnWindow(preview,new Point(100,60)); var b = OnWindow(target,new Point(95,65));
                Forms.Cursor.Position = a; Pump();
                var gesture = new Thread(delegate() {
                    mouse_event(2,0,0,0,UIntPtr.Zero);
                    try {
                        for (int i=1;i<=16;i++) {
                            Thread.Sleep(35); Forms.Cursor.Position = new D.Point(a.X+(b.X-a.X)*i/16,a.Y+(b.Y-a.Y)*i/16);
                        }
                        Thread.Sleep(120);
                    } finally { mouse_event(4,0,0,0,UIntPtr.Zero); }
                });
                gesture.Start(); Pump(1500); gesture.Join();
                Is(File.Exists(dest) && !File.Exists(item.Path) && !app.Windows.OfType<Preview>().Any(),
                    "OS drag from floating preview delivers file to a drop target and removes original");
                target.Close();
            } finally { Forms.Cursor.Position = before; }
        }
        static void Select(Controller controller,bool video) {
            // Drive the same mouse messages the selection form receives from a drag.
            var timer = new Forms.Timer { Interval = 80 };
            timer.Tick += delegate {
                var selector = Forms.Application.OpenForms.OfType<Selector>().FirstOrDefault();
                if (selector == null) return;
                timer.Stop(); timer.Dispose();
                SendMessage(selector.Handle,0x201,(IntPtr)1,(IntPtr)((280<<16)|390));
                SendMessage(selector.Handle,0x200,(IntPtr)1,(IntPtr)((153<<16)|169));
                SendMessage(selector.Handle,0x202,IntPtr.Zero,(IntPtr)((153<<16)|169));
            };
            timer.Start(); controller.Begin(video,true);
        }
    }
}
