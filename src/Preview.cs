using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Collections.Specialized;
using Forms = System.Windows.Forms;

namespace ScreenGrab {
    internal sealed class Preview : Window {
        readonly Capture item;
        Point down; bool armed;
        public Capture Item { get { return item; } }
        public Preview(Controller app, Capture item, Forms.Screen monitor) {
            this.item = item;
            Title = item.Video ? "Recording preview" : "Screenshot preview";
            Width = 268; Height = 194; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; UI.Brand(this);
            var panel = new DockPanel();
            var footer = new DockPanel { Margin = new Thickness(11,7,8,7) };
            var menu = UI.Button("•••", null, "Capture actions"); menu.Padding = new Thickness(6,2,6,3);
            menu.Click += delegate { ContextMenu.PlacementTarget = menu; ContextMenu.IsOpen = true; };
            UI.Dock(footer,menu,Dock.Right);
            var label = new StackPanel();
            label.Children.Add(UI.Text(item.Video ? "Recording" : "Screenshot",13,UI.White,true));
            label.Children.Add(UI.Text(item.Video ? "Click to play  ·  Drag to share" : "Click to mark up  ·  Drag to share",11,UI.Muted));
            footer.Children.Add(label); UI.Dock(panel,footer,Dock.Bottom);
            var img = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(5) };
            try { img.Source = item.Image(530); } catch (System.IO.IOException) {}
            var face = new Border { Background = UI.Paint("#101411"), Child = img, Cursor = Cursors.Hand };
            panel.Children.Add(face);
            Content = new Border { Child = panel, BorderBrush = UI.Paint("#798A7D"), BorderThickness = new Thickness(1) };
            ContextMenu = app.Menu(item);
            panel.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                down = e.GetPosition(panel); armed = true; panel.CaptureMouse(); e.Handled = true;
            };
            panel.MouseMove += delegate(object sender, MouseEventArgs e) {
                if (!armed || e.LeftButton != MouseButtonState.Pressed) return;
                var p = e.GetPosition(panel);
                if (Math.Abs(p.X-down.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(p.Y-down.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                armed = false; panel.ReleaseMouseCapture(); UI.Try(() => app.Drag(this,item));
            };
            panel.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (!armed) return; armed = false; panel.ReleaseMouseCapture();
                var p = e.GetPosition(panel);
                if (new Rect(panel.RenderSize).Contains(p)) app.Open(item);
            };
            panel.LostMouseCapture += delegate { armed = false; };
            Loaded += delegate { UI.Corner(this,monitor,false); };
            KeyDown += delegate(object sender,KeyEventArgs e) {
                if (e.Key == Key.Escape) Hide();
                else if (e.Key == Key.Enter) app.Open(item);
                else if (e.Key == Key.Delete) app.Delete(item);
            };
        }
    }

    internal sealed class RecordingBar : Window {
        readonly DispatcherTimer ticker = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        public RecordingBar(Recording session, Action stop, Forms.Screen monitor) {
            Title = "ScreenGrab recording"; Width = 222; Height = 51; WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; UI.Brand(this);
            var row = new DockPanel { Margin = new Thickness(10,6,8,6) };
            var button = UI.Button("■  Stop", null, "Stop recording (Ctrl + Shift + 6)");
            button.Click += delegate { button.IsEnabled = false; stop(); };
            button.Background = UI.Paint("#593631"); button.Foreground = UI.Rose; UI.Dock(row,button,Dock.Right);
            var dot = UI.Text("●",14,UI.Rose); dot.Margin = new Thickness(0,0,8,0); UI.Dock(row,dot,Dock.Left);
            var timer = UI.Text("Starting…",15,UI.White,true); row.Children.Add(timer);
            Content = new Border { Child = row, BorderBrush = UI.Edge, BorderThickness = new Thickness(1) };
            SourceInitialized += delegate { UI.Exclude(this); };
            Loaded += delegate { UI.Corner(this,monitor,true); ticker.Start(); };
            ticker.Tick += delegate { timer.Text = session.Elapsed.ToString(session.Elapsed.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss"); };
            Closed += delegate { ticker.Stop(); stop(); };
        }
    }
}
