using System.Collections.Generic;
using System.Linq;

namespace MacKeyMapper.Core;

/// <summary>
/// Descrição amigável de uma ação disponível na interface. O texto vem do idioma atual
/// (ver <see cref="Loc"/>); <see cref="LabelKey"/> é a chave de tradução.
/// </summary>
public sealed record ActionInfo(ActionType Type, string LabelKey)
{
    public string Label => Loc.T(LabelKey);
}

/// <summary>
/// Preset de uma tecla da fileira superior do Magic Keyboard (comportamento do macOS).
/// </summary>
public sealed record TopRowKey(int VirtualKey, string NameKey, ActionType Action)
{
    public string Name => Loc.T(NameKey);
}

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
        new(ActionType.None, "act.none"),
        new(ActionType.LockWorkstation, "act.lock"),
        new(ActionType.Sleep, "act.sleep"),
        new(ActionType.BrightnessDown, "act.brightDown"),
        new(ActionType.BrightnessUp, "act.brightUp"),
        new(ActionType.TaskView, "act.taskView"),
        new(ActionType.Search, "act.search"),
        new(ActionType.ShowDesktop, "act.showDesktop"),
        new(ActionType.Notifications, "act.notifications"),
        new(ActionType.Dictation, "act.dictation"),
        new(ActionType.Emoji, "act.emoji"),
        new(ActionType.Screenshot, "act.screenshot"),
        new(ActionType.VolumeUp, "act.volUp"),
        new(ActionType.VolumeDown, "act.volDown"),
        new(ActionType.VolumeMute, "act.mute"),
        new(ActionType.MediaPlayPause, "act.playPause"),
        new(ActionType.MediaNextTrack, "act.nextTrack"),
        new(ActionType.MediaPrevTrack, "act.prevTrack"),
        new(ActionType.MediaStop, "act.stop"),
        new(ActionType.Shortcut, "act.shortcut"),
        new(ActionType.LaunchApp, "act.launch"),
        new(ActionType.RunCommand, "act.runCmd"),
        new(ActionType.SendKey, "act.sendKey"),
    };

    /// <summary>
    /// Presets da fileira superior, iguais ao padrão do macOS (F1 a F12).
    /// </summary>
    public static IReadOnlyList<TopRowKey> TopRow { get; } = new List<TopRowKey>
    {
        new(NativeMethods.VK_F1,  "top.brightDown",  ActionType.BrightnessDown),
        new(NativeMethods.VK_F2,  "top.brightUp",    ActionType.BrightnessUp),
        new(NativeMethods.VK_F3,  "top.taskView",    ActionType.TaskView),
        new(NativeMethods.VK_F4,  "top.search",      ActionType.Search),
        new(NativeMethods.VK_F5,  "top.dictation",   ActionType.Dictation),
        new(NativeMethods.VK_F6,  "top.dnd",         ActionType.Notifications),
        new(NativeMethods.VK_F7,  "top.prevTrack",   ActionType.MediaPrevTrack),
        new(NativeMethods.VK_F8,  "top.playPause",   ActionType.MediaPlayPause),
        new(NativeMethods.VK_F9,  "top.nextTrack",   ActionType.MediaNextTrack),
        new(NativeMethods.VK_F10, "top.mute",        ActionType.VolumeMute),
        new(NativeMethods.VK_F11, "top.volDown",     ActionType.VolumeDown),
        new(NativeMethods.VK_F12, "top.volUp",       ActionType.VolumeUp),
    };

    /// <summary>
    /// Teclas que só existem com o driver MacKeyFilter (não chegam ao Windows).
    /// </summary>
    public static IReadOnlyList<TopRowKey> DriverKeys { get; } = new List<TopRowKey>
    {
        new(SpecialKeys.LockButton, "drv.lockButton", ActionType.LockWorkstation),
        new(SpecialKeys.FnTap,      "drv.fnTap",      ActionType.Emoji),
    };

    public static string LabelFor(ActionType type) =>
        All.FirstOrDefault(a => a.Type == type)?.Label ?? type.ToString();
}
