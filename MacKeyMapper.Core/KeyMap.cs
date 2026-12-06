using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace MacKeyMapper.Core;

/// <summary>
/// Tipo de ação executada quando uma tecla mapeada é pressionada.
/// </summary>
[JsonConverter(typeof(StringEnumConverter))]
public enum ActionType
{
    None,
    LockWorkstation,
    Sleep,
    BrightnessDown,
    BrightnessUp,
    TaskView,
    Search,
    ShowDesktop,
    Notifications,
    Dictation,
    Emoji,
    Screenshot,
    VolumeUp,
    VolumeDown,
    VolumeMute,
    MediaPlayPause,
    MediaNextTrack,
    MediaPrevTrack,
    MediaStop,
    Shortcut,
    LaunchApp,
    RunCommand,
    SendKey,
}

/// <summary>
/// Em que situação um mapeamento vale, conforme o estado da tecla fn do Magic
/// Keyboard (lido pelo driver MacKeyFilter).
/// </summary>
[JsonConverter(typeof(StringEnumConverter))]
public enum FnMode
{
    /// <summary>Vale sempre, com ou sem fn (comportamento sem driver).</summary>
    Any,
    /// <summary>Vale só quando o fn NÃO está pressionado (ex.: F1 = brilho).</summary>
    WithoutFn,
    /// <summary>Vale só quando o fn está pressionado (ex.: fn+F1).</summary>
    WithFn,
}

/// <summary>
/// Teclas do Magic Keyboard que o Windows não recebe como tecla. O driver
/// MacKeyFilter as lê do relatório HID cru; o app as trata como códigos
/// virtuais fora da faixa do Windows (acima de 0xFF).
/// </summary>
public static class SpecialKeys
{
    /// <summary>fn/globo pressionado e solto sozinho.</summary>
    public const int FnTap = 0x100;

    /// <summary>Botão de bloqueio (Touch ID), canto superior direito.</summary>
    public const int LockButton = 0x101;

    public static bool IsSpecial(int virtualKey) => virtualKey is FnTap or LockButton;

    public static string Describe(int virtualKey) => virtualKey switch
    {
        FnTap => Loc.T("drv.fnTap"),
        LockButton => Loc.T("drv.lockButton"),
        0x08 => Loc.T("key.delete"),
        0x2E => Loc.T("key.deleteFwd"),
        0x5F => Loc.T("key.power"),
        0xAD => Loc.T("top.mute"),
        0xAE => Loc.T("top.volDown"),
        0xAF => Loc.T("top.volUp"),
        0xB0 => Loc.T("top.nextTrack"),
        0xB1 => Loc.T("top.prevTrack"),
        0xB2 => Loc.T("act.stop"),
        0xB3 => Loc.T("top.playPause"),
        >= 0x70 and <= 0x7B => "F" + (virtualKey - 0x6F), // F1..F12
        _ => $"0x{virtualKey:X2}",
    };
}

/// <summary>
/// Mapeamento de uma tecla de origem (código virtual do Windows) para uma ação de destino.
/// </summary>
public class KeyMap
{
    /// <summary>
    /// Código virtual da tecla de origem (ex.: 0x5F = power, 0xAD = volume mudo).
    /// Usar -1 para indicar "qualquer tecla não mapeada" (coringa) — reservado para futuro.
    /// </summary>
    [JsonProperty("virtualKey")]
    public int VirtualKey { get; set; }

    /// <summary>
    /// Nome amigável da tecla de origem (apenas documentação/exibição).
    /// </summary>
    [JsonProperty("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Ação executada quando a tecla é pressionada.
    /// </summary>
    [JsonProperty("action")]
    public ActionType Action { get; set; } = ActionType.None;

    /// <summary>
    /// Argumento da ação (caminho do app para LaunchApp, comando para RunCommand, etc.).
    /// </summary>
    [JsonProperty("argument")]
    public string? Argument { get; set; }

    /// <summary>
    /// Se verdadeiro, a tecla original é suprimida (não chega ao Windows).
    /// </summary>
    [JsonProperty("suppressOriginal")]
    public bool SuppressOriginal { get; set; } = true;

    /// <summary>
    /// Quando o mapeamento vale em relação ao fn. Sem o driver, o fn é sempre
    /// visto como solto: <see cref="FnMode.WithFn"/> nunca dispara.
    /// </summary>
    [JsonProperty("fn")]
    public FnMode Fn { get; set; } = FnMode.Any;

    /// <summary>Rótulo do modo fn (apenas interface).</summary>
    [JsonIgnore]
    public string FnLabel => Fn switch
    {
        FnMode.WithoutFn => Loc.T("fn.without"),
        FnMode.WithFn => Loc.T("fn.with"),
        _ => Loc.T("fn.any"),
    };

    /// <summary>Rótulo da tecla de origem (apenas interface).</summary>
    [JsonIgnore]
    public string KeyLabel => SpecialKeys.Describe(VirtualKey);

    /// <summary>
    /// Rótulo amigável da ação (usado apenas na interface).
    /// </summary>
    [JsonIgnore]
    public string ActionLabel => ActionCatalog.LabelFor(Action);

    /// <summary>
    /// Se verdadeiro, o mapeamento está ativo.
    /// </summary>
    [JsonProperty("enabled")]
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Opções globais do mapeador de teclas.
/// </summary>
public class KeyMapperOptions
{
    [JsonProperty("startMinimized")]
    public bool StartMinimized { get; set; } = true;

    [JsonProperty("startWithWindows")]
    public bool StartWithWindows { get; set; } = false;

    [JsonProperty("logKeyEvents")]
    public bool LogKeyEvents { get; set; } = false;

    /// <summary>
    /// Indica que a fileira superior do Mac já foi aplicada automaticamente uma
    /// vez (no primeiro início com o driver). Evita reimpor o layout depois que
    /// o usuário ajustar os mapeamentos a seu gosto.
    /// </summary>
    [JsonProperty("topRowApplied")]
    public bool TopRowApplied { get; set; } = false;

    /// <summary>
    /// Atalhos de edição estilo Mac: ⌘C/⌘V/⌘X/⌘A/⌘Z viram Ctrl+tecla. Desligado
    /// por padrão (o usuário liga se quiser). Os demais atalhos com ⌘ continuam
    /// agindo como a tecla Windows.
    /// </summary>
    [JsonProperty("appleEditingShortcuts")]
    public bool AppleEditingShortcuts { get; set; } = false;

    /// <summary>
    /// Modo Mac completo: além do grupo base, liga os atalhos ⌘ que conflitam com
    /// a tecla Windows (⌘L, ⌘D, ⌘R, ⌘Tab, ⌘Espaço). Desligado por padrão.
    /// </summary>
    [JsonProperty("appleFullMode")]
    public bool AppleFullMode { get; set; } = false;

    /// <summary>
    /// Mostra um ícone extra na bandeja com a carga da bateria do teclado
    /// (porcentagem via Bluetooth; "carregando" quando está no cabo). Ligado por padrão.
    /// </summary>
    [JsonProperty("showBatteryTrayIcon")]
    public bool ShowBatteryTrayIcon { get; set; } = true;

    /// <summary>Procura versões novas no GitHub Releases (ao abrir e 1x por dia).</summary>
    [JsonProperty("checkForUpdates")]
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Idioma do app: "auto" (idioma do Windows), "pt", "en" ou "es".</summary>
    [JsonProperty("language")]
    public string Language { get; set; } = "auto";

    /// <summary>Aparência: "auto" (modo claro/escuro do Windows), "light" ou "dark".</summary>
    [JsonProperty("theme")]
    public string Theme { get; set; } = "auto";

    [JsonProperty("maps")]
    public List<KeyMap> Maps { get; set; } = new();
}
