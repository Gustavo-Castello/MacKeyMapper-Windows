using System;
using System.IO;
using System.Text;

namespace MacKeyMapper.Core;

/// <summary>
/// Registro local de erros inesperados (MacKeyMapper.log), para o usuário anexar num
/// relato de problema. Fica só no computador: nada é enviado para lugar nenhum.
/// O arquivo é girado ao passar de <see cref="MaxBytes"/> (guarda uma cópia .old).
/// </summary>
public static class CrashLog
{
    public const string FileName = "MacKeyMapper.log";
    public const long MaxBytes = 512 * 1024;

    private static readonly object Gate = new();
    private static string? _directory;

    /// <summary>Pasta do log. Padrão: %LOCALAPPDATA%\MacKeyMapper.</summary>
    public static string Directory
    {
        get => _directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MacKeyMapper");
        set => _directory = value;
    }

    public static string FilePath => Path.Combine(Directory, FileName);

    /// <summary>Anota um erro. Nunca lança exceção.</summary>
    public static void Write(Exception? ex, string source)
        => WriteEntry(source, ex?.ToString() ?? "(sem detalhes)");

    /// <summary>Anota uma linha informativa (ex.: configuração recuperada). Nunca lança exceção.</summary>
    public static void Info(string source, string message) => WriteEntry(source, message);

    private static void WriteEntry(string source, string body)
    {
        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(Directory);
                string path = FilePath;
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes)
                    File.Move(path, path + ".old", overwrite: true);

                var sb = new StringBuilder();
                sb.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("] ")
                  .Append(source).Append(" | v").Append(UpdateChecker.CurrentVersion)
                  .Append(" | ").Append(Environment.OSVersion.VersionString).AppendLine();
                sb.AppendLine(body).AppendLine();
                File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
            }
        }
        catch { /* registrar erro nunca pode virar outro erro */ }
    }
}
