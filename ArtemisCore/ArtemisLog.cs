using System;
using System.IO;

namespace Artemis.Core
{
    public static class ArtemisLog
    {
        private const long MaxSize = 2 * 1024 * 1024;
        private static readonly object Gate = new object();

        public static string FilePath { get; } = Path.Combine(Path.GetTempPath(), "artemis.log");

        public static event Action<string> Written;

        public static void StartSession(string version)
        {
            lock (Gate)
            {
                try
                {
                    var file = new FileInfo(FilePath);
                    if (file.Exists && file.Length > MaxSize) file.Delete();
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            Info("Artemis Core " + version + " started");
        }

        public static void Info(string message)
        {
            Write("INFO ", message);
        }

        public static void Error(string message, Exception error)
        {
            Write("ERROR", error == null ? message : message + ": " + error);
        }

        private static void Write(string level, string message)
        {
            var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + level + " " + message + Environment.NewLine;
            Written?.Invoke(line);
            lock (Gate)
            {
                try { File.AppendAllText(FilePath, line); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
