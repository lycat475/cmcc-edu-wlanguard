using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

namespace CmccEdu
{
    internal static class PortalParser
    {
        public static string FindFrameUrl(string html)
        {
            if (string.IsNullOrEmpty(html)) return null;
            var m = Regex.Match(html, "<frame[^>]*\\ssrc=[\"']([^\"']*index\\.jsp\\?paramStr=[^\"']*)[\"']", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(html, "src=[\"']([^\"']*index\\.jsp\\?paramStr=[^\"']*)[\"']", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(html, "(style/[^\"'\\s]*index\\.jsp\\?paramStr=[^\"'\\s]*)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Replace("&amp;", "&") : null;
        }

        public static string FindMainFrameUrl(string html)
        {
            if (string.IsNullOrEmpty(html)) return null;
            var m = Regex.Match(html, "<frame[^>]*name=[\"']mainFrame[\"'][^>]*src=[\"']([^\"']*)[\"']", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(html, "<frame[^>]*src=[\"']([^\"']*)[\"'][^>]*name=[\"']mainFrame[\"']", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(html, "src=[\"']([^\"']*(?:authServlet|index\\.jsp|logon\\.jsp)\\?paramStr=[^\"']*)[\"']", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Replace("&amp;", "&") : null;
        }

        public static string FindJsRedirectUrl(string html)
        {
            if (string.IsNullOrEmpty(html)) return null;
            var m = Regex.Match(html, "location\\.href\\s*=\\s*[\"'](http[^\"']+)[\"']", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Replace("&amp;", "&") : null;
        }

        public static string FindParamStr(string html)
        {
            if (string.IsNullOrEmpty(html)) return null;
            var m = Regex.Match(html, "name=[\"']paramStr[\"'][^>]*value=[\"']([^\"']*)[\"']", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(html, "id=[\"']paramStr[\"'][^>]*value=[\"']([^\"']*)[\"']", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(html, "value=[\"']([^\"']*)[\"'][^>]*name=[\"']paramStr[\"']", RegexOptions.IgnoreCase);
            return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value) : null;
        }

        public static string ExtractQueryParam(string url, string key)
        {
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(key)) return null;
            var m = Regex.Match(url, "(?:[?&])" + Regex.Escape(key) + "=([^&#\"'\\s]+)", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            try { return Uri.UnescapeDataString(m.Groups[1].Value); }
            catch { return m.Groups[1].Value; }
        }

        public static string ExtractPortalBase(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            // 仅从包含 AC 重定向参数的地址识别 Portal，避免把正常外网站点误认成 Portal
            if (url.IndexOf("wlanuserip=", StringComparison.OrdinalIgnoreCase) < 0 &&
                url.IndexOf("wlanacname=", StringComparison.OrdinalIgnoreCase) < 0)
                return null;

            try
            {
                var u = new Uri(url);
                if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return null;
                return (u.Scheme + "://" + u.Authority).TrimEnd('/');
            }
            catch
            {
                return null;
            }
        }

        public static string JoinUrl(string baseUrl, string relative)
        {
            if (string.IsNullOrEmpty(relative)) return baseUrl;
            try { return new Uri(new Uri(baseUrl), relative).AbsoluteUri; }
            catch { return relative; }
        }

        public static string HtmlToText(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            string t = Regex.Replace(html, "<script[\\s\\S]*?</script>", " ", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, "<style[\\s\\S]*?</style>", " ", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, "<[^>]+>", " ");
            t = WebUtility.HtmlDecode(t);
            return Regex.Replace(t, "\\s+", " ").Trim();
        }

        public static string ExtractFailReason(string html, string finalUrl)
        {
            string text = HtmlToText(html);
            string reason = "";

            var m = Regex.Match(text, "登录失败[：:]\\s*(.{0,200})");
            if (m.Success) reason = m.Groups[1].Value.Trim();

            if (reason.Length == 0)
            {
                var m2 = Regex.Match(text, ".{0,30}(?:密码|账号|用户名|验证码).{0,40}");
                if (m2.Success && Regex.IsMatch(m2.Value, "错误|不正确|失败|失效|过期"))
                    reason = m2.Value.Trim();
            }

            if (reason.Length == 0 && (finalUrl ?? "").IndexOf("login_fail", StringComparison.OrdinalIgnoreCase) >= 0)
                reason = "Portal 返回 login_fail.jsp";

            if (reason.Length == 0) reason = "认证后外网仍未放行";
            return reason.Length > 200 ? reason.Substring(0, 200) + "..." : reason;
        }

        public static bool IsTransientFailReason(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return false;
            return Regex.IsMatch(reason, "在线|频繁|繁忙|超时|重复|系统异常|稍后|稍候|上限|拥挤|网络异常");
        }

        public static Dictionary<string, string> ParseCookieHeader(string raw)
        {
            var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(raw)) return pairs;

            foreach (var part in raw.Split(';'))
            {
                string t = part.Trim();
                int eq = t.IndexOf('=');
                if (eq <= 0) continue;
                string name = t.Substring(0, eq).Trim();
                string val = t.Substring(eq + 1).Trim();
                if (name.Length > 0) pairs[name] = val;
            }
            return pairs;
        }

        /// <summary>
        /// 服务端下发的 Cookie Expires 为登录时刻 + 90 天，但每月 1 日服务端会重置会话，
        /// 实际有效截止时间取两者较早者。
        /// </summary>
        public static DateTime ComputeEffectiveCookieExpiry(DateTime serverExpire, DateTime now, out bool isMonthlyReset)
        {
            DateTime nextMonth = new DateTime(now.Year, now.Month, 1).AddMonths(1);
            if (nextMonth < serverExpire)
            {
                isMonthlyReset = true;
                return nextMonth;
            }
            isMonthlyReset = false;
            return serverExpire;
        }
    }
}
