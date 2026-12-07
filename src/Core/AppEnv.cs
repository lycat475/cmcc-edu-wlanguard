using System;
using System.IO;

namespace CmccEdu
{
    internal static class AppEnv
    {
        public static string Root;
        public static string ConfigPath;
        public static string LogPath;
        public static string StatusPath;
        public static string ErrorLogPath;
        public static string AuthHeadersLogPath;

        public static bool StartHidden;
        public static bool Force;
        public static bool CookieOnly;
        public static bool SmsLogin;
        public static bool PasswordLogin;
        public static bool LoopMode;
        public static bool LogoutMode;
        public static bool Diagnose;
        public static bool ShowHelp;

        public static void Init(string rootOverride = null)
        {
            Root = string.IsNullOrEmpty(rootOverride)
                ? AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')
                : rootOverride.TrimEnd('\\');

            ConfigPath = Path.Combine(Root, "config.json");
            LogPath = Path.Combine(Root, "autologin.log");
            StatusPath = Path.Combine(Root, "status.json");
            ErrorLogPath = Path.Combine(Root, "gui_error.log");
            AuthHeadersLogPath = Path.Combine(Root, "auth_headers.log");
        }

        public static void ParseArgs(string[] args)
        {
            StartHidden = false;
            Force = false;
            CookieOnly = false;
            SmsLogin = false;
            PasswordLogin = false;
            LoopMode = false;
            LogoutMode = false;
            Diagnose = false;
            ShowHelp = false;

            if (args == null) return;
            foreach (var raw in args)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                switch (raw.ToLowerInvariant())
                {
                    case "-tray":
                    case "--tray":
                        StartHidden = true;
                        break;
                    case "-force":
                    case "--force":
                        Force = true;
                        break;
                    case "-cookies":
                    case "--cookies":
                        CookieOnly = true;
                        break;
                    case "-sms":
                    case "--sms":
                        SmsLogin = true;
                        break;
                    case "-password":
                    case "--password":
                        PasswordLogin = true;
                        break;
                    case "-loop":
                    case "--loop":
                        LoopMode = true;
                        break;
                    case "-logout":
                    case "--logout":
                        LogoutMode = true;
                        break;
                    case "-diagnose":
                    case "--diagnose":
                        Diagnose = true;
                        break;
                    case "-h":
                    case "-help":
                    case "--help":
                    case "/?":
                        ShowHelp = true;
                        break;
                }
            }
        }
    }
}
