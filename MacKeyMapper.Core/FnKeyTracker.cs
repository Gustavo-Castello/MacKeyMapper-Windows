using System;

namespace MacKeyMapper.Core;

/// <summary>
/// Reconhece o fn e o botão de bloqueio do Magic Keyboard quando o descritor HID
/// em cache foi ajustado para entrega-los como teclas comuns:
/// <list type="bullet">
/// <item>fn   -> F24 (0x87)</item>
/// <item>Lock -> F23 (0x86)</item>
/// </list>
/// Assim o estado do fn chega ao hook de teclado sem driver de kernel.
/// </summary>
public sealed class FnKeyTracker
{
    public const int VkF23 = 0x86; // Lock
    public const int VkF24 = 0x87; // fn / globo

    /// <summary>Tempo máximo entre apertar e soltar o fn para contar como toque.</summary>
    public static readonly TimeSpan FnTapMaxDuration = TimeSpan.FromMilliseconds(600);

    private bool _clean;
    private bool _lockDown;
    private DateTime _downAt;

    /// <summary>True enquanto o fn estiver pressionado.</summary>
    public bool IsFnDown { get; private set; }

    /// <summary>
    /// Processa um evento de tecla. Devolve a tecla especial a disparar
    /// (<see cref="SpecialKeys.FnTap"/> ou <see cref="SpecialKeys.LockButton"/>)
    /// ou null. O chamador deve suprimir F23/F24.
    /// </summary>
    public int? Process(int vk, bool isDown, DateTime utcNow)
    {
        if (vk == VkF24)
        {
            if (isDown)
            {
                // Ignora o auto-repeat: só a primeira borda de descida inicia o toque.
                if (!IsFnDown)
                {
                    IsFnDown = true;
                    _clean = true;
                    _downAt = utcNow;
                }
            }
            else if (IsFnDown)
            {
                IsFnDown = false;
                if (_clean && utcNow - _downAt <= FnTapMaxDuration)
                    return SpecialKeys.FnTap;
            }
            return null;
        }

        if (vk == VkF23)
        {
            if (isDown)
            {
                if (_lockDown) return null;
                _lockDown = true;
                return SpecialKeys.LockButton;
            }
            _lockDown = false;
            return null;
        }

        // Qualquer outra tecla pressionada enquanto o fn está down invalida o
        // "fn sozinho" (fn+F1, fn+seta etc.).
        if (isDown && IsFnDown) _clean = false;
        return null;
    }

    /// <summary>Esquece o estado (ex.: ao pausar/retomar o hook).</summary>
    public void Reset()
    {
        IsFnDown = false;
        _lockDown = false;
        _clean = false;
    }
}
