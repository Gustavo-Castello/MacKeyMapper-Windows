using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NerdKeys.Core;

// Smoke test sem framework externo: valida a lógica do core que não depende do hook/SO.
// Retorna 0 se tudo passou, 1 caso contrário.

int failures = 0;

void Check(string name, bool condition)
{
    Console.WriteLine((condition ? "PASS" : "FAIL") + ": " + name);
    if (!condition) failures++;
}

// ---------- KeyRemapper: supressão e filtragem ----------
var maps = new List<KeyMap>
{
    new() { VirtualKey = 0x5F, Name = "power", Action = ActionType.None, SuppressOriginal = true,  Enabled = true },
    new() { VirtualKey = 0xAD, Name = "mute",  Action = ActionType.None, SuppressOriginal = false, Enabled = true },
    new() { VirtualKey = 0xB3, Name = "play",  Action = ActionType.None, SuppressOriginal = true,  Enabled = false },
};

var remapper = new KeyRemapper(maps);

Check("tecla mapeada com suppress=true deve suprimir", remapper.HandleKeyDown(0x5F));
Check("tecla mapeada com suppress=false não deve suprimir", !remapper.HandleKeyDown(0xAD));
Check("tecla não mapeada não deve suprimir", !remapper.HandleKeyDown(0x41));
Check("mapeamento desabilitado é ignorado", !remapper.HandleKeyDown(0xB3));

// Recarga dinâmica
remapper.Reload(new[]
{
    new KeyMap { VirtualKey = 0x41, Name = "A", Action = ActionType.None, SuppressOriginal = true, Enabled = true }
});
Check("após Reload, novo mapeamento funciona", remapper.HandleKeyDown(0x41));
Check("após Reload, mapeamento antigo é removido", !remapper.HandleKeyDown(0x5F));

// ---------- KeyRemapper: camada fn ----------
var fnRemapper = new KeyRemapper(new[]
{
    new KeyMap { VirtualKey = 0x70, Name = "F1 brilho", Action = ActionType.None, Fn = FnMode.WithoutFn, Enabled = true },
    new KeyMap { VirtualKey = 0x71, Name = "F2 sempre", Action = ActionType.None, Fn = FnMode.Any, Enabled = true },
    new KeyMap { VirtualKey = 0x71, Name = "fn+F2", Action = ActionType.None, Fn = FnMode.WithFn, Enabled = true },
    new KeyMap { VirtualKey = 0x72, Name = "F3 só com fn", Action = ActionType.None, Fn = FnMode.WithFn, Enabled = true },
});
bool consultouFn = false;
Check("F1 sem fn usa o mapa 'sem fn'", fnRemapper.FindMap(0x70, () => false)?.Name == "F1 brilho");
Check("fn+F1 não usa o mapa 'sem fn' (passa a tecla F1)", fnRemapper.FindMap(0x70, () => true) is null);
Check("fn+F1 não é suprimido", !fnRemapper.HandleKeyDown(0x70, () => true));
Check("F2 sem fn cai no mapa 'sempre'", fnRemapper.FindMap(0x71, () => false)?.Name == "F2 sempre");
Check("fn+F2 prefere o mapa 'com fn'", fnRemapper.FindMap(0x71, () => true)?.Name == "fn+F2");
Check("F3 sem fn não dispara mapa 'com fn'", fnRemapper.FindMap(0x72, () => false) is null);
Check("sem driver (fnDown nulo), fn é tratado como solto", fnRemapper.FindMap(0x70, null)?.Name == "F1 brilho");
Check("driver com erro é tratado como fn solto",
    fnRemapper.FindMap(0x70, () => throw new InvalidOperationException())?.Name == "F1 brilho");
fnRemapper.FindMap(0x41, () => { consultouFn = true; return false; });
Check("tecla sem mapa dependente de fn não consulta o driver", !consultouFn);

// ---------- fn + Delete = apagar para a frente ----------
var delRemapper = new KeyRemapper(new[]
{
    new KeyMap { VirtualKey = NativeMethods.VK_BACK, Name = "fn+Delete",
        Action = ActionType.SendKey, Argument = NativeMethods.VK_DELETE.ToString(),
        Fn = FnMode.WithFn, SuppressOriginal = true, Enabled = true },
});
Check("Backspace sem fn passa normal", delRemapper.FindMap(NativeMethods.VK_BACK, () => false) is null);
Check("fn+Backspace dispara apagar para frente", delRemapper.FindMap(NativeMethods.VK_BACK, () => true)?.Name == "fn+Delete");
Check("fn+Backspace é suprimido (envia Delete no lugar)", delRemapper.HandleKeyDown(NativeMethods.VK_BACK, () => true));

// ---------- Rótulos de tecla legíveis no grid ----------
Check("rótulo F1 é 'F1'", SpecialKeys.Describe(0x70) == "F1");
Check("rótulo F12 é 'F12'", SpecialKeys.Describe(0x7B) == "F12");
Check("rótulo Backspace nomeado", SpecialKeys.Describe(NativeMethods.VK_BACK).StartsWith("Delete"));
Check("rótulo Delete-frente nomeado", SpecialKeys.Describe(NativeMethods.VK_DELETE) == Loc.T("key.deleteFwd"));

// ---------- Default options trazem fn+Delete ----------
var tmpCfg = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mkm_defcheck_" + Guid.NewGuid().ToString("N") + ".json");
var defOpts = new AppConfig(tmpCfg).Load();
Check("opções padrão incluem fn+Delete (Backspace, com fn, SendKey)",
    defOpts.Maps.Exists(m => m.VirtualKey == NativeMethods.VK_BACK && m.Fn == FnMode.WithFn
        && m.Action == ActionType.SendKey && m.Argument == NativeMethods.VK_DELETE.ToString()));
Check("opções padrão incluem fn/globo sozinho = emoji",
    defOpts.Maps.Exists(m => m.VirtualKey == SpecialKeys.FnTap && m.Action == ActionType.Emoji));
try { System.IO.File.Delete(tmpCfg); } catch { }

// MacLayout com driver também traz emoji no fn/globo.
var layoutMaps = new System.Collections.Generic.List<KeyMap>();
MacLayout.EnsureTopRow(layoutMaps, withFnKeys: true);
Check("MacLayout (com driver) inclui fn/globo = emoji",
    layoutMaps.Exists(m => m.VirtualKey == SpecialKeys.FnTap && m.Action == ActionType.Emoji));

// ---------- Atalhos de edição estilo Mac ----------
Check("C/V/X/A/Z são teclas de edição (viram Ctrl+tecla)",
    KeyboardHook.IsAppleEditKey(0x43) && KeyboardHook.IsAppleEditKey(0x56) &&
    KeyboardHook.IsAppleEditKey(0x58) && KeyboardHook.IsAppleEditKey(0x41) &&
    KeyboardHook.IsAppleEditKey(0x5A));
Check("D/L/F não são teclas de edição (continuam como ⊞+tecla)",
    !KeyboardHook.IsAppleEditKey(0x44) && !KeyboardHook.IsAppleEditKey(0x4C) && !KeyboardHook.IsAppleEditKey(0x46));
var appleOpts = new KeyMapperOptions();
Check("atalhos de edição estilo Mac vêm desligados por padrão", !appleOpts.AppleEditingShortcuts);
appleOpts.AppleEditingShortcuts = true;
var appleCfg = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mkm_apple_" + Guid.NewGuid().ToString("N") + ".json");
var appleIo = new AppConfig(appleCfg);
appleIo.Save(appleOpts);
Check("AppleEditingShortcuts sobrevive ao round-trip", appleIo.Load().AppleEditingShortcuts);
try { System.IO.File.Delete(appleCfg); } catch { }
Check("KeyboardHook começa com atalhos de edição desligados",
    !(new KeyboardHook(new KeyRemapper(System.Array.Empty<KeyMap>())).AppleEditingShortcuts));

// ---------- Resolução dos atalhos ⌘ (grupo base / modo completo) ----------
static KeyboardHook.MacResolve R(int vk, bool shift, bool b, bool f) => KeyboardHook.ResolveCmdShortcut(vk, shift, b, f);
KeyboardHook.MacResolve Combo(int m, int k) => new(KeyboardHook.MacAction.Combo, m, k);
const int CTRL = 0x11, ALT = 0x12, WIN = 0x5B;
// base ligado, completo desligado
Check("⌘C -> Ctrl+C", R(0x43, false, true, false) == Combo(CTRL, 0x43));
Check("⌘S -> Ctrl+S", R(0x53, false, true, false) == Combo(CTRL, 0x53));
Check("⌘Q -> Alt+F4", R(0x51, false, true, false) == Combo(ALT, 0x73));
Check("⌘0 -> Ctrl+0 (zoom)", R(0x30, false, true, false) == Combo(CTRL, 0x30));
Check("⌘← -> Home", R(0x25, false, true, false) == Combo(0, 0x24));
Check("⌘→ -> End", R(0x27, false, true, false) == Combo(0, 0x23));
Check("⌘↑ -> Ctrl+Home", R(0x26, false, true, false) == Combo(CTRL, 0x24));
Check("⌘Delete -> apagar até início da linha", R(0x08, false, true, false).Action == KeyboardHook.MacAction.DeleteToLineStart);
Check("⌘⇧3 -> PrintScreen", R(0x33, true, true, false).Action == KeyboardHook.MacAction.PrintScreen);
Check("⌘⇧4 -> ⊞+S (recorte)", R(0x34, true, true, false) == Combo(WIN, 0x53));
Check("⌘4 sem shift -> tecla Windows (default)", R(0x34, false, true, false).Action == KeyboardHook.MacAction.WinKey);
Check("⌘L sem modo completo -> tecla Windows", R(0x4C, false, true, false).Action == KeyboardHook.MacAction.WinKey);
// modo completo ligado
Check("⌘L (completo) -> Ctrl+L", R(0x4C, false, true, true) == Combo(CTRL, 0x4C));
Check("⌘Tab (completo) -> Alt+Tab", R(0x09, false, true, true) == Combo(ALT, 0x09));
Check("⌘Espaço (completo) -> ⊞+S busca", R(0x20, false, true, true) == Combo(WIN, 0x53));
// tudo desligado
Check("sem modos, ⌘C -> tecla Windows", R(0x43, false, false, false).Action == KeyboardHook.MacAction.WinKey);

var fullOpts = new KeyMapperOptions();
Check("modo Mac completo vem desligado por padrão", !fullOpts.AppleFullMode);
fullOpts.AppleFullMode = true;
var fullCfg = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mkm_full_" + Guid.NewGuid().ToString("N") + ".json");
var fullIo = new AppConfig(fullCfg); fullIo.Save(fullOpts);
Check("AppleFullMode sobrevive ao round-trip", fullIo.Load().AppleFullMode);
try { System.IO.File.Delete(fullCfg); } catch { }

Check("ícone de bateria vem ligado por padrão", new KeyMapperOptions().ShowBatteryTrayIcon);
var batOpts = new KeyMapperOptions { ShowBatteryTrayIcon = false };
var batCfg = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mkm_bat_" + Guid.NewGuid().ToString("N") + ".json");
var batIo = new AppConfig(batCfg); batIo.Save(batOpts);
Check("ShowBatteryTrayIcon sobrevive ao round-trip", !batIo.Load().ShowBatteryTrayIcon);
try { System.IO.File.Delete(batCfg); } catch { }

// BatteryStatus: semântica dos campos
Check("BatteryStatus.None é ausente e sem carga", !BatteryStatus.None.Present && BatteryStatus.None.Percent is null && !BatteryStatus.None.Charging);
var bs = new BatteryStatus(true, 87, true);
Check("BatteryStatus guarda %, presença e carregando", bs.Present && bs.Percent == 87 && bs.Charging);

// ---------- Bateria pelo Bluetooth (modo "cabo só carrega": nunca há conexão USB) ----------
// Relatório 0x90 real do teclado 0x0321, sem cabo e carregado: 90 04 64 -> bits [0x46], carga 100.
Check("bateria sem cabo e cheia (só Fully Charged) = 100%, não carregando",
    BatteryReader.Interpret(100, new ushort[] { 0x46 }) == (100, false));
// Mesmo teclado com o cabo ligado (modo "cabo só carrega", medido em 2026-12-05): 90 03 64 -> [0x44, 0x61].
Check("relatório real com cabo (Charging + energia externa) = carregando, 100%",
    BatteryReader.Interpret(100, new ushort[] { 0x44, 0x61 }) == (100, true));
Check("bateria sem cabo e sem bits = % lida, não carregando",
    BatteryReader.Interpret(57, System.Array.Empty<ushort>()) == (57, false));
Check("bit Charging (0x44) = carregando pelo cabo",
    BatteryReader.Interpret(57, new ushort[] { 0x44 }) == (57, true));
Check("bit energia externa (0x61) com carga cheia = no cabo, carga completa",
    BatteryReader.Interpret(100, new ushort[] { 0x46, 0x61 }) == (100, true));
Check("carga fora da faixa é limitada a 100", BatteryReader.Interpret(180, System.Array.Empty<ushort>()).Percent == 100);
Check("sem a carga no relatório, % fica indisponível", BatteryReader.Interpret(null, new ushort[] { 0x44 }) == (null, true));

// ---------- Tema claro/escuro ----------
Check("tema: 'auto' segue o Windows escuro", ThemePalette.ResolveDark("auto", windowsIsDark: true));
Check("tema: 'auto' segue o Windows claro", !ThemePalette.ResolveDark("auto", windowsIsDark: false));
Check("tema: 'dark' força escuro", ThemePalette.ResolveDark("dark", windowsIsDark: false));
Check("tema: 'light' força claro", !ThemePalette.ResolveDark("light", windowsIsDark: true));
Check("tema: valor desconhecido ou vazio segue o Windows", ThemePalette.ResolveDark(null, true) && !ThemePalette.ResolveDark("xyz", false));
Check("aparência vem em automático por padrão", new KeyMapperOptions().Theme == "auto");
Check("tema claro e escuro têm as mesmas cores definidas",
    ThemePalette.Light.Keys.OrderBy(k => k).SequenceEqual(ThemePalette.Dark.Keys.OrderBy(k => k)));
foreach (var (nome, pal) in new[] { ("claro", ThemePalette.Light), ("escuro", ThemePalette.Dark) })
{
    double C(string a, string b) => ThemePalette.Contrast(pal[a], pal[b]);
    Check($"tema {nome}: texto principal legível no cartão (contraste {C("TextPrimary", "CardBg"):0.0} >= 7)", C("TextPrimary", "CardBg") >= 7);
    Check($"tema {nome}: texto principal legível no fundo (contraste {C("TextPrimary", "WindowBg"):0.0} >= 7)", C("TextPrimary", "WindowBg") >= 7);
    Check($"tema {nome}: texto secundário legível (contraste {C("TextSecondary", "CardBg"):0.0} >= 4.5)", C("TextSecondary", "CardBg") >= 4.5);
    Check($"tema {nome}: ação na pílula legível (contraste {C("AccentText", "AccentSoft"):0.0} >= 4.5)", C("AccentText", "AccentSoft") >= 4.5);
    Check($"tema {nome}: texto da linha selecionada legível (contraste {C("TextPrimary", "Selection"):0.0} >= 4.5)", C("TextPrimary", "Selection") >= 4.5);
    double branco = ThemePalette.Contrast("#FFFFFF", pal["Accent"]);
    Check($"tema {nome}: texto branco no botão azul legível (contraste {branco:0.0} >= 4.5)", branco >= 4.5);
}
// Cada cor da paleta existe em App.xaml (senão a troca de tema deixaria algo sem cor).
string? appXaml = null;
for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null && appXaml == null; dir = dir.Parent)
{
    var cand = Path.Combine(dir.FullName, "NerdKeys.UI", "App.xaml");
    if (File.Exists(cand)) appXaml = cand;
}
if (appXaml != null)
{
    string xaml = File.ReadAllText(appXaml);
    var faltamNoXaml = ThemePalette.Light.Keys.Where(k => !xaml.Contains($"x:Key=\"{k}\"")).ToList();
    Check("todas as cores do tema existem em App.xaml" + (faltamNoXaml.Count > 0 ? " (faltam: " + string.Join(", ", faltamNoXaml) + ")" : ""), faltamNoXaml.Count == 0);
    var estaticas = ThemePalette.Light.Keys.Where(k => xaml.Contains("{StaticResource " + k + "}")).ToList();
    Check("App.xaml usa as cores do tema com DynamicResource (troca na hora)" + (estaticas.Count > 0 ? " (estáticas: " + string.Join(", ", estaticas) + ")" : ""), estaticas.Count == 0);
}

// ---------- Localization: idioma pelo Windows e fallback ----------
Check("idioma do Windows pt-BR vira pt", Loc.FromCulture(new System.Globalization.CultureInfo("pt-BR")) == "pt");
Check("idioma do Windows es-MX vira es", Loc.FromCulture(new System.Globalization.CultureInfo("es-MX")) == "es");
Check("idioma sem tradução (fr-FR) cai em inglês", Loc.FromCulture(new System.Globalization.CultureInfo("fr-FR")) == "en");
Loc.Apply("pt"); Check("forçar pt traz o texto em português", Loc.T("tray.open") == "Abrir configuração…");
Loc.Apply("es"); Check("forçar es traz o texto em espanhol", Loc.T("tray.open") == "Abrir configuración…");
Loc.Apply("en"); Check("forçar en traz o texto em inglês", Loc.T("tray.open") == "Open settings…");
Check("chave inexistente devolve a própria chave", Loc.T("nao.existe") == "nao.existe");
Check("texto com argumento formata", Loc.T("tray.updateTo", "2.2.0") == "Update to version 2.2.0…");
Loc.Apply("auto");

// ---------- UpdateChecker: leitura da release do GitHub ----------
Check("tag v2.1.0 vira 2.1.0", UpdateChecker.ParseTag("v2.1.0") == new Version(2, 1, 0));
Check("tag 2.2 vira 2.2.0", UpdateChecker.ParseTag("2.2") == new Version(2, 2, 0));
Check("tag inválida vira null", UpdateChecker.ParseTag("latest") == null);
const string relJson = """
{"tag_name":"v2.2.0","html_url":"https://github.com/Gustavo-Castello/NerdKeys/releases/tag/v2.2.0",
 "draft":false,"prerelease":false,
 "assets":[{"name":"NerdKeys-Setup.zip","digest":"sha256:e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
   "browser_download_url":"https://github.com/Gustavo-Castello/NerdKeys/releases/download/v2.2.0/NerdKeys-Setup.zip"}]}
""";
var upd = UpdateChecker.ParseLatest(relJson, new Version(2, 1, 0));
Check("release mais nova é detectada", upd != null && upd.Version == new Version(2, 2, 0));
Check("SHA-256 do GitHub é lido sem o prefixo", string.Equals(upd?.Sha256, "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855", StringComparison.OrdinalIgnoreCase));
Check("mesma versão não oferece atualização", UpdateChecker.ParseLatest(relJson, new Version(2, 2, 0)) == null);
Check("release sem o zip não oferece atualização",
    UpdateChecker.ParseLatest(relJson.Replace("NerdKeys-Setup.zip\",\"digest", "outro.zip\",\"digest"), new Version(2, 1, 0)) == null);
Check("pré-release é ignorada",
    UpdateChecker.ParseLatest(relJson.Replace("\"prerelease\":false", "\"prerelease\":true"), new Version(2, 1, 0)) == null);
Check("download fora do github.com é recusado",
    UpdateChecker.ParseLatest(relJson.Replace("https://github.com/Gustavo-Castello/NerdKeys/releases/download", "https://evil.example/x"), new Version(2, 1, 0)) == null);
Check("aviso de atualização vem ligado por padrão", new KeyMapperOptions().CheckForUpdates);
Check("release sem SHA-256 publicado não oferece atualização (não dá para conferir)",
    UpdateChecker.ParseLatest(relJson.Replace("\"digest\":\"sha256:e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855\",", ""), new Version(2, 1, 0)) == null);
Check("SHA-256 malformado é recusado",
    UpdateChecker.ParseLatest(relJson.Replace("sha256:e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", "sha256:ABCDEF"), new Version(2, 1, 0)) == null);
Check("download por http (sem TLS) é recusado",
    UpdateChecker.ParseLatest(relJson.Replace("\"browser_download_url\":\"https://", "\"browser_download_url\":\"http://"), new Version(2, 1, 0)) == null);

// ---------- SpecialKeyDetector: relatórios crus (capturados pela sonda) ----------
static byte[] Hex(string h) => Convert.FromHexString(h);
var t0 = new DateTime(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);
var det = new SpecialKeyDetector();
var disparos = new List<int>();
void Feed(string hex, int ms) => disparos.AddRange(det.Process(Hex(hex), t0.AddMilliseconds(ms)));

// fn sozinho (sonda: 01..02 -> 01..00)
Feed("01000000000000000002", 0);
Feed("01000000000000000000", 95);
Check("fn tocado sozinho dispara FnTap", disparos.SequenceEqual(new[] { SpecialKeys.FnTap }));

// fn+F1 (sonda): não é toque de fn
disparos.Clear();
Feed("01000000000000000002", 1000);
Feed("0100003A000000000002", 1380);
Feed("01000000000000000002", 1570);
Feed("01000000000000000000", 1700);
Check("fn+F1 não dispara FnTap", disparos.Count == 0);

// fn segurado por muito tempo não é toque
Feed("01000000000000000002", 3000);
Feed("01000000000000000000", 4000);
Check("fn segurado 1 s não dispara FnTap", disparos.Count == 0);

// botão de bloqueio (sonda: byte 9 = 0x04), uma vez por toque
Feed("01000000000000000004", 5000);
Feed("01000000000000000004", 5010);
Feed("01000000000000000000", 5100);
Feed("01000000000000000004", 5400);
Feed("01000000000000000000", 5500);
Check("botão de bloqueio dispara uma vez por toque",
    disparos.SequenceEqual(new[] { SpecialKeys.LockButton, SpecialKeys.LockButton }));

disparos.Clear();
Feed("0200FF", 6000);
Feed("01000004000000000000", 6100);
Check("relatórios de outra coleção ou tecla A não disparam nada", disparos.Count == 0);

// ---------- FnKeyTracker: fn/Lock entregues como F24/F23 (sem driver) ----------
var ft = new FnKeyTracker();
var ftOut = new List<int?>();
var u0 = new DateTime(2026, 12, 4, 15, 0, 0, DateTimeKind.Utc);
ftOut.Add(ft.Process(FnKeyTracker.VkF24, true, u0));
Check("F24 down liga o estado do fn", ft.IsFnDown);
ftOut.Add(ft.Process(FnKeyTracker.VkF24, true, u0.AddMilliseconds(30))); // auto-repeat
ftOut.Add(ft.Process(FnKeyTracker.VkF24, false, u0.AddMilliseconds(90)));
Check("fn tocado sozinho (F24) dispara FnTap", ftOut.Contains(SpecialKeys.FnTap));
Check("F24 up desliga o estado do fn", !ft.IsFnDown);

ft.Reset(); ftOut.Clear();
ftOut.Add(ft.Process(FnKeyTracker.VkF24, true, u0.AddSeconds(1)));
ftOut.Add(ft.Process(0x70, true, u0.AddSeconds(1.2)));   // fn+F1
ftOut.Add(ft.Process(FnKeyTracker.VkF24, false, u0.AddSeconds(1.3)));
Check("fn+F1 (outra tecla durante o fn) não dispara FnTap", ftOut.All(o => o is null));

ft.Reset(); ftOut.Clear();
ftOut.Add(ft.Process(FnKeyTracker.VkF24, true, u0.AddSeconds(2)));
ftOut.Add(ft.Process(FnKeyTracker.VkF24, false, u0.AddSeconds(3.5)));
Check("fn segurado 1,5 s não dispara FnTap", ftOut.All(o => o is null));

ft.Reset(); ftOut.Clear();
ftOut.Add(ft.Process(FnKeyTracker.VkF23, true, u0.AddSeconds(4)));
ftOut.Add(ft.Process(FnKeyTracker.VkF23, true, u0.AddSeconds(4.05)));
ftOut.Add(ft.Process(FnKeyTracker.VkF23, false, u0.AddSeconds(4.1)));
Check("F23 (Lock) dispara uma vez por toque",
    ftOut.Count(o => o == SpecialKeys.LockButton) == 1);

ft.Reset();
Check("Reset esquece o fn pressionado", !ft.IsFnDown);

// ---------- ShortcutParser: interpretação de atalhos ----------
Check("WIN+TAB é aceito", ShortcutParser.TryParse("WIN+TAB", out var atalhoWinTab, out _));
Check("WIN+TAB resulta em WIN + TAB", atalhoWinTab.Count == 2 &&
    atalhoWinTab[0] == NativeMethods.VK_LWIN && atalhoWinTab[1] == 0x09);
Check("CTRL+SHIFT+ESC é aceito", ShortcutParser.TryParse("ctrl+shift+esc", out var atalhoEsc, out _) && atalhoEsc.Count == 3);
Check("WIN+. é aceito", ShortcutParser.TryParse("WIN+.", out _, out _));
Check("atalho com modificador fora de ordem é rejeitado", !ShortcutParser.TryParse("TAB+WIN", out _, out _));
Check("atalho vazio é rejeitado", !ShortcutParser.TryParse("", out _, out _));
Check("tecla desconhecida é rejeitada", !ShortcutParser.TryParse("WIN+FOO", out _, out _));
Check("tecla repetida é rejeitada", !ShortcutParser.TryParse("WIN+WIN", out _, out _));

// ---------- Catálogo de ações ----------
Check("catálogo cobre todas as ações", Enum.GetValues<ActionType>().All(t => ActionCatalog.All.Any(a => a.Type == t)));
Check("catálogo tem 12 teclas na fileira superior", ActionCatalog.TopRow.Count == 12);
Check("fileira superior começa em F1 e termina em F12",
    ActionCatalog.TopRow[0].VirtualKey == NativeMethods.VK_F1 &&
    ActionCatalog.TopRow[11].VirtualKey == NativeMethods.VK_F12);
Check("ActionFactory devolve ação para todos os tipos",
    Enum.GetValues<ActionType>().All(t => ActionFactory.Get(t) is not null));

// ---------- Volume/mídia: teclas multimídia, não broadcast ----------
Check("Volume + envia VK_VOLUME_UP",
    ActionFactory.Get(ActionType.VolumeUp) is MediaAction { VirtualKey: NativeMethods.VK_VOLUME_UP });
Check("Volume - envia VK_VOLUME_DOWN",
    ActionFactory.Get(ActionType.VolumeDown) is MediaAction { VirtualKey: NativeMethods.VK_VOLUME_DOWN });
Check("Mudo envia VK_VOLUME_MUTE",
    ActionFactory.Get(ActionType.VolumeMute) is MediaAction { VirtualKey: NativeMethods.VK_VOLUME_MUTE });
Check("Play/pause envia VK_MEDIA_PLAY_PAUSE",
    ActionFactory.Get(ActionType.MediaPlayPause) is MediaAction { VirtualKey: NativeMethods.VK_MEDIA_PLAY_PAUSE });
Check("tecla injetada pelo app leva a marca que o hook ignora",
    NativeMethods.CreateKeyInput(0xAF, keyUp: false, extended: true).u.ki.dwExtraInfo == NativeMethods.InjectedMarker);

// ---------- Layout nativo de INPUT (SendInput) ----------
int tamanhoInput = System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.INPUT));
int esperadoInput = IntPtr.Size == 8 ? 40 : 28;
Check($"INPUT tem o tamanho nativo esperado ({esperadoInput} bytes)", tamanhoInput == esperadoInput);

// ---------- AppConfig: round-trip ----------
string tmp = Path.Combine(Path.GetTempPath(), "mkm_test_" + Guid.NewGuid().ToString("N") + ".json");
try
{
    var config = new AppConfig(tmp);
    var options = new KeyMapperOptions
    {
        StartMinimized = false,
        StartWithWindows = true,
        LogKeyEvents = true,
        Maps = new List<KeyMap>
        {
            new()
            {
                VirtualKey = 0x5F,
                Name = "Bloquear",
                Action = ActionType.LockWorkstation,
                Argument = null,
                SuppressOriginal = true,
                Enabled = true
            },
            new()
            {
                VirtualKey = SpecialKeys.LockButton,
                Name = "Botão de bloqueio",
                Action = ActionType.LockWorkstation,
                Fn = FnMode.WithoutFn,
            }
        }
    };

    config.Save(options);
    Check("arquivo de configuração foi criado", File.Exists(tmp));

    var loaded = config.Load();
    Check("round-trip preserva quantidade de mapas", loaded.Maps.Count == 2);
    Check("round-trip preserva virtualKey", loaded.Maps.Count == 2 && loaded.Maps[0].VirtualKey == 0x5F);
    Check("round-trip preserva action", loaded.Maps.Count == 2 && loaded.Maps[0].Action == ActionType.LockWorkstation);
    Check("round-trip preserva fn (padrão = sempre)", loaded.Maps.Count == 2 && loaded.Maps[0].Fn == FnMode.Any);
    Check("round-trip preserva fn e tecla especial", loaded.Maps.Count == 2 &&
        loaded.Maps[1].Fn == FnMode.WithoutFn && loaded.Maps[1].VirtualKey == SpecialKeys.LockButton);
    Check("config antiga sem campo fn carrega como 'sempre'",
        Newtonsoft.Json.JsonConvert.DeserializeObject<KeyMap>("{\"virtualKey\":112,\"action\":\"VolumeUp\"}")?.Fn == FnMode.Any);
    Check("round-trip preserva StartMinimized", loaded.StartMinimized == false);
    Check("round-trip preserva StartWithWindows", loaded.StartWithWindows == true);
}
finally
{
    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* ignora */ }
}

// ---------- Traduções: os três idiomas têm as mesmas chaves e os mesmos {0} ----------
static string Placeholders(string text) =>
    string.Join(",", System.Text.RegularExpressions.Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Distinct().OrderBy(x => x));
var enPack = Loc.PackOf("en");
foreach (var lang in Loc.Languages.Where(l => l != "en"))
{
    var pack = Loc.PackOf(lang);
    var faltando = enPack.Keys.Where(k => !pack.ContainsKey(k)).ToList();
    var sobrando = pack.Keys.Where(k => !enPack.ContainsKey(k)).ToList();
    Check($"idioma {lang} tem todas as chaves do inglês" + (faltando.Count > 0 ? " (faltam: " + string.Join(", ", faltando) + ")" : ""), faltando.Count == 0);
    Check($"idioma {lang} não tem chaves que o inglês não tem" + (sobrando.Count > 0 ? " (" + string.Join(", ", sobrando) + ")" : ""), sobrando.Count == 0);
    var difPh = pack.Where(kv => enPack.TryGetValue(kv.Key, out var en) && Placeholders(en) != Placeholders(kv.Value)).Select(kv => kv.Key).ToList();
    Check($"idioma {lang} usa os mesmos {{0}} do inglês" + (difPh.Count > 0 ? " (" + string.Join(", ", difPh) + ")" : ""), difPh.Count == 0);
    var vazias = pack.Where(kv => string.IsNullOrWhiteSpace(kv.Value)).Select(kv => kv.Key).ToList();
    Check($"idioma {lang} não tem textos vazios", vazias.Count == 0);
}

// ---------- AppConfig: arquivo corrompido não some, gravação atômica ----------
string corruptDir = Path.Combine(Path.GetTempPath(), "mkm_corrupt_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(corruptDir);
try
{
    CrashLog.Directory = corruptDir;
    string cfgPath = Path.Combine(corruptDir, "appsettings.json");
    const string lixo = "{ \"maps\": [ { \"virtualKey\": 112, \"action\": ";
    File.WriteAllText(cfgPath, lixo);
    var cfgCorrupt = new AppConfig(cfgPath);
    var recovered = cfgCorrupt.Load();
    Check("config corrompida volta ao padrão", recovered.Maps.Count > 0);
    Check("config corrompida ganha uma cópia de segurança", cfgCorrupt.RecoveredBackupPath != null && File.Exists(cfgCorrupt.RecoveredBackupPath));
    Check("a cópia guarda o conteúdo original", cfgCorrupt.RecoveredBackupPath != null && File.ReadAllText(cfgCorrupt.RecoveredBackupPath) == lixo);
    Check("a recuperação fica anotada no log", File.Exists(CrashLog.FilePath) && File.ReadAllText(CrashLog.FilePath).Contains("config"));

    var enumRuim = new AppConfig(cfgPath);
    File.WriteAllText(cfgPath, "{ \"maps\": [ { \"virtualKey\": 112, \"action\": \"NaoExiste\" } ] }");
    var comEnumRuim = enumRuim.Load();
    Check("ação desconhecida num mapa não derruba o carregamento", comEnumRuim != null && comEnumRuim.Maps != null);

    cfgCorrupt.Save(recovered);
    Check("gravação não deixa o arquivo temporário para trás", !File.Exists(cfgPath + ".tmp"));
    var okCfg = new AppConfig(cfgPath);
    Check("arquivo regravado volta a carregar normalmente", okCfg.Load().Maps.Count == recovered.Maps.Count && okCfg.RecoveredBackupPath == null);
}
finally
{
    CrashLog.Directory = Path.GetTempPath();
    try { Directory.Delete(corruptDir, recursive: true); } catch { }
}

// ---------- CrashLog: grava e gira o arquivo ----------
string logDir = Path.Combine(Path.GetTempPath(), "mkm_log_" + Guid.NewGuid().ToString("N"));
try
{
    CrashLog.Directory = logDir;
    CrashLog.Write(new InvalidOperationException("erro de teste 123"), "teste");
    string conteudo = File.Exists(CrashLog.FilePath) ? File.ReadAllText(CrashLog.FilePath) : "";
    Check("log registra a origem e a mensagem do erro", conteudo.Contains("teste") && conteudo.Contains("erro de teste 123"));
    Check("log registra a versão do app", conteudo.Contains(" | v"));
    File.WriteAllText(CrashLog.FilePath, new string('x', (int)CrashLog.MaxBytes + 10));
    CrashLog.Write(null, "giro");
    Check("log grande é girado para .old", File.Exists(CrashLog.FilePath + ".old") && new FileInfo(CrashLog.FilePath).Length < CrashLog.MaxBytes);
    CrashLog.Directory = Path.Combine(logDir, "\0inválido");
    CrashLog.Write(new Exception("x"), "pasta ruim"); // não pode lançar
    Check("log com pasta inválida não lança exceção", true);
}
finally
{
    try { Directory.Delete(logDir, recursive: true); } catch { }
}

// ---------- SingleInstance: uma cópia só ----------
string instName = "NerdKeysTest-" + Guid.NewGuid().ToString("N");
using (var primeira = SingleInstance.Acquire(instName, TimeSpan.Zero))
{
    Check("primeira cópia é a principal", primeira.IsFirst);
    using var avisada = new ManualResetEventSlim(false);
    primeira.ListenForActivation(() => avisada.Set());
    bool segundaEhPrincipal = true, sinalizou = false;
    System.Threading.Tasks.Task.Run(() =>
    {
        using var segunda = SingleInstance.Acquire(instName, TimeSpan.FromMilliseconds(200));
        segundaEhPrincipal = segunda.IsFirst;
        sinalizou = segunda.SignalFirst();
    }).Wait();
    Check("segunda cópia não vira principal", !segundaEhPrincipal);
    Check("segunda cópia avisa a primeira (abre a janela)", sinalizou && avisada.Wait(TimeSpan.FromSeconds(3)));
}
bool depoisEhPrincipal = false;
System.Threading.Tasks.Task.Run(() =>
{
    using var depois = SingleInstance.Acquire(instName, TimeSpan.FromSeconds(1));
    depoisEhPrincipal = depois.IsFirst;
}).Wait();
Check("depois que a primeira fecha, uma nova cópia pode abrir", depoisEhPrincipal);

// ---------- Migração do nome antigo (MacKeyMapper → NerdKeys) ----------
{
    string mig = Path.Combine(Path.GetTempPath(), "nk-migration-" + Guid.NewGuid().ToString("N"));
    string oldDir = Path.Combine(mig, "MacKeyMapper"), newDir = Path.Combine(mig, "NerdKeys");
    Directory.CreateDirectory(oldDir);
    File.WriteAllText(Path.Combine(oldDir, "appsettings.json"), "{\"language\":\"pt\"}");
    File.WriteAllText(Path.Combine(oldDir, "appsettings.corrupt-20260101-000000.json"), "x");
    File.WriteAllText(Path.Combine(oldDir, "MacKeyMapper.log"), "old log");
    Check("migração copia os ajustes da pasta antiga", LegacyMigration.MigrateConfigDirectory(newDir, oldDir)
        && File.ReadAllText(Path.Combine(newDir, "appsettings.json")).Contains("pt"));
    Check("migração leva também os backups", File.Exists(Path.Combine(newDir, "appsettings.corrupt-20260101-000000.json")));
    Check("migração não leva o log antigo", !File.Exists(Path.Combine(newDir, "MacKeyMapper.log")));
    Check("pasta antiga fica intacta (cópia de segurança)", File.Exists(Path.Combine(oldDir, "appsettings.json")));
    File.WriteAllText(Path.Combine(newDir, "appsettings.json"), "{\"language\":\"es\"}");
    Check("migração não sobrescreve ajustes novos", !LegacyMigration.MigrateConfigDirectory(newDir, oldDir)
        && File.ReadAllText(Path.Combine(newDir, "appsettings.json")).Contains("es"));
    Check("sem pasta antiga, nada a migrar", !LegacyMigration.MigrateConfigDirectory(Path.Combine(mig, "x"), Path.Combine(mig, "y")));
    try { Directory.Delete(mig, true); } catch { }

    string regPath = @"Software\NerdKeys-SmokeTest-" + Guid.NewGuid().ToString("N");
    using (var run = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(regPath))
    {
        Check("sem entrada antiga, o Run não muda", !LegacyMigration.MigrateRunValue(run, "NerdKeys", @"C:\x\NerdKeys.exe")
            && run.GetValue("NerdKeys") == null);
        run.SetValue("MacKeyMapper", "\"C:\\Program Files\\MacKeyMapper\\app\\MacKeyMapper.UI.exe\"");
        Check("Iniciar com o Windows passa para o NerdKeys", LegacyMigration.MigrateRunValue(run, "NerdKeys", @"C:\x\NerdKeys.exe")
            && (run.GetValue("NerdKeys") as string) == "\"C:\\x\\NerdKeys.exe\"" && run.GetValue("MacKeyMapper") == null);
    }
    Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(regPath, false);

    // Quem tem o MacKeyMapper 2.1.0 a 2.3.1 procura este arquivo na release e roda o Setup.exe da raiz.
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root != null && !File.Exists(Path.Combine(root.FullName, "NerdKeys.sln"))) root = root.Parent;
    Check("achou a raiz do repositório", root != null);
    if (root != null)
    {
        string rel = File.ReadAllText(Path.Combine(root.FullName, ".github", "workflows", "release.yml"));
        Check("release publica também o MacKeyMapper-Setup.zip (atualizador antigo)", rel.Contains("dist/MacKeyMapper-Setup.zip"));
        string pkg = File.ReadAllText(Path.Combine(root.FullName, "build-package.ps1"));
        Check("pacote tem Setup.exe na raiz e o instalador em installer (atualizador antigo)",
            pkg.Contains(@"publish\Setup.exe") && pkg.Contains(@"installer\*.ps1"));
    }
}

Console.WriteLine();
Console.WriteLine(failures == 0 ? "TODOS OS TESTES PASSARAM." : $"{failures} TESTE(S) FALHARAM.");
return failures == 0 ? 0 : 1;
