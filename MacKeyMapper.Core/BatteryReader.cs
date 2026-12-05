using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MacKeyMapper.Core;

/// <summary>Estado da bateria do Magic Keyboard.</summary>
/// <param name="Present">Algum teclado Apple presente (Bluetooth ou USB).</param>
/// <param name="Percent">Carga 0–100, ou null quando indisponível (ex.: só no cabo).</param>
/// <param name="Charging">true quando o teclado está no cabo (enumeração USB presente).</param>
public readonly record struct BatteryStatus(bool Present, int? Percent, bool Charging)
{
    public static readonly BatteryStatus None = new(false, null, false);
}

/// <summary>
/// Lê a bateria do Magic Keyboard direto do HID. O Windows não expõe a carga
/// como propriedade para este teclado (HID clássico por Bluetooth), então lemos
/// o relatório de entrada da coleção de energia (usage page 0x85 Battery System,
/// usage 0x65 AbsoluteStateOfCharge). A % só vem pelo Bluetooth (VID 004C);
/// no cabo (VID 05AC) não há essa usage, mas a própria presença do aparelho USB
/// indica que está carregando.
/// </summary>
public static class BatteryReader
{
    private const ushort AppleBluetoothVid = 0x004C;
    private const ushort AppleUsbVid = 0x05AC;
    private const ushort BatterySystemPage = 0x85;
    private const ushort AbsoluteStateOfCharge = 0x65;

    /// <summary>Faz uma leitura ao vivo. Nunca lança; devolve None em falha.</summary>
    public static BatteryStatus Read()
    {
        try { return ReadCore(); }
        catch { return BatteryStatus.None; }
    }

    private static BatteryStatus ReadCore()
    {
        bool present = false, charging = false;
        int? percent = null;

        HidNative.HidD_GetHidGuid(out Guid hidGuid);
        IntPtr set = HidNative.SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero,
            HidNative.DIGCF_PRESENT | HidNative.DIGCF_DEVICEINTERFACE);
        if (set == new IntPtr(-1)) return BatteryStatus.None;

        try
        {
            var ifd = new HidNative.SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<HidNative.SP_DEVICE_INTERFACE_DATA>() };
            for (int i = 0; HidNative.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, i, ref ifd); i++)
            {
                int req = 0;
                HidNative.SetupDiGetDeviceInterfaceDetail(set, ref ifd, IntPtr.Zero, 0, ref req, IntPtr.Zero);
                if (req == 0) continue;
                IntPtr detail = Marshal.AllocHGlobal(req);
                try
                {
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    int r2 = 0;
                    if (!HidNative.SetupDiGetDeviceInterfaceDetail(set, ref ifd, detail, req, ref r2, IntPtr.Zero)) continue;
                    string? path = Marshal.PtrToStringUni(detail + 4);
                    if (string.IsNullOrEmpty(path)) continue;

                    IntPtr h = Open(path);
                    if (h == new IntPtr(-1)) continue;
                    try
                    {
                        var at = new HidNative.HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HidNative.HIDD_ATTRIBUTES>() };
                        if (!HidNative.HidD_GetAttributes(h, ref at)) continue;
                        if (at.ProductID != 0x0321) continue;                  // Magic Keyboard
                        if (at.VendorID != AppleBluetoothVid && at.VendorID != AppleUsbVid) continue;

                        present = true;
                        if (at.VendorID == AppleUsbVid) charging = true;       // no cabo => carregando
                        if (at.VendorID == AppleBluetoothVid && percent is null)
                        {
                            int? p = TryReadPercent(h);
                            if (p is not null) percent = p;
                        }
                    }
                    finally { HidNative.CloseHandle(h); }
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { HidNative.SetupDiDestroyDeviceInfoList(set); }

        return new BatteryStatus(present, percent, charging);
    }

    private static IntPtr Open(string path)
    {
        IntPtr h = HidNative.CreateFile(path, HidNative.GENERIC_READ | HidNative.GENERIC_WRITE,
            HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE, IntPtr.Zero, HidNative.OPEN_EXISTING, 0, IntPtr.Zero);
        if (h == new IntPtr(-1))
            h = HidNative.CreateFile(path, 0, HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
                IntPtr.Zero, HidNative.OPEN_EXISTING, 0, IntPtr.Zero);
        return h;
    }

    private static int? TryReadPercent(IntPtr h)
    {
        if (!HidNative.HidD_GetPreparsedData(h, out IntPtr pp)) return null;
        try
        {
            var caps = new HidNative.HIDP_CAPS { Reserved = new ushort[17] };
            if (HidNative.HidP_GetCaps(pp, ref caps) != HidNative.HIDP_OK) return null;
            if (caps.NumberInputValueCaps == 0 || caps.InputReportByteLength == 0) return null;

            var arr = new HidNative.HIDP_VALUE_CAPS[caps.NumberInputValueCaps];
            ushort len = caps.NumberInputValueCaps;
            if (HidNative.HidP_GetValueCaps(HidNative.HidP_Input, arr, ref len, pp) != HidNative.HIDP_OK) return null;

            var seen = new HashSet<byte>();
            foreach (var c in arr)
            {
                if (c.UsagePage != BatterySystemPage || !seen.Add(c.ReportID)) continue;
                var buf = new byte[caps.InputReportByteLength];
                buf[0] = c.ReportID;
                if (!HidNative.HidD_GetInputReport(h, buf, buf.Length)) continue;

                if (HidNative.HidP_GetUsageValue(HidNative.HidP_Input, BatterySystemPage, 0, AbsoluteStateOfCharge,
                        out uint v, pp, buf, buf.Length) == HidNative.HIDP_OK)
                    return Clamp(v);
                // fallback: a usage declarada no próprio cap
                if (HidNative.HidP_GetUsageValue(HidNative.HidP_Input, c.UsagePage, 0, c.UsageMin,
                        out uint v2, pp, buf, buf.Length) == HidNative.HIDP_OK)
                    return Clamp(v2);
            }
            return null;
        }
        finally { HidNative.HidD_FreePreparsedData(pp); }
    }

    private static int Clamp(uint v) => v > 100 ? 100 : (int)v;
}
