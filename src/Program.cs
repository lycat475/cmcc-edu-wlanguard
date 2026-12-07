using System;
using System.Threading;
using System.Windows.Forms;

namespace CmccEdu
{
    internal static class Program
    {
        private const string GuiMutexName = @"Local\CmccEduGui";
        private const string ShowEventName = @"Local\CmccEduShow";

        [STAThread]
        private static int Main(string[] args)
        {
            AppEnv.Init();
            AppEnv.ParseArgs(args);

            try
            {
                if (AppEnv.ShowHelp) return Cli.PrintHelp();
                if (AppEnv.LoopMode) return GuardEngine.RunStandaloneLoop();
                if (AppEnv.LogoutMode) return Cli.RunLogout();
                if (AppEnv.Diagnose) return Cli.RunDiagnose();
                if (AppEnv.Force || AppEnv.CookieOnly || AppEnv.SmsLogin || AppEnv.PasswordLogin)
                    return Cli.RunLogin();
            }
            catch (Exception ex)
            {
                AppLog.Write("执行异常: " + ex.Message, "ERR");
                return 2;
            }
            finally
            {
                Cli.ReleaseConsole();
            }

            return RunGui();
        }

        private static int RunGui()
        {
            bool created;
            using (var mutex = new Mutex(true, GuiMutexName, out created))
            {
                if (!created)
                {
                    try
                    {
                        using (var ev = EventWaitHandle.OpenExisting(ShowEventName))
                            ev.Set();
                    }
                    catch { }

                    Thread.Sleep(250);
                    return 0;
                }

                // 如果存在旧版独立 -loop 守护进程，先通知其优雅退出，避免重复守护
                GuardEngine.SignalExternalLoopStop();

                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    AppLog.Write("程序启动 v" + AppInfo.Version, "SYS");
                    using (var form = new MainForm(showEvent))
                    {
                        Application.Run(form);
                    }
                }
            }
            return 0;
        }
    }
}
