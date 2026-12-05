using System;
using System.Collections.Generic;

namespace MacKeyMapper.Core;

/// <summary>
/// Interpreta os relatórios HID crus do Magic Keyboard (vindos do driver
/// MacKeyFilter) e reconhece as teclas que o Windows não recebe:
/// o botão de bloqueio e o fn tocado sozinho.
///
/// Relatório de teclado (Report ID 1, 10 bytes):
///   [0] report ID = 1   [1] modificadores   [2] reservado
///   [3..8] teclas       [9] bits do fornecedor (0x02 = fn, 0x04 = bloqueio)
/// </summary>
public sealed class SpecialKeyDetector
{
    public const byte FnBit = 0x02;
    public const byte LockBit = 0x04;

    /// <summary>Tempo máximo entre apertar e soltar o fn para contar como toque.</summary>
    public static readonly TimeSpan FnTapMaxDuration = TimeSpan.FromMilliseconds(600);

    private bool _fnDown;
    private bool _lockDown;
    private bool _fnClean;
    private DateTime _fnDownAt;

    /// <summary>
    /// Processa um relatório e devolve as teclas especiais disparadas por ele
    /// (códigos de <see cref="SpecialKeys"/>). Relatórios que não são de teclado
    /// são ignorados.
    /// </summary>
    public IReadOnlyList<int> Process(ReadOnlySpan<byte> report, DateTime timestampUtc)
    {
        if (report.Length < 10 || report[0] != 0x01) return Array.Empty<int>();

        List<int>? fired = null;
        byte vendor = report[9];
        bool fn = (vendor & FnBit) != 0;
        bool lockBtn = (vendor & LockBit) != 0;
        bool otherInput = report[1] != 0 || lockBtn;
        for (int i = 3; i <= 8 && !otherInput; i++)
        {
            if (report[i] != 0) otherInput = true;
        }

        // Botão de bloqueio: dispara na borda de subida.
        if (lockBtn && !_lockDown)
        {
            (fired ??= new List<int>()).Add(SpecialKeys.LockButton);
        }
        _lockDown = lockBtn;

        // fn sozinho: apertou e soltou rápido, sem nenhuma outra tecla no meio.
        if (fn && !_fnDown)
        {
            _fnDownAt = timestampUtc;
            _fnClean = !otherInput;
        }
        else if (fn && otherInput)
        {
            _fnClean = false;
        }
        else if (!fn && _fnDown)
        {
            if (_fnClean && timestampUtc - _fnDownAt <= FnTapMaxDuration)
            {
                (fired ??= new List<int>()).Add(SpecialKeys.FnTap);
            }
            _fnClean = false;
        }
        _fnDown = fn;

        return fired ?? (IReadOnlyList<int>)Array.Empty<int>();
    }

    /// <summary>Esquece o estado (ex.: depois de reconectar ao driver).</summary>
    public void Reset()
    {
        _fnDown = _lockDown = _fnClean = false;
    }
}
