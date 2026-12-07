using System;
using System.IO;
using System.Text;
using System.Threading;

namespace CmccEdu
{
    internal static class AppLog
    {
        private const string LogMutexName = @"Local\CmccEduLogLock";
        private const long MaxLogBytes = 512 * 1024;
        private const int TrimKeepLines = 1000;

        private static readonly object Gate = new object();
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static event Action<string> LineWritten;

        public static void Write(string message, string tag = null)
        {
            var sb = new StringBuilder(64);
            sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.Append("  ");
            if (!string.IsNullOrEmpty(tag))
            {
                sb.Append('[').Append(tag).Append("] ");
            }
            sb.Append(message ?? "");
            string line = sb.ToString();

            AppendSafe(AppEnv.LogPath, line, true);

            var handler = LineWritten;
            if (handler != null)
            {
                try { handler(line); } catch { }
            }
        }

        public static void WriteErrorLog(string message)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + (message ?? "");
            AppendSafe(AppEnv.ErrorLogPath, line, false);
        }

        public static void ClearMainLog()
        {
            WithCrossProcessLock(delegate
            {
                if (!string.IsNullOrEmpty(AppEnv.LogPath) && File.Exists(AppEnv.LogPath))
                    File.WriteAllText(AppEnv.LogPath, "", Utf8NoBom);
            });
        }

        private static void AppendSafe(string path, string line, bool fallbackToError)
        {
            if (string.IsNullOrEmpty(path)) return;

            bool ok = WithCrossProcessLock(delegate
            {
                using (var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                using (var sw = new StreamWriter(fs, Utf8NoBom))
                {
                    sw.WriteLine(line);
                }
                TrimIfOversized(path);
            });

            if (!ok && fallbackToError && !string.Equals(path, AppEnv.ErrorLogPath, StringComparison.OrdinalIgnoreCase))
            {
                AppendSafe(AppEnv.ErrorLogPath, line, false);
            }
        }

        private static void TrimIfOversized(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length <= MaxLogBytes) return;

                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                int keep = Math.Min(lines.Length, TrimKeepLines);
                string[] tail = new string[keep];
                Array.Copy(lines, lines.Length - keep, tail, 0, keep);

                string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(tmp, string.Join("\r\n", tail) + "\r\n", Utf8NoBom);
                try
                {
                    File.Replace(tmp, path, null);
                }
                catch
                {
                    File.Copy(tmp, path, true);
                    SafeDelete.File(tmp, "LOG");
                }
            }
            catch
            {
                // 截断失败不阻断日志写入
            }
        }

        private static bool WithCrossProcessLock(Action action)
        {
            lock (Gate)
            {
                Mutex mutex = null;
                bool acquired = false;
                try
                {
                    mutex = new Mutex(false, LogMutexName);
                    try
                    {
                        acquired = mutex.WaitOne(1500);
                    }
                    catch (AbandonedMutexException)
                    {
                        acquired = true;
                    }

                    action();
                    return true;
                }
                catch
                {
                    return false;
                }
                finally
                {
                    if (acquired && mutex != null)
                    {
                        try { mutex.ReleaseMutex(); } catch { }
                    }
                    if (mutex != null) mutex.Dispose();
                }
            }
        }
    }
}
