using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using MacKeyMapper.Core;
using Microsoft.Win32;

namespace MacKeyMapper.UI;

/// <summary>
/// Tema claro/escuro. Troca os pincéis de App.xaml (usados com DynamicResource, então
/// janelas abertas mudam na hora) e a barra de título das janelas.
/// </summary>
public static class Theme
{
    public static bool IsDark { get; private set; }

    /// <summary>Tema de apps do Windows (Configurações → Personalização → Cores).</summary>
    public static bool WindowsIsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    /// <summary>Aplica a preferência ("auto", "light" ou "dark") ao app inteiro.</summary>
    public static void Apply(string? preference)
    {
        var app = System.Windows.Application.Current;
        if (app == null) return;
        IsDark = ThemePalette.ResolveDark(preference, WindowsIsDark());
        foreach (var (key, hex) in ThemePalette.For(IsDark))
        {
            var (r, g, b) = ThemePalette.Parse(hex);
            var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
            brush.Freeze();
            app.Resources[key] = brush;
        }
        foreach (Window w in app.Windows) ApplyTitleBar(w);
    }

    /// <summary>Liga a barra de título escura (Windows 10 20H1+ e 11) conforme o tema.</summary>
    public static void ApplyTitleBar(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            int on = IsDark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkModeOld, ref on, sizeof(int));
        }
        catch { /* versão do Windows sem suporte: fica a barra padrão */ }
    }

    /// <summary>Chamado no construtor das janelas: barra de título no tema certo desde o início.</summary>
    public static void Attach(Window window)
        => window.SourceInitialized += (_, _) => ApplyTitleBar(window);

    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeOld = 19;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
