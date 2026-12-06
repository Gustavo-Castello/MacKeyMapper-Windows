using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace MacKeyMapper.Core;

/// <summary>Uma release mais nova encontrada no GitHub.</summary>
public sealed record UpdateInfo(Version Version, string Tag, string PageUrl, string ZipUrl, string Sha256);

/// <summary>
/// Atualização pelo GitHub Releases, sem servidor próprio: consulta a última release
/// pública do repositório, baixa o MacKeyMapper-Setup.zip, confere o SHA-256 (quando o
/// GitHub informa) e roda o instalador em modo atualização (um UAC). Não envia nenhum
/// dado do usuário: é só um GET anônimo na API pública do GitHub.
/// </summary>
public static class UpdateChecker
{
    public const string Owner = "Gustavo-Castello";
    public const string Repo = "MacKeyMapper-Windows";
    public const string AssetName = "MacKeyMapper-Setup.zip";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("MacKeyMapper-Updater");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    /// <summary>Versão deste executável (Directory.Build.props → Version).</summary>
    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    /// <summary>Converte "v2.1.0" / "2.1" em Version; null se não der.</summary>
    public static Version? ParseTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        string s = tag.Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut >= 0) s = s[..cut];
        if (!Version.TryParse(s, out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    /// <summary>
    /// Interpreta o JSON de /releases/latest. Devolve a atualização se a release for
    /// mais nova que <paramref name="current"/> e tiver o zip do instalador.
    /// Separado da rede para poder ser testado.
    /// </summary>
    public static UpdateInfo? ParseLatest(string json, Version current)
    {
        var o = JObject.Parse(json);
        if (o.Value<bool?>("draft") == true || o.Value<bool?>("prerelease") == true) return null;
        string? tag = o.Value<string>("tag_name");
        var ver = ParseTag(tag);
        if (ver == null || ver <= current) return null;

        var asset = (o["assets"] as JArray)?.OfType<JObject>()
            .FirstOrDefault(a => string.Equals(a.Value<string>("name"), AssetName, StringComparison.OrdinalIgnoreCase));
        string? zip = asset?.Value<string>("browser_download_url");
        if (zip == null || !zip.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) return null;

        // Sem o SHA-256 publicado pelo GitHub não há como conferir o download: não oferece.
        string? digest = asset!.Value<string>("digest");
        if (digest == null || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) return null;
        string sha = digest[7..];
        if (sha.Length != 64 || !sha.All(Uri.IsHexDigit)) return null;

        string page = o.Value<string>("html_url") ?? $"https://github.com/{Owner}/{Repo}/releases";
        return new UpdateInfo(ver, tag!, page, zip, sha);
    }

    /// <summary>Consulta o GitHub. null = já está na última (ou sem rede / repositório privado).</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            string url = $"https://api.github.com/repos/{Owner}/{Repo}/releases/latest";
            using var resp = await Http.GetAsync(url, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseLatest(json, CurrentVersion);
        }
        catch { return null; }
    }

    /// <summary>
    /// Baixa e extrai o pacote; confere o SHA-256 quando disponível. Devolve o caminho
    /// do instalador extraído (installer\Install-NoDriver.ps1).
    /// </summary>
    public static async Task<string> DownloadAsync(UpdateInfo info, CancellationToken ct = default)
    {
        string root = Path.Combine(Path.GetTempPath(), "MacKeyMapper-update");
        CleanOldDownloads(root);
        string dir = Path.Combine(root, info.Version.ToString());
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        Directory.CreateDirectory(dir);
        string zip = Path.Combine(dir, AssetName);

        using (var resp = await Http.GetAsync(info.ZipUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            resp.EnsureSuccessStatusCode();
            await using var fs = File.Create(zip);
            await resp.Content.CopyToAsync(fs, ct).ConfigureAwait(false);
        }

        string got;
        await using (var fs = File.OpenRead(zip))
            got = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false));
        if (!got.Equals(info.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Loc.T("msg.update.badHash"));

        string outDir = Path.Combine(dir, "pkg");
        ZipFile.ExtractToDirectory(zip, outDir);
        string installer = Path.Combine(outDir, "installer", "Install-NoDriver.ps1");
        if (!File.Exists(installer)) throw new FileNotFoundException("Pacote sem o instalador.", installer);
        return installer;
    }

    /// <summary>Apaga downloads de atualizações anteriores (já instaladas). Melhor esforço.</summary>
    private static void CleanOldDownloads(string root)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            foreach (var d in Directory.GetDirectories(root))
            {
                try { Directory.Delete(d, recursive: true); } catch { /* em uso: fica para a próxima */ }
            }
        }
        catch { /* ignora */ }
    }

    /// <summary>Roda o instalador em modo atualização (pede UAC). false se o usuário cancelar.</summary>
    public static bool RunInstaller(string installerPath)
    {
        try
        {
            // Pacotes 2.1+: Setup.exe na raiz (sem nenhuma janela de terminal).
            string? root = Path.GetDirectoryName(Path.GetDirectoryName(installerPath));
            string setup = root == null ? "" : Path.Combine(root, "Setup.exe");
            if (File.Exists(setup))
            {
                Process.Start(new ProcessStartInfo(setup, "/update") { UseShellExecute = true, Verb = "runas" });
                return true;
            }
            Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{installerPath}\" -SkipBuild -Update -Gui")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            return true;
        }
        catch { return false; }
    }
}
