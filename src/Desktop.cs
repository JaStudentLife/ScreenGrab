using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenGrab {
    internal static class Desktop {
        public static Bitmap Grab(Rectangle area) {
            var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
            try { using (var g = Graphics.FromImage(bitmap)) Fill(g, area); return bitmap; }
            catch { bitmap.Dispose(); throw; }
        }
        public static void Fill(Graphics target, Rectangle area) {
            target.CopyFromScreen(area.Location, Point.Empty, area.Size, CopyPixelOperation.SourceCopy);
        }
        public static Rectangle Between(Point a, Point b) {
            return Rectangle.FromLTRB(Math.Min(a.X,b.X), Math.Min(a.Y,b.Y), Math.Max(a.X,b.X), Math.Max(a.Y,b.Y));
        }
        [StructLayout(LayoutKind.Sequential)] struct CursorInfo { public int size, flags; public IntPtr cursor; public Point position; }
        [StructLayout(LayoutKind.Sequential)] struct IconInfo { public int icon, xHot, yHot; public IntPtr mask, color; }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr cursor, out IconInfo info);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        public static void DrawCursor(Graphics graphics, Rectangle area) {
            var cursor = new CursorInfo { size = Marshal.SizeOf(typeof(CursorInfo)) };
            IconInfo icon;
            if (!GetCursorInfo(ref cursor) || (cursor.flags & 1) == 0 || !GetIconInfo(cursor.cursor, out icon)) return;
            try {
                IntPtr dc = graphics.GetHdc();
                try { DrawIconEx(dc, cursor.position.X-area.X-icon.xHot, cursor.position.Y-area.Y-icon.yHot,
                    cursor.cursor, 0, 0, 0, IntPtr.Zero, 3); }
                finally { graphics.ReleaseHdc(dc); }
            } finally { if (icon.color != IntPtr.Zero) DeleteObject(icon.color); if (icon.mask != IntPtr.Zero) DeleteObject(icon.mask); }
        }
    }

    internal sealed class Selector : Form {
        readonly Bitmap desktop;
        readonly bool video;
        Point anchor, pointer;
        bool dragging;
        public Rectangle Selection { get; private set; }
        public Selector(Bitmap desktop, Rectangle bounds, bool video) {
            this.desktop = desktop; this.video = video;
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; Bounds = bounds; TopMost = true; ShowInTaskbar = false;
            Cursor = Cursors.Cross; DoubleBuffered = true; KeyPreview = true;
            Text = video ? "Select recording area" : "Select screenshot area";
            Shown += delegate { Bounds = bounds; Activate(); pointer = PointToClient(Cursor.Position); Invalidate(); };
        }
        protected override void OnKeyDown(KeyEventArgs e) {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            else base.OnKeyDown(e);
        }
        protected override void OnMouseDown(MouseEventArgs e) {
            if (e.Button == MouseButtons.Right) { DialogResult = DialogResult.Cancel; Close(); return; }
            if (e.Button != MouseButtons.Left) return;
            anchor = pointer = e.Location; dragging = true; Capture = true; Invalidate();
        }
        Point Clamp(Point p) { return new Point(Math.Max(0,Math.Min(desktop.Width,p.X)),Math.Max(0,Math.Min(desktop.Height,p.Y))); }
        protected override void OnMouseMove(MouseEventArgs e) { pointer = Clamp(e.Location); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) {
            if (e.Button != MouseButtons.Left || !dragging) return;
            pointer = Clamp(e.Location); Selection = Desktop.Between(anchor, pointer); dragging = false; Capture = false;
            int minimum = video ? 16 : 2;
            if (Selection.Width < minimum || Selection.Height < minimum) { Invalidate(); return; }
            DialogResult = DialogResult.OK; Close();
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.DrawImageUnscaled(desktop, 0, 0);
            var rect = Desktop.Between(anchor, pointer);
            using (var shade = new SolidBrush(Color.FromArgb(112,10,17,13))) g.FillRectangle(shade, ClientRectangle);
            if (dragging && rect.Width > 0 && rect.Height > 0) {
                g.DrawImage(desktop, rect, rect, GraphicsUnit.Pixel);
                using (var pen = new Pen(Color.FromArgb(181,240,181), 2)) g.DrawRectangle(pen, rect);
            }
            string text = dragging ? rect.Width + " × " + rect.Height + " px" : "Drag to select " + (video ? "a recording area" : "an area") + "     ·     Esc to cancel";
            using (var font = new Font("Segoe UI", 11, FontStyle.Bold)) {
                Size size = TextRenderer.MeasureText(text, font);
                var label = new Rectangle(Math.Max(0, Math.Min(ClientSize.Width - size.Width - 24, pointer.X + 18)),
                    Math.Max(0, Math.Min(ClientSize.Height - size.Height - 14, pointer.Y + 22)), size.Width+20, size.Height+10);
                using (var back = new SolidBrush(Color.FromArgb(28,36,30))) g.FillRectangle(back, label);
                TextRenderer.DrawText(g,text,font,label, Color.White,TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }
}
