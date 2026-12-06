using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using MacKeyMapper.Core;
using Brush = System.Windows.Media.Brush;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;
using Color = System.Windows.Media.Color;
using DataGridCellEditEndingEventArgs = System.Windows.Controls.DataGridCellEditEndingEventArgs;
using DataGridEditAction = System.Windows.Controls.DataGridEditAction;

namespace MacKeyMapper.UI;

/// <summary>
/// Janela principal de configuração dos mapeamentos de teclas.
/// As alterações são salvas e aplicadas automaticamente (sem botão Salvar).
/// </summary>
public partial class MainWindow : Window
{
    private readonly AppConfig _config;
    private readonly KeyMapperOptions _options;
    private readonly KeyRemapper _remapper;
    private readonly KeyboardHook _hook;

    private readonly ObservableCollection<KeyMap> _workingMaps = new();
    private bool _loadingStartup;
    private bool _allowClose;
    private bool _ready;   // libera o auto-save depois da carga inicial

    private static readonly Brush Verde = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));
    private static readonly Brush Ambar = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06));
    private static readonly Brush Cinza = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));
    private static readonly Brush BatVerde = new SolidColorBrush(Color.FromRgb(0x19, 0xA3, 0x4A));
    private static readonly Brush BatAmbar = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06));
    private static readonly Brush BatVermelho = new SolidColorBrush(Color.FromRgb(0xE2, 0x3B, 0x3B));
    private const double BatTrackWidth = 21.0;
    private bool _batBusy;

    public MainWindow(AppConfig config, KeyMapperOptions options, KeyRemapper remapper, KeyboardHook hook)
    {
        InitializeComponent();
        Theme.Attach(this);

        // Tamanho padrão alto o bastante para os Ajustes rápidos caberem sem rolagem,
        // mas nunca maior que a área útil da tela (notebooks, escala de 125–150%).
        var area = SystemParameters.WorkArea;
        MinHeight = Math.Min(MinHeight, area.Height - 24);
        MinWidth = Math.Min(MinWidth, area.Width - 24);
        Height = Math.Min(Height, area.Height - 24);
        Width = Math.Min(Width, area.Width - 24);
        _config = config;
        _options = options;
        _remapper = remapper;
        _hook = hook;

        MapsGrid.ItemsSource = _workingMaps;
        RefreshMaps();
        UpdateStatus();

        _loadingStartup = true;
        StartWithWindowsCheck.IsChecked = StartupRegistrar.IsEnabled();
        AppleShortcutsCheck.IsChecked = _options.AppleEditingShortcuts;
        AppleFullCheck.IsChecked = _options.AppleFullMode;
        BatteryIconCheck.IsChecked = _options.ShowBatteryTrayIcon;
        CableChargeOnlyCheck.IsChecked = CableChargeOnly.IsEnabled();
        foreach (var (code, name) in Loc.Choices)
            LanguageCombo.Items.Add(new System.Windows.Controls.ComboBoxItem { Content = name, Tag = code });
        foreach (System.Windows.Controls.ComboBoxItem item in LanguageCombo.Items)
            if ((string)item.Tag == _options.Language) LanguageCombo.SelectedItem = item;
        foreach (var code in ThemePalette.Choices)
        {
            var item = new System.Windows.Controls.ComboBoxItem { Content = Loc.T("theme." + code), Tag = code };
            ThemeCombo.Items.Add(item);
            if (code == (_options.Theme ?? "auto")) ThemeCombo.SelectedItem = item;
        }
        if (ThemeCombo.SelectedItem == null) ThemeCombo.SelectedIndex = 0;
        _loadingStartup = false;

        // Salva e aplica automaticamente quando a lista muda (add/remove/editar linha).
        _workingMaps.CollectionChanged += OnMapsChanged;
        _ready = true;

        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => UpdateStatus();
        timer.Start();

        SetSaved(Loc.T("win.saved.auto"), Cinza);

        // Bateria no cabeçalho: leitura inicial + atualização a cada 2 s (fora da thread de UI).
        UpdateBattery();
        var batTimer = new System.Windows.Threading.DispatcherTimer { Interval = BatteryReader.PollInterval };
        batTimer.Tick += (_, _) => UpdateBattery();
        batTimer.Start();

        // A janela é recriada a cada abertura; sem parar os timers, os da janela fechada
        // continuariam lendo a bateria em segundo plano.
        Closed += (_, _) => { timer.Stop(); batTimer.Stop(); };
    }

    /// <summary>Lê a carga do teclado (fora da thread de UI) e atualiza a pílula no cabeçalho.</summary>
    private void UpdateBattery()
    {
        if (_batBusy) return;
        _batBusy = true;
        Task.Run(() =>
        {
            BatteryStatus s;
            try { s = BatteryReader.Read(); } catch { s = BatteryStatus.None; }
            try { Dispatcher.BeginInvoke(new Action(() => ApplyBattery(s))); } catch { /* app encerrando */ }
        });
    }

    private void ApplyBattery(BatteryStatus s)
    {
        _batBusy = false;
        BatteryBolt.Visibility = s.Charging ? Visibility.Visible : Visibility.Collapsed;

        if (!s.Present)
        {
            BatteryText.Text = "—";
            BatteryChip.ToolTip = Loc.T("win.battery.none");
            BatteryFill.Width = 0;
            return;
        }

        if (s.Percent is int p)
        {
            BatteryFill.Width = Math.Max(2.0, BatTrackWidth * Math.Clamp(p, 0, 100) / 100.0);
            BatteryFill.Background = p <= 15 ? BatVermelho : p <= 35 ? BatAmbar : BatVerde;
            BatteryText.Text = $"{p}%";
            BatteryChip.ToolTip = !s.Charging ? Loc.T("win.battery.pct", p)
                : p >= 100 ? Loc.T("win.battery.full", p) : Loc.T("win.battery.charging.pct", p);
        }
        else
        {
            // Sem porcentagem (ex.: no cabo, via USB) — mostra só o estado de carga.
            BatteryFill.Width = BatTrackWidth;
            BatteryFill.Background = BatVerde;
            BatteryText.Text = s.Charging ? Loc.T("win.battery.cable") : "—";
            BatteryChip.ToolTip = s.Charging ? Loc.T("win.battery.charging") : Loc.T("win.battery.unavailable");
        }
    }

    private void RefreshMaps()
    {
        _workingMaps.Clear();
        foreach (var m in _options.Maps) _workingMaps.Add(m);
        MapsGrid.Items.Refresh();
    }

    private void OnMapsChanged(object? sender, NotifyCollectionChangedEventArgs e) => PersistAndApply();

    /// <summary>Sincroniza, salva no disco e reaplica os mapeamentos ao vivo.</summary>
    private void PersistAndApply()
    {
        if (!_ready) return;
        _options.Maps.Clear();
        foreach (var m in _workingMaps) _options.Maps.Add(m);
        try
        {
            _config.Save(_options);
            _remapper.Reload(_options.Maps);
            SetSaved(Loc.T("win.saved.autoAt", DateTime.Now.ToString("HH:mm:ss")), Verde);
        }
        catch (Exception ex)
        {
            SetSaved(Loc.T("win.saved.fail", ex.Message), Ambar);
        }
    }

    private void SetSaved(string text, Brush color)
    {
        SavedText.Text = text;
        SavedText.Foreground = color;
    }

    private void UpdateStatus()
    {
        bool hookOk = _hook.IsRunning;
        HookDot.Fill = hookOk ? Verde : Ambar;
        HookText.Text = hookOk ? Loc.T("win.hook.active") : Loc.T("win.hook.paused");

        bool fnOk = FnConnected;
        DriverDot.Fill = fnOk ? Verde : Cinza;
        DriverText.Text = fnOk ? Loc.T("tray.status.fnOn") : Loc.T("tray.status.fnOff");
    }

    /// <summary>True quando o descritor HID do teclado já entrega fn/Lock como F24/F23.</summary>
    private bool FnConnected => FnDescriptorPatch.IsApplied();

    private bool HasConflict(KeyMap candidate, KeyMap? ignore = null) =>
        _workingMaps.Any(m => m != ignore && m.VirtualKey == candidate.VirtualKey && m.Fn == candidate.Fn);

    private void WarnConflict(KeyMap map) =>
        System.Windows.MessageBox.Show(
            Loc.T("win.dlg.exists", map.KeyLabel, map.FnLabel), Loc.T("msg.hookFailed.title"),
            MessageBoxButton.OK, MessageBoxImage.Warning);

    // Edições feitas direto na tabela (Ativo, Nome, Argumento, Suprimir) também salvam.
    private void MapsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction == DataGridEditAction.Commit)
            Dispatcher.BeginInvoke(new Action(PersistAndApply), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new AddEditMapWindow(null) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Result is { } map)
        {
            if (HasConflict(map)) { WarnConflict(map); return; }
            _workingMaps.Add(map);
            MapsGrid.SelectedItem = map;
            MapsGrid.ScrollIntoView(map);
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (MapsGrid.SelectedItem is KeyMap map) _workingMaps.Remove(map);
        else System.Windows.MessageBox.Show(Loc.T("win.dlg.selectRemove"), Loc.T("msg.hookFailed.title"),
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (MapsGrid.SelectedItem is not KeyMap map)
        {
            System.Windows.MessageBox.Show(Loc.T("win.dlg.selectEdit"), Loc.T("msg.hookFailed.title"),
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new AddEditMapWindow(map) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Result is { } editado)
        {
            int indice = _workingMaps.IndexOf(map);
            if (indice < 0) return;
            if (HasConflict(editado, ignore: map)) { WarnConflict(editado); return; }
            _workingMaps[indice] = editado;   // dispara OnMapsChanged -> salva
            MapsGrid.SelectedIndex = indice;
        }
    }

    private void MapsGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (MapsGrid.SelectedItem is KeyMap) Edit_Click(sender, e);
    }

    /// <summary>
    /// Cria os mapeamentos da fileira superior no padrão do macOS (F1..F12).
    /// Com o fn disponível, valem só sem fn (fn+F1 continua sendo F1) e o botão
    /// de bloqueio vira "bloquear a estação".
    /// </summary>
    private void ApplyTopRow_Click(object sender, RoutedEventArgs e)
    {
        bool comFn = FnConnected;
        string aviso = comFn
            ? Loc.T("win.top.fnOn")
            : Loc.T("win.top.fnOff");

        var resp = System.Windows.MessageBox.Show(
            Loc.T("win.top.ask", aviso),
            Loc.T("win.top.titleBox"),
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (resp != MessageBoxResult.Yes) return;

        bool before = _ready; _ready = false;   // aplica tudo de uma vez, salva no fim
        int mudou = MacLayout.EnsureTopRow(_workingMaps, comFn);
        _options.TopRowApplied = true;
        _ready = before;

        MapsGrid.Items.Refresh();
        PersistAndApply();
        SetSaved(Loc.T("win.top.done", mudou), Verde);
    }

    private void Detect_Click(object sender, RoutedEventArgs e)
    {
        if (!_hook.IsRunning)
        {
            System.Windows.MessageBox.Show(Loc.T("win.paused.detect"),
                "MacKeyMapper", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _hook.KeyDetected -= Hook_KeyDetected;
        _hook.KeyDetected += Hook_KeyDetected;
        _hook.DetectNextKey = true;
        SetSaved(Loc.T("win.detect.wait"), Ambar);
    }

    private void Hook_KeyDetected(int vkCode)
    {
        Dispatcher.Invoke(() =>
        {
            _hook.KeyDetected -= Hook_KeyDetected;
            string nome = SpecialKeys.IsSpecial(vkCode)
                ? SpecialKeys.Describe(vkCode) + Loc.T("win.detect.special")
                : $"0x{vkCode:X2} (decimal {vkCode})";
            SetSaved(Loc.T("win.detect.found", nome), Verde);

            var resp = System.Windows.MessageBox.Show(
                Loc.T("win.detect.ask", nome),
                Loc.T("win.detect.titleBox"), MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (resp == MessageBoxResult.Yes)
            {
                var dlg = new AddEditMapWindow(null, vkCode) { Owner = this };
                if (dlg.ShowDialog() == true && dlg.Result is { } map)
                {
                    if (HasConflict(map)) WarnConflict(map);
                    else { _workingMaps.Add(map); MapsGrid.SelectedItem = map; MapsGrid.ScrollIntoView(map); }
                }
            }
        });
    }

    private void StartWithWindows_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingStartup) return;
        bool enabled = StartWithWindowsCheck.IsChecked == true;
        StartupRegistrar.SetEnabled(enabled);
        _options.StartWithWindows = enabled;
        PersistAndApply();
    }

    private void AppleShortcuts_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingStartup) return;
        bool on = AppleShortcutsCheck.IsChecked == true;
        _hook.AppleEditingShortcuts = on;   // vale na hora
        _options.AppleEditingShortcuts = on;
        PersistAndApply();
        SetSaved(on ? Loc.T("win.mac.on") : Loc.T("win.mac.off"), Verde);
    }

    private void AppleFull_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingStartup) return;
        bool on = AppleFullCheck.IsChecked == true;
        _hook.AppleFullMode = on;   // vale na hora
        _options.AppleFullMode = on;
        PersistAndApply();
        SetSaved(on
            ? Loc.T("win.macFull.on")
            : Loc.T("win.macFull.off"), Verde);
    }

    private void BatteryIcon_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingStartup) return;
        bool on = BatteryIconCheck.IsChecked == true;
        // O App é quem cria/destrói o ícone da bandeja e salva a preferência.
        (System.Windows.Application.Current as App)?.SetBatteryIconVisible(on);
        SetSaved(on ? Loc.T("win.battery.on") : Loc.T("win.battery.off"), Verde);
    }

    private void Language_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loadingStartup || LanguageCombo.SelectedItem is not System.Windows.Controls.ComboBoxItem item) return;
        string code = (string)item.Tag;
        if (code == _options.Language) return;
        _options.Language = code;
        try { _config.Save(_options); } catch { /* segue em memória */ }
        // Trocar o idioma vale ao reabrir o app (os textos já montados não são refeitos).
        SetSaved(Loc.T("win.quick.language.sub"), Verde);
    }

    private void Theme_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loadingStartup || ThemeCombo.SelectedItem is not System.Windows.Controls.ComboBoxItem item) return;
        string code = (string)item.Tag;
        if (code == _options.Theme) return;
        _options.Theme = code;
        try { _config.Save(_options); } catch { /* segue em memória */ }
        Theme.Apply(code); // vale na hora, inclusive para esta janela
        SetSaved(Loc.T("win.theme.saved"), Verde);
    }

    private async void CableChargeOnly_Click(object sender, RoutedEventArgs e)
    {
        bool want = CableChargeOnlyCheck.IsChecked == true;
        if (System.Windows.Application.Current is not App app) return;
        CableChargeOnlyCheck.IsEnabled = false;
        SetSaved(Loc.T("win.cable.waitingAdmin"), Cinza);
        try
        {
            bool final = await app.SetCableChargeOnlyAsync(want);
            CableChargeOnlyCheck.IsChecked = final;
            if (final != want) SetSaved(Loc.T("win.cable.noChange"), Ambar);
            else SetSaved(final
                ? Loc.T("win.cable.on")
                : Loc.T("win.cable.off"), Verde);
        }
        finally { CableChargeOnlyCheck.IsEnabled = true; }
    }

    private void NerdWork_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo { FileName = e.Uri.AbsoluteUri, UseShellExecute = true }); }
        catch { /* sem navegador */ }
        e.Handled = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Hide();

    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = _config.ConfigDirectory, UseShellExecute = true }); }
        catch { /* ignora */ }
    }

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;   // X apenas esconde; a bandeja mantem o app vivo
        Hide();
    }

    public void AllowClose() => _allowClose = true;
}
