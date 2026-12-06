using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Extensions.Configuration;

namespace NerdKeys.Core;

/// <summary>
/// Carrega e grava as opções de mapeamento em appsettings.json. Por padrão, usa a pasta
/// do executável quando ela é gravável (modo portátil) e, caso contrário, %APPDATA%\NerdKeys.
/// </summary>
public class AppConfig
{
    private readonly string _configPath;

    public string ConfigPath => _configPath;
    public string ConfigDirectory => Path.GetDirectoryName(_configPath) ?? AppContext.BaseDirectory;

    public AppConfig(string? configPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configPath))
        {
            _configPath = configPath;
            return;
        }

        var exeDir = AppContext.BaseDirectory;
        var local = Path.Combine(exeDir, "appsettings.json");
        var appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "NerdKeys");
        var appData = Path.Combine(appDataDir, "appsettings.json");

        // Só usa a pasta do exe quando ela é gravável de verdade (modo portátil)
        // e não é uma instalação em Program Files. Em Program Files o arquivo
        // pode existir mas ser somente leitura (ou gravável só para admin), então
        // a configuração sempre vai para %APPDATA%\NerdKeys.
        if (!IsUnderProgramFiles(exeDir) && IsDirectoryWritable(exeDir))
        {
            _configPath = local;
            return;
        }

        _configPath = appData;

        // Quem vem do MacKeyMapper (até a 2.3.1): traz os ajustes de %APPDATA%\MacKeyMapper.
        LegacyMigration.MigrateConfigDirectory(appDataDir, LegacyMigration.LegacyConfigDirectory);

        // Migração única: leva o appsettings.json somente leitura da instalação
        // antiga para a pasta gravável, preservando os mapeamentos do usuário.
        if (!File.Exists(appData) && File.Exists(local))
        {
            try
            {
                Directory.CreateDirectory(appDataDir);
                File.Copy(local, appData, overwrite: false);
            }
            catch { /* sem permissão: segue com os padrões em memória */ }
        }
    }

    private static bool IsDirectoryWritable(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, ".mkm_write_test_" + Guid.NewGuid().ToString("N"));
            using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>True quando o diretório está dentro de Program Files (x86).</summary>
    private static bool IsUnderProgramFiles(string dir)
    {
        foreach (var root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                 })
        {
            if (string.IsNullOrEmpty(root)) continue;
            var prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (dir.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public KeyMapperOptions Load()
    {
        var options = new KeyMapperOptions();

        if (!File.Exists(_configPath))
        {
            // Gera um arquivo de exemplo com os mapeamentos mais úteis para o Magic Keyboard no Windows.
            options = CreateDefaultOptions();
            try { Save(options); } catch { /* sem permissão de escrita: segue com defaults em memória */ }
            return options;
        }

        try
        {
            var builder = new ConfigurationBuilder()
                .SetBasePath(Path.GetDirectoryName(_configPath) ?? AppContext.BaseDirectory)
                .AddJsonFile(_configPath, optional: false, reloadOnChange: false);

            var config = builder.Build();
            config.Bind(options);
        }
        catch (Exception ex)
        {
            // Arquivo corrompido (ex.: editado à mão ou PC desligado no meio da gravação).
            // Guarda uma cópia antes de voltar ao padrão, para o próximo Save não apagar
            // os mapeamentos do usuário sem deixar rastro.
            RecoveredBackupPath = BackupCorruptFile();
            CrashLog.Info("config", $"Configuração inválida ({ex.Message}). Cópia: {RecoveredBackupPath ?? "não foi possível copiar"}");
            options = CreateDefaultOptions();
        }

        return options;
    }

    /// <summary>
    /// Preenchido pelo <see cref="Load"/> quando o arquivo estava corrompido: caminho da
    /// cópia guardada (appsettings.corrupt-AAAAMMDD-HHMMSS.json). null quando tudo certo.
    /// </summary>
    public string? RecoveredBackupPath { get; private set; }

    private string? BackupCorruptFile()
    {
        try
        {
            string dir = ConfigDirectory;
            string name = Path.GetFileNameWithoutExtension(_configPath);
            string backup = Path.Combine(dir, $"{name}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.Copy(_configPath, backup, overwrite: true);
            return backup;
        }
        catch { return null; }
    }

    public void Save(KeyMapperOptions options)
    {
        var dir = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = Newtonsoft.Json.JsonConvert.SerializeObject(options, Newtonsoft.Json.Formatting.Indented);

        // Gravação atômica: escreve num arquivo temporário e troca de uma vez. Se o PC
        // desligar no meio, sobra o arquivo antigo inteiro em vez de um JSON pela metade.
        var tmp = _configPath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, _configPath, overwrite: true);
    }

    private static KeyMapperOptions CreateDefaultOptions()
    {
        var maps = new List<KeyMap>
        {
            // Tecla de bloqueio/power do Magic Keyboard (no lugar do Touch ID) -> bloquear estação (Win+L)
            new KeyMap
            {
                VirtualKey = NativeMethods.VK_POWER,
                Name = "Bloquear / Power (Magic Keyboard)",
                Action = ActionType.LockWorkstation,
                SuppressOriginal = true,
                Enabled = true
            },

            // Botão de bloqueio do Magic Keyboard with Touch ID (exige o driver MacKeyFilter)
            new KeyMap
            {
                VirtualKey = SpecialKeys.LockButton,
                Name = "Botão de bloqueio (Touch ID)",
                Action = ActionType.LockWorkstation,
                SuppressOriginal = true,
                Enabled = true
            },

            // fn/globo sozinho = painel de emoji (Win+.), como no Mac (exige o driver).
            new KeyMap
            {
                VirtualKey = SpecialKeys.FnTap,
                Name = "fn/globo sozinho = emoji",
                Action = ActionType.Emoji,
                SuppressOriginal = true,
                Enabled = true
            },

            // fn + Delete (Backspace) = apagar para a frente, como no Mac (exige o driver).
            // Sem o driver o fn é sempre visto como solto, então o Backspace funciona normal.
            new KeyMap
            {
                VirtualKey = NativeMethods.VK_BACK,
                Name = "fn + Delete = apagar para frente",
                Action = ActionType.SendKey,
                Argument = NativeMethods.VK_DELETE.ToString(),
                Fn = FnMode.WithFn,
                SuppressOriginal = true,
                Enabled = true
            },

            // Volume
            new KeyMap
            {
                VirtualKey = NativeMethods.VK_VOLUME_UP,
                Name = "Volume +",
                Action = ActionType.VolumeUp,
                SuppressOriginal = true,
                Enabled = true
            },
            new KeyMap
            {
                VirtualKey = NativeMethods.VK_VOLUME_DOWN,
                Name = "Volume -",
                Action = ActionType.VolumeDown,
                SuppressOriginal = true,
                Enabled = true
            },
            new KeyMap
            {
                VirtualKey = NativeMethods.VK_VOLUME_MUTE,
                Name = "Mudo",
                Action = ActionType.VolumeMute,
                SuppressOriginal = true,
                Enabled = true
            },

            // Mídia
            new KeyMap
            {
                VirtualKey = NativeMethods.VK_MEDIA_PLAY_PAUSE,
                Name = "Play/Pause",
                Action = ActionType.MediaPlayPause,
                SuppressOriginal = true,
                Enabled = true
            },
            new KeyMap
            {
                VirtualKey = NativeMethods.VK_MEDIA_NEXT_TRACK,
                Name = "Próxima faixa",
                Action = ActionType.MediaNextTrack,
                SuppressOriginal = true,
                Enabled = true
            },
            new KeyMap
            {
                VirtualKey = NativeMethods.VK_MEDIA_PREV_TRACK,
                Name = "Faixa anterior",
                Action = ActionType.MediaPrevTrack,
                SuppressOriginal = true,
                Enabled = true
            },
            new KeyMap
            {
                VirtualKey = NativeMethods.VK_MEDIA_STOP,
                Name = "Parar",
                Action = ActionType.MediaStop,
                SuppressOriginal = true,
                Enabled = true
            },
        };

        return new KeyMapperOptions
        {
            StartMinimized = true,
            StartWithWindows = false,
            LogKeyEvents = false,
            Maps = maps
        };
    }
}
