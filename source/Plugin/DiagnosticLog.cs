using System;
using System.IO;
using System.Text;

namespace ControllerLogoff
{
    internal static class DiagnosticLog
    {
        private static readonly object Gate = new object();
        internal static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "vatSys", "ControllerLogoff", "diagnostic.log");

        internal static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 262144)
                        File.WriteAllText(FilePath, "", Encoding.UTF8);
                    File.AppendAllText(FilePath, DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss'Z'")
                        + " " + message + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
