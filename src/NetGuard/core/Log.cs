// ---------------------------------------------------------------------------
// NetGuard - Log.cs  (Stage 15)
// Tiny thread-safe rolling logger. File lives in %APPDATA%\NetGuard\NetGuard.log
// and is trimmed to ~64 KB so it can never grow out of control.
// ---------------------------------------------------------------------------

using System;
using System.IO;
using System.Text;

namespace NetGuard.Core
{
    public static class Log
    {
        private static readonly object Gate = new object();
        private static string _dir;

        private static string Dir()
        {
            if (_dir == null)
            {
                try
                {
                    string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    _dir = Path.Combine(baseDir, "NetGuard");
                    if (!Directory.Exists(_dir)) Directory.CreateDirectory(_dir);
                }
                catch (Exception)
                {
                    _dir = Path.GetTempPath();
                }
            }
            return _dir;
        }

        public static string LogFilePath
        {
            get { return Path.Combine(Dir(), "NetGuard.log"); }
        }

        public static void Info(string msg)  { Write("INFO ", msg); }
        public static void Warn(string msg)  { Write("WARN ", msg); }
        public static void Error(string msg) { Write("ERROR", msg); }

        public static void Error(string msg, Exception ex)
        {
            if (ex == null) { Error(msg); return; }
            Write("ERROR", msg + " :: " + ex.GetType().Name + ": " + ex.Message);
            Write("ERROR", "   at " + ex.StackTrace);
        }

        private static void Write(string level, string msg)
        {
            try
            {
                lock (Gate)
                {
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + level + "] " +
                                  (msg == null ? "" : msg.Replace("\r", " ").Replace("\n", " | ")) + Environment.NewLine;
                    File.AppendAllText(LogFilePath, line, Encoding.UTF8);
                    Trim();
                }
            }
            catch (Exception)
            {
                // Logging must never crash the app.
            }
        }

        private static void Trim()
        {
            try
            {
                FileInfo fi = new FileInfo(LogFilePath);
                const long max = 64 * 1024;
                if (fi.Exists && fi.Length > max)
                {
                    string all = File.ReadAllText(LogFilePath, Encoding.UTF8);
                    if (all.Length > 4096)
                    {
                        File.WriteAllText(LogFilePath, all.Substring(all.Length - 4096), Encoding.UTF8);
                    }
                }
            }
            catch (Exception) { }
        }
    }
}
