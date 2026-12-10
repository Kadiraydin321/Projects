using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;

internal static class Program
{
    private static string FormatVersion(uint value) =>
        string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}", value >> 16, (value >> 8) & 255, value & 255);

    private static bool IsRunning(string name)
    {
        var processes = Process.GetProcessesByName(name);
        try { return processes.Length > 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    private static int Main(string[] args)
    {
        ushort port = 5000;
        if (args.Length < 2 || args.Length > 3 ||
            !IPAddress.TryParse(args[0], out var address) || address.AddressFamily != AddressFamily.InterNetwork ||
            args[0] != address.ToString() || IPAddress.IsLoopback(address) ||
            address.GetAddressBytes()[0] == 0 || address.GetAddressBytes()[0] >= 224 ||
            !Version.TryParse(args[1], out var expected) || expected.Build < 0 || expected.Revision != -1 ||
            (args.Length == 3 && (!ushort.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out port) || port == 0)))
        {
            Console.Error.WriteLine("Kullanım: HarogicEthernetProbe <cihaz IPv4> <onaylı SDK sürümü> [cihaz portu, varsayılan 5000]");
            return 2;
        }
        try
        {
            if (IsRunning("SAStudio4") || IsRunning("SAStudio"))
            {
                Console.Error.WriteLine("Önce SAStudio'yu ve aynı cihaza erişen diğer uygulamaları kapat.");
                return 3;
            }
            if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "htra_api.dll")))
            {
                Console.Error.WriteLine("Onaylı HAROGIC SDK dosyası bu aracın yanında bulunamadı.");
                return 4;
            }
            string api = FormatVersion(unchecked((uint)HtraApi.Get_APIVersion()));
            if (!string.Equals(api, expected.ToString(3), StringComparison.Ordinal))
            {
                Console.Error.WriteLine("SDK sürümü eşleşmedi: " + api + ". Cihaza bağlanılmadı.");
                return 4;
            }
            var boot = new HtraApi.BootProfile_TypeDef
            {
                DevicePowerSupply = HtraApi.DevicePowerSupply_TypeDef.USBPortAndPowerPort,
                PhysicalInterface = HtraApi.PhysicalInterface_TypeDef.ETH,
                ETH_IPVersion = HtraApi.IPVersion_TypeDef.IPv4,
                ETH_RemotePort = port,
                ETH_ReadTimeOut = 5000,
                ETH_IPAddress = new byte[16]
            };
            address.GetAddressBytes().CopyTo(boot.ETH_IPAddress, 0);
            var result = new HtraApi.BootInfo_TypeDef();
            var device = IntPtr.Zero;
            try
            {
                int status = HtraApi.Device_Open(ref device, 0, ref boot, ref result);
                if (status != 0 || device == IntPtr.Zero)
                {
                    Console.Error.WriteLine("Doğrudan Ethernet bağlantısı doğrulanamadı. HTRA kodu: " + status +
                        "; açılış ayrıntısı: " + string.Join(",", result.ErrorCodes ?? Enumerable.Empty<int>()) + ".");
                    return 5;
                }
                Console.WriteLine("Doğrudan Ethernet kimliği okundu. Model kodu: " + result.DeviceInfo.Model +
                    "; donanım: " + result.DeviceInfo.HardwareVersion + "; API: " + api +
                    "; MCU: " + FormatVersion(result.DeviceInfo.MFWVersion) +
                    "; FPGA: " + FormatVersion(result.DeviceInfo.FFWVersion) + "; BUS: " + FormatVersion(result.BusVersion) + ".");
                return 0;
            }
            finally
            {
                if (device != IntPtr.Zero) HtraApi.Device_Close(ref device);
            }
        }
        catch (Exception e) when (e is DllNotFoundException || e is BadImageFormatException || e is EntryPointNotFoundException ||
                                  e is System.ComponentModel.Win32Exception || e is InvalidOperationException)
        {
            Console.Error.WriteLine("SDK veya bağlantı hazırlığı başarısız: " + e.Message);
            return 6;
        }
    }
}
