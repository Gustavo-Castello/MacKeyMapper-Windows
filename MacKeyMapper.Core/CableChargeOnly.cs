using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace MacKeyMapper.Core;

/// <summary>
/// Modo "cabo só carrega". No cabo USB o Magic Keyboard vira outro aparelho (VID 05AC)
/// cujo fn o Windows não entrega a programas comuns. Com este modo, uma política padrão
/// do Windows (Device Installation Restrictions → DenyDeviceIDs) impede que o teclado
/// seja instalado como USB: o cabo só carrega e o teclado continua no Bluetooth, onde o
/// ajuste do fn funciona. Ligar/desligar exige administrador (script
/// installer/cable-charge-only.ps1, rodado com UAC); ler o estado não.
/// </summary>
public static class CableChargeOnly
{
    public const string ScriptName = "cable-charge-only.ps1";

    private const string ListKey = @"SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions\DenyDeviceIDs";

    /// <summary>IDs USB (Apple VID 05AC) dos Magic Keyboards tratados pelo script.</summary>
    public static readonly string[] UsbIds =
    {
        @"USB\VID_05AC&PID_0321", @"USB\VID_05AC&PID_029C", @"USB\VID_05AC&PID_029F",
    };

    /// <summary>true quando a política bloqueia algum teclado Apple via USB.</summary>
    public static bool IsEnabled()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(ListKey);
            if (k == null) return false;
            return k.GetValueNames()
                .Select(n => k.GetValue(n) as string)
                .Any(v => v != null && UsbIds.Contains(v, StringComparer.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    /// <summary>Procura o script ao lado do app instalado (app\..\tools) ou no repositório (dev).</summary>
    public static string? FindScript()
    {
        string exeDir = AppContext.BaseDirectory;
        string[] cands =
        {
            Path.Combine(exeDir, "..", "tools", ScriptName),
            Path.Combine(exeDir, "tools", ScriptName),
            Path.Combine(exeDir, "..", "..", "..", "..", "installer", ScriptName),
            Path.Combine(exeDir, "..", "..", "..", "..", "..", "installer", ScriptName),
        };
        foreach (var c in cands)
        {
            try { string full = Path.GetFullPath(c); if (File.Exists(full)) return full; }
            catch { /* tenta o próximo */ }
        }
        return null;
    }

    /// <summary>
    /// Liga/desliga o modo rodando o script com UAC e espera terminar (até 60 s).
    /// Devolve o estado final lido do registro. Bloqueante: chame fora da thread de UI.
    /// </summary>
    public static bool Set(bool enable)
    {
        var script = FindScript();
        if (script == null) return IsEnabled();
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" {(enable ? "-Enable" : "-Disable")} -Quiet")
            {
                UseShellExecute = true, // necessário para Verb=runas
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            p?.WaitForExit(60_000);
        }
        catch { /* UAC cancelado */ }
        return IsEnabled();
    }
}
