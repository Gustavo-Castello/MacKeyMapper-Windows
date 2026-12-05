using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace MacKeyMapper.Core;

/// <summary>
/// Instala e mantém um hook de teclado de baixo nível (WH_KEYBOARD_LL) em uma
/// thread dedicada com loop de mensagens. Encaminha as teclas pressionadas para
/// o <see cref="KeyRemapper"/>.
/// </summary>
public class KeyboardHook : IDisposable
{
    private readonly KeyRemapper _remapper;
    private readonly NativeMethods.LowLevelKeyboardProc _proc;
    private IntPtr _hookHandle = IntPtr.Zero;
    private Thread? _hookThread;
    private volatile bool _running;
    private readonly ManualResetEventSlim _started = new(false);
    private Exception? _startError;

    public bool IsRunning => _running;

    /// <summary>
    /// Atalhos de edição/produtividade estilo Mac (grupo base): quando ligado, a
    /// tecla ⌘ (Command, que no Windows chega como tecla Windows) passa a acionar
    /// os atalhos do Mac que NÃO conflitam com os atalhos do Windows — copiar,
    /// colar, salvar, buscar, abas, zoom, início/fim de linha, print (⌘⇧3/⌘⇧4),
    /// etc. — e ⌥ (Alt) + setas/Delete vira navegação/apagar por palavra. As
    /// combinações com ⌘ não mapeadas continuam agindo como a tecla Windows.
    /// Desligado por padrão.
    /// </summary>
    public bool AppleEditingShortcuts { get; set; }

    /// <summary>
    /// Modo Mac completo: além do grupo base, ativa os atalhos que conflitam com a
    /// tecla Windows (⌘L, ⌘D, ⌘R, ⌘Tab = Alt+Tab, ⌘Espaço = busca). Desligado por
    /// padrão. Enquanto ligado, esses atalhos ⊞ deixam de valer com a tecla ⌘.
    /// </summary>
    public bool AppleFullMode { get; set; }

    private bool AnyMacMode => AppleEditingShortcuts || AppleFullMode;

    // Teclas de edição mapeadas: C, V, X, A, Z (iguais no Mac e no Windows).
    private static readonly HashSet<int> EditKeys = new() { 0x41, 0x43, 0x56, 0x58, 0x5A };

    /// <summary>Se a tecla faz parte dos atalhos de edição estilo Mac (⌘ -> Ctrl).</summary>
    public static bool IsAppleEditKey(int vk) => EditKeys.Contains(vk);

    /// <summary>Shift/Ctrl/Alt (genéricos e esquerda/direita) — passam direto no modo Mac.</summary>
    private static bool IsModifierKey(int vk) => vk is 0x10 or 0x11 or 0x12   // Shift, Ctrl, Alt
        or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5                        // L/R Shift, Ctrl, Alt
        or 0x5B or 0x5C;                                                       // L/R Win (⌘)
    private volatile bool _cmdDown;
    private readonly HashSet<int> _cmdHandledKeys = new();
    private readonly HashSet<int> _altHandledKeys = new();

    // --- códigos virtuais usados pelos atalhos do Mac ---
    private const int VkBack = 0x08, VkTab = 0x09, VkSpace = 0x20, VkPrtScn = 0x2C;
    private const int VkEnd = 0x23, VkHome = 0x24, VkLeft = 0x25, VkUp = 0x26, VkRight = 0x27, VkDown = 0x28;
    private const int Vk0 = 0x30, Vk3 = 0x33, Vk4 = 0x34;
    private const int VkA = 0x41, VkC = 0x43, VkD = 0x44, VkF = 0x46, VkL = 0x4C, VkN = 0x4E, VkO = 0x4F,
        VkP = 0x50, VkQ = 0x51, VkR = 0x52, VkS = 0x53, VkT = 0x54, VkV = 0x56, VkW = 0x57, VkX = 0x58, VkZ = 0x5A;
    private const int VkF4 = 0x73, VkOemPlus = 0xBB, VkOemMinus = 0xBD;
    private const int VkControl = 0x11, VkMenu = 0x12, VkShift = 0x10, VkLWin = 0x5B;

    /// <summary>
    /// Quando true, a próxima tecla pressionada é capturada e reportada via <see cref="KeyDetected"/>,
    /// sem ser remapeada. Útil para descobrir o código virtual de teclas específicas do teclado.
    /// </summary>
    public bool DetectNextKey { get; set; }

    /// <summary>
    /// Disparado (na thread do hook) quando uma tecla é detectada em modo de detecção.
    /// O argumento é o código virtual (VK) da tecla.
    /// </summary>
    public event Action<int>? KeyDetected;

    private readonly Func<bool>? _fnDown;
    private readonly FnKeyTracker _fnTracker = new();
    private readonly Func<bool> _fnState;

    /// <param name="fnDown">
    /// Fallback opcional para o estado do fn (driver MacKeyFilter legado). O caminho
    /// normal é o <see cref="FnKeyTracker"/>: fn/Lock chegam como F24/F23 quando o
    /// descritor HID em cache foi ajustado.
    /// </param>
    public KeyboardHook(KeyRemapper remapper, Func<bool>? fnDown = null)
    {
        _remapper = remapper ?? throw new ArgumentNullException(nameof(remapper));
        _fnDown = fnDown;
        _fnState = FnDown;
        // CRÍTICO: manter o delegate vivo para o tempo todo que o hook estiver ativo.
        // Se o GC coletar esse delegate, o Windows chamará memória inválida e o processo cai.
        _proc = HookCallback;
    }

    public void Start()
    {
        if (_running) return;

        _fnTracker.Reset();
        _started.Reset();
        _startError = null;
        _hookThread = new Thread(RunMessageLoop)
        {
            IsBackground = true,
            Name = "MacKeyMapper.KeyboardHook"
        };
        _hookThread.SetApartmentState(ApartmentState.STA);
        _hookThread.Start();

        // Aguarda o hook ser instalado (ou falhar).
        if (!_started.Wait(TimeSpan.FromSeconds(5)))
        {
            Stop();
            throw new TimeoutException("O hook de teclado não foi instalado dentro do tempo esperado.");
        }

        if (_startError != null)
        {
            Stop();
            throw new InvalidOperationException("Falha ao instalar o hook de teclado.", _startError);
        }
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;

        // Solicita saída do loop de mensagens da thread do hook.
        if (_hookThread != null)
        {
            NativeMethods.PostThreadMessage((uint)_hookThread.ManagedThreadId, NativeMethods.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            if (!_hookThread.Join(TimeSpan.FromSeconds(3)))
            {
                // Thread não terminou; abandona (é background).
            }
            _hookThread = null;
        }

        if (_hookHandle != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
    }

    private void RunMessageLoop()
    {
        try
        {
            // Instala o hook nesta thread. hMod = NULL porque WH_KEYBOARD_LL não exige módulo.
            _hookHandle = NativeMethods.SetWindowsHookEx(
                NativeMethods.WH_KEYBOARD_LL,
                _proc,
                IntPtr.Zero,
                0);

            if (_hookHandle == IntPtr.Zero)
            {
                int err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                _startError = new InvalidOperationException($"SetWindowsHookEx falhou. Código de erro: {err}");
                _started.Set();
                return;
            }

            _running = true;
            _started.Set();

            // Loop de mensagens. O hook só funciona enquanto esta thread processar mensagens.
            while (_running)
            {
                bool got = NativeMethods.GetMessage(out NativeMethods.MSG msg, IntPtr.Zero, 0, 0);
                if (!got) break; // WM_QUIT recebido

                NativeMethods.TranslateMessage(ref msg);
                NativeMethods.DispatchMessage(ref msg);
            }
        }
        catch (Exception ex)
        {
            _startError = ex;
            _started.Set();
        }
        finally
        {
            _running = false;
            if (_hookHandle != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_hookHandle);
                _hookHandle = IntPtr.Zero;
            }
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _running)
        {
            int msg = (int)wParam;
            bool isDown = msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN;
            bool isUp   = msg == NativeMethods.WM_KEYUP   || msg == NativeMethods.WM_SYSKEYUP;

            if (isDown || isUp)
            {
                var hookStruct = System.Runtime.InteropServices.Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
                int vkCode = hookStruct.vkCode;

                // Tecla injetada pelo próprio app (volume, mídia, atalhos): não reprocessa.
                if (hookStruct.dwExtraInfo == NativeMethods.InjectedMarker)
                {
                    return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                }

                // fn e Lock chegam como F24/F23 quando o descritor HID em cache
                // foi ajustado (sem driver). O tracker também alimenta o estado
                // do fn usado pelo remapeamento de F1..F12.
                int? special = _fnTracker.Process(vkCode, isDown, DateTime.UtcNow);
                if (vkCode is FnKeyTracker.VkF23 or FnKeyTracker.VkF24)
                {
                    // O modo "detectar tecla" precisa enxergar fn/Lock como as
                    // teclas especiais mapeáveis (0x100/0x101), não como F24/F23.
                    if (isDown && DetectNextKey)
                    {
                        DetectNextKey = false;
                        int detected = vkCode == FnKeyTracker.VkF24 ? SpecialKeys.FnTap : SpecialKeys.LockButton;
                        try { KeyDetected?.Invoke(detected); } catch { /* não deixar exceção derrubar o hook */ }
                    }
                    else if (special is int key)
                    {
                        HandleSpecialKey(key);
                    }
                    return (IntPtr)1;
                }

                // Atalhos estilo Mac. Trata down e up, inclusive para a tecla ⌘
                // (Windows). Quando os dois modos estão desligados, não interfere.
                if (AnyMacMode && HandleAppleShortcut(vkCode, isDown))
                {
                    return (IntPtr)1;
                }

                // O remapeamento normal só age no pressionar.
                if (isDown)
                {
                    // Modo de detecção: reporta a próxima tecla e não a remapeia.
                    if (DetectNextKey)
                    {
                        DetectNextKey = false;
                        try { KeyDetected?.Invoke(vkCode); } catch { /* não deixar exceção derrubar o hook */ }
                        return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                    }

                    if (_remapper.HandleKeyDown(vkCode, _fnState))
                    {
                        // Suprime a tecla: não repassa para o próximo hook / para o sistema.
                        return (IntPtr)1;
                    }
                }
            }
        }

        // Repassa adiante para o sistema.
        return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    /// <summary>
    /// Trata os atalhos estilo Mac. Retorna true quando o evento deve ser suprimido
    /// (virou um atalho injetado, ou é a própria tecla ⌘).
    /// </summary>
    private bool HandleAppleShortcut(int vk, bool isDown)
    {
        // A tecla ⌘ (Command) chega como tecla Windows: engole e rastreia o estado,
        // para o sistema não a ver e podermos recompor o atalho certo.
        if (vk == NativeMethods.VK_LWIN || vk == NativeMethods.VK_RWIN)
        {
            _cmdDown = isDown;
            if (!isDown) _cmdHandledKeys.Clear();
            return true;
        }

        // ⌥ (Alt) + setas/Delete: navegação e apagar por palavra (só no grupo base,
        // e só quando ⌘ não está envolvido). Alt não é engolido: neutralizamos só
        // nessas combinações específicas e deixamos Alt+Tab, Alt+F4 etc. passarem.
        if (AppleEditingShortcuts && !_cmdDown && IsAltWordKey(vk) && NativeMethods.IsKeyDown(VkMenu))
        {
            if (isDown)
            {
                if (_altHandledKeys.Add(vk)) InjectAltWord(vk);
            }
            else
            {
                _altHandledKeys.Remove(vk);
            }
            return true;
        }

        if (!_cmdDown) return false; // sem ⌘, nada muda

        // Modificadores (Shift/Ctrl/Alt) passam direto: precisam ficar realmente
        // pressionados para compor o atalho (ex.: ⌘⇧Z = Ctrl+Shift+Z, ⌘⇧4 = print).
        if (IsModifierKey(vk)) return false;

        if (isDown)
        {
            if (_cmdHandledKeys.Add(vk)) InjectCmdShortcut(vk, NativeMethods.IsKeyDown(VkShift));
            return true;
        }

        _cmdHandledKeys.Remove(vk); // keyup: o atalho já foi injetado inteiro
        return true;
    }

    private static bool IsAltWordKey(int vk) =>
        vk is VkLeft or VkRight or VkUp or VkDown or VkBack;

    /// <summary>O que fazer para um ⌘ + tecla.</summary>
    public enum MacAction { Combo, WinKey, PrintScreen, DeleteToLineStart }

    /// <summary>Atalho resolvido: ação e, quando Combo, modificador + tecla (modificador 0 = só a tecla).</summary>
    public readonly record struct MacResolve(MacAction Action, int Modifier, int Key);

    /// <summary>
    /// Decide (sem injetar) o que ⌘ + tecla deve fazer, conforme os grupos ligados.
    /// Função pura — usada pela injeção e pelos testes.
    /// </summary>
    public static MacResolve ResolveCmdShortcut(int vk, bool shift, bool baseOn, bool full)
    {
        if (baseOn)
        {
            switch (vk)
            {
                // Edição e produtividade -> Ctrl+tecla (Shift físico acompanha).
                case VkC: case VkV: case VkX: case VkA: case VkZ:
                case VkS: case VkF: case VkP: case VkO: case VkT: case VkW: case VkN:
                    return new(MacAction.Combo, VkControl, vk);
                case VkQ: return new(MacAction.Combo, VkMenu, VkF4);           // fechar app -> Alt+F4
                case Vk0: return new(MacAction.Combo, VkControl, Vk0);          // zoom reset
                case VkOemPlus: return new(MacAction.Combo, VkControl, VkOemPlus);
                case VkOemMinus: return new(MacAction.Combo, VkControl, VkOemMinus);
                case VkLeft: return new(MacAction.Combo, 0, VkHome);            // início da linha
                case VkRight: return new(MacAction.Combo, 0, VkEnd);            // fim da linha
                case VkUp: return new(MacAction.Combo, VkControl, VkHome);      // início do documento
                case VkDown: return new(MacAction.Combo, VkControl, VkEnd);     // fim do documento
                case VkBack: return new(MacAction.DeleteToLineStart, 0, 0);     // ⌘+Delete
                case Vk3 when shift: return new(MacAction.PrintScreen, 0, 0);   // print tela cheia
                case Vk4 when shift: return new(MacAction.Combo, VkLWin, VkS);  // print recorte (⊞+⇧+S)
            }
        }

        if (full)
        {
            switch (vk)
            {
                case VkL: return new(MacAction.Combo, VkControl, VkL);
                case VkD: return new(MacAction.Combo, VkControl, VkD);
                case VkR: return new(MacAction.Combo, VkControl, VkR);
                case VkTab: return new(MacAction.Combo, VkMenu, VkTab);   // trocar de app -> Alt+Tab
                case VkSpace: return new(MacAction.Combo, VkLWin, VkS);    // busca (estilo Spotlight)
            }
        }

        // Não mapeado: age como a tecla Windows, preservando os atalhos do Windows.
        return new(MacAction.WinKey, VkLWin, vk);
    }

    /// <summary>Decide e injeta o atalho para ⌘ + tecla.</summary>
    private void InjectCmdShortcut(int vk, bool shift)
    {
        var r = ResolveCmdShortcut(vk, shift, AppleEditingShortcuts, AppleFullMode);
        switch (r.Action)
        {
            case MacAction.Combo: InjectCombo(r.Modifier, r.Key); break;
            case MacAction.WinKey: InjectCombo(VkLWin, r.Key); break;
            case MacAction.PrintScreen: InjectKeys((VkPrtScn, false), (VkPrtScn, true)); break;
            case MacAction.DeleteToLineStart: InjectDeleteToLineStart(); break;
        }
    }

    /// <summary>⌥ + seta (por palavra / documento) ou ⌥ + Delete (apagar palavra).</summary>
    private void InjectAltWord(int vk)
    {
        int target = vk == VkBack ? VkBack : vk; // Backspace -> Ctrl+Backspace; setas -> Ctrl+seta
        // Neutraliza o Alt físico, aplica Ctrl+tecla e restaura o Alt (para Alt+Tab
        // seguir funcionando se o usuário continuar segurando). Shift físico acompanha.
        InjectKeys(
            (VkMenu, true),
            (VkControl, false), (target, false), (target, true), (VkControl, true),
            (VkMenu, false));
    }

    /// <summary>⌘+Delete: apaga até o início da linha (Shift+Home e depois Backspace).</summary>
    private static void InjectDeleteToLineStart()
    {
        InjectKeys(
            (VkShift, false), (VkHome, false), (VkHome, true), (VkShift, true),
            (VkBack, false), (VkBack, true));
    }

    /// <summary>Injeta modificador + tecla (down/up). modifierVk 0 = só a tecla.</summary>
    private static void InjectCombo(int modifierVk, int keyVk)
    {
        if (modifierVk == 0)
            InjectKeys((keyVk, false), (keyVk, true));
        else
            InjectKeys((modifierVk, false), (keyVk, false), (keyVk, true), (modifierVk, true));
    }

    /// <summary>Envia uma sequência de eventos de tecla (vk, keyDown), marcada como injetada.</summary>
    private static void InjectKeys(params (int vk, bool down)[] events)
    {
        var inputs = new NativeMethods.INPUT[events.Length];
        for (int i = 0; i < events.Length; i++)
        {
            ushort vk = (ushort)events[i].vk;
            inputs[i] = NativeMethods.CreateKeyInput(vk, keyUp: !events[i].down,
                extended: ShortcutParser.EhTeclaEstendida(vk));
        }
        NativeMethods.SendInput((uint)inputs.Length, inputs,
            System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.INPUT)));
    }

    /// <summary>
    /// Entrega uma tecla especial vinda do driver (botão de bloqueio, fn sozinho).
    /// Respeita a pausa e o modo de detecção, como uma tecla comum.
    /// </summary>
    public void HandleSpecialKey(int specialKey)
    {
        if (!_running) return;

        if (DetectNextKey)
        {
            DetectNextKey = false;
            try { KeyDetected?.Invoke(specialKey); } catch { /* ignora */ }
            return;
        }

        _remapper.HandleKeyDown(specialKey, _fnState);
    }

    /// <summary>
    /// Estado do fn para o remapeamento: F24 (descritor ajustado) ou, como
    /// fallback, o driver MacKeyFilter legado.
    /// </summary>
    private bool FnDown() => _fnTracker.IsFnDown || (_fnDown?.Invoke() ?? false);

    public void Dispose()
    {
        Stop();
        _started.Dispose();
        GC.SuppressFinalize(this);
    }
}
