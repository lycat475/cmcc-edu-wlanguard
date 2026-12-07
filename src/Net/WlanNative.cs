using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace CmccEdu
{
    internal sealed class WlanInterfaceSnapshot
    {
        public Guid InterfaceGuid;
        public string Description;
        public bool IsConnected;
        public string Ssid;
    }

    internal static class WlanNative
    {
        private const uint WlanClientVersionVista = 2;
        private const int WlanIntfOpcodeCurrentConnection = 7;
        private const int WlanInterfaceStateConnected = 1;
        private const int ConnAttrSsidLengthOffset = 520;
        private const int ConnAttrSsidBytesOffset = 524;
        private const int ConnAttrMinSize = 556;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WLAN_INTERFACE_INFO
        {
            public Guid InterfaceGuid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strInterfaceDescription;
            public int isState;
        }

        [DllImport("wlanapi.dll")]
        private static extern uint WlanOpenHandle(
            uint dwClientVersion,
            IntPtr pReserved,
            out uint pdwNegotiatedVersion,
            out IntPtr phClientHandle);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanEnumInterfaces(
            IntPtr hClientHandle,
            IntPtr pReserved,
            out IntPtr ppInterfaceList);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanQueryInterface(
            IntPtr hClientHandle,
            ref Guid pInterfaceGuid,
            int opCode,
            IntPtr pReserved,
            out uint pdwDataSize,
            out IntPtr ppData,
            IntPtr pWlanOpcodeValueType);

        [DllImport("wlanapi.dll")]
        private static extern void WlanFreeMemory(IntPtr pMemory);

        /// <summary>
        /// 通过 Windows Native Wi-Fi API 查询全部无线网卡及其当前连接 SSID。
        /// 失败（如无无线服务）时返回 null。
        /// </summary>
        public static List<WlanInterfaceSnapshot> QueryInterfaces()
        {
            IntPtr handle = IntPtr.Zero;
            IntPtr listPtr = IntPtr.Zero;
            try
            {
                uint negotiated;
                if (WlanOpenHandle(WlanClientVersionVista, IntPtr.Zero, out negotiated, out handle) != 0)
                    return null;

                if (WlanEnumInterfaces(handle, IntPtr.Zero, out listPtr) != 0 || listPtr == IntPtr.Zero)
                    return null;

                int count = Marshal.ReadInt32(listPtr, 0);
                int itemSize = Marshal.SizeOf(typeof(WLAN_INTERFACE_INFO));
                var result = new List<WlanInterfaceSnapshot>(Math.Max(0, count));

                for (int i = 0; i < count; i++)
                {
                    IntPtr itemPtr = new IntPtr(listPtr.ToInt64() + 8 + (long)i * itemSize);
                    var info = (WLAN_INTERFACE_INFO)Marshal.PtrToStructure(itemPtr, typeof(WLAN_INTERFACE_INFO));

                    var snap = new WlanInterfaceSnapshot
                    {
                        InterfaceGuid = info.InterfaceGuid,
                        Description = info.strInterfaceDescription ?? "",
                        IsConnected = info.isState == WlanInterfaceStateConnected,
                        Ssid = null
                    };

                    if (snap.IsConnected)
                    {
                        snap.Ssid = QueryConnectedSsid(handle, info.InterfaceGuid);
                    }
                    result.Add(snap);
                }

                return result;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (listPtr != IntPtr.Zero) WlanFreeMemory(listPtr);
                if (handle != IntPtr.Zero) WlanCloseHandle(handle, IntPtr.Zero);
            }
        }

        private static string QueryConnectedSsid(IntPtr handle, Guid ifaceGuid)
        {
            IntPtr dataPtr = IntPtr.Zero;
            try
            {
                uint dataSize;
                if (WlanQueryInterface(handle, ref ifaceGuid, WlanIntfOpcodeCurrentConnection,
                        IntPtr.Zero, out dataSize, out dataPtr, IntPtr.Zero) != 0)
                    return null;

                if (dataPtr == IntPtr.Zero || dataSize < ConnAttrMinSize) return null;

                int ssidLen = Marshal.ReadInt32(dataPtr, ConnAttrSsidLengthOffset);
                if (ssidLen <= 0 || ssidLen > 32) return null;

                byte[] buf = new byte[ssidLen];
                Marshal.Copy(new IntPtr(dataPtr.ToInt64() + ConnAttrSsidBytesOffset), buf, 0, ssidLen);
                return Encoding.UTF8.GetString(buf);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (dataPtr != IntPtr.Zero) WlanFreeMemory(dataPtr);
            }
        }
    }
}
