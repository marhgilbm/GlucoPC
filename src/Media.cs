// Background images and alarm sounds the user picks (GW-11, B11, B13, B16).
// A picked file is read once, checked (size, real type, picture dimensions), and the checked bytes are saved in
// GlucoWin's own folder under a new random name: later changes to the original file, or a link put in its place,
// never reach GlucoWin. Only files on this PC are used: a network address (\\server\share) is never opened, so
// Windows never connects to another computer, or sends it the user's sign-in, just to show a picture or play a sound.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace GlucoPC
{
    static class Media
    {
        internal const long MaxImageBytes = 20L * 1024 * 1024, MaxSoundBytes = 10L * 1024 * 1024;
        internal const int MaxSide = 10000, MaxFrames = 300;
        internal const long MaxPixels = 40L * 1000 * 1000;
        public const string ImageFolder = "fondos", SoundFolder = "sonidos";

        // ---------- paths ----------

        /// <summary>An absolute path on a drive of this PC ("C:\..."), with nothing that could change its meaning: no
        /// network or device path, no quotes, no alternate data stream.</summary>
        public static bool IsLocalPath(string p)
        {
            if (string.IsNullOrWhiteSpace(p) || p.Length < 4 || p.Length > 260) return false;
            if (!char.IsLetter(p[0]) || p[1] != ':' || (p[2] != '\\' && p[2] != '/')) return false;
            if (p.IndexOf(':', 2) >= 0 || p.IndexOfAny(new[] { '"', '\0', '\r', '\n', '*', '?', '<', '>', '|' }) >= 0) return false;
            if (p.Contains("..")) return false;
            // a drive letter mapped to a network share is a network path too
            try { if (new DriveInfo(p.Substring(0, 1)).DriveType == DriveType.Network) return false; } catch { return false; }
            try { return string.Equals(Path.GetFullPath(p).TrimEnd('\\'), p.Replace('/', '\\').TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>One of GlucoWin's own media folders (created if missing), never a link (R-07).</summary>
        static string OwnFolder(string name)
        {
            string dir = Path.Combine(Paths.Dir, name);
            if (Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(I18n.T("La carpeta de GlucoWin no es segura (es un enlace)."));
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>A file GlucoWin saved in one of its media folders (so it may delete it when it is replaced).</summary>
        public static bool IsOwned(string path, string folder)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                string dir = Path.Combine(Paths.Dir, folder);
                return string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>Deletes a picture or sound GlucoWin saved earlier and no longer uses. Files elsewhere are never touched.</summary>
        public static void DeleteOwned(string path, string folder)
        {
            try
            {
                if (!IsOwned(path, folder) || !File.Exists(path)) return;
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return;
                File.Delete(path);
            }
            catch (Exception ex) { Log.E("Media: no se pudo borrar un archivo anterior (" + ex.GetType().Name + ")"); }
        }

        /// <summary>Reads a whole local file once, refusing anything over max bytes.</summary>
        static byte[] ReadLocal(string path, long max)
        {
            if (!IsLocalPath(path)) throw new IOException(I18n.T("Solo se pueden usar archivos de este PC (no de una carpeta de red)."));
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (fs.Length > max) throw new IOException(I18n.T("El archivo es demasiado grande."));
                var b = new byte[fs.Length];
                int off = 0, n;
                while (off < b.Length && (n = fs.Read(b, off, b.Length - off)) > 0) off += n;
                if (off != b.Length || fs.ReadByte() != -1) throw new IOException(I18n.T("El archivo cambió mientras se leía."));
                return b;
            }
        }

        /// <summary>Writes checked bytes into a GlucoWin media folder under a new random name (never an existing file).</summary>
        static string SaveOwned(string folder, string ext, byte[] data)
        {
            string dir = OwnFolder(folder);
            string dest = Path.Combine(dir, Guid.NewGuid().ToString("N") + ext);
            using (var fs = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(data, 0, data.Length);
                fs.Flush(true);
            }
            return dest;
        }

        // ---------- images ----------

        /// <summary>What the bytes really are (not what the name says): ".png", ".jpg", ".gif", ".bmp", or null.</summary>
        internal static string ImageKind(byte[] b)
        {
            if (b == null || b.Length < 12) return null;
            if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A) return ".png";
            if (b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ".jpg";
            if (b[0] == 'G' && b[1] == 'I' && b[2] == 'F' && b[3] == '8' && (b[4] == '7' || b[4] == '9') && b[5] == 'a') return ".gif";
            if (b[0] == 'B' && b[1] == 'M') return ".bmp";
            return null;
        }

        /// <summary>Decodes checked image bytes into a picture of its own (the bytes are not kept). Refuses other kinds of
        /// file, and pictures too big to draw safely (dimensions, total pixels, animation frames).</summary>
        internal static Bitmap DecodeImage(byte[] b)
        {
            if (b == null || b.Length > MaxImageBytes) throw new IOException(I18n.T("El archivo es demasiado grande."));
            if (ImageKind(b) == null) throw new IOException(I18n.T("No es una imagen JPG, PNG, BMP o GIF."));
            using (var ms = new MemoryStream(b, false))
            using (var img = Image.FromStream(ms, false, true))
            {
                if (img.Width <= 0 || img.Height <= 0 || img.Width > MaxSide || img.Height > MaxSide || (long)img.Width * img.Height > MaxPixels)
                    throw new IOException(I18n.T("La imagen es demasiado grande (máximo {0} × {0} píxeles).", MaxSide));
                try
                {
                    if (img.FrameDimensionsList.Contains(FrameDimension.Time.Guid) && img.GetFrameCount(FrameDimension.Time) > MaxFrames)
                        throw new IOException(I18n.T("La imagen tiene demasiados fotogramas."));
                }
                catch (IOException) { throw; }
                catch { } // no frame information: a still picture
                return new Bitmap(img);
            }
        }

        /// <summary>Loads a picture for the background: only a local file, read once with a size limit, checked like an import.
        /// Null (and nothing opened) for a network path or anything that is not a picture.</summary>
        public static Bitmap LoadImage(string path)
        {
            if (string.IsNullOrEmpty(path) || !IsLocalPath(path) || !File.Exists(path)) return null;
            return DecodeImage(ReadLocal(path, MaxImageBytes));
        }

        /// <summary>Checks a picture the user chose and saves a copy of exactly the checked bytes in GlucoWin's folder.
        /// Returns the new file's path. Throws with a message for the user when the file cannot be used.</summary>
        public static string ImportImage(string source)
        {
            var b = ReadLocal(source, MaxImageBytes);
            using (DecodeImage(b)) { }
            return SaveOwned(ImageFolder, ImageKind(b), b);
        }

        // ---------- sounds ----------

        /// <summary>What the bytes really are: ".wav", ".mp3", ".wma", or null.</summary>
        internal static string SoundKind(byte[] b)
        {
            if (b == null || b.Length < 16) return null;
            if (b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'A' && b[10] == 'V' && b[11] == 'E') return ".wav";
            if (b[0] == 'I' && b[1] == 'D' && b[2] == '3') return ".mp3";
            if (b[0] == 0xFF && (b[1] & 0xE0) == 0xE0 && (b[1] & 0x06) != 0) return ".mp3"; // MPEG audio frame (layer set)
            byte[] asf = { 0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C };
            bool isAsf = true;
            for (int i = 0; i < 16; i++) if (b[i] != asf[i]) { isAsf = false; break; }
            return isAsf ? ".wma" : null;
        }

        /// <summary>Checks a sound the user chose and saves a copy of exactly the checked bytes in GlucoWin's folder.</summary>
        public static string ImportSound(string source)
        {
            var b = ReadLocal(source, MaxSoundBytes);
            string ext = SoundKind(b);
            if (ext == null) throw new IOException(I18n.T("No es un sonido WAV, MP3 o WMA."));
            return SaveOwned(SoundFolder, ext, b);
        }

        /// <summary>A sound path that may be handed to Windows' player: a local file, with a known kind of sound inside
        /// and no characters that could change the player command (GW-11). Otherwise the built-in tone is used.</summary>
        public static bool PlayableSound(string path)
        {
            try
            {
                if (!IsLocalPath(path) || !File.Exists(path)) return false;
                var fi = new FileInfo(path);
                if ((fi.Attributes & FileAttributes.ReparsePoint) != 0 || fi.Length > MaxSoundBytes || fi.Length < 16) return false;
                var head = new byte[16];
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    if (fs.Read(head, 0, 16) != 16) return false;
                return SoundKind(head) != null;
            }
            catch { return false; }
        }
    }
}
