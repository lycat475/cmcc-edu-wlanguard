using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace CmccEdu
{
    internal enum GuardState
    {
        Stopped,
        Online,
        Offline,
        Busy,
        WaitingIp,
        Captcha,
        Error
    }

    internal sealed class StatusSnapshot
    {
        public int Pid;
        public string Time;
        public GuardState State;
        public string Action;
        public string Message;
        public int Interval;
        public int Fails;
        public string Mode;

        public string StateName
        {
            get { return Status.StateToString(State); }
        }
    }

    internal static class Status
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly object Gate = new object();
        private static StatusSnapshot _latest;

        public static StatusSnapshot Latest
        {
            get { lock (Gate) { return _latest; } }
        }

        public static string StateToString(GuardState state)
        {
            switch (state)
            {
                case GuardState.Online:    return "online";
                case GuardState.Offline:   return "offline";
                case GuardState.Busy:      return "busy";
                case GuardState.WaitingIp: return "waiting";
                case GuardState.Captcha:   return "captcha";
                case GuardState.Error:     return "error";
                default:                   return "stopped";
            }
        }

        public static GuardState ParseState(string raw)
        {
            switch ((raw ?? "").ToLowerInvariant())
            {
                case "online":  return GuardState.Online;
                case "offline": return GuardState.Offline;
                case "busy":    return GuardState.Busy;
                case "waiting": return GuardState.WaitingIp;
                case "captcha": return GuardState.Captcha;
                case "error":   return GuardState.Error;
                default:        return GuardState.Stopped;
            }
        }

        public static StatusSnapshot Write(GuardState state, string message, string action, int interval, int fails = 0, string mode = "")
        {
            var snap = new StatusSnapshot
            {
                Pid = Process.GetCurrentProcess().Id,
                Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                State = state,
                Action = action ?? "",
                Message = message ?? "",
                Interval = interval,
                Fails = fails,
                Mode = mode ?? ""
            };

            lock (Gate) _latest = snap;
            PersistFile(snap);
            return snap;
        }

        private static void PersistFile(StatusSnapshot snap)
        {
            if (string.IsNullOrEmpty(AppEnv.StatusPath)) return;
            string tmp = AppEnv.StatusPath + "." + snap.Pid + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var o = new Dictionary<string, object>
                {
                    { "pid", snap.Pid },
                    { "time", snap.Time },
                    { "state", snap.StateName },
                    { "action", snap.Action },
                    { "message", snap.Message },
                    { "interval", snap.Interval },
                    { "fails", snap.Fails }
                };
                if (!string.IsNullOrEmpty(snap.Mode)) o["mode"] = snap.Mode;

                string text = new JavaScriptSerializer().Serialize(o);
                File.WriteAllText(tmp, text, Utf8NoBom);

                if (File.Exists(AppEnv.StatusPath))
                {
                    try
                    {
                        File.Replace(tmp, AppEnv.StatusPath, null);
                        return;
                    }
                    catch
                    {
                        File.Copy(tmp, AppEnv.StatusPath, true);
                        SafeDelete.File(tmp, "STS");
                        return;
                    }
                }
                File.Move(tmp, AppEnv.StatusPath);
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("写状态文件失败: " + ex.Message);
            }
            finally
            {
                if (File.Exists(tmp)) SafeDelete.File(tmp, "STS");
            }
        }

        public static StatusSnapshot Read()
        {
            lock (Gate)
            {
                if (_latest != null) return _latest;
            }

            try
            {
                if (string.IsNullOrEmpty(AppEnv.StatusPath) || !File.Exists(AppEnv.StatusPath)) return null;
                string text = File.ReadAllText(AppEnv.StatusPath, Encoding.UTF8);
                var dict = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(text);
                if (dict == null) return null;

                return new StatusSnapshot
                {
                    Pid = ToInt(dict, "pid"),
                    Time = ToStr(dict, "time"),
                    State = ParseState(ToStr(dict, "state")),
                    Action = ToStr(dict, "action"),
                    Message = ToStr(dict, "message"),
                    Interval = ToInt(dict, "interval"),
                    Fails = ToInt(dict, "fails"),
                    Mode = ToStr(dict, "mode")
                };
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("读状态文件失败: " + ex.Message);
                return null;
            }
        }

        public static void Clear()
        {
            lock (Gate) _latest = null;
            SafeDelete.File(AppEnv.StatusPath, "STS");
        }

        private static string ToStr(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : "";
        }

        private static int ToInt(Dictionary<string, object> d, string k)
        {
            int n;
            object v;
            return d.TryGetValue(k, out v) && v != null && int.TryParse(Convert.ToString(v), out n) ? n : 0;
        }
    }
}
