using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using NerdKeys.Core;

namespace NerdKeys.UI;

/// <summary>
/// Ponto de entrada da aplicação. Configura injeção de dependência, carrega o
/// appsettings.json, inicia o hook de teclado e mantém um ícone na bandeja do sistema.
/// </summary>
public partial class App : System.Windows.Application
{
    private readonly AppConfig _config;
    private readonly KeyMapperOptions _options;
    private readonly KeyRemapper _remapper;
    private readonly KeyboardHook _hook;
    private BrightnessOsd? _brightnessOsd;
    private readonly NotifyIcon _tray;
    private MainWindow? _mainWindow;
    private ToolStripMenuItem? _miToggle;
    private ToolStripMenuItem? _miStatus;
    private ToolStripMenuItem? _miStartup;
    private ToolStripMenuItem? _miApple;
    private ToolStripMenuItem? _miAppleFull;
    private ToolStripMenuItem? _miBattery;
    private ToolStripMenuItem? _miPatch;
    private ToolStripMenuItem? _miCable;
    private bool _cableBusy;
    private ToolStripMenuItem? _miUpdate;
    private ToolStripMenuItem? _miAutoUpdate;
    private System.Windows.Forms.Timer? _updateTimer;
    private UpdateInfo? _pendingUpdate;
    private bool _updating;
    private BatteryTrayIcon? _battery;
    private AppleKeyboardWatcher? _appleWatcher;
    private bool _autoPatching;
    private bool _hookEnabled = true;
    private Exception? _hookStartError;
    private SingleInstance? _instance;
    private int _uiErrors;
    private DateTime _uiErrorsSince = DateTime.UtcNow;

    public App()
    {
        // ---------- Carrega configuração ----------
        _config = new AppConfig();
        CrashLog.Directory = _config.ConfigDirectory;
        _options = _config.Load();
        Loc.Apply(_options.Language);

        // ---------- Uma cópia só ----------
        // Duas cópias = dois hooks = cada tecla mapeada dispara duas vezes. A segunda
        // cópia pede à primeira para abrir a janela e sai antes de instalar qualquer hook.
        _instance = SingleInstance.Acquire();
        if (!_instance.IsFirst)
        {
            if (!_instance.SignalFirst())
                System.Windows.MessageBox.Show(Loc.T("msg.alreadyRunning"), "NerdKeys",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            _instance.Dispose();
            Environment.Exit(0);
        }

        // Quem vem do MacKeyMapper: "Iniciar com o Windows" passa a abrir o NerdKeys.
        LegacyMigration.MigrateStartup();

        // ---------- Erros inesperados: registra e segue ----------
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => CrashLog.Write(e.ExceptionObject as Exception, "fatal");
        TaskScheduler.UnobservedTaskException += (_, e) => { CrashLog.Write(e.Exception, "task"); e.SetObserved(); };

        // ---------- Monta os componentes ----------
        _remapper = new KeyRemapper(_options.Maps, _options.LogKeyEvents);
        // fn e Lock chegam como F24/F23 depois do ajuste do descritor HID em
        // cache (tools/hid-probe/patch-fn-lock.ps1). Sem driver de kernel.
        _hook = new KeyboardHook(_remapper)
        {
            AppleEditingShortcuts = _options.AppleEditingShortcuts,
            AppleFullMode = _options.AppleFullMode,
        };

        // ---------- Inicia o hook de teclado ----------
        try
        {
            _hook.Start();
        }
        catch (Exception ex)
        {
            // Não derruba o app: o usuário ainda pode abrir a configuração e ver o erro.
            _hookStartError = ex;
        }

        // Menu da bandeja (WinForms) no mesmo tema. Vale para o processo todo, então uma
        // troca de tema com o app aberto chega ao menu no próximo início.
        try
        {
#pragma warning disable WFO5001 // API de modo de cor do WinForms ainda marcada como experimental
            System.Windows.Forms.Application.SetColorMode((_options.Theme ?? "auto") switch
            {
                "dark" => SystemColorMode.Dark,
                "light" => SystemColorMode.Classic,
                _ => SystemColorMode.System,
            });
#pragma warning restore WFO5001
        }
        catch { /* sem suporte: menu claro */ }

        // ---------- Ícone e menu da bandeja ----------
        _tray = new NotifyIcon
        {
            Text = "NerdKeys",
            Visible = true,
            Icon = LoadTrayIcon() ?? TryLoadIcon() ?? SystemIcons.Application,
        };

        var menu = new ContextMenuStrip();

        // Cabeçalho de status (somente leitura), atualizado ao abrir o menu.
        _miStatus = new ToolStripMenuItem(Loc.T("tray.status.app")) { Enabled = false };
        menu.Items.Add(_miStatus);
        menu.Items.Add(new ToolStripSeparator());

        var miOpen = new ToolStripMenuItem(Loc.T("tray.open"));
        miOpen.Click += (_, _) => ShowMainWindow();
        menu.Items.Add(miOpen);

        _miToggle = new ToolStripMenuItem(Loc.T("tray.pause"));
        _miToggle.Click += (_, _) => ToggleHook();
        menu.Items.Add(_miToggle);

        _miStartup = new ToolStripMenuItem(Loc.T("tray.startup")) { CheckOnClick = true };
        _miStartup.Click += (_, _) => StartupRegistrar.SetEnabled(_miStartup.Checked);
        menu.Items.Add(_miStartup);

        _miApple = new ToolStripMenuItem(Loc.T("tray.macShortcuts")) { CheckOnClick = true };
        _miApple.Click += (_, _) =>
        {
            _hook.AppleEditingShortcuts = _miApple.Checked;
            _options.AppleEditingShortcuts = _miApple.Checked;
            try { _config.Save(_options); } catch { /* segue em memória */ }
        };
        menu.Items.Add(_miApple);

        _miAppleFull = new ToolStripMenuItem(Loc.T("tray.macFull")) { CheckOnClick = true };
        _miAppleFull.Click += (_, _) =>
        {
            _hook.AppleFullMode = _miAppleFull.Checked;
            _options.AppleFullMode = _miAppleFull.Checked;
            try { _config.Save(_options); } catch { /* segue em memória */ }
        };
        menu.Items.Add(_miAppleFull);

        _miBattery = new ToolStripMenuItem(Loc.T("tray.battery")) { CheckOnClick = true };
        _miBattery.Click += (_, _) => SetBatteryIconVisible(_miBattery.Checked);
        menu.Items.Add(_miBattery);

        _miPatch = new ToolStripMenuItem(Loc.T("tray.patch"))
        {
            ToolTipText = Loc.T("tray.patch.tip"),
        };
        _miPatch.Click += (_, _) => _ = ApplyPatchManuallyAsync();
        menu.Items.Add(_miPatch);

        _miCable = new ToolStripMenuItem(Loc.T("tray.cable"))
        {
            ToolTipText = Loc.T("tray.cable.tip"),
        };
        _miCable.Click += (_, _) => _ = SetCableChargeOnlyAsync(!CableChargeOnly.IsEnabled());
        menu.Items.Add(_miCable);

        var miFolder = new ToolStripMenuItem(Loc.T("tray.openFolder"));
        miFolder.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = _config.ConfigDirectory, UseShellExecute = true }); }
            catch { /* ignora */ }
        };
        menu.Items.Add(miFolder);

        var miReport = new ToolStripMenuItem(Loc.T("tray.report"));
        miReport.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo { FileName = ProjectUrl + "/issues/new/choose", UseShellExecute = true }); }
            catch { /* sem navegador */ }
        };
        menu.Items.Add(miReport);

        menu.Items.Add(new ToolStripSeparator());

        _miUpdate = new ToolStripMenuItem(Loc.T("tray.checkUpdates"));
        _miUpdate.Click += (_, _) => _ = OnUpdateMenuClickAsync();
        menu.Items.Add(_miUpdate);

        _miAutoUpdate = new ToolStripMenuItem(Loc.T("tray.updateNotices")) { CheckOnClick = true, Checked = _options.CheckForUpdates };
        _miAutoUpdate.Click += (_, _) =>
        {
            _options.CheckForUpdates = _miAutoUpdate.Checked;
            try { _config.Save(_options); } catch { /* segue em memória */ }
        };
        menu.Items.Add(_miAutoUpdate);

        var miNerd = new ToolStripMenuItem($"Powered by NerdWork · v{UpdateChecker.CurrentVersion}");
        miNerd.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo { FileName = ProjectUrl, UseShellExecute = true }); }
            catch { /* sem navegador */ }
        };
        menu.Items.Add(miNerd);

        var miExit = new ToolStripMenuItem(Loc.T("tray.exit"));
        miExit.Click += (_, _) => ExitApplication();
        menu.Items.Add(miExit);

        // Mantém o menu e a dica do ícone em dia com o estado real.
        menu.Opening += (_, _) => RefreshTrayMenu();

        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => ShowMainWindow();

        // Indicador de brilho na tela (o Windows só mostra o dele para as teclas do notebook).
        MonitorBrightness.BrightnessChanged += valor =>
            Dispatcher.BeginInvoke(() => (_brightnessOsd ??= new BrightnessOsd()).ShowValue(valor));

        // Ícone de bateria do teclado (opcional).
        if (_options.ShowBatteryTrayIcon) CreateBatteryIcon();

        // Não encerra o app quando a janela principal fecha; a bandeja mantém o processo vivo.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }

    private void CreateBatteryIcon()
    {
        if (_battery != null) return;
        _battery = new BatteryTrayIcon(Dispatcher);
        _battery.OpenRequested += ShowMainWindow;
        _battery.HideRequested += () => SetBatteryIconVisible(false);
    }

    /// <summary>Mostra/esconde o ícone de bateria e salva a preferência.</summary>
    public void SetBatteryIconVisible(bool show)
    {
        if (show) CreateBatteryIcon();
        else { _battery?.Dispose(); _battery = null; }
        _options.ShowBatteryTrayIcon = show;
        try { _config.Save(_options); } catch { /* segue em memória */ }
        if (_miBattery != null) _miBattery.Checked = show;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Tema claro/escuro (segue o Windows no automático, inclusive se ele mudar com o app aberto).
        Theme.Apply(_options.Theme);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        // Outra cópia foi aberta (atalho, menu Iniciar): mostra a janela desta.
        _instance?.ListenForActivation(() => Dispatcher.BeginInvoke(new Action(ShowMainWindow)));

        if (_config.RecoveredBackupPath != null)
        {
            _tray.ShowBalloonTip(10000, "NerdKeys",
                Loc.T("msg.config.recovered", _config.RecoveredBackupPath), ToolTipIcon.Warning);
        }

        if (_hookStartError != null)
        {
            System.Windows.MessageBox.Show(
                Loc.T("msg.hookFailed", _hookStartError.Message),
                Loc.T("msg.hookFailed.title"), MessageBoxButton.OK, MessageBoxImage.Error);
        }

        // Ativação automática: no primeiro início com o driver presente, aplica o
        // layout do Mac (F1–F12, botão de bloqueio e fn+Delete) sem pedir nada.
        MaybeAutoApplyMacLayout();

        // Vigia teclados Apple novos/re-pareados sem o patch do descritor e reaplica
        // sozinho (via tarefa agendada de sistema, sem UAC), avisando discretamente.
        _appleWatcher = new AppleKeyboardWatcher();
        _appleWatcher.UnpatchedKeyboardDetected += OnUnpatchedKeyboardDetected;
        _appleWatcher.Start();

        // Atualizações: confere 20 s depois de abrir e depois 1x por dia (só avisa; instala com 1 clique).
        _tray.BalloonTipClicked += (_, _) => { if (_pendingUpdate != null) _ = InstallUpdateAsync(_pendingUpdate); };
        _updateTimer = new System.Windows.Forms.Timer { Interval = 20_000 };
        _updateTimer.Tick += (_, _) =>
        {
            _updateTimer.Interval = 24 * 60 * 60 * 1000;
            if (_options.CheckForUpdates) _ = CheckForUpdatesAsync(manual: false);
        };
        _updateTimer.Start();

        if (_options.StartMinimized && _hookStartError == null)
        {
            // Apenas bandeja; janela abre quando o usuário clicar no ícone.
            return;
        }

        ShowMainWindow();
    }

    /// <summary>
    /// Aplica a fileira superior do Mac uma única vez, quando o descritor HID do
    /// teclado já entrega fn/Lock como F24/F23. Sem o ajuste não faz nada (aplicar
    /// F1–F12 "sempre" quebraria as teclas de função), e tenta de novo no próximo
    /// início, quando o teclado estiver pareado e o patch aplicado.
    /// </summary>
    private async void MaybeAutoApplyMacLayout()
    {
        if (_options.TopRowApplied) return;

        // O patch é lido do registro; espera um pouco caso o teclado esteja conectando.
        for (int i = 0; i < 10 && !FnDescriptorPatch.IsApplied(); i++)
            await Task.Delay(500);
        if (!FnDescriptorPatch.IsApplied()) return;

        MacLayout.EnsureTopRow(_options.Maps, withFnKeys: true);
        _options.TopRowApplied = true;
        try
        {
            _config.Save(_options);
            _remapper.Reload(_options.Maps);
        }
        catch { /* sem permissão de escrita: segue com o que está em memória */ }
    }

    // ---------- Auto-detecção de teclado Apple sem patch ----------

    /// <summary>Chamado (fora da thread de UI) quando aparece um teclado Apple sem patch.</summary>
    private void OnUnpatchedKeyboardDetected()
        => Dispatcher.BeginInvoke(new Action(async () => await TryAutoPatchAsync()));

    /// <summary>
    /// Reaplica o patch sozinho via tarefa agendada de sistema (sem UAC) e avisa pela
    /// bandeja. Se a tarefa não existir (ex.: build de dev), orienta o uso manual.
    /// </summary>
    private async Task TryAutoPatchAsync()
    {
        if (_autoPatching) return;
        _autoPatching = true;
        try
        {
            _tray.ShowBalloonTip(3000, "NerdKeys", Loc.T("msg.autopatch.detected"), ToolTipIcon.Info);

            if (!RunAutoPatchTask())
            {
                _tray.ShowBalloonTip(6000, "NerdKeys",
                    Loc.T("msg.autopatch.manual"),
                    ToolTipIcon.Warning);
                return;
            }

            if (await WaitPatchAppliedAsync())
            {
                try { _remapper.Reload(_options.Maps); } catch { /* segue */ }
                _tray.ShowBalloonTip(4000, "NerdKeys", Loc.T("msg.autopatch.ok"), ToolTipIcon.Info);
            }
            else
            {
                _tray.ShowBalloonTip(6000, "NerdKeys",
                    Loc.T("msg.autopatch.fail"),
                    ToolTipIcon.Warning);
            }
        }
        finally { _autoPatching = false; }
    }

    /// <summary>Ação manual do menu da bandeja: tarefa de sistema ou, se não houver, script com UAC.</summary>
    private async Task ApplyPatchManuallyAsync()
    {
        if (_autoPatching) return;
        _autoPatching = true;
        try
        {
            bool started = RunAutoPatchTask() || RunPatchScriptElevated();
            if (!started)
            {
                _tray.ShowBalloonTip(5000, "NerdKeys", Loc.T("msg.patch.notFound"), ToolTipIcon.Error);
                return;
            }
            _tray.ShowBalloonTip(3000, "NerdKeys", Loc.T("msg.patch.running"), ToolTipIcon.Info);
            if (await WaitPatchAppliedAsync())
            {
                try { _remapper.Reload(_options.Maps); } catch { /* segue */ }
                _appleWatcher?.Rearm();
                _tray.ShowBalloonTip(4000, "NerdKeys", Loc.T("msg.patch.ok"), ToolTipIcon.Info);
            }
        }
        finally { _autoPatching = false; }
    }

    /// <summary>Espera o patch surtir efeito (a aplicação reinicia o teclado).</summary>
    private static async Task<bool> WaitPatchAppliedAsync()
    {
        for (int i = 0; i < 20; i++)
        {
            await Task.Delay(1000);
            if (FnDescriptorPatch.IsApplied(force: true)) return true;
        }
        return false;
    }

    /// <summary>Dispara a tarefa agendada de sistema (roda como SYSTEM, sem UAC). true se iniciou.</summary>
    private static bool RunAutoPatchTask()
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", $"/run /tn \"{FnDescriptorPatch.AutoPatchTaskName}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            if (!p.WaitForExit(8000)) return false;
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    /// <summary>Fallback (sem a tarefa): roda o script, que pede elevação (UAC) por conta própria.</summary>
    private static bool RunPatchScriptElevated()
    {
        var script = FindPatchScript();
        if (script == null) return false;
        try
        {
            Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -NoPause")
            {
                UseShellExecute = true, // necessário para Verb=runas
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            return true;
        }
        catch { return false; } // usuário cancelou o UAC, por ex.
    }

    private static string? FindPatchScript()
    {
        string exeDir = AppContext.BaseDirectory;
        string[] cands =
        {
            Path.Combine(exeDir, "..", "tools", "patch-fn-lock.ps1"),                 // instalado: app\ + tools\
            Path.Combine(exeDir, "tools", "patch-fn-lock.ps1"),
            Path.Combine(exeDir, "..", "..", "..", "..", "tools", "hid-probe", "patch-fn-lock.ps1"), // dev
        };
        foreach (var c in cands)
        {
            try { string full = Path.GetFullPath(c); if (File.Exists(full)) return full; }
            catch { /* caminho inválido; tenta o próximo */ }
        }
        return null;
    }

    public const string ProjectUrl = "https://github.com/Gustavo-Castello/NerdKeys";

    // ---------- Atualização pelo GitHub Releases ----------

    private async Task OnUpdateMenuClickAsync()
    {
        if (_pendingUpdate != null) await InstallUpdateAsync(_pendingUpdate);
        else await CheckForUpdatesAsync(manual: true);
    }

    /// <summary>Consulta a última release. Automático: só avisa se houver novidade.</summary>
    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (_updating) return;
        var info = await UpdateChecker.CheckAsync();
        if (info == null)
        {
            if (manual)
                _tray.ShowBalloonTip(4000, "NerdKeys",
                    Loc.T("msg.update.uptodate", UpdateChecker.CurrentVersion.ToString()), ToolTipIcon.Info);
            return;
        }
        _pendingUpdate = info;
        if (_miUpdate != null) _miUpdate.Text = Loc.T("tray.updateTo", info.Version.ToString());
        if (manual) await InstallUpdateAsync(info);
        else
            _tray.ShowBalloonTip(10000, "NerdKeys",
                Loc.T("msg.update.available", info.Version.ToString()), ToolTipIcon.Info);
    }

    /// <summary>Pergunta, baixa, confere e roda o instalador (UAC). O instalador reinicia o app.</summary>
    private async Task InstallUpdateAsync(UpdateInfo info)
    {
        if (_updating) return;
        var r = System.Windows.MessageBox.Show(
            Loc.T("msg.update.ask", info.Version.ToString(), UpdateChecker.CurrentVersion.ToString()),
            Loc.T("msg.update.title"), MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        _updating = true;
        try
        {
            _tray.ShowBalloonTip(3000, "NerdKeys", Loc.T("msg.update.downloading", info.Version.ToString()), ToolTipIcon.Info);
            string installer = await Task.Run(() => UpdateChecker.DownloadAsync(info));
            if (!UpdateChecker.RunInstaller(installer))
                _tray.ShowBalloonTip(5000, "NerdKeys", Loc.T("msg.update.cancelled"), ToolTipIcon.Warning);
            // Se o UAC foi aceito, o instalador encerra este processo e abre a versão nova.
        }
        catch (Exception ex)
        {
            _tray.ShowBalloonTip(8000, "NerdKeys", Loc.T("msg.update.failed", ex.Message), ToolTipIcon.Error);
        }
        finally { _updating = false; }
    }

    /// <summary>
    /// Liga/desliga o "cabo só carrega" (pede UAC) e devolve o estado final.
    /// Usado pelo menu da bandeja e pela janela principal.
    /// </summary>
    public async Task<bool> SetCableChargeOnlyAsync(bool enable)
    {
        if (_cableBusy) return CableChargeOnly.IsEnabled();
        _cableBusy = true;
        try
        {
            if (CableChargeOnly.FindScript() == null)
            {
                _tray.ShowBalloonTip(5000, "NerdKeys", Loc.T("msg.cable.noScript"), ToolTipIcon.Error);
                return CableChargeOnly.IsEnabled();
            }
            bool final = await Task.Run(() => CableChargeOnly.Set(enable));
            if (final == enable)
            {
                _tray.ShowBalloonTip(5000, "NerdKeys", enable
                    ? Loc.T("win.cable.on")
                    : Loc.T("win.cable.off"), ToolTipIcon.Info);
            }
            if (_miCable != null) _miCable.Checked = final;
            return final;
        }
        finally { _cableBusy = false; }
    }

    private void ShowMainWindow()
    {
        if (_mainWindow == null || !_mainWindow.IsLoaded)
        {
            _mainWindow = new MainWindow(_config, _options, _remapper, _hook);
            _mainWindow.Closed += (_, _) => { /* mantém o app rodando na bandeja */ _mainWindow = null; };
        }

        _mainWindow.Show();
        _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private void ToggleHook()
    {
        if (_hookEnabled)
        {
            _hook.Stop();
            _hookEnabled = false;
        }
        else
        {
            try { _hook.Start(); _hookEnabled = true; _hookStartError = null; }
            catch (Exception ex) { _hookStartError = ex; }
        }
        RefreshTrayMenu();
    }

    /// <summary>Deixa o texto do menu e a dica do ícone coerentes com o estado atual.</summary>
    private void RefreshTrayMenu()
    {
        bool ativo = _hookEnabled && _hookStartError == null;
        string fn = FnDescriptorPatch.IsApplied() ? Loc.T("tray.status.fnOn") : Loc.T("tray.status.fnOff");
        string estado = ativo ? Loc.T("tray.status.active") : Loc.T("tray.status.paused");

        if (_miStatus != null) _miStatus.Text = $"{Loc.T("tray.status.app")} — {estado} · {fn}";
        if (_miToggle != null) _miToggle.Text = ativo ? Loc.T("tray.pause") : Loc.T("tray.resume");
        if (_miStartup != null) _miStartup.Checked = StartupRegistrar.IsEnabled();
        if (_miApple != null) _miApple.Checked = _hook.AppleEditingShortcuts;
        if (_miAppleFull != null) _miAppleFull.Checked = _hook.AppleFullMode;
        if (_miBattery != null) _miBattery.Checked = _battery != null;
        if (_miCable != null) _miCable.Checked = CableChargeOnly.IsEnabled();
        _tray.Text = $"NerdKeys ({estado})";
    }

    /// <summary>Ícone da bandeja no tamanho certo para a escala da tela.</summary>
    private static Icon? LoadTrayIcon()
    {
        try
        {
            var info = GetResourceStream(new Uri("pack://application:,,,/Assets/NerdKeys.ico"));
            if (info == null) return null;
            using var stream = info.Stream;
            return new Icon(stream, SystemInformation.SmallIconSize);
        }
        catch { return null; }
    }

    private static Icon? TryLoadIcon()
    {
        try
        {
            var exe = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                return Icon.ExtractAssociatedIcon(exe);
            }
        }
        catch { /* ignora */ }
        return null;
    }

    /// <summary>
    /// Erro inesperado na thread de UI: grava no log e mantém o app vivo (o hook de teclado
    /// continua valendo). Se os erros se repetirem sem parar, deixa o app fechar.
    /// </summary>
    private void OnDispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        CrashLog.Write(e.Exception, "ui");
        var now = DateTime.UtcNow;
        if (now - _uiErrorsSince > TimeSpan.FromMinutes(1)) { _uiErrorsSince = now; _uiErrors = 0; }
        if (++_uiErrors > 5) return; // em laço: não segura mais

        e.Handled = true;
        if (_uiErrors == 1)
        {
            try { _tray.ShowBalloonTip(8000, "NerdKeys", Loc.T("msg.crash", CrashLog.FilePath), ToolTipIcon.Warning); }
            catch { /* bandeja indisponível */ }
        }
    }

    private void OnUserPreferenceChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category != Microsoft.Win32.UserPreferenceCategory.General) return;
        Dispatcher.BeginInvoke(new Action(() => Theme.Apply(_options.Theme)));
    }

    private void ExitApplication()
    {
        // Permite que a janela (se existir) feche de verdade e encerra o app.
        _mainWindow?.AllowClose();
        System.Windows.Application.Current.Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _appleWatcher?.Dispose(); } catch { /* ignora */ }
        try { _updateTimer?.Dispose(); } catch { /* ignora */ }
        try { _battery?.Dispose(); } catch { /* ignora */ }
        try { _tray.Visible = false; _tray.Dispose(); } catch { /* ignora */ }
        try { _hook.Dispose(); } catch { /* ignora */ }
        try { Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { /* ignora */ }
        try { _instance?.Dispose(); } catch { /* ignora */ }
        base.OnExit(e);
    }
}
