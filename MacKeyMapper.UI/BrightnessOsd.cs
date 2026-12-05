using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace MacKeyMapper.UI;

/// <summary>
/// Indicador de brilho na tela, no estilo do indicador de volume do Windows 11:
/// pílula arredondada acima da barra de tarefas, com ícone de sol, barra e valor.
/// Não rouba o foco e deixa os cliques passarem.
/// </summary>
public sealed class BrightnessOsd : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20;
    private const int WS_EX_TOOLWINDOW = 0x80;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private readonly Border _fill;
    private readonly TextBlock _value;
    private readonly Border _card;
    private readonly Border _track;
    private readonly TextBlock _sun;
    private readonly DispatcherTimer _hideTimer;
    private const double TrackWidth = 120;

    public BrightnessOsd()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;

        _sun = new TextBlock
        {
            Text = "", // Segoe Fluent Icons / MDL2: Brightness
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 14, 0),
        };

        _fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Height = 4 };
        _track = new Border
        {
            Width = TrackWidth,
            Height = 4,
            CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _fill,
        };

        _value = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 14,
            Width = 30,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0),
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_sun);
        row.Children.Add(_track);
        row.Children.Add(_value);

        _card = new Border
        {
            CornerRadius = new CornerRadius(24),
            Padding = new Thickness(18, 13, 18, 13),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(12), // espaço para a sombra
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 16, ShadowDepth = 2, Opacity = 0.28, Direction = 270,
            },
            Child = row,
        };
        Content = _card;

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
        _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); Hide(); };

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        };
    }

    /// <summary>Mostra o indicador com o valor (0–100) e reinicia o tempo de exibição.</summary>
    public void ShowValue(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        ApplyTheme();

        _fill.Width = TrackWidth * percent / 100.0;
        _value.Text = percent.ToString();

        if (!IsVisible) Show();
        UpdateLayout();
        PositionAboveTaskbar();

        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void PositionAboveTaskbar()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Bottom - ActualHeight - 36;
    }

    private void ApplyTheme()
    {
        bool light = IsLightTheme();
        var fg = light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
        var accent = SystemParameters.WindowGlassColor;
        if (accent.A == 0) accent = Color.FromRgb(0x00, 0x67, 0xC0);

        _card.Background = new SolidColorBrush(light ? Color.FromArgb(0xF2, 0xF9, 0xF9, 0xF9) : Color.FromArgb(0xF2, 0x2C, 0x2C, 0x2C));
        _card.BorderBrush = new SolidColorBrush(light ? Color.FromArgb(0x1F, 0, 0, 0) : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        _track.Background = new SolidColorBrush(light ? Color.FromArgb(0x72, 0, 0, 0) : Color.FromArgb(0x8B, 0xFF, 0xFF, 0xFF));
        _fill.Background = new SolidColorBrush(GetAccentColor(light) ?? accent);
        _sun.Foreground = _value.Foreground = new SolidColorBrush(fg);
    }

    private static bool IsLightTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is int v && v != 0;
        }
        catch { return false; }
    }

    /// <summary>Cor de destaque do Windows (a mesma da barra de volume).</summary>
    private static Color? GetAccentColor(bool light)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
            if (key?.GetValue("AccentPalette") is byte[] p && p.Length >= 32)
            {
                // Paleta: 8 cores RGBA. Tema claro usa um tom mais escuro (índice 4),
                // tema escuro um tom mais claro (índice 1), como o shell faz.
                int i = (light ? 4 : 1) * 4;
                return Color.FromRgb(p[i], p[i + 1], p[i + 2]);
            }
        }
        catch { /* usa o padrão */ }
        return null;
    }
}
