using System;
using Microsoft.Win32;

namespace MacKeyMapper.Core;

/// <summary>
/// Detecta se o descritor HID em cache do teclado Bluetooth já foi ajustado para
/// entregar fn/Lock como F24/F23 (sem driver de kernel).
///
/// O Windows guarda o descritor em
/// HKLM\SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices\&lt;MAC&gt;\
/// CachedServices e DynamicCachedServices. O patch troca, no mesmo tamanho,
/// a página vendor 0xFF01/0x03 por Keyboard 0x73 (F24).
/// </summary>
public static class FnDescriptorPatch
{
    private const string DevicesKey = @"SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices";
    private const int AppleVid = 0x004C;

    // PIDs conhecidos de Magic Keyboard com fn vendor 0xFF01/0x03.
    private static readonly int[] KeyboardPids = { 0x0321, 0x029C, 0x029F };

    // 06 07 00 09 73 81 02 = Usage Page (Keyboard), Usage 0x73 (F24), Input.
    private static readonly byte[] PatchedFn = { 0x06, 0x07, 0x00, 0x09, 0x73, 0x81, 0x02 };

    // 06 01 FF 09 03 81 02 = Usage Page (vendor 0xFF01), Usage 0x03, Input (fn original, sem patch).
    private static readonly byte[] OrigFn = { 0x06, 0x01, 0xFF, 0x09, 0x03, 0x81, 0x02 };

    /// <summary>Nome da tarefa agendada (SYSTEM) que reaplica o patch sem UAC.</summary>
    public const string AutoPatchTaskName = @"MacKeyMapper\AutoPatchFn";

    // A leitura do registro é barata, mas o estado é consultado a cada segundo
    // pela interface; um cache curto evita varrer as chaves sem necessidade.
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(10);
    private static readonly object CacheLock = new();
    private static bool _cached;
    private static DateTime _cachedAt;

    /// <summary>True se algum Magic Keyboard pareado tem o patch aplicado.</summary>
    /// <param name="force">Ignora o cache (usado ao aplicar/restaurar o patch).</param>
    public static bool IsApplied(bool force = false)
    {
        lock (CacheLock)
        {
            if (!force && _cached && DateTime.UtcNow - _cachedAt < CacheTtl)
                return _cached;

            _cached = Scan();
            _cachedAt = DateTime.UtcNow;
            return _cached;
        }
    }

    private static bool Scan() => AnyKeyboard(PatchedFn);

    /// <summary>
    /// True se existe um Magic Keyboard Apple pareado cujo descritor ainda NÃO foi
    /// ajustado (ou seja, continua com os bytes originais do fn). É o gatilho para a
    /// auto-aplicação: teclado novo ou re-pareado perde o patch do cache.
    /// </summary>
    public static bool HasUnpatchedKeyboard() => AnyKeyboard(OrigFn);

    /// <summary>Varre os teclados Apple pareados procurando a assinatura <paramref name="signature"/>.</summary>
    private static bool AnyKeyboard(byte[] signature)
    {
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(DevicesKey);
            if (root == null) return false;

            foreach (var mac in root.GetSubKeyNames())
            {
                using var dev = root.OpenSubKey(mac);
                if (dev == null) continue;

                if (dev.GetValue("VID") is not int vid || vid != AppleVid) continue;
                if (dev.GetValue("PID") is not int pid || Array.IndexOf(KeyboardPids, pid) < 0) continue;

                foreach (var sub in new[] { "CachedServices", "DynamicCachedServices" })
                {
                    using var services = dev.OpenSubKey(sub);
                    if (services == null) continue;

                    foreach (var name in services.GetValueNames())
                    {
                        if (services.GetValue(name) is byte[] data && Contains(data, signature))
                            return true;
                    }
                }
            }
        }
        catch
        {
            // Sem acesso ao registro: trata como não encontrado.
        }

        return false;
    }

    private static bool Contains(byte[] haystack, byte[] needle)
    {
        for (int i = 0; i <= haystack.Length - needle.Length; i++)
        {
            bool ok = true;
            for (int j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j]) { ok = false; break; }
            }
            if (ok) return true;
        }
        return false;
    }
}
