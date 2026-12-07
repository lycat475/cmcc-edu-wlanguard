using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace CmccEdu
{
    internal enum WifiMatchKind
    {
        OnTargetSsid,
        OnOtherSsid,
        WifiDisconnected,
        NoWifiAdapter
    }

    internal sealed class WifiMatchResult
    {
        public WifiMatchKind Kind;
        public string ActualSsid;
        public string AdapterName;
        public string Ipv4;
    }

    internal interface INetworkProbe
    {
        bool IsOnline(int timeoutSec = 5);
        WifiMatchResult CheckWifi(string targetSsid);
        string GetClientIp(string targetSsid);
        bool RenewDhcpForSsid(string ssid, out string message);
    }

    internal sealed class SystemNetworkProbe : INetworkProbe
    {
        private static readonly string[] VirtualKeywords = new[]
        {
            "wintun", "flclash", "clash", "mihomo", "wireguard", "tailscale",
            "zerotier", "tap-windows", "openvpn", "hyper-v", "vethernet",
            "vmware", "virtualbox", "loopback", "teredo", "isatap", "sing-box"
        };

        [DllImport("iphlpapi.dll", CharSet = CharSet.Auto)]
        private static extern int GetBestInterface(uint destAddr, out uint bestIfIndex);

        public bool IsOnline(int timeoutSec = 5)
        {
            int timeoutMs = Math.Max(1, timeoutSec) * 1000;

            if (Check204("http://connect.rom.miui.com/generate_204", timeoutMs)) return true;
            if (CheckBodyContains("http://www.msftconnecttest.com/connecttest.txt", "Microsoft Connect Test", timeoutMs)) return true;
            if (Check204("http://connectivitycheck.gstatic.com/generate_204", timeoutMs)) return true;
            return false;
        }

        private static bool Check204(string url, int timeoutMs)
        {
            try
            {
                var req = CreateDirectRequest(url, timeoutMs);
                req.AllowAutoRedirect = false;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    return (int)resp.StatusCode == 204;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool CheckBodyContains(string url, string expected, int timeoutMs)
        {
            try
            {
                var req = CreateDirectRequest(url, timeoutMs);
                req.AllowAutoRedirect = false;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    if ((int)resp.StatusCode != 200) return false;
                    var stream = resp.GetResponseStream();
                    if (stream == null) return false;
                    using (var reader = new StreamReader(stream))
                    {
                        string body = reader.ReadToEnd();
                        return body != null && body.IndexOf(expected, StringComparison.Ordinal) >= 0;
                    }
                }
            }
            catch
            {
                return false;
            }
        }

        internal static HttpWebRequest CreateDirectRequest(string url, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            // 显式绕过系统代理，避免 Clash/FlClash 等本地代理劫持 Portal 或连通性探测
            req.Proxy = null;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            return req;
        }

        public WifiMatchResult CheckWifi(string targetSsid)
        {
            var wlanList = WlanNative.QueryInterfaces();
            if (wlanList == null || wlanList.Count == 0)
            {
                return new WifiMatchResult
                {
                    Kind = WifiMatchKind.NoWifiAdapter,
                    Ipv4 = GetPhysicalDefaultIp()
                };
            }

            string firstOtherSsid = null;
            foreach (var w in wlanList)
            {
                if (!w.IsConnected || string.IsNullOrEmpty(w.Ssid)) continue;

                if (string.IsNullOrWhiteSpace(targetSsid) ||
                    string.Equals(w.Ssid, targetSsid, StringComparison.Ordinal))
                {
                    var ni = FindAdapterByGuid(w.InterfaceGuid);
                    return new WifiMatchResult
                    {
                        Kind = WifiMatchKind.OnTargetSsid,
                        ActualSsid = w.Ssid,
                        AdapterName = ni != null ? ni.Name : null,
                        Ipv4 = ni != null ? GetAdapterIpv4(ni) : null
                    };
                }

                if (firstOtherSsid == null) firstOtherSsid = w.Ssid;
            }

            if (firstOtherSsid != null)
            {
                return new WifiMatchResult
                {
                    Kind = WifiMatchKind.OnOtherSsid,
                    ActualSsid = firstOtherSsid
                };
            }

            // 无线未连接时，如果有物理有线网在线则按无无线处理（支持有线接入场景）
            if (HasUpPhysicalEthernet())
            {
                return new WifiMatchResult
                {
                    Kind = WifiMatchKind.NoWifiAdapter,
                    Ipv4 = GetPhysicalDefaultIp()
                };
            }

            return new WifiMatchResult { Kind = WifiMatchKind.WifiDisconnected };
        }

        public string GetClientIp(string targetSsid)
        {
            var wifi = CheckWifi(targetSsid);
            if (wifi.Kind == WifiMatchKind.OnTargetSsid && !string.IsNullOrEmpty(wifi.Ipv4))
                return wifi.Ipv4;

            return GetPhysicalDefaultIp();
        }

        public bool RenewDhcpForSsid(string ssid, out string message)
        {
            message = null;
            var wifi = CheckWifi(ssid);
            string adapterName = wifi.AdapterName;
            if (string.IsNullOrEmpty(adapterName))
            {
                message = "未找到对应无线网卡";
                return false;
            }

            try
            {
                var psi = new ProcessStartInfo("ipconfig.exe", "/renew \"" + adapterName + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        message = "无法启动 ipconfig";
                        return false;
                    }
                    if (!proc.WaitForExit(15000))
                    {
                        try { proc.Kill(); } catch { }
                        message = "ipconfig 超时";
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }

            for (int i = 0; i < 20; i++)
            {
                var recheck = CheckWifi(ssid);
                if (!string.IsNullOrEmpty(recheck.Ipv4)) return true;
                Thread.Sleep(500);
            }

            message = "续租后仍未获得 IPv4 地址";
            return false;
        }

        public static string GetPhysicalDefaultIp()
        {
            try
            {
                var all = NetworkInterface.GetAllNetworkInterfaces();

                // 优先取默认路由接口（排除 TUN/虚拟网卡与 APIPA）
                uint idx;
                uint dest = BitConverter.ToUInt32(new byte[] { 8, 8, 8, 8 }, 0);
                if (GetBestInterface(dest, out idx) == 0)
                {
                    foreach (var ni in all)
                    {
                        if (!IsUsablePhysicalAdapter(ni)) continue;
                        var v4 = GetIpv4PropsSafe(ni);
                        if (v4 == null || v4.Index != (int)idx) continue;
                        string ip = GetAdapterIpv4(ni);
                        if (!string.IsNullOrEmpty(ip)) return ip;
                    }
                }

                // 若默认路由被 TUN 虚拟网卡接管，退回到有默认网关的物理无线/有线网卡
                string wiredFallback = null;
                foreach (var ni in all)
                {
                    if (!IsUsablePhysicalAdapter(ni)) continue;
                    var ipProps = ni.GetIPProperties();
                    if (ipProps.GatewayAddresses.Count == 0) continue;
                    string ip = GetAdapterIpv4(ni);
                    if (string.IsNullOrEmpty(ip)) continue;

                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) return ip;
                    if (wiredFallback == null) wiredFallback = ip;
                }
                if (wiredFallback != null) return wiredFallback;
            }
            catch { }

            return null;
        }

        private static bool HasUpPhysicalEthernet()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet)
                        continue;
                    if (!IsUsablePhysicalAdapter(ni)) continue;
                    if (!string.IsNullOrEmpty(GetAdapterIpv4(ni))) return true;
                }
            }
            catch { }
            return false;
        }

        private static NetworkInterface FindAdapterByGuid(Guid guid)
        {
            string want = guid.ToString("D").ToLowerInvariant();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                string id = (ni.Id ?? "").Trim('{', '}').ToLowerInvariant();
                if (string.Equals(id, want, StringComparison.Ordinal)) return ni;
            }
            return null;
        }

        private static bool IsUsablePhysicalAdapter(NetworkInterface ni)
        {
            if (ni == null || ni.OperationalStatus != OperationalStatus.Up) return false;
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                return false;

            string text = ((ni.Name ?? "") + " " + (ni.Description ?? "")).ToLowerInvariant();
            for (int i = 0; i < VirtualKeywords.Length; i++)
            {
                if (text.IndexOf(VirtualKeywords[i], StringComparison.Ordinal) >= 0) return false;
            }
            return true;
        }

        private static IPv4InterfaceProperties GetIpv4PropsSafe(NetworkInterface ni)
        {
            try
            {
                var props = ni.GetIPProperties();
                return props != null ? props.GetIPv4Properties() : null;
            }
            catch
            {
                return null;
            }
        }

        private static string GetAdapterIpv4(NetworkInterface ni)
        {
            try
            {
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    byte[] b = ua.Address.GetAddressBytes();
                    if (b.Length != 4) continue;
                    // 跳过回环 127/8、APIPA 169.254/16 与常见代理 Fake-IP 网段 198.18/15
                    if (b[0] == 127) continue;
                    if (b[0] == 169 && b[1] == 254) continue;
                    if (b[0] == 198 && (b[1] == 18 || b[1] == 19)) continue;
                    return ua.Address.ToString();
                }
            }
            catch { }
            return null;
        }
    }

    internal static class Network
    {
        public static INetworkProbe Default = new SystemNetworkProbe();

        public static bool IsOnline(int timeoutSec = 5) { return Default.IsOnline(timeoutSec); }
        public static WifiMatchResult CheckWifi(string ssid) { return Default.CheckWifi(ssid); }
        public static string GetClientIp(string ssid) { return Default.GetClientIp(ssid); }
        public static bool RenewDhcpForSsid(string ssid, out string message) { return Default.RenewDhcpForSsid(ssid, out message); }
    }
}
