using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace CmccEdu
{
    internal static class Autostart
    {
        public const string TaskName = "CMCC-EDU Guard";
        private const string LegacyTaskGuard = "CMCC-EDU AutoLogin";
        private const string LegacyTaskClient = "CMCC-EDU Client";

        public static bool IsEnabled()
        {
            return Exists(TaskName) || Exists(LegacyTaskGuard) || Exists(LegacyTaskClient);
        }

        public static void MigrateLegacyTasksIfNeeded(bool startHidden)
        {
            try
            {
                bool hasLegacy = Exists(LegacyTaskGuard) || Exists(LegacyTaskClient);
                if (!hasLegacy) return;

                if (SetEnabled(true, startHidden))
                {
                    AppLog.Write("已将旧版开机自启任务迁移为单进程任务", "SYS");
                }
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("迁移旧版自启任务失败: " + ex.Message);
            }
        }

        public static bool Exists(string taskName)
        {
            try
            {
                string stdout, stderr;
                return RunSchtasks("/Query /TN \"" + taskName + "\"", 5000, out stdout, out stderr);
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("查询计划任务失败: " + ex.Message);
                return false;
            }
        }

        public static bool SetEnabled(bool on, bool startHidden)
        {
            try
            {
                // 清理旧版拆分出来的两个任务，统一收口到单进程任务
                DeleteIfExists(LegacyTaskGuard);
                DeleteIfExists(LegacyTaskClient);

                if (!on)
                {
                    return DeleteIfExists(TaskName);
                }

                string xmlPath = Path.Combine(Path.GetTempPath(), "cmcc_task_" + Guid.NewGuid().ToString("N") + ".xml");
                string args = startHidden ? "-tray" : "";
                File.WriteAllText(xmlPath, BuildXml(args, "登录后启动 CMCC-EDU 网络守护"), new UnicodeEncoding(false, true));
                try
                {
                    string stdout, stderr;
                    bool ok = RunSchtasks("/Create /XML \"" + xmlPath + "\" /TN \"" + TaskName + "\" /F", 10000, out stdout, out stderr);
                    if (!ok) AppLog.WriteErrorLog("创建计划任务失败: " + stdout + " " + stderr);
                    return ok;
                }
                finally
                {
                    SafeDelete.File(xmlPath, "SYS");
                }
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("设置开机自启失败: " + ex.Message);
                return false;
            }
        }

        private static bool DeleteIfExists(string taskName)
        {
            if (!Exists(taskName)) return true;
            string stdout, stderr;
            bool ok = RunSchtasks("/Delete /TN \"" + taskName + "\" /F", 10000, out stdout, out stderr);
            if (!ok) AppLog.WriteErrorLog("删除计划任务 " + taskName + " 失败: " + stdout + " " + stderr);
            return ok;
        }

        private static bool RunSchtasks(string args, int timeoutMs, out string stdout, out string stderr)
        {
            var errBuf = new StringBuilder();
            var psi = new ProcessStartInfo("schtasks", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (var p = Process.Start(psi))
            {
                if (p == null)
                {
                    stdout = "";
                    stderr = "无法启动 schtasks";
                    return false;
                }

                // 异步消费 stderr，避免与 stdout.ReadToEnd() 发生缓冲区死锁
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null) errBuf.AppendLine(e.Data);
                };
                p.BeginErrorReadLine();

                stdout = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    stderr = "schtasks 超时";
                    return false;
                }
                p.WaitForExit();
                stderr = errBuf.ToString();
                return p.ExitCode == 0;
            }
        }

        private static string BuildXml(string arguments, string description)
        {
            string user = WindowsIdentity.GetCurrent().Name;
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-16\"?>");
            sb.Append("<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">");
            sb.Append("<RegistrationInfo><Description>").Append(Escape(description)).Append("</Description></RegistrationInfo>");
            sb.Append("<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>").Append(Escape(user)).Append("</UserId><Delay>PT10S</Delay></LogonTrigger></Triggers>");
            sb.Append("<Principals><Principal id=\"Author\"><UserId>").Append(Escape(user)).Append("</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>");
            sb.Append("<Settings>");
            sb.Append("<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>");
            sb.Append("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>");
            sb.Append("<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>");
            sb.Append("<AllowHardTerminate>true</AllowHardTerminate>");
            sb.Append("<StartWhenAvailable>true</StartWhenAvailable>");
            sb.Append("<RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>");
            sb.Append("<IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>");
            sb.Append("<Enabled>true</Enabled>");
            sb.Append("<Hidden>false</Hidden>");
            sb.Append("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>");
            sb.Append("</Settings>");
            sb.Append("<Actions Context=\"Author\"><Exec><Command>").Append(Escape(Application.ExecutablePath)).Append("</Command>");
            if (!string.IsNullOrEmpty(arguments))
            {
                sb.Append("<Arguments>").Append(Escape(arguments)).Append("</Arguments>");
            }
            sb.Append("<WorkingDirectory>").Append(Escape(AppEnv.Root)).Append("</WorkingDirectory></Exec></Actions>");
            sb.Append("</Task>");
            return sb.ToString();
        }

        private static string Escape(string s)
        {
            return s == null ? "" : SecurityElement.Escape(s);
        }
    }
}
