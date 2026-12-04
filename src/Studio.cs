using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Controls.Primitives;

namespace ScreenGrab {
    internal sealed class Studio : Window {
        readonly Controller app;
        Button shot, record, whole, area, capture;
        TextBlock hint, section;
        StackPanel history;
        bool video, region;
        public bool AllowClose;
        public Studio(Controller app) {
            this.app = app; Title = "ScreenGrab"; Width = 566; Height = 612; MinWidth = 430; MinHeight = 490;
            WindowStartupLocation = WindowStartupLocation.CenterScreen; UI.Brand(this);
            var root = new DockPanel { Margin = new Thickness(24,20,24,18) }; Content = root;
            var head = new DockPanel { Margin = new Thickness(0,0,0,18) };
            var logo = new Image { Source = Icon, Width = 32, Height = 32, Margin = new Thickness(0,0,10,0) };
            UI.Dock(head,logo,Dock.Left);
            var keys = UI.Button("Shortcuts", Shortcuts); UI.Dock(head,keys,Dock.Right);
            head.Children.Add(UI.Text("ScreenGrab",23,UI.White,true)); UI.Dock(root,head,Dock.Top);

            var tabs = new UniformGrid { Columns = 2, Margin = new Thickness(0,0,0,16) };
            shot = UI.Button("Screenshot", () => Mode(false)); record = UI.Button("Screen recording", () => Mode(true));
            shot.Margin = new Thickness(0,0,3,0); record.Margin = new Thickness(3,0,0,0);
            tabs.Children.Add(shot); tabs.Children.Add(record); UI.Dock(root,tabs,Dock.Top);
            var targets = new UniformGrid { Columns = 2, Margin = new Thickness(0,0,0,12) };
            whole = Target(false); area = Target(true); whole.Margin = new Thickness(0,0,6,0); area.Margin = new Thickness(6,0,0,0);
            targets.Children.Add(whole); targets.Children.Add(area); UI.Dock(root,targets,Dock.Top);
            capture = UI.Button("", () => app.Begin(video,region)); capture.Height = 42; UI.Accent(capture); UI.Dock(root,capture,Dock.Top);
            hint = UI.Text("",12,UI.Muted); hint.Margin = new Thickness(0,9,0,19); UI.Dock(root,hint,Dock.Top);
            UI.Dock(root,new Border { Height = 1, Background = UI.Edge },Dock.Top);
            var recentHead = new DockPanel { Margin = new Thickness(0,15,0,10) };
            var folder = UI.Button("Open folder", () => UI.Try(app.Folder)); UI.Dock(recentHead,folder,Dock.Right);
            section = UI.Text("Recent captures",17,UI.White,true); recentHead.Children.Add(section); UI.Dock(root,recentHead,Dock.Top);
            history = new StackPanel();
            root.Children.Add(new ScrollViewer { Content = history, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Mode(false);
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                if (!AllowClose) { e.Cancel = true; Hide(); }
            };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { Hide(); e.Handled = true; } };
        }
        Button Target(bool partial) {
            var stack = new StackPanel();
            var visual = new Grid { Width = 85, Height = 48, Margin = new Thickness(0,1,0,8), HorizontalAlignment = HorizontalAlignment.Left };
            var monitor = UI.Box(null,UI.Paint("#303C34"),4,new Thickness(0));
            monitor.BorderBrush = UI.Paint("#7F9786"); monitor.BorderThickness = new Thickness(1.5);
            monitor.Margin = new Thickness(1,2,6,7); visual.Children.Add(monitor);
            var line = new Border { Background = UI.Paint("#849B89"), Width = 22, Height = 2, Margin = new Thickness(0,0,5,2),
                VerticalAlignment = VerticalAlignment.Bottom }; visual.Children.Add(line);
            if (partial) visual.Children.Add(new Rectangle { Width = 39, Height = 23, Stroke = UI.Mint, Fill = UI.Paint("#4D6753"),
                StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 3,2 }, Margin = new Thickness(9,-4,0,0) });
            else monitor.Child = UI.Box(null,UI.Paint("#526D57"),2,new Thickness(0));
            if (!partial) ((Border)monitor.Child).Margin = new Thickness(4);
            stack.Children.Add(visual); stack.Children.Add(UI.Text(partial ? "Selected area" : "Full screen",16,UI.White,true));
            var b = UI.Button("", () => { region = partial; Update(); });
            b.Content = stack; b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(15,10,10,11);
            System.Windows.Automation.AutomationProperties.SetName(b,partial ? "Selected area" : "Full screen");
            return b;
        }
        void Mode(bool value) { video = value; Update(); }
        void Update() {
            UI.Selected(shot,!video); UI.Selected(record,video); UI.Selected(whole,!region); UI.Selected(area,region);
            capture.Content = video ? (region ? "Select area to record" : "Start recording") : (region ? "Select area to capture" : "Take screenshot");
            hint.Text = video ? "MP4 video  ·  24 fps  ·  No audio" : (region ? "Drag to select an area. Press Esc to cancel." : "Capture the entire desktop, including connected displays.");
        }
        void Shortcuts() {
            MessageBox.Show(this,"Ctrl + Shift + 3     Full-screen screenshot\nCtrl + Shift + 4     Select a screenshot area\nCtrl + Shift + 5     Open ScreenGrab\nCtrl + Shift + 6     Start full-screen recording or stop recording\n\nEsc     Cancel an area selection\n\nIn the markup editor\nCtrl + Z / Y     Undo / redo\nCtrl + S     Save changes\nCtrl + C     Copy the marked-up image\nDelete     Delete the capture", "ScreenGrab shortcuts", MessageBoxButton.OK);
        }
        public void Refresh() {
            history.Children.Clear();
            var items = app.Files.Recent().Take(30).ToList();
            if (items.Count == 0) {
                var empty = new StackPanel { Margin = new Thickness(16,16,16,16) };
                empty.Children.Add(UI.Text("No captures yet",15,UI.White,true));
                var sub = UI.Text("Your screenshots and recordings will appear here.",13,UI.Muted);
                sub.Margin = new Thickness(0,4,0,0); sub.TextWrapping = TextWrapping.Wrap; empty.Children.Add(sub);
                history.Children.Add(UI.Box(empty,UI.Panel,8,new Thickness(0))); return;
            }
            foreach (var item in items) {
                var row = new DockPanel();
                var thumb = new Image { Width = 60, Height = 34, Stretch = Stretch.Uniform };
                try { thumb.Source = item.Image(100); } catch (Exception) { /* A capture may have been moved in Explorer. */ }
                UI.Dock(row,UI.Box(thumb,UI.Ink,3,new Thickness(1)),Dock.Left);
                var type = UI.Text(item.Video ? "MP4" : "PNG",11,UI.Muted,true); UI.Dock(row,type,Dock.Right);
                var labels = new StackPanel { Margin = new Thickness(12,0,8,0) };
                labels.Children.Add(UI.Text(item.Video ? "Screen recording" : "Screenshot",14,UI.White,true));
                labels.Children.Add(UI.Text(File.GetCreationTime(item.Path).ToString("MMM d  ·  h:mm:ss tt"),12,UI.Muted));
                row.Children.Add(labels);
                var button = UI.Button("",() => app.Open(item));
                button.Content = row; button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.Margin = new Thickness(0,0,0,5); button.Background = UI.Panel;
                button.ContextMenu = app.Menu(item); history.Children.Add(button);
            }
        }
    }
}
