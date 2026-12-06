using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MacKeyMapper.Core;

/// <summary>Estado da bateria do Magic Keyboard.</summary>
/// <param name="Present">Algum teclado Apple presente (Bluetooth ou USB).</param>
/// <param name="Percent">Carga 0–100, ou null quando indisponível (ex.: só no cabo).</param>
/// <param name="Charging">true quando o teclado está no cabo: enumeração USB presente ou,
/// pelo Bluetooth, os bits "Charging"/"energia externa" do relatório de bateria.</param>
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

    /// <summary>
    /// Intervalo recomendado entre leituras. O teclado muda os bits de cabo em menos de
    /// 3 s (medido); com o caminho em cache cada leitura é só um GET_REPORT pelo Bluetooth.
    /// </summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    // Caminho da coleção de bateria do teclado pelo Bluetooth, para não varrer todos os
    // dispositivos HID a cada leitura. Some quando o teclado desconecta ou muda para o cabo.
    private static volatile string? _cachedPath;

    /// <summary>Faz uma leitura ao vivo. Nunca lança; devolve None em falha.</summary>
    public static BatteryStatus Read()
    {
        try
        {
            var path = _cachedPath;
            if (path != null)
            {
                var fast = ReadBluetoothPath(path);
                if (fast is BatteryStatus ok) return ok;
                _cachedPath = null;
            }
            return ReadCore();
        }
        catch { return BatteryStatus.None; }
    }

    /// <summary>Leitura rápida pelo caminho já conhecido; null se o caminho não serve mais.</summary>
    private static BatteryStatus? ReadBluetoothPath(string path)
    {
        IntPtr h = Open(path);
        if (h == new IntPtr(-1)) return null;
        try
        {
            var at = new HidNative.HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HidNative.HIDD_ATTRIBUTES>() };
            if (!HidNative.HidD_GetAttributes(h, ref at) || at.VendorID != AppleBluetoothVid || at.ProductID != 0x0321)
                return null;
            var (p, plugged) = TryReadBattery(h);
            if (p is null) return null;
            return new BatteryStatus(true, p, plugged);
        }
        finally { HidNative.CloseHandle(h); }
    }

    private static BatteryStatus ReadCore()
    {
        bool present = false, charging = false, usbPresent = false;
        int? percent = null;
        string? btPath = null;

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
                        if (at.VendorID == AppleUsbVid) { charging = true; usbPresent = true; } // no cabo => carregando
                        if (at.VendorID == AppleBluetoothVid && percent is null)
                        {
                            var (p, plugged) = TryReadBattery(h);
                            if (p is not null) { percent = p; btPath = path; }
                            if (plugged) charging = true;
                        }
                    }
                    finally { HidNative.CloseHandle(h); }
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { HidNative.SetupDiDestroyDeviceInfoList(set); }

        // Cache só no caso comum (só Bluetooth). Com o teclado também no USB, a leitura
        // rápida não veria o cabo, então segue varrendo tudo.
        _cachedPath = usbPresent ? null : btPath;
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

    // Bits do mesmo relatório (page 0x85), observados no Magic Keyboard 0x0321 por Bluetooth:
    // 0x44 Charging, 0x46 Fully Charged, 0x61 = cabo/energia externa conectada.
    private const ushort UsageCharging = 0x44;
    private const ushort UsageExternalPower = 0x61;

    /// <summary>Lê a % e se o cabo está ligado (energia externa ou carregando).</summary>
    private static (int? Percent, bool Plugged) TryReadBattery(IntPtr h)
    {
        if (!HidNative.HidD_GetPreparsedData(h, out IntPtr pp)) return (null, false);
        try
        {
            var caps = new HidNative.HIDP_CAPS { Reserved = new ushort[17] };
            if (HidNative.HidP_GetCaps(pp, ref caps) != HidNative.HIDP_OK) return (null, false);
            if (caps.NumberInputValueCaps == 0 || caps.InputReportByteLength == 0) return (null, false);

            var arr = new HidNative.HIDP_VALUE_CAPS[caps.NumberInputValueCaps];
            ushort len = caps.NumberInputValueCaps;
            if (HidNative.HidP_GetValueCaps(HidNative.HidP_Input, arr, ref len, pp) != HidNative.HIDP_OK) return (null, false);

            var seen = new HashSet<byte>();
            foreach (var c in arr)
            {
                if (c.UsagePage != BatterySystemPage || !seen.Add(c.ReportID)) continue;
                var buf = new byte[caps.InputReportByteLength];
                buf[0] = c.ReportID;
                if (!HidNative.HidD_GetInputReport(h, buf, buf.Length)) continue;

                var flags = ReadFlags(pp, buf);
                uint? soc = null;
                if (HidNative.HidP_GetUsageValue(HidNative.HidP_Input, BatterySystemPage, 0, AbsoluteStateOfCharge,
                        out uint v, pp, buf, buf.Length) == HidNative.HIDP_OK)
                    soc = v;
                // fallback: a usage declarada no próprio cap
                else if (HidNative.HidP_GetUsageValue(HidNative.HidP_Input, c.UsagePage, 0, c.UsageMin,
                        out uint v2, pp, buf, buf.Length) == HidNative.HIDP_OK)
                    soc = v2;
                var (pct, plugged) = Interpret(soc, flags);
                if (pct is not null || plugged) return (pct, plugged);
            }
            return (null, false);
        }
        finally { HidNative.HidD_FreePreparsedData(pp); }
    }

    private static ushort[] ReadFlags(IntPtr pp, byte[] report)
    {
        var usages = new ushort[16];
        uint n = (uint)usages.Length;
        if (HidNative.HidP_GetUsages(HidNative.HidP_Input, BatterySystemPage, 0, usages, ref n, pp, report, report.Length) != HidNative.HIDP_OK)
            return Array.Empty<ushort>();
        return usages[..(int)n];
    }

    /// <summary>
    /// Interpreta o relatório de bateria do Bluetooth: a carga (0–100) e os bits ligados
    /// da página 0x85. "No cabo" = Charging (0x44) ou energia externa (0x61). Fully
    /// Charged (0x46) sozinho não indica cabo (aparece também com o teclado cheio e sem cabo).
    /// Separado do HID para poder ser testado.
    /// </summary>
    public static (int? Percent, bool Plugged) Interpret(uint? stateOfCharge, IEnumerable<ushort> flags)
    {
        bool plugged = false;
        foreach (var u in flags)
            if (u == UsageCharging || u == UsageExternalPower) plugged = true;
        return (stateOfCharge is uint v ? Clamp(v) : null, plugged);
    }

    private static int Clamp(uint v) => v > 100 ? 100 : (int)v;
}
