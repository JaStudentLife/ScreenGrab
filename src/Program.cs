using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace ScreenGrab {
    internal static class Program {
        [STAThread] public static void Main(string[] args) {
            bool background = args.Any(a => String.Equals(a,"--background",StringComparison.OrdinalIgnoreCase));
            bool first;
            using (var signal = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ScreenGrab.Open.9AF1"))
            using (var instance = new Mutex(true,@"Local\ScreenGrab.Instance.9AF1",out first)) {
                if (!first) { signal.Set(); return; }
                try {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    UI.LoadTheme(app);
                    using (var controller = new Controller(app)) {
                        var listen = ThreadPool.RegisterWaitForSingleObject(signal,delegate {
                            app.Dispatcher.BeginInvoke((Action)controller.ShowStudio);
                        },null,-1,false);
                        try { controller.Start(!background); app.Run(); } finally { listen.Unregister(null); }
                    }
                } catch (Exception ex) { UI.Error("ScreenGrab could not start. " + ex.Message); }
            }
        }
    }

    internal static class Startup {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "ScreenGrab";
        static string Command { get { return "\"" + Process.GetCurrentProcess().MainModule.FileName + "\" --background"; } }
        public static bool Enabled {
            get {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key))
                    return key != null && String.Equals(key.GetValue(Name) as string,Command,StringComparison.OrdinalIgnoreCase);
            }
        }
        public static void Set(bool enabled) {
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key)) {
                if (enabled) key.SetValue(Name,Command); else key.DeleteValue(Name,false);
            }
        }
    }

    internal sealed class Controller : IDisposable {
        public readonly Files Files;
        readonly Application app;
        readonly Dictionary<string,Editor> editors = new Dictionary<string,Editor>(StringComparer.OrdinalIgnoreCase);
        Studio studio;
        Preview preview;
        Recording recording;
        RecordingBar bar;
        Forms.NotifyIcon tray;
        Forms.ToolStripMenuItem stopMenu;
        Drawing.Icon trayIcon;
        readonly List<int> registered = new List<int>();
        readonly System.Windows.Threading.DispatcherTimer cleanup = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        HwndSource source;
        bool busy, quitting;
        [DllImport("user32.dll",SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        public Controller(Application app, string root = null) {
            this.app = app;
            Files = new Files(root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ScreenGrab"));
        }
        public void Start(bool show = true) {
            Files.PruneTransfers();
            cleanup.Tick += delegate { Files.PruneTransfers(); };
            cleanup.Start();
            studio = new Studio(this); studio.SourceInitialized += delegate { RegisterShortcuts(); };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open ScreenGrab",null,delegate { ShowStudio(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Full-screen screenshot",null,delegate { Begin(false,false); });
            menu.Items.Add("Select screenshot area…",null,delegate { Begin(false,true); });
            menu.Items.Add("Record full screen",null,delegate { Begin(true,false); });
            menu.Items.Add("Record selected area…",null,delegate { Begin(true,true); });
            stopMenu = (Forms.ToolStripMenuItem)menu.Items.Add("Stop recording",null,delegate { StopRecording(); });
            stopMenu.Enabled = false; menu.Items.Add(new Forms.ToolStripSeparator());
            var autostart = new Forms.ToolStripMenuItem("Start with Windows") { Checked = Startup.Enabled, CheckOnClick = false };
            autostart.Click += delegate { UI.Try(delegate { Startup.Set(!Startup.Enabled); autostart.Checked = Startup.Enabled; }); };
            menu.Opening += delegate { autostart.Checked = Startup.Enabled; };
            menu.Items.Add(autostart);
            menu.Items.Add("Quit ScreenGrab",null,delegate { Quit(); });
            trayIcon = UI.AppIcon();
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "ScreenGrab", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += delegate(object s, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Left) ShowStudio(); };
            if (show) ShowStudio();
            else new WindowInteropHelper(studio).EnsureHandle();
        }
        void RegisterShortcuts() {
            source = HwndSource.FromHwnd(new WindowInteropHelper(studio).Handle);
            source.AddHook(OnMessage);
            var unavailable = new List<string>();
            for (int i = 3; i <= 6; i++) {
                if (RegisterHotKey(source.Handle,i,0x4006,(uint)(0x30+i))) registered.Add(i);
                else unavailable.Add("Ctrl + Shift + " + i);
            }
            if (unavailable.Count > 0) tray.ShowBalloonTip(5000,"Shortcut already in use",
                String.Join(", ",unavailable) + ". You can use the ScreenGrab tray menu.",Forms.ToolTipIcon.Info);
        }
        IntPtr OnMessage(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled) {
            if (msg == 0x0312) {
                handled = true; int id = wParam.ToInt32();
                app.Dispatcher.BeginInvoke((Action)delegate {
                    if (id == 5) ShowStudio();
                    else if (id == 6 && recording != null) StopRecording();
                    else if (id == 6) Begin(true,false);
                    else Begin(false,id == 4);
                });
            }
            return IntPtr.Zero;
        }
        public void ShowStudio() {
            if (quitting || busy) return;
            if (recording != null) { bar.Show(); bar.Activate(); return; }
            Refresh(); studio.Show(); studio.WindowState = WindowState.Normal; studio.Activate();
        }
        public void Refresh() { if (studio != null) studio.Refresh(); }
        public void Folder() { Process.Start("explorer.exe","\"" + Files.Library + "\""); }
        public async void Begin(bool video,bool region) {
            if (recording != null) { bar.Activate(); return; }
            if (busy || quitting) return; busy = true;
            bool restoreStudio = studio.IsVisible;
            var previous = preview;
            bool restorePreview = previous != null && previous.IsVisible;
            var hidden = editors.Values.Where(w => w.IsVisible).ToList();
            bool success = false;
            try {
                studio.Hide(); if (previous != null) previous.Hide(); foreach (var w in hidden) w.Hide();
                await Task.Delay(170); DwmFlush();
                var desktop = Forms.SystemInformation.VirtualScreen;
                var bounds = desktop;
                using (var frozen = region || !video ? Desktop.Grab(desktop) : null) {
                    var relative = new Drawing.Rectangle(Drawing.Point.Empty,bounds.Size);
                    if (region) {
                        using (var picker = new Selector(frozen,desktop,video)) {
                            if (picker.ShowDialog() != Forms.DialogResult.OK) return;
                            relative = picker.Selection; bounds = relative; bounds.Offset(desktop.Location);
                        }
                    }
                    var item = Files.NewCapture(video);
                    var monitor = Forms.Screen.FromPoint(Forms.Cursor.Position);
                    if (video) {
                        await Task.Delay(120); DwmFlush();
                        StartRecording(item,bounds,monitor,hidden);
                    } else {
                        string temp = item.Path + ".part";
                        try {
                            using (var image = frozen.Clone(relative,PixelFormat.Format32bppRgb)) image.Save(temp,ImageFormat.Png);
                            ScreenGrab.Files.Commit(temp,item.Path);
                        } finally { ScreenGrab.Files.QuietDelete(temp); }
                        ShowPreview(item,monitor);
                    }
                }
                success = true;
            } catch (Exception ex) { UI.Error("Capture failed. " + ex.Message); }
            finally {
                busy = false;
                if (!video || !success) foreach (var w in hidden) if (editors.ContainsValue(w)) w.Show();
                if (!success) {
                    if (restoreStudio) ShowStudio();
                    if (restorePreview && previous == preview) previous.Show();
                }
            }
        }
        async void StartRecording(Capture item,Drawing.Rectangle area,Forms.Screen monitor,List<Editor> hidden) {
            var session = new Recording(item,area); recording = session;
            stopMenu.Enabled = true; tray.Text = "ScreenGrab — recording";
            bar = new RecordingBar(session,StopRecording,monitor); bar.Show();
            try { await session.Completion; }
            catch (Exception ex) { UI.Error("Recording could not be saved. " + ex.Message); }
            finally {
                bar.Close(); bar = null; recording = null; session.Dispose();
                stopMenu.Enabled = false; tray.Text = "ScreenGrab";
                foreach (var w in hidden) if (editors.ContainsValue(w)) w.Show();
            }
            if (File.Exists(item.Path)) ShowPreview(item,monitor);
            else { if (preview != null) preview.Show(); ShowStudio(); }
        }
        void StopRecording() { if (recording != null) recording.Stop(); }
        internal void ShowPreview(Capture item,Forms.Screen monitor) {
            if (preview != null) preview.Close();
            var next = new Preview(this,item,monitor); preview = next;
            next.Closed += delegate { if (preview == next) preview = null; }; next.Show();
            Refresh();
        }
        public ContextMenu Menu(Capture item) {
            var menu = new ContextMenu();
            menu.Items.Add(UI.Item(item.Video ? "Play recording" : "Open markup",() => Open(item)));
            menu.Items.Add(new Separator());
            menu.Items.Add(UI.Item("Copy",() => UI.Try(() => Copy(item))));
            menu.Items.Add(UI.Item("Copy and Delete",() => UI.Try(() => { Copy(item); DeleteCore(item); })));
            menu.Items.Add(UI.Item("Save as…",() => UI.Try(() => Export(item,null))));
            menu.Items.Add(new Separator());
            menu.Items.Add(UI.Item("Delete",() => Delete(item)));
            return menu;
        }
        void Copy(Capture item) {
            Editor editor;
            if (editors.TryGetValue(item.Path,out editor)) editor.Copy();
            else Files.Copy(item);
        }
        public void Open(Capture item) {
            UI.Try(delegate {
                Editor edit;
                if (!editors.TryGetValue(item.Path,out edit)) {
                    if (!File.Exists(item.Path)) { Refresh(); throw new FileNotFoundException("This capture was moved or deleted."); }
                    edit = new Editor(this,item); editors[item.Path] = edit;
                    edit.Closed += delegate { editors.Remove(item.Path); Refresh(); };
                }
                if (preview != null && preview.Item.Path == item.Path) preview.Close();
                edit.Show(); edit.WindowState = WindowState.Normal; edit.Activate();
            });
        }
        public void Delete(Capture item) { UI.Try(() => DeleteCore(item)); }
        void DeleteCore(Capture item) {
            Editor editor; editors.TryGetValue(item.Path,out editor);
            if (editor != null) editor.ReleasePlayer();
            try { ScreenGrab.Files.Remove(item); }
            catch { if (editor != null) editor.RestorePlayer(); throw; }
            if (editor != null) editor.Deleted();
            if (preview != null && preview.Item.Path == item.Path) preview.Close();
            Refresh();
        }
        public void Drag(UIElement sourceElement,Capture item) {
            Transfer(item,data => DragDrop.DoDragDrop(sourceElement,data,DragDropEffects.Copy | DragDropEffects.Move));
        }
        internal void Transfer(Capture item,Func<DataObject,DragDropEffects> drop) {
            string payload = Files.Stage(item);
            bool accepted = false;
            try {
                var data = new DataObject(); data.SetFileDropList(new StringCollection { payload });
                DragDropEffects result = drop(data);
                accepted = (result & (DragDropEffects.Copy | DragDropEffects.Move)) != 0;
                if (accepted) DeleteCore(item);
            } finally { if (!accepted) Files.ClearTransfer(payload); }
        }
        public void Export(Capture item,Func<BitmapSource> image) {
            var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Save capture as", FileName = Path.GetFileName(item.Path),
                Filter = item.Video ? "MP4 video (*.mp4)|*.mp4" : "PNG image (*.png)|*.png", AddExtension = true,
                InitialDirectory = Environment.GetFolderPath(item.Video ? Environment.SpecialFolder.MyVideos : Environment.SpecialFolder.MyPictures) };
            if (dialog.ShowDialog() != true) return;
            if (image != null) ScreenGrab.Files.SavePng(image(),dialog.FileName); else ScreenGrab.Files.SaveCopy(item,dialog.FileName);
        }
        public void Quit() {
            if (busy || quitting) return;
            if (recording != null) {
                if (MessageBox.Show("Stop and save the recording before quitting?","ScreenGrab",MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                quitting = true; recording.Stop();
                app.Dispatcher.BeginInvoke((Action)(async delegate {
                    while (recording != null) await Task.Delay(100);
                    quitting = false; Quit();
                })); return;
            }
            foreach (var editor in editors.Values.ToArray()) { editor.Close(); if (editors.ContainsValue(editor)) return; }
            quitting = true; studio.AllowClose = true; app.Shutdown();
        }
        public void Dispose() {
            cleanup.Stop();
            if (source != null && !source.IsDisposed) foreach (int id in registered) UnregisterHotKey(source.Handle,id);
            if (tray != null) { tray.Visible = false; tray.ContextMenuStrip.Dispose(); tray.Dispose(); }
            if (trayIcon != null) trayIcon.Dispose();
        }
    }
}
