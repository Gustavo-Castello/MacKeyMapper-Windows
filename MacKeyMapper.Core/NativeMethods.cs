using System;
using System.Runtime.InteropServices;

namespace MacKeyMapper.Core;

/// <summary>
/// Declarações P/Invoke das APIs nativas do Windows usadas para hook de teclado,
/// controle de áudio, mídia, bloqueio de estação e execução de comandos.
/// </summary>
public static class NativeMethods
{
    // ---------- Hook de teclado de baixo nível (WH_KEYBOARD_LL) ----------

    public const int WH_KEYBOARD_LL = 13;
    public const int WM_KEYDOWN = 0x0100;
    public const int WM_KEYUP = 0x0101;
    public const int WM_SYSKEYDOWN = 0x0104;
    public const int WM_SYSKEYUP = 0x0105;

    // Flags da estrutura KBDLLHOOKSTRUCT
    public const int LLKHF_EXTENDED = 0x01;
    public const int LLKHF_INJECTED = 0x10;
    public const int LLKHF_ALTDOWN = 0x20;
    public const int LLKHF_UP = 0x80;

    public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern IntPtr GetModuleHandle(string? lpModuleName);

    [StructLayout(LayoutKind.Sequential)]
    public struct KBDLLHOOKSTRUCT
    {
        public int vkCode;
        public int scanCode;
        public int flags;
        public int time;
        public IntPtr dwExtraInfo;
    }

    // ---------- Teclas virtuais de mídia / sistema ----------

    public const int VK_VOLUME_MUTE = 0xAD;
    public const int VK_VOLUME_DOWN = 0xAE;
    public const int VK_VOLUME_UP = 0xAF;
    public const int VK_MEDIA_NEXT_TRACK = 0xB0;
    public const int VK_MEDIA_PREV_TRACK = 0xB1;
    public const int VK_MEDIA_STOP = 0xB2;
    public const int VK_MEDIA_PLAY_PAUSE = 0xB3;
    public const int VK_LAUNCH_MEDIA_SELECT = 0xB7;
    public const int VK_LAUNCH_MAIL = 0xB4;
    public const int VK_LAUNCH_APP1 = 0xB5;
    public const int VK_LAUNCH_APP2 = 0xB6;

    public const int VK_POWER = 0x5F;
    public const int VK_SLEEP = 0x5F; // partilha o mesmo código em alguns drivers

    public const int VK_BACK = 0x08;   // Backspace (a tecla "delete" do Magic Keyboard)
    public const int VK_DELETE = 0x2E; // Delete (apagar para a frente, como fn+Delete no Mac)

    // ---------- Bloqueio de estação de trabalho ----------

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool LockWorkStation();

    // ---------- Controle de áudio via comandos de onda (mixer simples) ----------

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    public static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

    public const int HWND_BROADCAST = 0xFFFF;
    public const int WM_APPCOMMAND = 0x319;

    public const int APPCOMMAND_VOLUME_UP = 0x000A;
    public const int APPCOMMAND_VOLUME_DOWN = 0x0009;
    public const int APPCOMMAND_VOLUME_MUTE = 0x0008;
    public const int APPCOMMAND_MEDIA_NEXTTRACK = 0x000B;
    public const int APPCOMMAND_MEDIA_PREVIOUSTRACK = 0x000C;
    public const int APPCOMMAND_MEDIA_PLAY_PAUSE = 0x000D;
    public const int APPCOMMAND_MEDIA_STOP = 0x000E;

    // ---------- Execução de processos ----------

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    public static extern int ShellExecute(IntPtr hwnd, string? lpOperation, string? lpFile,
        string? lpParameters, string? lpDirectory, int nShowCmd);

    public const int SW_SHOWNORMAL = 1;

    // ---------- Simulação de teclado (SendInput) ----------

    public const int INPUT_KEYBOARD = 1;
    public const int KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    /// <summary>
    /// União das entradas possíveis de <see cref="INPUT"/>. O Windows exige que o
    /// tamanho de INPUT seja o da maior variante (MOUSEINPUT); sem a união, SendInput
    /// falha com ERROR_INVALID_PARAMETER.
    /// </summary>
    [StructLayout(LayoutKind.Explicit)]
    public struct INPUTUNION
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT
    {
        public int type;
        public INPUTUNION u;
    }

    /// <summary>
    /// Monta uma entrada de teclado pronta para <see cref="SendInput"/>.
    /// </summary>
    /// <summary>
    /// Marca (dwExtraInfo) das teclas que o próprio app injeta. O hook ignora essas
    /// teclas, para que enviar VK_VOLUME_UP não dispare de novo o mapeamento de volume.
    /// </summary>
    public static readonly IntPtr InjectedMarker = new(0x4D4B4D21); // "MKM!"

    public static INPUT CreateKeyInput(ushort vk, bool keyUp, bool extended = false) => new()
    {
        type = INPUT_KEYBOARD,
        u = new INPUTUNION
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                dwFlags = (uint)((keyUp ? KEYEVENTF_KEYUP : 0) | (extended ? KEYEVENTF_EXTENDEDKEY : 0)),
                dwExtraInfo = InjectedMarker,
            }
        }
    };

    // ---------- Loop de mensagens do hook (thread dedicada) ----------

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern bool GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern IntPtr DispatchMessage(ref MSG lpmsg);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern bool PostQuitMessage(int nExitCode);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);

    public const uint WM_QUIT = 0x0012;

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public int time;
        public int ptX;
        public int ptY;
    }

    // ---------- Teclas de função e modificadores ----------

    public const int VK_F1 = 0x70;
    public const int VK_F2 = 0x71;
    public const int VK_F3 = 0x72;
    public const int VK_F4 = 0x73;
    public const int VK_F5 = 0x74;
    public const int VK_F6 = 0x75;
    public const int VK_F7 = 0x76;
    public const int VK_F8 = 0x77;
    public const int VK_F9 = 0x78;
    public const int VK_F10 = 0x79;
    public const int VK_F11 = 0x7A;
    public const int VK_F12 = 0x7B;

    public const int VK_LWIN = 0x5B;
    public const int VK_RWIN = 0x5C;
    public const int VK_CONTROL = 0x11; // Ctrl genérico
    public const int VK_LSHIFT = 0xA0;
    public const int VK_LCONTROL = 0xA2;
    public const int VK_LALT = 0xA4;

    public const int KEYEVENTF_EXTENDEDKEY = 0x0001;

    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);

    /// <summary>Se a tecla está fisicamente pressionada agora.</summary>
    public static bool IsKeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    // ---------- Brilho do monitor (Dxva2) ----------

    public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint numberOfPhysicalMonitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyPhysicalMonitors(uint dwArraySize, [In] PHYSICAL_MONITOR[] pPhysicalMonitorArray);
}
