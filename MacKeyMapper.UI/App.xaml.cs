using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using MacKeyMapper.Core;

namespace MacKeyMapper.UI;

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

    public App()
    {
        // ---------- Carrega configuração ----------
        _config = new AppConfig();
        _options = _config.Load();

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

        // ---------- Ícone e menu da bandeja ----------
        _tray = new NotifyIcon
        {
            Text = "MacKeyMapper",
            Visible = true,
            Icon = LoadTrayIcon() ?? TryLoadIcon() ?? SystemIcons.Application,
        };

        var menu = new ContextMenuStrip();

        // Cabeçalho de status (somente leitura), atualizado ao abrir o menu.
        _miStatus = new ToolStripMenuItem("MacKeyMapper") { Enabled = false };
        menu.Items.Add(_miStatus);
        menu.Items.Add(new ToolStripSeparator());

        var miOpen = new ToolStripMenuItem("Abrir configuração…");
        miOpen.Click += (_, _) => ShowMainWindow();
        menu.Items.Add(miOpen);

        _miToggle = new ToolStripMenuItem("Pausar remapeamento");
        _miToggle.Click += (_, _) => ToggleHook();
        menu.Items.Add(_miToggle);

        _miStartup = new ToolStripMenuItem("Iniciar com o Windows") { CheckOnClick = true };
        _miStartup.Click += (_, _) => StartupRegistrar.SetEnabled(_miStartup.Checked);
        menu.Items.Add(_miStartup);

        _miApple = new ToolStripMenuItem("Atalhos estilo Mac (⌘C/⌘V/⌘S/print…)") { CheckOnClick = true };
        _miApple.Click += (_, _) =>
        {
            _hook.AppleEditingShortcuts = _miApple.Checked;
            _options.AppleEditingShortcuts = _miApple.Checked;
            try { _config.Save(_options); } catch { /* segue em memória */ }
        };
        menu.Items.Add(_miApple);

        _miAppleFull = new ToolStripMenuItem("Modo Mac completo (⌘L/⌘D/⌘R/⌘Tab)") { CheckOnClick = true };
        _miAppleFull.Click += (_, _) =>
        {
            _hook.AppleFullMode = _miAppleFull.Checked;
            _options.AppleFullMode = _miAppleFull.Checked;
            try { _config.Save(_options); } catch { /* segue em memória */ }
        };
        menu.Items.Add(_miAppleFull);

        _miBattery = new ToolStripMenuItem("Mostrar bateria na bandeja") { CheckOnClick = true };
        _miBattery.Click += (_, _) => SetBatteryIconVisible(_miBattery.Checked);
        menu.Items.Add(_miBattery);

        _miPatch = new ToolStripMenuItem("Ajustar fn do teclado Apple")
        {
            ToolTipText = "Reaplica o ajuste (fn→F24) caso um teclado Apple novo ou re-pareado tenha perdido o patch.",
        };
        _miPatch.Click += (_, _) => _ = ApplyPatchManuallyAsync();
        menu.Items.Add(_miPatch);

        _miCable = new ToolStripMenuItem("Cabo só carrega (fn também no cabo)")
        {
            ToolTipText = "Com o cabo ligado, o teclado continua no Bluetooth (o fn segue funcionando) e o cabo só carrega. Pede administrador.",
        };
        _miCable.Click += (_, _) => _ = SetCableChargeOnlyAsync(!CableChargeOnly.IsEnabled());
        menu.Items.Add(_miCable);

        var miFolder = new ToolStripMenuItem("Abrir pasta de configuração");
        miFolder.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = _config.ConfigDirectory, UseShellExecute = true }); }
            catch { /* ignora */ }
        };
        menu.Items.Add(miFolder);

        menu.Items.Add(new ToolStripSeparator());

        _miUpdate = new ToolStripMenuItem("Procurar atualizações");
        _miUpdate.Click += (_, _) => _ = OnUpdateMenuClickAsync();
        menu.Items.Add(_miUpdate);

        _miAutoUpdate = new ToolStripMenuItem("Avisar sobre novas versões") { CheckOnClick = true, Checked = _options.CheckForUpdates };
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

        var miExit = new ToolStripMenuItem("Sair");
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

        if (_hookStartError != null)
        {
            System.Windows.MessageBox.Show(
                "Não foi possível instalar o hook de teclado.\n\n" +
                $"{_hookStartError.Message}\n\n" +
                "O app continuará aberto, mas o remapeamento ficará inativo até que o problema seja resolvido " +
                "(tente reiniciar o app; alguns antivírus bloqueiam hooks de teclado).",
                "MacKeyMapper", MessageBoxButton.OK, MessageBoxImage.Error);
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
            _tray.ShowBalloonTip(3000, "MacKeyMapper", "Teclado Apple detectado — ajustando o fn…", ToolTipIcon.Info);

            if (!RunAutoPatchTask())
            {
                _tray.ShowBalloonTip(6000, "MacKeyMapper",
                    "Teclado Apple detectado. Abra o menu da bandeja e clique em \"Ajustar fn do teclado Apple\".",
                    ToolTipIcon.Warning);
                return;
            }

            if (await WaitPatchAppliedAsync())
            {
                try { _remapper.Reload(_options.Maps); } catch { /* segue */ }
                _tray.ShowBalloonTip(4000, "MacKeyMapper", "Teclado Apple ajustado ✓ (fn pronto)", ToolTipIcon.Info);
            }
            else
            {
                _tray.ShowBalloonTip(6000, "MacKeyMapper",
                    "Não consegui ajustar automaticamente. Use \"Ajustar fn do teclado Apple\" no menu da bandeja.",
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
                _tray.ShowBalloonTip(5000, "MacKeyMapper", "Não encontrei o ajuste do teclado para aplicar.", ToolTipIcon.Error);
                return;
            }
            _tray.ShowBalloonTip(3000, "MacKeyMapper", "Ajustando o teclado…", ToolTipIcon.Info);
            if (await WaitPatchAppliedAsync())
            {
                try { _remapper.Reload(_options.Maps); } catch { /* segue */ }
                _appleWatcher?.Rearm();
                _tray.ShowBalloonTip(4000, "MacKeyMapper", "Teclado ajustado ✓ (fn pronto)", ToolTipIcon.Info);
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

    public const string ProjectUrl = "https://github.com/Gustavo-Castello/MacKeyMapper-Windows";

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
                _tray.ShowBalloonTip(4000, "MacKeyMapper",
                    $"Você já está na versão mais recente (v{UpdateChecker.CurrentVersion}).", ToolTipIcon.Info);
            return;
        }
        _pendingUpdate = info;
        if (_miUpdate != null) _miUpdate.Text = $"Atualizar para a versão {info.Version}…";
        if (manual) await InstallUpdateAsync(info);
        else
            _tray.ShowBalloonTip(10000, "MacKeyMapper",
                $"Versão {info.Version} disponível. Clique aqui para atualizar.", ToolTipIcon.Info);
    }

    /// <summary>Pergunta, baixa, confere e roda o instalador (UAC). O instalador reinicia o app.</summary>
    private async Task InstallUpdateAsync(UpdateInfo info)
    {
        if (_updating) return;
        var r = System.Windows.MessageBox.Show(
            $"Instalar o MacKeyMapper {info.Version} agora?\n\n" +
            "O app baixa a versão nova do GitHub, pede permissão de administrador uma vez e reinicia sozinho. " +
            "Suas configurações são mantidas.\n\nVersão atual: " + UpdateChecker.CurrentVersion,
            "Atualizar MacKeyMapper", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        _updating = true;
        try
        {
            _tray.ShowBalloonTip(3000, "MacKeyMapper", $"Baixando a versão {info.Version}…", ToolTipIcon.Info);
            string installer = await Task.Run(() => UpdateChecker.DownloadAsync(info));
            if (!UpdateChecker.RunInstaller(installer))
                _tray.ShowBalloonTip(5000, "MacKeyMapper", "Atualização cancelada.", ToolTipIcon.Warning);
            // Se o UAC foi aceito, o instalador encerra este processo e abre a versão nova.
        }
        catch (Exception ex)
        {
            _tray.ShowBalloonTip(8000, "MacKeyMapper", "Não consegui atualizar: " + ex.Message, ToolTipIcon.Error);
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
                _tray.ShowBalloonTip(5000, "MacKeyMapper", "Não encontrei o script do modo cabo. Reinstale o MacKeyMapper.", ToolTipIcon.Error);
                return CableChargeOnly.IsEnabled();
            }
            bool final = await Task.Run(() => CableChargeOnly.Set(enable));
            if (final == enable)
            {
                _tray.ShowBalloonTip(5000, "MacKeyMapper", enable
                    ? "Cabo só carrega: ligado. Se o cabo estiver conectado, desconecte e conecte de novo."
                    : "Cabo só carrega: desligado. Reconecte o cabo para usar o teclado pela USB.", ToolTipIcon.Info);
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
        string fn = FnDescriptorPatch.IsApplied() ? "fn ativo (F24)" : "fn não ativado";
        string estado = ativo ? "Ativo" : "Pausado";

        if (_miStatus != null) _miStatus.Text = $"MacKeyMapper — {estado} · {fn}";
        if (_miToggle != null) _miToggle.Text = ativo ? "Pausar remapeamento" : "Retomar remapeamento";
        if (_miStartup != null) _miStartup.Checked = StartupRegistrar.IsEnabled();
        if (_miApple != null) _miApple.Checked = _hook.AppleEditingShortcuts;
        if (_miAppleFull != null) _miAppleFull.Checked = _hook.AppleFullMode;
        if (_miBattery != null) _miBattery.Checked = _battery != null;
        if (_miCable != null) _miCable.Checked = CableChargeOnly.IsEnabled();
        _tray.Text = $"MacKeyMapper ({estado})";
    }

    /// <summary>Ícone da bandeja no tamanho certo para a escala da tela.</summary>
    private static Icon? LoadTrayIcon()
    {
        try
        {
            var info = GetResourceStream(new Uri("pack://application:,,,/Assets/MacKeyMapper.ico"));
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
        base.OnExit(e);
    }
}
