using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace ScreenGrab {
    internal static class Video {
        const string Dll = "ScreenGrab.Video.dll";
        [DllImport(Dll, CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int VideoOpen(string file, int width, int height, int fps, out IntPtr encoder);
        [DllImport(Dll)] static extern int VideoWrite(IntPtr encoder, IntPtr pixels, int stride, long time, long duration);
        [DllImport(Dll)] static extern int VideoClose(IntPtr encoder);
        public const int Fps = 24;
        public static Size OutputSize(Size source) {
            double scale = Math.Min(1, Math.Min(1920.0/Math.Max(source.Width,source.Height), 1080.0/Math.Min(source.Width,source.Height)));
            return new Size(Math.Max(16, ((int)(source.Width*scale)/2)*2), Math.Max(16, ((int)(source.Height*scale)/2)*2));
        }
        public static IntPtr Open(string path, Size size) {
            IntPtr result; Marshal.ThrowExceptionForHR(VideoOpen(path,size.Width,size.Height,Fps,out result)); return result;
        }
        public static void Write(IntPtr encoder, Bitmap frame, long stamp, long duration) {
            var data = frame.LockBits(new Rectangle(Point.Empty,frame.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try { Marshal.ThrowExceptionForHR(VideoWrite(encoder,data.Scan0,data.Stride,stamp,duration)); }
            finally { frame.UnlockBits(data); }
        }
        public static void Close(IntPtr encoder) { Marshal.ThrowExceptionForHR(VideoClose(encoder)); }
    }

    internal sealed class Recording : IDisposable {
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly Stopwatch timer = new Stopwatch();
        public readonly Task Completion;
        public TimeSpan Elapsed { get { return timer.Elapsed; } }
        public Recording(Capture item, Rectangle area) {
            Completion = Task.Factory.StartNew(() => Run(item, area), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        public void Stop() { stop.Set(); }
        public void Dispose() { stop.Dispose(); }
        void Run(Capture item, Rectangle area) {
            string partial = Path.Combine(Path.GetDirectoryName(item.Path), "." + Path.GetFileName(item.Path));
            try {
                Size size = Video.OutputSize(area.Size);
                using (var source = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb))
                using (var scaled = size == source.Size ? null : new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb))
                using (var screen = Graphics.FromImage(source))
                using (var resize = scaled == null ? null : Graphics.FromImage(scaled)) {
                    if (resize != null) resize.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    IntPtr encoder = Video.Open(partial,size);
                    try {
                        long stamp = 0, interval = TimeSpan.TicksPerSecond/Video.Fps;
                        timer.Start();
                        for (;;) {
                            Desktop.Fill(screen,area); Desktop.DrawCursor(screen,area);
                            if (resize != null) resize.DrawImage(source, new Rectangle(Point.Empty,size));
                            Bitmap frame = scaled ?? source;
                            if (stamp == 0) frame.Save(item.Poster,ImageFormat.Png);
                            long delay = stamp + interval - timer.Elapsed.Ticks;
                            bool ended = stop.WaitOne((int)Math.Max(0,delay/TimeSpan.TicksPerMillisecond));
                            long next = Math.Max(timer.Elapsed.Ticks, stamp + 1);
                            Video.Write(encoder, frame, stamp, Math.Max(ended && stamp == 0 ? interval : 1,next - stamp));
                            if (ended) break;
                            stamp = next;
                        }
                    } finally { timer.Stop(); Video.Close(encoder); }
                }
                File.Move(partial,item.Path);
            } catch { Files.QuietDelete(partial); Files.QuietDelete(item.Poster); throw; }
        }
    }
}
