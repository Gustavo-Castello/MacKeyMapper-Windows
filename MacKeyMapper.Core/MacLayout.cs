using System.Collections.Generic;
using System.Linq;

namespace MacKeyMapper.Core;

/// <summary>
/// Monta os mapeamentos no padrão do macOS (fileira superior F1–F12 e as teclas
/// que dependem do fn). Compartilhado entre a interface (botão "Fileira
/// superior do Mac") e a ativação automática no primeiro início.
/// </summary>
public static class MacLayout
{
    /// <summary>
    /// Garante os mapeamentos da fileira superior (e, com o fn disponível, o
    /// botão de bloqueio e o fn+Delete). Idempotente: não duplica o que já existe.
    /// </summary>
    /// <param name="maps">Lista de mapeamentos a completar (alterada no lugar).</param>
    /// <param name="withFnKeys">
    /// true quando o fn e o Lock chegam ao app (descritor HID ajustado para
    /// F24/F23): F1–F12 valem só sem fn (fn+F1–F12 continuam F1–F12) e inclui
    /// as teclas especiais.
    /// </param>
    /// <returns>Quantos mapeamentos foram adicionados ou ajustados.</returns>
    public static int EnsureTopRow(IList<KeyMap> maps, bool withFnKeys)
    {
        var modo = withFnKeys ? FnMode.WithoutFn : FnMode.Any;
        int mudou = 0;

        foreach (var tecla in ActionCatalog.TopRow)
        {
            var existentes = maps.Where(m => m.VirtualKey == tecla.VirtualKey).ToList();
            if (existentes.Count > 0)
            {
                // Já havia F-key mapeada como "sempre": com o driver, restringe a "sem fn".
                var antigo = existentes.FirstOrDefault(m => m.Fn == FnMode.Any && m.Action == tecla.Action);
                if (withFnKeys && antigo != null && existentes.All(m => m.Fn != FnMode.WithoutFn))
                {
                    antigo.Fn = FnMode.WithoutFn;
                    mudou++;
                }
                continue;
            }
            maps.Add(new KeyMap
            {
                VirtualKey = tecla.VirtualKey, Name = tecla.Name, Action = tecla.Action,
                SuppressOriginal = true, Enabled = true, Fn = modo,
            });
            mudou++;
        }

        if (withFnKeys)
        {
            if (maps.All(m => m.VirtualKey != SpecialKeys.LockButton))
            {
                var bloqueio = ActionCatalog.DriverKeys.First(k => k.VirtualKey == SpecialKeys.LockButton);
                maps.Add(new KeyMap
                {
                    VirtualKey = bloqueio.VirtualKey, Name = bloqueio.Name, Action = bloqueio.Action,
                    SuppressOriginal = true, Enabled = true,
                });
                mudou++;
            }

            // fn/globo sozinho = painel de emoji, como no Mac.
            if (maps.All(m => m.VirtualKey != SpecialKeys.FnTap))
            {
                var fnTap = ActionCatalog.DriverKeys.First(k => k.VirtualKey == SpecialKeys.FnTap);
                maps.Add(new KeyMap
                {
                    VirtualKey = fnTap.VirtualKey, Name = fnTap.Name, Action = fnTap.Action,
                    SuppressOriginal = true, Enabled = true,
                });
                mudou++;
            }

            // fn + Delete (Backspace) = apagar para a frente, como no Mac.
            if (maps.All(m => !(m.VirtualKey == NativeMethods.VK_BACK && m.Fn == FnMode.WithFn)))
            {
                maps.Add(new KeyMap
                {
                    VirtualKey = NativeMethods.VK_BACK, Name = "fn + Delete = apagar para frente",
                    Action = ActionType.SendKey, Argument = NativeMethods.VK_DELETE.ToString(),
                    Fn = FnMode.WithFn, SuppressOriginal = true, Enabled = true,
                });
                mudou++;
            }
        }

        return mudou;
    }
}
