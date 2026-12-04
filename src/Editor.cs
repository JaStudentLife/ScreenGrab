using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace ScreenGrab {
    internal sealed class Editor : Window {
        readonly Controller app;
        readonly Capture item;
        readonly Canvas canvas = new Canvas { ClipToBounds = true, Cursor = Cursors.Cross };
        readonly Stack<UIElement> redo = new Stack<UIElement>();
        readonly Dictionary<string, Button> tools = new Dictionary<string, Button>();
        readonly List<Button> swatches = new List<Button>();
        readonly DockPanel root = new DockPanel();
        Button undoButton, redoButton, playButton;
        MediaElement player;
        bool playing, discard, dirty;
        UIElement active;
        Point start;
        string tool = "Pen";
        Brush color = UI.Paint("#FF625B");
        double stroke = 4;
        public Editor(Controller app, Capture item) {
            this.item = item; this.app = app;
            Title = (item.Video ? "Recording" : "Markup") + " — ScreenGrab"; Width = 1000; Height = 690;
            MinWidth = 520; MinHeight = 380; WindowStartupLocation = WindowStartupLocation.CenterScreen; UI.Brand(this); Content = root;
            var header = new DockPanel { Margin = new Thickness(18,10,16,10) };
            var done = UI.Button("Done", () => UI.Try(() => { Save(); Close(); }));
            UI.Accent(done); UI.Dock(header,done,Dock.Right);
            var title = new StackPanel(); title.Children.Add(UI.Text(item.Video ? "Screen recording" : "Markup",19,UI.White,true));
            title.Children.Add(UI.Text(File.GetCreationTime(item.Path).ToString("MMMM d, yyyy  ·  h:mm:ss tt"),12,UI.Muted));
            header.Children.Add(title); UI.Dock(root,header,Dock.Top);
            if (item.Video) BuildPlayer(); else BuildCanvas();
            Closing += OnClosing;
            Closed += delegate { ReleasePlayer(); };
            PreviewKeyDown += OnKey;
        }
        void Footer(string info) {
            var bar = new DockPanel { Margin = new Thickness(14,10,14,10) };
            var delete = UI.Button("Delete",() => app.Delete(item)); delete.Foreground = UI.Rose; UI.Dock(bar,delete,Dock.Right);
            var saveAs = UI.Button("Save as…",() => UI.Try(() => app.Export(item, item.Video ? null : (Func<BitmapSource>)Flatten)));
            saveAs.Margin = new Thickness(0,0,6,0); UI.Dock(bar,saveAs,Dock.Right);
            var copy = UI.Button("Copy",() => UI.Try(Copy)); copy.Margin = new Thickness(0,0,6,0); UI.Dock(bar,copy,Dock.Right);
            bar.Children.Add(UI.Text(info,12,UI.Muted)); UI.Dock(root,bar,Dock.Bottom);
        }
        void BuildPlayer() {
            Footer("MP4  ·  Screen recording");
            player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Stretch = Stretch.Uniform };
            playButton = UI.Button("Pause",TogglePlay); playButton.Margin = new Thickness(14,2,14,3);
            UI.Dock(root,playButton,Dock.Bottom);
            player.MediaEnded += delegate { player.Position = TimeSpan.Zero; player.Pause(); playing = false; playButton.Content = "Play"; };
            player.MediaFailed += delegate(object s, ExceptionRoutedEventArgs e) { UI.Error("Windows could not play this recording. " + e.ErrorException.Message); };
            root.Children.Add(UI.Box(player,Brushes.Black,0,new Thickness(0))); ResumePlayer();
        }
        void ResumePlayer() {
            if (player == null) return;
            player.Source = new Uri(item.Path); player.Play(); playing = true; playButton.Content = "Pause";
        }
        void TogglePlay() {
            if (playing) player.Pause(); else player.Play();
            playing = !playing; playButton.Content = playing ? "Pause" : "Play";
        }
        public void ReleasePlayer() { if (player != null) { player.Close(); player.Source = null; } }
        public void RestorePlayer() { if (item.Video) ResumePlayer(); }
        public void Deleted() { discard = true; Close(); }
        public void Copy() { if (item.Video) app.Files.Copy(item); else Files.CopyImage(Flatten()); }
        void BuildCanvas() {
            var original = item.Image(); canvas.Width = original.PixelWidth; canvas.Height = original.PixelHeight;
            canvas.Background = new ImageBrush(original) { Stretch = Stretch.Fill };
            Footer(original.PixelWidth + " × " + original.PixelHeight + " px");
            var bar = new WrapPanel { Margin = new Thickness(12,0,12,4) };
            foreach (string name in new[] { "Pen", "Highlight", "Arrow", "Rectangle", "Ellipse", "Text" }) {
                string selected = name;
                var b = UI.Button(name, () => SelectTool(selected));
                b.Margin = new Thickness(2,2,2,2); tools[name] = b; bar.Children.Add(b);
            }
            undoButton = UI.Button("Undo",Undo,"Ctrl + Z"); redoButton = UI.Button("Redo",Redo,"Ctrl + Y");
            undoButton.Margin = new Thickness(10,2,2,2); redoButton.Margin = new Thickness(2); bar.Children.Add(undoButton); bar.Children.Add(redoButton);
            UI.Dock(root,bar,Dock.Top);
            var settings = UI.Row(); settings.Margin = new Thickness(15,1,15,8);
            var colors = new[] { "#FF625B", "#FFD650", "#80E49A", "#67BCFF", "#FFFFFF", "#171917" };
            var names = new[] { "Coral", "Yellow", "Green", "Blue", "White", "Black" };
            for (int j = 0; j < colors.Length; j++) {
                var fill = UI.Paint(colors[j]);
                var button = UI.Button("",null,names[j]); button.Width = 25; button.Height = 25; button.Padding = new Thickness(3);
                button.Margin = new Thickness(0,0,4,0); button.Content = new Ellipse { Fill = fill, Width = 15, Height = 15 };
                System.Windows.Automation.AutomationProperties.SetName(button,names[j]);
                button.Click += delegate { color = fill; foreach (var b in swatches) b.BorderBrush = UI.Edge; button.BorderBrush = UI.Mint; };
                swatches.Add(button); settings.Children.Add(button);
            }
            swatches[0].BorderBrush = UI.Mint;
            var widthLabel = UI.Text("Width",12,UI.Muted); widthLabel.Margin = new Thickness(11,0,7,0); settings.Children.Add(widthLabel);
            var widths = new ComboBox { ItemsSource = new[] { 2, 4, 8, 12 }, SelectedItem = 4, Width = 51 };
            widths.SelectionChanged += delegate { stroke = (int)widths.SelectedItem; }; settings.Children.Add(widths);
            UI.Dock(root,settings,Dock.Top);
            var view = new Viewbox { Child = canvas, Stretch = Stretch.Uniform, Margin = new Thickness(14) };
            root.Children.Add(UI.Box(view,UI.Paint("#0F1310"),0,new Thickness(0)));
            SelectTool("Pen"); UpdateHistory();
            canvas.MouseLeftButtonDown += Down;
            canvas.MouseMove += Move;
            canvas.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) {
                if (active != null) { UpdateShape(Clamp(e.GetPosition(canvas))); FinishStroke(); }
            };
            canvas.LostMouseCapture += delegate { if (active != null) FinishStroke(); };
        }
        void SelectTool(string value) {
            tool = value; foreach (var kv in tools) UI.Selected(kv.Value,kv.Key == value);
        }
        Point Clamp(Point point) { return new Point(Math.Max(0,Math.Min(canvas.Width,point.X)),Math.Max(0,Math.Min(canvas.Height,point.Y))); }
        void Down(object sender, MouseButtonEventArgs e) {
            start = Clamp(e.GetPosition(canvas));
            if (tool == "Text") {
                string value = AskText();
                if (String.IsNullOrWhiteSpace(value)) return;
                var label = UI.Text(value,Math.Max(18,stroke*6),color,true);
                Canvas.SetLeft(label,start.X); Canvas.SetTop(label,start.Y); canvas.Children.Add(label);
                Changed(); return;
            }
            Shape shape;
            if (tool == "Pen" || tool == "Highlight") {
                var line = new Polyline { StrokeLineJoin = PenLineJoin.Round };
                line.Points.Add(start); line.Points.Add(new Point(start.X+.01,start.Y+.01)); shape = line;
            } else if (tool == "Arrow") shape = new System.Windows.Shapes.Path();
            else shape = tool == "Ellipse" ? (Shape)new Ellipse() : new Rectangle();
            shape.Stroke = color; shape.StrokeThickness = tool == "Highlight" ? stroke*4 : stroke;
            shape.Opacity = tool == "Highlight" ? .45 : 1;
            shape.StrokeStartLineCap = shape.StrokeEndLineCap = PenLineCap.Round;
            active = shape; canvas.Children.Add(active); canvas.CaptureMouse(); UpdateShape(start); e.Handled = true;
        }
        void Move(object sender, MouseEventArgs e) {
            if (active != null && e.LeftButton == MouseButtonState.Pressed) UpdateShape(Clamp(e.GetPosition(canvas)));
        }
        void UpdateShape(Point end) {
            var freehand = active as Polyline;
            if (freehand != null) { freehand.Points.Add(end); return; }
            var arrow = active as System.Windows.Shapes.Path;
            if (arrow != null) {
                double angle = Math.Atan2(end.Y-start.Y,end.X-start.X);
                double head = Math.Min((end-start).Length*.45, Math.Max(12,stroke*4));
                var geometry = new StreamGeometry();
                using (var ctx = geometry.Open()) {
                    ctx.BeginFigure(start,false,false); ctx.LineTo(end,true,false);
                    ctx.LineTo(new Point(end.X-head*Math.Cos(angle-.53),end.Y-head*Math.Sin(angle-.53)),true,false);
                    ctx.BeginFigure(end,false,false); ctx.LineTo(new Point(end.X-head*Math.Cos(angle+.53),end.Y-head*Math.Sin(angle+.53)),true,false);
                }
                geometry.Freeze(); arrow.Data = geometry; return;
            }
            var shape = (Shape)active;
            Canvas.SetLeft(shape,Math.Min(start.X,end.X)); Canvas.SetTop(shape,Math.Min(start.Y,end.Y));
            shape.Width = Math.Abs(start.X-end.X); shape.Height = Math.Abs(start.Y-end.Y);
        }
        void FinishStroke() { active = null; canvas.ReleaseMouseCapture(); Changed(); }
        void Changed() { redo.Clear(); dirty = true; UpdateHistory(); }
        void UpdateHistory() {
            undoButton.IsEnabled = canvas.Children.Count > 0; redoButton.IsEnabled = redo.Count > 0;
        }
        void Undo() {
            if (active != null || canvas.Children.Count == 0) return;
            int last = canvas.Children.Count-1; redo.Push(canvas.Children[last]); canvas.Children.RemoveAt(last);
            dirty = canvas.Children.Count > 0; UpdateHistory();
        }
        void Redo() { if (active == null && redo.Count > 0) { canvas.Children.Add(redo.Pop()); dirty = true; UpdateHistory(); } }
        string AskText() {
            var dialog = new Window { Owner = this, Title = "Add text", Width = 370, SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            UI.Brand(dialog);
            var box = new TextBox { FontSize = 16, Padding = new Thickness(6), Margin = new Thickness(0,8,0,10) };
            var panel = new StackPanel { Margin = new Thickness(16) };
            panel.Children.Add(UI.Text("Annotation text",14,UI.White,true)); panel.Children.Add(box);
            var add = UI.Button("Add text",() => { dialog.DialogResult = true; }); add.IsDefault = true; UI.Accent(add); panel.Children.Add(add);
            dialog.Content = panel; dialog.Loaded += delegate { box.Focus(); };
            dialog.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) dialog.DialogResult = false; };
            return dialog.ShowDialog() == true ? box.Text : null;
        }
        internal BitmapSource Flatten() {
            // Paint the image in native pixels, independently of the window's fit-to-view scale.
            canvas.UpdateLayout();
            var size = new Size(canvas.Width,canvas.Height);
            canvas.Measure(size); canvas.Arrange(new Rect(size)); canvas.UpdateLayout();
            var result = new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);
            result.Render(canvas); result.Freeze(); return result;
        }
        void Save() {
            if (!dirty || item.Video) return;
            var image = Flatten(); Files.SavePng(image,item.Path);
            canvas.Background = new ImageBrush(image) { Stretch = Stretch.Fill };
            canvas.Children.Clear(); redo.Clear(); dirty = false; UpdateHistory(); app.Refresh();
        }
        void OnClosing(object sender, CancelEventArgs e) {
            if (!dirty || discard) return;
            var answer = MessageBox.Show(this,"Save your markup before closing?","ScreenGrab",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel) e.Cancel = true;
            if (answer == MessageBoxResult.Yes) {
                try { Save(); } catch (Exception ex) { e.Cancel = true; UI.Error(ex.Message); }
            }
        }
        void OnKey(object sender, KeyEventArgs e) {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (ctrl && e.Key == Key.C) UI.Try(Copy);
            else if (ctrl && e.Key == Key.S) UI.Try(Save);
            else if (!item.Video && ctrl && e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) Undo();
            else if (!item.Video && ctrl && (e.Key == Key.Y || e.Key == Key.Z)) Redo();
            else if (e.Key == Key.Delete) app.Delete(item);
            else if (e.Key == Key.Escape) Close();
            else return;
            e.Handled = true;
        }
    }
}
