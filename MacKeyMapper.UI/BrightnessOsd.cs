using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.ComponentModel;
using System.Windows.Threading;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace MacKeyMapper.UI;

/// <summary>
/// Indicador de brilho na tela, no estilo do indicador de brilho/volume do Windows 11:
/// pílula arredondada centralizada acima da barra de tarefas, com ícone de sol e uma
/// barra fina (sem número), que aparece com fade + leve subida e some sozinha.
/// Medidas em DIPs (escala do Windows 100%). Não rouba o foco e deixa os cliques passarem.
/// </summary>
public sealed class BrightnessOsd : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20;
    private const int WS_EX_TOOLWINDOW = 0x80;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    // Medidas aproximadas do indicador nativo do Windows 11 (ajustar lado a lado se preciso).
    private const double PillWidth = 170;
    private const double PillHeight = 46;
    private const double PillRadius = 8;
    private const double ShadowMargin = 12;         // espaço transparente para a sombra
    private const double GapAboveTaskbar = 12; // distância entre a pílula e a área de trabalho
    private const double TrackWidth = 111;
    private const double IconSize = 13;

    private static readonly Duration FadeIn = new(TimeSpan.FromMilliseconds(200));
    private static readonly Duration SlideOut = new(TimeSpan.FromMilliseconds(170));
    private static readonly TimeSpan ShowTime = TimeSpan.FromMilliseconds(1800);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private readonly Border _fill;
    private readonly Grid _root = new();
    private readonly Border _card;
    private readonly Border _track;
    private readonly TextBlock _sun;
    private readonly TranslateTransform _slide = new(0, 0);
    private readonly DispatcherTimer _hideTimer;
    private bool _hiding;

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

        // Ícone "Brilho" do Segoe Fluent Icons (E706), como no indicador nativo.
        _sun = new TextBlock
        {
            Text = "",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = IconSize,
            Width = IconSize + 4,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        _fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Height = 4 };
        _track = new Border
        {
            Width = TrackWidth,
            Height = 4,
            CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0),
            Child = _fill,
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(_sun);
        row.Children.Add(_track);

        _card = new Border
        {
            Width = PillWidth,
            Height = PillHeight,
            CornerRadius = new CornerRadius(PillRadius),
            Padding = new Thickness(14, 0, 14, 0),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(ShadowMargin),
            RenderTransform = _slide,
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Opacity = 0.30, Direction = 270 },
            Child = row,
        };
        _root.Children.Add(_card);
        Content = _root;
        DependencyPropertyDescriptor.FromProperty(TopProperty, typeof(Window)).AddValueChanged(this, UpdateClip);

        _hideTimer = new DispatcherTimer { Interval = ShowTime };
        _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); SlideOutAndHide(); };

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

        _hideTimer.Stop();
        _hideTimer.Start();

        bool wasHidden = !IsVisible || _hiding;
        _hiding = false;
        BeginAnimation(TopProperty, null); // cancela uma descida em andamento
        if (!IsVisible) { Opacity = 0; Show(); }
        UpdateLayout();
        PositionAboveTaskbar();

        if (wasHidden) AnimateIn();
    }

    private void PositionAboveTaskbar()
    {
        // A janela inclui a margem da sombra; a pílula fica GapAboveTaskbar acima da área de trabalho.
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Bottom - ActualHeight + ShadowMargin - GapAboveTaskbar;
    }

    private void AnimateIn()
    {
        _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, FadeIn)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, FadeIn)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    // Some descendo e sendo recortado pela barra de tarefas (como o indicador nativo).
    private void SlideOutAndHide()
    {
        _hiding = true;
        var slide = new DoubleAnimation(Top, TaskbarTop() + 2, SlideOut)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
        };
        slide.Completed += (_, _) =>
        {
            if (!_hiding) return; // foi mostrado de novo durante a animação
            _hiding = false;
            BeginAnimation(TopProperty, null);
            _root.Clip = null;
            Hide();
        };
        BeginAnimation(TopProperty, slide);
    }

    // Enquanto desce, a parte abaixo da área de trabalho fica invisível (recorte pela barra).
    private void UpdateClip(object? sender, EventArgs e)
    {
        if (!_hiding) { _root.Clip = null; return; }
        double visible = Math.Clamp(TaskbarTop() - Top, 0, ActualHeight);
        _root.Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, visible));
    }

    // Topo real da barra de tarefas (em DIPs, para qualquer escala/DPI). Usa a janela
    // Shell_TrayWnd; se não achar, cai na área de trabalho do Windows.
    private double TaskbarTop()
    {
        double fallback = SystemParameters.WorkArea.Bottom;
        try
        {
            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero || !GetWindowRect(tray, out RECT r)) return fallback;
            double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;
            return r.Top * scale;
        }
        catch { return fallback; }
    }

    private void ApplyTheme()
    {
        bool light = IsLightTheme();
        var fg = light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
        var accent = SystemParameters.WindowGlassColor;
        if (accent.A == 0) accent = Color.FromRgb(0x00, 0x67, 0xC0);

        _card.Background = new SolidColorBrush(light ? Color.FromArgb(0xF2, 0xF3, 0xF3, 0xF3) : Color.FromArgb(0xF2, 0x2B, 0x2B, 0x2B));
        _card.BorderBrush = new SolidColorBrush(light ? Color.FromArgb(0x1F, 0, 0, 0) : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        _track.Background = new SolidColorBrush(light ? Color.FromArgb(0x4D, 0, 0, 0) : Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF));
        _fill.Background = new SolidColorBrush(GetAccentColor(light) ?? accent);
        _sun.Foreground = new SolidColorBrush(fg);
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
