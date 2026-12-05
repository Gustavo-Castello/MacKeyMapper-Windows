using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MacKeyMapper.Core;

/// <summary>
/// Ajuste de brilho.
/// <para>
/// Primeiro tenta o painel interno do notebook pela WMI (<c>WmiMonitorBrightnessMethods</c>),
/// que é o mesmo caminho das teclas de brilho do próprio notebook. Só quando não há
/// painel interno (desktop) recorre ao DDC/CI via Dxva2, que alcança monitores externos.
/// </para>
/// <para>
/// Antes o Dxva2 vinha primeiro: em notebook com monitor externo ele mudava o brilho
/// do monitor externo, e não o da tela do notebook.
/// </para>
/// </summary>
public static class MonitorBrightness
{
    /// <summary>
    /// Disparado depois de ajustar o brilho, com o novo valor (0–100) quando
    /// conhecido. A interface usa para mostrar o indicador na tela.
    /// </summary>
    public static event Action<int>? BrightnessChanged;

    /// <summary>
    /// Soma <paramref name="delta"/> (em %) ao brilho. Retorna false (com mensagem)
    /// quando nenhum display oferece o recurso.
    /// </summary>
    public static bool TryAdjust(int delta, out string? error)
    {
        if (TryAdjustInternalPanel(delta, out error, out int novo))
        {
            BrightnessChanged?.Invoke(novo);
            return true;
        }
        return TryAdjustDdc(delta, out error);
    }

    /// <summary>Brilho atual do painel interno (0–100), ou null se não houver.</summary>
    public static int? GetInternalPanelBrightness()
    {
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(
                @"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
            foreach (System.Management.ManagementObject mo in searcher.Get())
            {
                using (mo) return Convert.ToInt32(mo["CurrentBrightness"]);
            }
        }
        catch { /* sem WMI de brilho */ }
        return null;
    }

    private static bool TryAdjustInternalPanel(int delta, out string? error, out int novo)
    {
        error = null;
        novo = 0;
        int? atual = GetInternalPanelBrightness();
        if (atual is null)
        {
            error = "Sem painel interno com controle de brilho.";
            return false;
        }

        int alvo = Math.Clamp(atual.Value + delta, 0, 100);
        novo = alvo;
        if (alvo == atual.Value) return true;

        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(
                @"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
            bool ok = false;
            foreach (System.Management.ManagementObject mo in searcher.Get())
            {
                using (mo)
                {
                    // WmiSetBrightness(Timeout em segundos, Brightness em %)
                    mo.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)alvo });
                    ok = true;
                }
            }
            if (!ok) error = "Sem painel interno com controle de brilho.";
            return ok;
        }
        catch (Exception ex)
        {
            error = "Falha ao ajustar o brilho do painel interno: " + ex.Message;
            return false;
        }
    }

    private static bool TryAdjustDdc(int delta, out string? error)
    {
        error = null;
        int ajustados = 0;
        var falhas = new List<string>();

        try
        {
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr hdc, ref NativeMethods.RECT rect, IntPtr data) =>
            {
                if (!NativeMethods.GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint quantidade) || quantidade == 0)
                {
                    return true;
                }

                var monitores = new NativeMethods.PHYSICAL_MONITOR[quantidade];
                if (!NativeMethods.GetPhysicalMonitorsFromHMONITOR(hMonitor, quantidade, monitores))
                {
                    return true;
                }

                try
                {
                    foreach (var monitor in monitores)
                    {
                        if (!NativeMethods.GetMonitorBrightness(monitor.hPhysicalMonitor,
                                out _, out uint atual, out uint maximo) || maximo == 0)
                        {
                            continue;
                        }

                        long alvo = (long)atual + delta;
                        if (alvo < 0) alvo = 0;
                        if (alvo > maximo) alvo = maximo;

                        if (alvo != atual && NativeMethods.SetMonitorBrightness(monitor.hPhysicalMonitor, (uint)alvo))
                        {
                            ajustados++;
                        }
                        else if (alvo != atual)
                        {
                            falhas.Add($"Falha ao definir brilho ({Marshal.GetLastWin32Error()}).");
                        }
                    }
                }
                finally
                {
                    NativeMethods.DestroyPhysicalMonitors(quantidade, monitores);
                }

                return true;
            }, IntPtr.Zero);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }

        if (ajustados > 0)
        {
            return true;
        }

        error = falhas.Count > 0
            ? string.Join(" ", falhas)
            : "Nenhum monitor com controle de brilho. O brilho só funciona no display interno do notebook.";
        return false;
    }
}
