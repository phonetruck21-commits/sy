using System.Runtime.InteropServices;
using System.Text;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Windows.Native;

/// <summary>Native Wi-Fi API (language-independent, unlike parsing netsh output).</summary>
internal static class Wlan
{
    [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr clientHandle);
    [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr clientHandle, IntPtr reserved);
    [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr clientHandle, IntPtr reserved, out IntPtr interfaceList);
    [DllImport("wlanapi.dll")] static extern int WlanQueryInterface(IntPtr clientHandle, ref Guid interfaceGuid, int opCode, IntPtr reserved, out int dataSize, out IntPtr data, IntPtr opcodeValueType);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr memory);

    const int wlan_intf_opcode_current_connection = 7;
    const int wlan_intf_opcode_channel_number = 8;
    const int wlan_interface_state_connected = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WLAN_INTERFACE_INFO
    {
        public Guid InterfaceGuid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strInterfaceDescription;
        public int isState;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DOT11_SSID
    {
        public uint uSSIDLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] ucSSID;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WLAN_ASSOCIATION_ATTRIBUTES
    {
        public DOT11_SSID dot11Ssid;
        public int dot11BssType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public byte[] dot11Bssid;
        public int dot11PhyType;
        public uint uDot11PhyIndex;
        public uint wlanSignalQuality;
        public uint ulRxRate;
        public uint ulTxRate;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WLAN_SECURITY_ATTRIBUTES
    {
        public int bSecurityEnabled;
        public int bOneXEnabled;
        public int dot11AuthAlgorithm;
        public int dot11CipherAlgorithm;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WLAN_CONNECTION_ATTRIBUTES
    {
        public int isState;
        public int wlanConnectionMode;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strProfileName;
        public WLAN_ASSOCIATION_ATTRIBUTES wlanAssociationAttributes;
        public WLAN_SECURITY_ATTRIBUTES wlanSecurityAttributes;
    }

    static string Phy(int t) => t switch { 4 => "802.11a", 5 => "802.11b", 6 => "802.11g", 7 => "802.11n (Wi-Fi 4)", 8 => "802.11ac (Wi-Fi 5)", 9 => "802.11ad", 10 => "802.11ax (Wi-Fi 6)", 11 => "802.11be (Wi-Fi 7)", _ => $"type {t}" };

    public static WifiInfo? GetCurrentConnection()
    {
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out var client) != 0) return null; // WLAN service not running / no Wi-Fi
        IntPtr list = IntPtr.Zero;
        try
        {
            if (WlanEnumInterfaces(client, IntPtr.Zero, out list) != 0) return null;
            var count = Marshal.ReadInt32(list);
            var itemSize = Marshal.SizeOf<WLAN_INTERFACE_INFO>();
            var first = list + 8; // dwNumberOfItems + dwIndex
            for (var i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<WLAN_INTERFACE_INFO>(first + i * itemSize);
                if (info.isState != wlan_interface_state_connected) continue;
                var guid = info.InterfaceGuid;
                if (WlanQueryInterface(client, ref guid, wlan_intf_opcode_current_connection, IntPtr.Zero, out _, out var data, IntPtr.Zero) != 0) continue;
                try
                {
                    var attr = Marshal.PtrToStructure<WLAN_CONNECTION_ATTRIBUTES>(data);
                    var a = attr.wlanAssociationAttributes;
                    var ssid = Encoding.UTF8.GetString(a.dot11Ssid.ucSSID, 0, (int)Math.Min(a.dot11Ssid.uSSIDLength, 32u));
                    int? channel = null;
                    if (WlanQueryInterface(client, ref guid, wlan_intf_opcode_channel_number, IntPtr.Zero, out _, out var ch, IntPtr.Zero) == 0)
                    {
                        channel = Marshal.ReadInt32(ch);
                        WlanFreeMemory(ch);
                    }
                    return new WifiInfo(ssid, (int)a.wlanSignalQuality, a.ulRxRate / 1000.0, a.ulTxRate / 1000.0, Phy(a.dot11PhyType), channel);
                }
                finally { WlanFreeMemory(data); }
            }
            return null;
        }
        finally
        {
            if (list != IntPtr.Zero) WlanFreeMemory(list);
            WlanCloseHandle(client, IntPtr.Zero);
        }
    }
}
