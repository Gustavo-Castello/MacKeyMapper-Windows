using System;
using System.IO;
using Microsoft.Win32;

namespace NerdKeys.Core;

/// <summary>
/// Migração do nome antigo (MacKeyMapper, até a 2.3.1) para NerdKeys, feita uma vez e
/// sem perguntar nada: leva os ajustes da pasta antiga para a nova e troca a entrada
/// de "Iniciar com o Windows". A pasta antiga fica intacta, como cópia de segurança.
/// A parte de máquina (Program Files, atalho, tarefa agendada, desinstalador) fica no
/// instalador, que roda como administrador.
/// </summary>
public static class LegacyMigration
{
    public const string LegacyName = "MacKeyMapper";
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>%APPDATA%\MacKeyMapper.</summary>
    public static string LegacyConfigDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyName);

    /// <summary>
    /// Copia os arquivos da pasta antiga para a nova quando a nova ainda não tem o
    /// appsettings.json. Devolve true se copiou. Nunca apaga a pasta antiga.
    /// </summary>
    public static bool MigrateConfigDirectory(string newDir, string oldDir)
    {
        try
        {
            string oldFile = Path.Combine(oldDir, "appsettings.json");
            string newFile = Path.Combine(newDir, "appsettings.json");
            if (File.Exists(newFile) || !File.Exists(oldFile)) return false;

            Directory.CreateDirectory(newDir);
            foreach (var src in Directory.GetFiles(oldDir))
            {
                string name = Path.GetFileName(src);
                // O log de erros ganha nome novo; o antigo fica só na pasta antiga.
                if (name.StartsWith(LegacyName + ".log", StringComparison.OrdinalIgnoreCase)) continue;
                string dst = Path.Combine(newDir, name);
                if (!File.Exists(dst)) File.Copy(src, dst);
            }
            CrashLog.Info("migration", $"Settings copied from {oldDir} to {newDir}.");
            return File.Exists(newFile);
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "migration");
            return false;
        }
    }

    /// <summary>
    /// Troca o valor "MacKeyMapper" da chave Run por "NerdKeys" apontando para
    /// <paramref name="exePath"/>. Só liga o novo se o antigo existia. Devolve true se trocou.
    /// </summary>
    public static bool MigrateRunValue(RegistryKey runKey, string newName, string? exePath)
    {
        try
        {
            if (runKey.GetValue(LegacyName) == null) return false;
            if (!string.IsNullOrWhiteSpace(exePath))
                runKey.SetValue(newName, $"\"{exePath}\"");
            runKey.DeleteValue(LegacyName, throwOnMissingValue: false);
            return true;
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "migration");
            return false;
        }
    }

    /// <summary>Migra o "Iniciar com o Windows" do usuário atual (HKCU).</summary>
    public static bool MigrateStartup()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            return key != null && MigrateRunValue(key, StartupRegistrar.AppName, Environment.ProcessPath);
        }
        catch { return false; }
    }
}
