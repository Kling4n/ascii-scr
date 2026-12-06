// A few lines about what went wrong, in %LOCALAPPDATA%\AsciiSS\AsciiSS.log.
using System;
using System.IO;

namespace AsciiSS
{
    public static class Log
    {
        static readonly object Gate = new object();

        public static string Folder
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AsciiSS");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static void Write(string line)
        {
            try
            {
                lock (Gate)
                {
                    string path = Path.Combine(Folder, "AsciiSS.log");
                    var info = new FileInfo(path);
                    if (info.Exists && info.Length > 256 * 1024) info.Delete();
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine);
                }
            }
            catch { }
        }
    }
}
