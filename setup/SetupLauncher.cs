// MacKeyMapper Setup.exe - launcher sem janela de terminal.
//
// Compilado com o csc do .NET Framework 4.x (já vem no Windows 10/11), então o
// Setup.exe tem poucos KB e não precisa de runtime extra. O manifesto pede
// administrador (um UAC) e o PowerShell do instalador roda sem janela
// (CreateNoWindow): o usuário vê só a janelinha de progresso do instalador.
//
//   Setup.exe              instala (ou reinstala) a partir da pasta extraída do zip
//   Setup.exe /update      igual, mas mantém a escolha do "cabo só carrega" (usado pelo app)
//   Setup.exe /uninstall   remove o MacKeyMapper (usado por "Aplicativos instalados")
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("MacKeyMapper Setup")]
[assembly: AssemblyProduct("MacKeyMapper")]
[assembly: AssemblyCompany("NerdWork")]
[assembly: AssemblyDescription("MacKeyMapper installer - Powered by NerdWork")]
[assembly: AssemblyCopyright("Copyright (c) 2026 NerdWork")]
[assembly: AssemblyVersion(SetupInfo.Version)]
[assembly: AssemblyFileVersion(SetupInfo.Version)]

static class SetupInfo
{
    public const string Version = "2.1.0.0"; // build-setup.ps1 troca pelo valor de Directory.Build.props
}

static class Program
{
    const string Title = "MacKeyMapper";

    // Textos no idioma do Windows (pt, en ou es; outros caem em inglês).
    static string T(string key)
    {
        string lang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        bool pt = lang == "pt", es = lang == "es";
        switch (key)
        {
            case "noInstaller":
                return pt ? "Não encontrei os arquivos do instalador.\n\nExtraia o arquivo MacKeyMapper-Setup.zip inteiro para uma pasta (botão direito > Extrair tudo) e abra o Setup.exe de dentro dessa pasta."
                  : es ? "No encontré los archivos del instalador.\n\nExtrae MacKeyMapper-Setup.zip completo en una carpeta (clic derecho > Extraer todo) y abre Setup.exe desde dentro de esa carpeta."
                  : "Could not find the installer files.\n\nExtract MacKeyMapper-Setup.zip completely into a folder (right-click > Extract All) and open Setup.exe from inside that folder.";
            case "confirmRemove":
                return pt ? "Remover o MacKeyMapper deste computador?"
                  : es ? "¿Quitar MacKeyMapper de este equipo?"
                  : "Remove MacKeyMapper from this computer?";
            case "noUninstaller":
                return pt ? "Não encontrei o desinstalador."
                  : es ? "No encontré el desinstalador."
                  : "Could not find the uninstaller.";
            case "failed":
                return pt ? "Não foi possível continuar:\n\n" : es ? "No se pudo continuar:\n\n" : "Could not continue:\n\n";
        }
        return key;
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        bool update = Has(args, "/update");
        bool uninstall = Has(args, "/uninstall");

        try
        {
            if (uninstall) return Uninstall(dir, Has(args, "/quiet"));

            string installer = Path.Combine(dir, Path.Combine("installer", "Install-NoDriver.ps1"));
            if (!File.Exists(installer))
            {
                MessageBox.Show(T("noInstaller"), Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 2;
            }
            return RunPowerShell(installer, "-SkipBuild -Gui" + (update ? " -Update" : ""), true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(T("failed") + ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    static int Uninstall(string dir, bool quiet)
    {
        if (!quiet && MessageBox.Show(T("confirmRemove"), Title,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return 1;

        // Copia os scripts para a pasta temporária: a desinstalação apaga a pasta do app
        // (inclusive este Setup.exe), então ela não pode rodar de dentro dela.
        string tmp = Path.Combine(Path.GetTempPath(), "MacKeyMapper-uninstall");
        Directory.CreateDirectory(tmp);
        foreach (string name in new[] { "Uninstall-NoDriver.ps1", "cable-charge-only.ps1" })
        {
            string src = Find(dir, name);
            if (src != null) File.Copy(src, Path.Combine(tmp, name), true);
        }
        string script = Path.Combine(tmp, "Uninstall-NoDriver.ps1");
        if (!File.Exists(script))
        {
            MessageBox.Show(T("noUninstaller"), Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }
        // Não espera: o script aguarda este processo sair antes de apagar a pasta.
        return RunPowerShell(script, "-Quiet", false);
    }

    static string Find(string dir, string name)
    {
        foreach (string c in new[] { Path.Combine(dir, name), Path.Combine(dir, Path.Combine("installer", name)),
                                     Path.Combine(dir, Path.Combine("tools", name)) })
            if (File.Exists(c)) return c;
        return null;
    }

    static int RunPowerShell(string script, string extra, bool wait)
    {
        string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            @"WindowsPowerShell\v1.0\powershell.exe");
        var psi = new ProcessStartInfo(ps,
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\" " + extra);
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.WorkingDirectory = Path.GetDirectoryName(script);
        using (var p = Process.Start(psi))
        {
            if (!wait) return 0;
            p.WaitForExit();
            return p.ExitCode;
        }
    }

    static bool Has(string[] args, string flag)
    {
        foreach (string a in args)
            if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "-" + flag.TrimStart('/'), StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }
}
