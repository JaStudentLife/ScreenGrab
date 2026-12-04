using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace ScreenGrab {
    internal static class UI {
        public static readonly Brush Ink = Paint("#181D1B"), Panel = Paint("#222925"), Edge = Paint("#414A44"),
            White = Paint("#F1F4EE"), Muted = Paint("#AFBAB1"), Mint = Paint("#B5F0B5"), Deep = Paint("#17271B"),
            Rose = Paint("#FFABA0");
        public static Brush Paint(string color) {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(color);
            brush.Freeze();
            return brush;
        }
        public static void LoadTheme(Application app) {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
        }
        public static System.Drawing.Icon AppIcon() {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ScreenGrab.ico"))
            using (var icon = new System.Drawing.Icon(stream, 32, 32)) return (System.Drawing.Icon)icon.Clone();
        }
        public static TextBlock Text(string value, double size, Brush color, bool bold = false) {
            return new TextBlock { Text = value, FontSize = size, Foreground = color,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        }
        public static Button Button(string label, Action action, string tip = null) {
            var b = new Button { Content = label, ToolTip = tip, VerticalContentAlignment = VerticalAlignment.Center };
            if (action != null) b.Click += delegate { action(); };
            return b;
        }
        public static void Accent(Button b) { b.Background = Mint; b.Foreground = Deep; b.BorderBrush = Mint; }
        public static void Selected(Button b, bool selected) {
            b.Background = selected ? Paint("#324438") : Panel;
            b.Foreground = selected ? Mint : White;
            b.BorderBrush = selected ? Mint : Edge;
        }
        public static StackPanel Row() { return new StackPanel { Orientation = Orientation.Horizontal }; }
        public static void Dock(DockPanel parent, UIElement child, Dock dock) {
            DockPanel.SetDock(child, dock); parent.Children.Add(child);
        }
        public static Border Box(UIElement child, Brush color, double radius, Thickness pad) {
            return new Border { Child = child, Background = color, CornerRadius = new CornerRadius(radius), Padding = pad };
        }
        public static MenuItem Item(string title, Action run) {
            var item = new MenuItem { Header = title, Padding = new Thickness(10,5,16,5) };
            item.Click += delegate { run(); };
            return item;
        }
        public static void Error(string message) { MessageBox.Show(message, "ScreenGrab", MessageBoxButton.OK, MessageBoxImage.Warning); }
        public static void Try(Action action) {
            try { action(); } catch (Exception ex) { Error(ex.Message); }
        }
        public static void Brand(Window window) {
            using (var icon = AppIcon()) {
                var image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze(); window.Icon = image;
            }
            window.Background = Ink; window.Foreground = White; window.FontFamily = new FontFamily("Segoe UI");
            window.UseLayoutRounding = true;
            window.SourceInitialized += delegate {
                int dark = 1;
                DwmSetWindowAttribute(new WindowInteropHelper(window).Handle,20,ref dark,sizeof(int));
            };
        }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        public static bool Exclude(Window window) {
            return SetWindowDisplayAffinity(new WindowInteropHelper(window).Handle, 0x11);
        }
        // Use physical screen coordinates to land on the correct monitor at mixed DPI.
        public static void Corner(Window window, Forms.Screen screen, bool top) {
            var handle = new WindowInteropHelper(window).Handle;
            var area = screen.WorkingArea;
            SetWindowPos(handle, IntPtr.Zero, area.Left, area.Top, 0, 0, 0x15);
            double scale = GetDpiForWindow(handle) / 96.0;
            int w = (int)Math.Ceiling(window.Width * scale), h = (int)Math.Ceiling(window.Height * scale);
            int gap = (int)(18 * scale);
            SetWindowPos(handle, IntPtr.Zero, area.Right - w - gap, top ? area.Top + gap : area.Bottom - h - gap, w, h, 0x14);
        }
    }
}
