using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace ScreenGrab {
    internal sealed class Capture {
        public readonly string Path;
        public Capture(string path) { Path = path; }
        public bool Video { get { return System.IO.Path.GetExtension(Path).Equals(".mp4", StringComparison.OrdinalIgnoreCase); } }
        public string Poster { get { return Video ? Path + ".poster" : Path; } }
        public string Name { get { return System.IO.Path.GetFileNameWithoutExtension(Path); } }
        public BitmapSource Image(int width = 0) { return Files.ReadImage(Poster, width); }
    }

    internal sealed class Files {
        public readonly string Library;
        readonly string transfers;
        public Files(string root) {
            Library = Directory.CreateDirectory(Path.Combine(root, "Captures")).FullName;
            transfers = Directory.CreateDirectory(Path.Combine(root, "Transfers")).FullName;
        }
        public Capture NewCapture(bool video) {
            string name = (video ? "Recording " : "Screenshot ") + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")
                + " " + Guid.NewGuid().ToString("N").Substring(0, 8);
            return new Capture(Path.Combine(Library, name + (video ? ".mp4" : ".png")));
        }
        public IEnumerable<Capture> Recent() {
            return Directory.EnumerateFiles(Library).Where(p =>
                (p.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
                && !Path.GetFileName(p).StartsWith(".")).OrderByDescending(File.GetCreationTimeUtc).Select(p => new Capture(p));
        }
        public static BitmapSource ReadImage(string path, int width = 0) {
            var bitmap = new BitmapImage();
            using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                if (width > 0) bitmap.DecodePixelWidth = width;
                bitmap.StreamSource = stream;
                bitmap.EndInit(); bitmap.Freeze();
            }
            return bitmap;
        }
        public static void SavePng(BitmapSource image, string destination) {
            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".part";
            try {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var stream = File.Create(temp)) encoder.Save(stream);
                Commit(temp, destination);
            } finally { QuietDelete(temp); }
        }
        public static void Commit(string temp, string destination) {
            if (File.Exists(destination)) File.Replace(temp, destination, null);
            else File.Move(temp, destination);
        }
        public static void SaveCopy(Capture item, string destination) {
            if (String.Equals(Path.GetFullPath(destination), Path.GetFullPath(item.Path), StringComparison.OrdinalIgnoreCase)) return;
            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".part";
            try { File.Copy(item.Path, temp); Commit(temp, destination); }
            finally { QuietDelete(temp); }
        }
        public static void QuietDelete(string path) {
            try { File.Delete(path); } catch (IOException) {} catch (UnauthorizedAccessException) {}
        }
        public static void Remove(Capture item) {
            File.Delete(item.Path);
            if (item.Video) QuietDelete(item.Poster);
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string newName, string existing, IntPtr reserved);
        public string Stage(Capture item) {
            string dir = Directory.CreateDirectory(Path.Combine(transfers, Guid.NewGuid().ToString("N"))).FullName;
            // A friendly export name also keeps dropping into the library from targeting
            // the original file that will be removed after a successful drop.
            string name = item.Name;
            int suffix = name.LastIndexOf(' ');
            if (suffix > 0 && name.Length - suffix == 9 && name.Skip(suffix + 1).All(Uri.IsHexDigit))
                name = name.Substring(0,suffix);
            string path = Path.Combine(dir,name + Path.GetExtension(item.Path));
            try {
                if (!CreateHardLink(path, item.Path, IntPtr.Zero)) File.Copy(item.Path, path);
                return path;
            } catch { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); throw; }
        }
        public void ClearTransfer(string path) {
            QuietDelete(path);
            try { Directory.Delete(Path.GetDirectoryName(path)); } catch (IOException) {} catch (UnauthorizedAccessException) {}
        }
        public void PruneTransfers() {
            // File-drop consumers can read after DoDragDrop returns. Keep accepted payloads
            // available for a day and keep any current clipboard payload for longer.
            StringCollection clipboard;
            try { clipboard = Clipboard.GetFileDropList(); } catch (ExternalException) { return; }
            try {
                foreach (string directory in Directory.GetDirectories(transfers)) {
                    Guid transferId;
                    if (!Guid.TryParseExact(Path.GetFileName(directory),"N",out transferId) ||
                        (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) continue;
                    if (Directory.GetCreationTimeUtc(directory) >= DateTime.UtcNow.AddDays(-1)) continue;
                    foreach (string path in Directory.GetFiles(directory)) {
                        if (!clipboard.Cast<string>().Contains(path, StringComparer.OrdinalIgnoreCase)) ClearTransfer(path);
                    }
                    if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
                }
            } catch (IOException) {} catch (UnauthorizedAccessException) {}
        }
        public void Copy(Capture item) {
            if (!item.Video) { CopyImage(item.Image()); return; }
            string path = Stage(item);
            try {
                var data = new DataObject();
                data.SetFileDropList(new StringCollection { path });
                Clipboard.SetDataObject(data, true);
            } catch { ClearTransfer(path); throw; }
        }
        public static void CopyImage(BitmapSource image) {
            var data = new DataObject();
            data.SetImage(image);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
            using (var stream = new MemoryStream()) {
                png.Save(stream); stream.Position = 0; data.SetData("PNG", stream);
                Clipboard.SetDataObject(data, true);
            }
        }
    }
}
