using System;
using System.Collections.Generic;
using System.Linq;

namespace MacKeyMapper.Core;

/// <summary>
/// Interpreta atalhos em texto (ex.: "WIN+TAB", "CTRL+SHIFT+ESC") e os envia ao Windows
/// através de SendInput, simulando o teclado.
/// </summary>
public static class ShortcutParser
{
    private static readonly Dictionary<string, ushort> Nomes = new(StringComparer.OrdinalIgnoreCase)
    {
        // modificadores (usamos as variantes esquerdas)
        ["WIN"] = NativeMethods.VK_LWIN,
        ["WINDOWS"] = NativeMethods.VK_LWIN,
        ["META"] = NativeMethods.VK_LWIN,
        ["CMD"] = NativeMethods.VK_LWIN,
        ["COMMAND"] = NativeMethods.VK_LWIN,
        ["CTRL"] = NativeMethods.VK_LCONTROL,
        ["CONTROL"] = NativeMethods.VK_LCONTROL,
        ["ALT"] = NativeMethods.VK_LALT,
        ["OPTION"] = NativeMethods.VK_LALT,
        ["OPT"] = NativeMethods.VK_LALT,
        ["SHIFT"] = NativeMethods.VK_LSHIFT,

        // teclas nomeadas
        ["TAB"] = 0x09,
        ["SPACE"] = 0x20,
        ["ENTER"] = 0x0D,
        ["RETURN"] = 0x0D,
        ["ESC"] = 0x1B,
        ["ESCAPE"] = 0x1B,
        ["BACKSPACE"] = 0x08,
        ["BACK"] = 0x08,
        ["DELETE"] = 0x2E,
        ["DEL"] = 0x2E,
        ["INSERT"] = 0x2D,
        ["INS"] = 0x2D,
        ["HOME"] = 0x24,
        ["END"] = 0x23,
        ["PAGEUP"] = 0x21,
        ["PGUP"] = 0x21,
        ["PAGEDOWN"] = 0x22,
        ["PGDN"] = 0x22,
        ["LEFT"] = 0x25,
        ["UP"] = 0x26,
        ["RIGHT"] = 0x27,
        ["DOWN"] = 0x28,
        ["PRINTSCREEN"] = 0x2C,
        ["PRTSC"] = 0x2C,
        ["PAUSE"] = 0x13,
        ["APPS"] = 0x5D,
        ["MENU"] = 0x5D,
        ["PERIOD"] = 0xBE,
        ["DOT"] = 0xBE,
        ["COMMA"] = 0xBC,
        ["MINUS"] = 0xBD,
        ["PLUS"] = 0xBB,
        ["SLASH"] = 0xBF,
        ["BACKSLASH"] = 0xDC,
        ["SEMICOLON"] = 0xBA,
        ["QUOTE"] = 0xDE,
        ["LBRACKET"] = 0xDB,
        ["RBRACKET"] = 0xDD,
        ["TILDE"] = 0xC0,

        // símbolos, para permitir atalhos como WIN+.
        ["."] = 0xBE,
        [","] = 0xBC,
        ["-"] = 0xBD,
        ["="] = 0xBB,
        ["/"] = 0xBF,
        ["\\"] = 0xDC,
        [";"] = 0xBA,
        ["'"] = 0xDE,
        ["["] = 0xDB,
        ["]"] = 0xDD,
        ["`"] = 0xC0,
    };

    /// <summary>
    /// Teclas que exigem a flag KEYEVENTF_EXTENDEDKEY para serem interpretadas corretamente.
    /// </summary>
    private static readonly HashSet<ushort> Estendidas = new()
    {
        0x2E, 0x2D, 0x24, 0x23, 0x21, 0x22, // Del Ins Home End PgUp PgDn
        0x25, 0x26, 0x27, 0x28,             // setas
        0x2C, 0x5D,                         // PrintScreen Apps
        0x5B, 0x5C,                         // Win esquerdo/direito
    };

    /// <summary>
    /// Indica se a tecla precisa da flag de tecla estendida ao ser enviada.
    /// </summary>
    public static bool EhTeclaEstendida(ushort vk) => Estendidas.Contains(vk);

    /// <summary>
    /// Converte "WIN+TAB" na sequência de teclas virtuais a pressionar.
    /// </summary>
    public static bool TryParse(string? texto, out List<ushort> teclas, out string? erro)
    {
        teclas = new List<ushort>();
        erro = null;

        if (string.IsNullOrWhiteSpace(texto))
        {
            erro = "Informe um atalho, por exemplo WIN+TAB.";
            return false;
        }

        var partes = texto.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (partes.Length == 0)
        {
            erro = "Atalho vazio.";
            return false;
        }

        var vistos = new HashSet<ushort>();
        foreach (var parte in partes)
        {
            if (!TryParseTecla(parte, out ushort vk))
            {
                erro = $"Tecla desconhecida no atalho: '{parte}'.";
                return false;
            }

            if (!vistos.Add(vk))
            {
                erro = $"Tecla repetida no atalho: '{parte}'.";
                return false;
            }

            teclas.Add(vk);
        }

        // A última tecla é a principal; as anteriores são modificadores.
        if (teclas.Count > 1 && teclas[..^1].Any(vk => !EhModificador(vk)))
        {
            erro = "Use modificadores (WIN, CTRL, ALT, SHIFT) antes da tecla principal.";
            return false;
        }

        return true;
    }

    private static bool EhModificador(ushort vk) =>
        vk is NativeMethods.VK_LWIN or NativeMethods.VK_LCONTROL or NativeMethods.VK_LALT or NativeMethods.VK_LSHIFT;

    private static bool TryParseTecla(string parte, out ushort vk)
    {
        vk = 0;

        if (Nomes.TryGetValue(parte, out vk))
        {
            return true;
        }

        // F1..F24
        if (parte.Length >= 2 && (parte[0] == 'F' || parte[0] == 'f') &&
            int.TryParse(parte[1..], out int numero) && numero >= 1 && numero <= 24)
        {
            vk = (ushort)(0x6F + numero); // F1 = 0x70
            return true;
        }

        // Letras e dígitos
        if (parte.Length == 1)
        {
            char c = char.ToUpperInvariant(parte[0]);
            if (c >= 'A' && c <= 'Z')
            {
                vk = (ushort)c;
                return true;
            }
            if (c >= '0' && c <= '9')
            {
                vk = (ushort)c;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Envia o atalho ao Windows. Lança <see cref="InvalidOperationException"/> se o texto for inválido.
    /// </summary>
    public static void Send(string? texto)
    {
        if (!TryParse(texto, out var teclas, out var erro))
        {
            throw new InvalidOperationException(erro ?? "Atalho inválido.");
        }

        var entradas = new List<NativeMethods.INPUT>(teclas.Count * 2);

        foreach (var vk in teclas)
        {
            entradas.Add(Criar(vk, teclaSolta: false));
        }
        for (int i = teclas.Count - 1; i >= 0; i--)
        {
            entradas.Add(Criar(teclas[i], teclaSolta: true));
        }

        var array = entradas.ToArray();
        uint enviados = NativeMethods.SendInput((uint)array.Length, array,
            System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.INPUT)));

        if (enviados != array.Length)
        {
            throw new InvalidOperationException($"Falha ao enviar o atalho. Enviados {enviados} de {array.Length}.");
        }
    }

    private static NativeMethods.INPUT Criar(ushort vk, bool teclaSolta) =>
        NativeMethods.CreateKeyInput(vk, teclaSolta, Estendidas.Contains(vk));
}
