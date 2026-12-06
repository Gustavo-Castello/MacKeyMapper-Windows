using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MacKeyMapper.Core;
using MacKeyMapper.UI;

// Gera as capturas da janela principal para o README, sem tocar na área de trabalho:
// a janela é mostrada fora da tela, desenhada em memória e salva como PNG.
// Uso: DocRender.exe <pasta-de-saida> <en|pt|es> <caminho para MacKeyMapper.UI\App.xaml> [light|dark]
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("Uso: DocRender.exe <pasta-de-saida> <en|pt|es> <caminho para App.xaml>");
            return 2;
        }
        string outDir = args[0];
        string lang = args[1];
        string appXaml = args[2];
        string theme = args.Length > 3 ? args[3] : "light";
        string suffix = theme == "dark" ? "-dark" : "";
        Directory.CreateDirectory(outDir);

        // Textos e recursos (cores, estilos) como no app de verdade.
        Loc.Apply(lang);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(LoadAppResources(appXaml));
        Theme.Apply(theme);

        // Configuração de exemplo (não usa a configuração do usuário).
        string tmp = Path.Combine(Path.GetTempPath(), "MacKeyMapper-docrender");
        Directory.CreateDirectory(tmp);
        var config = new AppConfig(Path.Combine(tmp, "config.json"));
        var options = new KeyMapperOptions { Language = lang };
        MacLayout.EnsureTopRow(options.Maps, withFnKeys: true);

        var remapper = new KeyRemapper(options.Maps, false);
        var hook = new KeyboardHook(remapper);
        try { hook.Start(); } catch { /* sem hook a janela ainda mostra o layout */ }

        var win = new MainWindow(config, options, remapper, hook)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -30000,
            Top = -30000,
            ShowInTaskbar = false,
        };
        win.Show();
        Pump(400); // deixa o DataGrid terminar as passadas de layout, como no app real
        win.UpdateLayout();
        Save(win, Path.Combine(outDir, $"main-window-{lang}{suffix}.png"));

        // Janela de adicionar/editar mapeamento.
        var dlg = new AddEditMapWindow(options.Maps[0])
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -30000,
            Top = -30000,
            ShowInTaskbar = false,
        };
        dlg.Show();
        dlg.UpdateLayout();
        Save(dlg, Path.Combine(outDir, $"edit-window-{lang}{suffix}.png"));
        dlg.Close();

        // Indicador de brilho (pílula), em posição e com a animação de entrada concluída.
        var osd = new BrightnessOsd();
        osd.ShowValue(60);
        var until = DateTime.Now.AddMilliseconds(700);
        while (DateTime.Now < until)
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        Save(osd, Path.Combine(outDir, $"brightness-osd-{lang}{suffix}.png"));
        osd.Close();

        win.Close();
        hook.Dispose();
        return 0;
    }

    // Lê o <Application.Resources> do App.xaml e o transforma num ResourceDictionary.
    static ResourceDictionary LoadAppResources(string path)
    {
        string src = File.ReadAllText(path);
        string inner = Regex.Match(src, @"<Application\.Resources>(.*)</Application\.Resources>", RegexOptions.Singleline).Groups[1].Value;
        string xaml =
            "<ResourceDictionary " +
            "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" " +
            "xmlns:local=\"clr-namespace:MacKeyMapper.UI;assembly=MacKeyMapper.UI\">" +
            inner + "</ResourceDictionary>";
        return (ResourceDictionary)XamlReader.Parse(xaml);
    }

    static void Pump(int ms)
    {
        var until = DateTime.Now.AddMilliseconds(ms);
        while (DateTime.Now < until)
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
    }

    static void Save(FrameworkElement el, string path)
    {
        const double scale = 2; // 2x para ficar nítido no README
        el.UpdateLayout();
        int w = (int)Math.Ceiling(el.ActualWidth * scale);
        int h = (int)Math.Ceiling(el.ActualHeight * scale);
        var rtb = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        rtb.Render(el);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
