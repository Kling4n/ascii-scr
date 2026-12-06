// A few lines about what went wrong, in AsciiSS.log in the program's data folder
// (%LOCALAPPDATA%\AsciiSS on Windows).
using System;
using System.IO;

namespace AsciiSS
{
    public static class Log
    {
        static readonly object Gate = new object();

        /// <summary>Also to standard error, for a program run from a terminal.</summary>
        public static bool Echo;

        public static string Folder
        {
            get
            {
                string dir = Platform.DataFolder;
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static void Write(string line)
        {
            try
            {
                if (Echo) Console.Error.WriteLine(line);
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
