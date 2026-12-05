using System;
using System.Collections.Generic;

namespace MacKeyMapper.Core;

/// <summary>
/// Cria a instância de ação correspondente a cada <see cref="ActionType"/>.
/// </summary>
public static class ActionFactory
{
    private static readonly Dictionary<ActionType, IKeyAction> _actions = new()
    {
        [ActionType.None] = new NoneAction(),
        [ActionType.LockWorkstation] = new LockWorkstationAction(),
        [ActionType.Sleep] = new SleepAction(),
        [ActionType.BrightnessDown] = new BrightnessAction("Diminuir brilho", -10),
        [ActionType.BrightnessUp] = new BrightnessAction("Aumentar brilho", +10),
        [ActionType.TaskView] = new ShortcutAction("Visão de tarefas", "WIN+TAB"),
        [ActionType.Search] = new ShortcutAction("Buscar", "WIN+S"),
        [ActionType.ShowDesktop] = new ShortcutAction("Mostrar área de trabalho", "WIN+D"),
        [ActionType.Notifications] = new ShortcutAction("Notificações", "WIN+N"),
        [ActionType.Dictation] = new ShortcutAction("Digitação por voz", "WIN+H"),
        [ActionType.Emoji] = new ShortcutAction("Painel de emoji", "WIN+."),
        [ActionType.Screenshot] = new ShortcutAction("Captura de tela", "WIN+SHIFT+S"),
        [ActionType.VolumeUp] = new MediaAction("Aumentar volume", NativeMethods.VK_VOLUME_UP),
        [ActionType.VolumeDown] = new MediaAction("Diminuir volume", NativeMethods.VK_VOLUME_DOWN),
        [ActionType.VolumeMute] = new MediaAction("Alternar mudo", NativeMethods.VK_VOLUME_MUTE),
        [ActionType.MediaPlayPause] = new MediaAction("Play/pause", NativeMethods.VK_MEDIA_PLAY_PAUSE),
        [ActionType.MediaNextTrack] = new MediaAction("Próxima faixa", NativeMethods.VK_MEDIA_NEXT_TRACK),
        [ActionType.MediaPrevTrack] = new MediaAction("Faixa anterior", NativeMethods.VK_MEDIA_PREV_TRACK),
        [ActionType.MediaStop] = new MediaAction("Parar mídia", NativeMethods.VK_MEDIA_STOP),
        [ActionType.Shortcut] = new ShortcutAction("Atalho do teclado"),
        [ActionType.LaunchApp] = new LaunchAppAction(),
        [ActionType.RunCommand] = new RunCommandAction(),
        [ActionType.SendKey] = new SendKeyAction(),
    };

    public static IKeyAction Get(ActionType type) =>
        _actions.TryGetValue(type, out var action) ? action : new NoneAction();
}
