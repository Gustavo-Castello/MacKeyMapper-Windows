using System;
using System.Diagnostics;

namespace MacKeyMapper.Core;

/// <summary>
/// Contrato para uma ação executada quando uma tecla mapeada é acionada.
/// </summary>
public interface IKeyAction
{
    string Name { get; }
    void Execute(KeyMap map);
}

/// <summary>
/// Nenhuma ação (passa a tecla adiante ou apenas ignora).
/// </summary>
public sealed class NoneAction : IKeyAction
{
    public string Name => "Nenhuma";
    public void Execute(KeyMap map) { }
}

/// <summary>
/// Bloqueia a estação de trabalho do Windows (Win + L).
/// </summary>
public sealed class LockWorkstationAction : IKeyAction
{
    public string Name => "Bloquear estação de trabalho";
    public void Execute(KeyMap map)
    {
        bool ok = NativeMethods.LockWorkStation();
        if (!ok)
        {
            int err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            throw new InvalidOperationException($"Falha ao bloquear estação de trabalho. Erro: {err}");
        }
    }
}

/// <summary>
/// Coloca o computador em modo de suspensão.
/// </summary>
public sealed class SleepAction : IKeyAction
{
    public string Name => "Suspender computador";
    public void Execute(KeyMap map)
    {
        // Ação de suspensão robusta: delega ao powrprof via rundll32.
        Process.Start(new ProcessStartInfo
        {
            FileName = "rundll32.exe",
            Arguments = "powrprof.dll,SetSuspendState 0,1,0",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
    }
}

/// <summary>
/// Volume / mídia: pressiona a tecla multimídia do Windows (a mesma que as teclas
/// do notebook enviam). O Windows aplica o passo padrão e mostra o indicador.
/// </summary>
/// <remarks>
/// A versão anterior fazia broadcast de WM_APPCOMMAND para todas as janelas. Cada
/// janela repassava o comando ao shell, e um toque virava dezenas: o volume ia
/// direto a 0 ou 100, e o play/pause alternava várias vezes.
/// </remarks>
public sealed class MediaAction : IKeyAction
{
    public string Name { get; }
    public ushort VirtualKey { get; }

    public MediaAction(string name, int virtualKey)
    {
        Name = name;
        VirtualKey = (ushort)virtualKey;
    }

    public void Execute(KeyMap map)
    {
        var inputs = new[]
        {
            NativeMethods.CreateKeyInput(VirtualKey, keyUp: false, extended: true),
            NativeMethods.CreateKeyInput(VirtualKey, keyUp: true, extended: true),
        };
        uint sent = NativeMethods.SendInput((uint)inputs.Length, inputs,
            System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.INPUT)));
        if (sent != inputs.Length)
            throw new InvalidOperationException($"Falha ao enviar tecla de mídia. Enviados {sent} de {inputs.Length}.");
    }
}

/// <summary>
/// Lança um aplicativo ou arquivo pelo caminho informado no argumento.
/// </summary>
public sealed class LaunchAppAction : IKeyAction
{
    public string Name => "Iniciar aplicativo";
    public void Execute(KeyMap map)
    {
        if (string.IsNullOrWhiteSpace(map.Argument)) return;
        int result = NativeMethods.ShellExecute(
            IntPtr.Zero, "open", map.Argument, null, null, NativeMethods.SW_SHOWNORMAL);
        if (result <= 32)
        {
            // Tenta fallback via Process.Start
            try
            {
                Process.Start(new ProcessStartInfo(map.Argument)
                {
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Normal
                });
            }
            catch { /* ignorar */ }
        }
    }
}

/// <summary>
/// Executa um comando de shell via cmd.exe.
/// </summary>
public sealed class RunCommandAction : IKeyAction
{
    public string Name => "Executar comando";
    public void Execute(KeyMap map)
    {
        if (string.IsNullOrWhiteSpace(map.Argument)) return;
        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c {map.Argument}",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
    }
}

/// <summary>
/// Ajusta o brilho do display interno do notebook (o mesmo que as teclas de brilho
/// do próprio notebook controlam).
/// </summary>
public sealed class BrightnessAction : IKeyAction
{
    public string Name { get; }
    private readonly int _delta;

    public BrightnessAction(string name, int delta)
    {
        Name = name;
        _delta = delta;
    }

    public void Execute(KeyMap map)
    {
        if (!MonitorBrightness.TryAdjust(_delta, out var erro))
        {
            throw new InvalidOperationException(erro ?? "Não foi possível ajustar o brilho.");
        }
    }
}

/// <summary>
/// Envia um atalho de teclado descrito em texto (ex.: "WIN+TAB", "CTRL+SHIFT+ESC").
/// </summary>
public sealed class ShortcutAction : IKeyAction
{
    public string Name { get; }
    private readonly string? _atalhoFixo;

    /// <summary>
    /// Cria uma ação de atalho fixo (usado pelos presets: Visão de tarefas, Buscar, etc.).
    /// </summary>
    public ShortcutAction(string name, string? atalhoFixo = null)
    {
        Name = name;
        _atalhoFixo = atalhoFixo;
    }

    public void Execute(KeyMap map)
    {
        ShortcutParser.Send(_atalhoFixo ?? map.Argument);
    }
}

/// <summary>
/// Simula o pressionamento de uma tecla virtual específica (ex.: mapear power para F13).
/// </summary>
public sealed class SendKeyAction : IKeyAction
{
    public string Name => "Enviar tecla";
    public void Execute(KeyMap map)
    {
        if (string.IsNullOrWhiteSpace(map.Argument)) return;
        if (!int.TryParse(map.Argument, out int vk)) return;

        // Usa SendInput para pressionar e soltar a tecla alvo.
        var inputs = new[]
        {
            NativeMethods.CreateKeyInput((ushort)vk, keyUp: false, ShortcutParser.EhTeclaEstendida((ushort)vk)),
            NativeMethods.CreateKeyInput((ushort)vk, keyUp: true, ShortcutParser.EhTeclaEstendida((ushort)vk))
        };
        int sent = (int)NativeMethods.SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.INPUT)));
        if (sent != inputs.Length)
            throw new InvalidOperationException($"Falha ao enviar tecla. Enviados {sent} de {inputs.Length}");
    }
}
