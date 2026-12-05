using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using MacKeyMapper.Core;

namespace MacKeyMapper.UI;

/// <summary>
/// Janela de diálogo para adicionar ou editar um mapeamento de tecla.
/// </summary>
public partial class AddEditMapWindow : Window
{
    private class PresetItem
    {
        public int Key { get; init; }
        public string Name { get; init; } = string.Empty;
        public ActionType Action { get; init; } = ActionType.None;
        public string? Argument { get; init; }
        public override string ToString() => Name;
    }

    private static List<PresetItem> BuildPresets()
    {
        var lista = new List<PresetItem>();

        // Fileira superior: F1..F12 (a mesma tecla que o macOS usa para brilho/mídia).
        for (int i = 0; i < ActionCatalog.TopRow.Count; i++)
        {
            var tecla = ActionCatalog.TopRow[i];
            lista.Add(new PresetItem
            {
                Key = tecla.VirtualKey,
                Name = $"F{i + 1} — {tecla.Name}",
                Action = tecla.Action,
            });
        }

        // Teclas que só o driver MacKeyFilter enxerga.
        foreach (var tecla in ActionCatalog.DriverKeys)
        {
            lista.Add(new PresetItem
            {
                Key = tecla.VirtualKey,
                Name = $"{tecla.Name} — exige o driver",
                Action = tecla.Action,
            });
        }

        // Teclas especiais que o firmware expõe ao Windows.
        lista.AddRange(new[]
        {
            new PresetItem { Key = NativeMethods.VK_POWER,             Name = "Power (0x5F) — só se o modelo enviar", Action = ActionType.LockWorkstation },
            new PresetItem { Key = NativeMethods.VK_VOLUME_MUTE,       Name = "Mudo",                                      Action = ActionType.VolumeMute },
            new PresetItem { Key = NativeMethods.VK_VOLUME_DOWN,       Name = "Volume -",                                  Action = ActionType.VolumeDown },
            new PresetItem { Key = NativeMethods.VK_VOLUME_UP,         Name = "Volume +",                                  Action = ActionType.VolumeUp },
            new PresetItem { Key = NativeMethods.VK_MEDIA_PLAY_PAUSE,  Name = "Play / Pause",                              Action = ActionType.MediaPlayPause },
            new PresetItem { Key = NativeMethods.VK_MEDIA_NEXT_TRACK,  Name = "Próxima faixa",                             Action = ActionType.MediaNextTrack },
            new PresetItem { Key = NativeMethods.VK_MEDIA_PREV_TRACK,  Name = "Faixa anterior",                            Action = ActionType.MediaPrevTrack },
            new PresetItem { Key = NativeMethods.VK_MEDIA_STOP,        Name = "Parar mídia",                               Action = ActionType.MediaStop },
            new PresetItem { Key = NativeMethods.VK_LAUNCH_MAIL,       Name = "E-mail / Mail",                             Action = ActionType.LaunchApp, Argument = "mailto:" },
            new PresetItem { Key = NativeMethods.VK_LAUNCH_APP1,       Name = "Aplicativo 1",                              Action = ActionType.LaunchApp },
            new PresetItem { Key = NativeMethods.VK_LAUNCH_APP2,       Name = "Aplicativo 2",                              Action = ActionType.LaunchApp },
        });

        return lista;
    }

    private readonly List<PresetItem> _presets = BuildPresets();

    private sealed record FnOption(FnMode Mode, string Label);

    private static readonly List<FnOption> FnOptions = new()
    {
        new(FnMode.Any, "Sempre (com ou sem fn)"),
        new(FnMode.WithoutFn, "Só sem fn (ex.: F1 = brilho)"),
        new(FnMode.WithFn, "Só com fn (ex.: fn+F1)"),
    };

    public KeyMap? Result { get; private set; }
    private readonly KeyMap? _editing;

    public AddEditMapWindow(KeyMap? editing = null, int? initialVirtualKey = null)
    {
        InitializeComponent();
        _editing = editing;

        ActionCombo.ItemsSource = ActionCatalog.All;
        ActionCombo.DisplayMemberPath = nameof(ActionInfo.Label);
        ActionCombo.SelectedValuePath = nameof(ActionInfo.Type);

        PresetCombo.ItemsSource = _presets;

        FnCombo.ItemsSource = FnOptions;
        FnCombo.DisplayMemberPath = nameof(FnOption.Label);
        FnCombo.SelectedValuePath = nameof(FnOption.Mode);
        FnCombo.SelectedValue = _editing?.Fn ?? FnMode.Any;

        if (_editing != null)
        {
            VkText.Text = $"0x{_editing.VirtualKey:X2}";
            NameText.Text = _editing.Name;
            ActionCombo.SelectedValue = _editing.Action;
            ArgText.Text = _editing.Argument ?? string.Empty;
            EnabledCheck.IsChecked = _editing.Enabled;
            SuppressCheck.IsChecked = _editing.SuppressOriginal;
            UpdateArgumentVisibility();
        }
        else if (initialVirtualKey is int vk)
        {
            VkText.Text = $"0x{vk:X2}";
            NameText.Text = $"Tecla 0x{vk:X2}";
            // Tenta casar com um preset conhecido para sugerir ação.
            var match = _presets.FirstOrDefault(p => p.Key == vk);
            if (match != null)
            {
                NameText.Text = match.Name;
                ActionCombo.SelectedValue = match.Action;
                ArgText.Text = match.Argument ?? string.Empty;
            }
            else
            {
                ActionCombo.SelectedValue = ActionType.None;
            }
            UpdateArgumentVisibility();
        }
        else
        {
            // Seleciona o primeiro preset por padrão.
            PresetCombo.SelectedIndex = 0;
        }
    }

    private void PresetCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (PresetCombo.SelectedItem is PresetItem p)
        {
            VkText.Text = $"0x{p.Key:X2}";
            if (string.IsNullOrWhiteSpace(NameText.Text) || _editing == null)
                NameText.Text = p.Name;
            ActionCombo.SelectedValue = p.Action;
            ArgText.Text = p.Argument ?? string.Empty;
            UpdateArgumentVisibility();
        }
    }

    private void ActionCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdateArgumentVisibility();
    }

    private void UpdateArgumentVisibility()
    {
        var acao = ActionCombo.SelectedValue as ActionType? ?? ActionType.None;
        bool precisa = acao is ActionType.LaunchApp or ActionType.RunCommand
            or ActionType.SendKey or ActionType.Shortcut;

        ArgLabel.Visibility = precisa ? Visibility.Visible : Visibility.Collapsed;
        ArgText.Visibility = precisa ? Visibility.Visible : Visibility.Collapsed;
        ArgLabel.Text = acao switch
        {
            ActionType.LaunchApp => "Caminho do aplicativo ou arquivo:",
            ActionType.RunCommand => "Comando (executado via cmd.exe):",
            ActionType.SendKey => "Código virtual da tecla de destino (ex.: 7B = F12):",
            ActionType.Shortcut => "Atalho (ex.: WIN+TAB, CTRL+SHIFT+ESC):",
            _ => "Argumento:",
        };

        if (!precisa) ArgText.Clear();
    }

    private static int? ParseVirtualKey(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        try
        {
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || text.Contains('x'))
                return Convert.ToInt32(text, 16);
            return int.Parse(text, CultureInfo.InvariantCulture);
        }
        catch { return null; }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        int? vk = ParseVirtualKey(VkText.Text);
        if (vk is null || vk < 0 || (vk > 0xFF && !SpecialKeys.IsSpecial(vk.Value)))
        {
            System.Windows.MessageBox.Show("Informe um código virtual válido (0x00 a 0xFF, ou 0x100 = fn sozinho, 0x101 = botão de bloqueio).", "MacKeyMapper",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(NameText.Text))
        {
            System.Windows.MessageBox.Show("Informe um nome amigável para a tecla.", "MacKeyMapper",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var action = ActionCombo.SelectedValue as ActionType? ?? ActionType.None;
        string? argument = string.IsNullOrWhiteSpace(ArgText.Text) ? null : ArgText.Text.Trim();

        if (action == ActionType.Shortcut && !ShortcutParser.TryParse(argument, out _, out var erro))
        {
            System.Windows.MessageBox.Show(erro ?? "Atalho inválido.", "MacKeyMapper",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Result = new KeyMap
        {
            VirtualKey = vk.Value,
            Name = NameText.Text.Trim(),
            Action = action,
            Argument = argument,
            SuppressOriginal = SuppressCheck.IsChecked == true,
            Enabled = EnabledCheck.IsChecked == true,
            Fn = FnCombo.SelectedValue as FnMode? ?? FnMode.Any,
        };

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
