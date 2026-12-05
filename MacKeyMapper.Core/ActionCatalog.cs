using System.Collections.Generic;
using System.Linq;

namespace MacKeyMapper.Core;

/// <summary>
/// Descrição amigável de uma ação disponível na interface.
/// </summary>
public sealed record ActionInfo(ActionType Type, string Label);

/// <summary>
/// Preset de uma tecla da fileira superior do Magic Keyboard (comportamento do macOS).
/// </summary>
public sealed record TopRowKey(int VirtualKey, string Name, ActionType Action);

/// <summary>
/// Catálogo central de ações e dos presets da fileira superior. Mantém os rótulos
/// em um único lugar, para a interface e o grid usarem o mesmo texto.
/// </summary>
public static class ActionCatalog
{
    /// <summary>
    /// Todas as ações, na ordem em que aparecem nos menus.
    /// </summary>
    public static IReadOnlyList<ActionInfo> All { get; } = new List<ActionInfo>
    {
        new(ActionType.None, "Nenhuma (deixa a tecla passar)"),
        new(ActionType.LockWorkstation, "Bloquear estação de trabalho"),
        new(ActionType.Sleep, "Suspender computador"),
        new(ActionType.BrightnessDown, "Diminuir brilho do display interno"),
        new(ActionType.BrightnessUp, "Aumentar brilho do display interno"),
        new(ActionType.TaskView, "Visão de tarefas (Win+Tab)"),
        new(ActionType.Search, "Buscar (Win+S)"),
        new(ActionType.ShowDesktop, "Mostrar área de trabalho (Win+D)"),
        new(ActionType.Notifications, "Notificações (Win+N)"),
        new(ActionType.Dictation, "Digitação por voz (Win+H)"),
        new(ActionType.Emoji, "Painel de emoji (Win+.)"),
        new(ActionType.Screenshot, "Captura de tela (Win+Shift+S)"),
        new(ActionType.VolumeUp, "Aumentar volume"),
        new(ActionType.VolumeDown, "Diminuir volume"),
        new(ActionType.VolumeMute, "Alternar mudo"),
        new(ActionType.MediaPlayPause, "Reproduzir / pausar"),
        new(ActionType.MediaNextTrack, "Próxima faixa"),
        new(ActionType.MediaPrevTrack, "Faixa anterior"),
        new(ActionType.MediaStop, "Parar mídia"),
        new(ActionType.Shortcut, "Atalho do teclado (ex.: WIN+TAB)"),
        new(ActionType.LaunchApp, "Iniciar aplicativo"),
        new(ActionType.RunCommand, "Executar comando"),
        new(ActionType.SendKey, "Enviar uma tecla (código virtual)"),
    };

    /// <summary>
    /// Presets da fileira superior, iguais ao padrão do macOS (F1 a F12).
    /// </summary>
    public static IReadOnlyList<TopRowKey> TopRow { get; } = new List<TopRowKey>
    {
        new(NativeMethods.VK_F1,  "Brilho -",           ActionType.BrightnessDown),
        new(NativeMethods.VK_F2,  "Brilho +",           ActionType.BrightnessUp),
        new(NativeMethods.VK_F3,  "Visão de tarefas",   ActionType.TaskView),
        new(NativeMethods.VK_F4,  "Buscar",             ActionType.Search),
        new(NativeMethods.VK_F5,  "Digitação por voz",  ActionType.Dictation),
        new(NativeMethods.VK_F6,  "Não perturbe",       ActionType.Notifications),
        new(NativeMethods.VK_F7,  "Faixa anterior",     ActionType.MediaPrevTrack),
        new(NativeMethods.VK_F8,  "Reproduzir / pausar", ActionType.MediaPlayPause),
        new(NativeMethods.VK_F9,  "Próxima faixa",      ActionType.MediaNextTrack),
        new(NativeMethods.VK_F10, "Mudo",               ActionType.VolumeMute),
        new(NativeMethods.VK_F11, "Volume -",           ActionType.VolumeDown),
        new(NativeMethods.VK_F12, "Volume +",           ActionType.VolumeUp),
    };

    /// <summary>
    /// Teclas que só existem com o driver MacKeyFilter (não chegam ao Windows).
    /// </summary>
    public static IReadOnlyList<TopRowKey> DriverKeys { get; } = new List<TopRowKey>
    {
        new(SpecialKeys.LockButton, "Botão de bloqueio (Touch ID)", ActionType.LockWorkstation),
        new(SpecialKeys.FnTap,      "fn/globo sozinho",             ActionType.Emoji),
    };

    public static string LabelFor(ActionType type) =>
        All.FirstOrDefault(a => a.Type == type)?.Label ?? type.ToString();
}
