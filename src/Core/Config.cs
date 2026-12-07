using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace CmccEdu
{
    internal sealed class Config
    {
        private const string DpapiPrefix = "dpapi:";
        private const string ConfigMutexName = @"Local\CmccEduConfigLock";

        private static readonly object CacheLock = new object();
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private static string _cachedPath;
        private static string _cachedText;
        private static DateTime _cachedStamp;
        private static long _cachedLength;

        private readonly Dictionary<string, object> _raw;

        private Config(Dictionary<string, object> raw)
        {
            _raw = raw;
        }

        public static Config Load()
        {
            Config loaded = null;
            bool migrated = false;

            WithConfigLock(delegate
            {
                if (!File.Exists(AppEnv.ConfigPath))
                {
                    var fresh = new Config(new Dictionary<string, object>());
                    fresh.ApplyDefaults();
                    fresh.SaveCore();
                    AppLog.Write("已生成默认 config.json", "CFG");
                    loaded = fresh;
                    return;
                }

                string text = ReadCachedText();
                var ser = new JavaScriptSerializer();
                var dict = ser.Deserialize<Dictionary<string, object>>(text);
                if (dict == null) throw new ConfigException("config.json 格式无效");

                var cfg = new Config(dict);
                if (cfg.MigratePlaintextSecrets())
                {
                    cfg.SaveCore();
                    migrated = true;
                }
                loaded = cfg;
            });

            if (migrated) AppLog.Write("已将旧版明文凭据迁移为 DPAPI 加密存储", "CFG");
            return loaded;
        }

        public static void InvalidateCache()
        {
            lock (CacheLock)
            {
                _cachedPath = null;
                _cachedText = null;
                _cachedStamp = default(DateTime);
                _cachedLength = -1;
            }
        }

        private static string ReadCachedText()
        {
            var fi = new FileInfo(AppEnv.ConfigPath);
            lock (CacheLock)
            {
                if (_cachedText != null &&
                    string.Equals(_cachedPath, AppEnv.ConfigPath, StringComparison.OrdinalIgnoreCase) &&
                    fi.LastWriteTimeUtc == _cachedStamp &&
                    fi.Length == _cachedLength)
                {
                    return _cachedText;
                }
            }

            string text = File.ReadAllText(AppEnv.ConfigPath, Encoding.UTF8);
            fi.Refresh();

            lock (CacheLock)
            {
                _cachedPath = AppEnv.ConfigPath;
                _cachedText = text;
                _cachedStamp = fi.LastWriteTimeUtc;
                _cachedLength = fi.Length;
            }
            return text;
        }

        public string GetString(string key)
        {
            object v;
            if (!_raw.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v);
        }

        public void SetString(string key, string value)
        {
            _raw[key] = value ?? "";
        }

        public bool GetBool(string key, bool fallback)
        {
            string v = GetString(key);
            if (string.IsNullOrWhiteSpace(v)) return fallback;
            if (string.Equals(v, "true", StringComparison.OrdinalIgnoreCase) || v == "1") return true;
            if (string.Equals(v, "false", StringComparison.OrdinalIgnoreCase) || v == "0") return false;
            return fallback;
        }

        public void SetBool(string key, bool value)
        {
            _raw[key] = value ? "true" : "false";
        }

        public int GetInt(string key, int fallback)
        {
            int n;
            return int.TryParse(GetString(key), out n) ? n : fallback;
        }

        public void SetInt(string key, int value)
        {
            _raw[key] = value;
        }

        public void Save()
        {
            WithConfigLock(SaveCore);
        }

        private void SaveCore()
        {
            var ser = new JavaScriptSerializer();
            string text = ser.Serialize(_raw);
            string tmp = AppEnv.ConfigPath + "." + Process.GetCurrentProcess().Id + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
                File.WriteAllText(tmp, text, Utf8NoBom);
                if (File.Exists(AppEnv.ConfigPath))
                {
                    SafeDelete.Try(delegate { File.Copy(AppEnv.ConfigPath, AppEnv.ConfigPath + ".bak", true); }, "备份配置", "CFG");
                    try
                    {
                        File.Replace(tmp, AppEnv.ConfigPath, null);
                    }
                    catch
                    {
                        File.Copy(tmp, AppEnv.ConfigPath, true);
                        SafeDelete.File(tmp, "CFG");
                    }
                }
                else
                {
                    File.Move(tmp, AppEnv.ConfigPath);
                }
            }
            finally
            {
                InvalidateCache();
                if (File.Exists(tmp)) SafeDelete.File(tmp, "CFG");
            }
        }

        public void SetSecret(string plainKey, string encKey, string plainValue)
        {
            _raw[encKey] = Protect(plainValue);
            _raw.Remove(plainKey);
        }

        public string GetSecret(string encKey, string plainKey)
        {
            string enc = GetString(encKey);
            if (!string.IsNullOrEmpty(enc)) return Unprotect(enc);
            return GetString(plainKey);
        }

        private bool MigratePlaintextSecrets()
        {
            bool changed = false;
            changed |= MigrateOne("username", "usernameEnc");
            changed |= MigrateOne("password", "passwordEnc");
            changed |= MigrateOne("autoCookies", "autoCookiesEnc");
            return changed;
        }

        private bool MigrateOne(string plainKey, string encKey)
        {
            if (!_raw.ContainsKey(plainKey)) return false;

            string plain = GetString(plainKey);
            string existingEnc = GetString(encKey);
            if (string.IsNullOrEmpty(existingEnc) && !string.IsNullOrEmpty(plain))
            {
                _raw[encKey] = Protect(plain);
            }
            _raw.Remove(plainKey);
            return true;
        }

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(plain);
                byte[] enc = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
                return DpapiPrefix + Convert.ToBase64String(enc);
            }
            catch (Exception ex)
            {
                throw new ConfigException("DPAPI 加密失败，拒绝明文写入凭据: " + ex.Message);
            }
        }

        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return "";
            if (!stored.StartsWith(DpapiPrefix, StringComparison.Ordinal)) return stored;
            try
            {
                byte[] enc = Convert.FromBase64String(stored.Substring(DpapiPrefix.Length));
                byte[] bytes = ProtectedData.Unprotect(enc, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch (Exception ex)
            {
                AppLog.Write("凭据解密失败（可能已更换设备或 Windows 用户）: " + ex.Message, "CFG");
                return "";
            }
        }

        public void ApplyDefaults()
        {
            SetDefault("portal", "");
            SetDefault("acName", "");
            SetDefault("lastPortal", "");
            SetDefault("lastAcName", "");
            SetDefault("ssid", "CMCC-EDU");
            SetDefault("triggerUrl", "http://www.baidu.com/");
            SetDefault("loginMode", "dynamic");
            if (GetInt("interval", 0) <= 0) _raw["interval"] = 60;
            SetDefault("autoload", "checked");
            SetDefault("guiStartMode", "tray");
            if (string.IsNullOrEmpty(GetString("logoutOnShutdown"))) _raw["logoutOnShutdown"] = "true";
        }

        private void SetDefault(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(GetString(key))) _raw[key] = value;
        }

        public static void SaveDiscoveredEndpoint(string portalBase, string acName)
        {
            if (string.IsNullOrWhiteSpace(portalBase) && string.IsNullOrWhiteSpace(acName)) return;
            try
            {
                var cfg = Load();
                bool changed = false;

                string p = (portalBase ?? "").TrimEnd('/');
                if (p.Length > 0 && !string.Equals(cfg.GetString("lastPortal"), p, StringComparison.OrdinalIgnoreCase))
                {
                    cfg.SetString("lastPortal", p);
                    changed = true;
                }

                string ac = (acName ?? "").Trim();
                if (ac.Length > 0 && !string.Equals(cfg.GetString("lastAcName"), ac, StringComparison.Ordinal))
                {
                    cfg.SetString("lastAcName", ac);
                    changed = true;
                }

                if (changed) cfg.Save();
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("保存识别到的 Portal 信息失败: " + ex.Message);
            }
        }

        public LoginSettings GetLoginSettings(bool requireCredentials = true)
        {
            var s = new LoginSettings();
            s.Username = GetSecret("usernameEnc", "username");
            s.Password = GetSecret("passwordEnc", "password");
            s.AutoCookies = GetSecret("autoCookiesEnc", "autoCookies");
            s.LoginMode = GetString("loginMode");
            if (string.IsNullOrWhiteSpace(s.LoginMode)) s.LoginMode = "dynamic";
            s.Portal = GetString("portal").TrimEnd('/');
            s.LastPortal = GetString("lastPortal").TrimEnd('/');
            s.Ssid = GetString("ssid");
            s.AcName = GetString("acName");
            s.LastAcName = GetString("lastAcName");
            s.TriggerUrl = GetString("triggerUrl");
            if (string.IsNullOrWhiteSpace(s.TriggerUrl)) s.TriggerUrl = "http://www.baidu.com/";
            s.Interval = Math.Max(5, GetInt("interval", 60));
            s.Autoload = GetString("autoload");
            s.DumpCookies = GetBool("dumpCookies", false);

            if (requireCredentials)
            {
                if (string.IsNullOrWhiteSpace(s.Username))
                    throw new ConfigException("尚未配置手机号，请填写后保存账号");
                if (s.LoginMode != "dynamic" && string.IsNullOrWhiteSpace(s.Password))
                    throw new ConfigException("尚未配置静态密码，请填写后保存账号");
            }
            return s;
        }

        private static void WithConfigLock(Action action)
        {
            Mutex mutex = null;
            bool acquired = false;
            try
            {
                mutex = new Mutex(false, ConfigMutexName);
                try
                {
                    acquired = mutex.WaitOne(5000);
                }
                catch (AbandonedMutexException)
                {
                    acquired = true;
                }
                action();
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

    internal sealed class ConfigException : Exception
    {
        public ConfigException(string message) : base(message) { }
    }

    internal sealed class LoginSettings
    {
        public string Username;
        public string Password;
        public string AutoCookies;
        public string LoginMode;
        public string Portal;
        public string LastPortal;
        public string Ssid;
        public string AcName;
        public string LastAcName;
        public string TriggerUrl;
        public string Autoload;
        public int Interval;
        public bool DumpCookies;

        public string EffectivePortal
        {
            get { return !string.IsNullOrWhiteSpace(Portal) ? Portal : LastPortal; }
        }

        public string EffectiveAcName
        {
            get { return !string.IsNullOrWhiteSpace(AcName) ? AcName : LastAcName; }
        }

        public LoginSettings Clone()
        {
            return new LoginSettings
            {
                Username = Username,
                Password = Password,
                AutoCookies = AutoCookies,
                LoginMode = LoginMode,
                Portal = Portal,
                LastPortal = LastPortal,
                Ssid = Ssid,
                AcName = AcName,
                LastAcName = LastAcName,
                TriggerUrl = TriggerUrl,
                Autoload = Autoload,
                Interval = Interval,
                DumpCookies = DumpCookies
            };
        }
    }
}
