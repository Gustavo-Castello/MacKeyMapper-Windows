using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MacKeyMapper.Core;

/// <summary>
/// Um relatório HID cru capturado pelo driver MacKeyFilter.
/// </summary>
public sealed class MacKeyFilterEvent
{
    /// <summary>Horário UTC em que o relatório passou pelo filtro.</summary>
    public DateTime TimestampUtc { get; init; }

    /// <summary>Flags do evento (bit 0 = teclado, bit 1 = fn pressionado).</summary>
    public uint Flags { get; init; }

    /// <summary>Bytes do relatório, incluindo o Report ID no primeiro byte.</summary>
    public byte[] Data { get; init; } = Array.Empty<byte>();

    /// <summary>O relatório é da coleção de teclado (Report ID 1).</summary>
    public bool IsKeyboard => (Flags & 1u) != 0;

    /// <summary>O bit de fn (FF01:0003) estava ligado neste relatório.</summary>
    public bool FnDown => (Flags & 2u) != 0;

    /// <summary>Report ID (primeiro byte), quando existir.</summary>
    public int ReportId => Data.Length > 0 ? Data[0] : -1;

    public string Hex => Convert.ToHexString(Data);
}

/// <summary>
/// Estado do driver MacKeyFilter.
/// </summary>
public sealed record MacKeyFilterInfo(uint Version, uint EventSize, uint MaxEvents, uint PendingEvents, uint TotalEvents, uint ObservedReads);

/// <summary>
/// Estado instantâneo: se o fn está pressionado agora e o último relatório visto.
/// </summary>
public sealed record MacKeyFilterState(uint Version, bool FnDown, uint LastLength, byte[] LastData);

/// <summary>
/// Cliente do dispositivo de controle <c>\\.\MacKeyFilter</c>, criado pelo driver
/// de filtro. Permite ler os relatórios HID crus que o Windows descarta.
/// </summary>
public sealed class MacKeyFilterClient : IDisposable
{
    private const string DevicePath = @"\\.\MacKeyFilter";

    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;

    private const uint MKF_DEVICE_TYPE = 0x8000;
    private const uint METHOD_BUFFERED = 0;
    private const uint FILE_READ_DATA = 1;
    private const uint FILE_WRITE_DATA = 2;

    private const uint IOCTL_MKF_GET_EVENTS =
        (MKF_DEVICE_TYPE << 16) | (FILE_READ_DATA << 14) | (0x800u << 2) | METHOD_BUFFERED;

    private const uint IOCTL_MKF_CLEAR_EVENTS =
        (MKF_DEVICE_TYPE << 16) | (FILE_WRITE_DATA << 14) | (0x801u << 2) | METHOD_BUFFERED;

    private const uint IOCTL_MKF_GET_INFO =
        (MKF_DEVICE_TYPE << 16) | (FILE_READ_DATA << 14) | (0x802u << 2) | METHOD_BUFFERED;

    private const uint IOCTL_MKF_GET_STATE =
        (MKF_DEVICE_TYPE << 16) | (FILE_READ_DATA << 14) | (0x803u << 2) | METHOD_BUFFERED;

    /// <summary>Tamanho nativo de MKF_EVENT (8 + 4 + 4 + 256).</summary>
    public const int EventSize = 272;

    /// <summary>Tamanho nativo de MKF_INFO (5 contadores + ObservedReads).</summary>
    public const int InfoSize = 24;

    /// <summary>Tamanho nativo de MKF_STATE (4 + 4 + 4 + 16).</summary>
    public const int StateSize = 28;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        uint nInBufferSize,
        byte[] lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        uint nInBufferSize,
        IntPtr lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    private readonly SafeFileHandle _handle;

    public bool IsOpen => !_handle.IsInvalid && !_handle.IsClosed;

    private MacKeyFilterClient(SafeFileHandle handle)
    {
        _handle = handle;
    }

    /// <summary>
    /// Abre o dispositivo de controle. Retorna <c>null</c> quando o driver não está
    /// carregado (o que é normal antes da Fase 2).
    /// </summary>
    public static MacKeyFilterClient? TryOpen()
    {
        var handle = CreateFileW(
            DevicePath,
            GENERIC_READ | GENERIC_WRITE,
            FILE_SHARE_READ | FILE_SHARE_WRITE,
            IntPtr.Zero,
            OPEN_EXISTING,
            FILE_ATTRIBUTE_NORMAL,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }

        return new MacKeyFilterClient(handle);
    }

    /// <summary>
    /// Lê até <paramref name="maxEvents"/> eventos pendentes. Retorna lista vazia
    /// quando não há nada novo.
    /// </summary>
    public IReadOnlyList<MacKeyFilterEvent> ReadEvents(int maxEvents = 64)
    {
        if (!IsOpen || maxEvents <= 0) return Array.Empty<MacKeyFilterEvent>();

        int byteCount = maxEvents * EventSize;
        var buffer = new byte[byteCount];

        if (!DeviceIoControl(_handle, IOCTL_MKF_GET_EVENTS, IntPtr.Zero, 0,
                buffer, (uint)buffer.Length, out uint returned, IntPtr.Zero))
        {
            int error = Marshal.GetLastWin32Error();
            // Sem eventos pendentes é um caso normal, não um erro.
            if (error == 259 /* ERROR_NO_MORE_ITEMS */) return Array.Empty<MacKeyFilterEvent>();
            throw new Win32Exception(error, "Falha ao ler eventos do MacKeyFilter.");
        }

        int count = (int)(returned / EventSize);
        var events = new List<MacKeyFilterEvent>(count);

        for (int i = 0; i < count; i++)
        {
            int offset = i * EventSize;
            long fileTime = BitConverter.ToInt64(buffer, offset);
            int length = BitConverter.ToInt32(buffer, offset + 8);
            uint flags = BitConverter.ToUInt32(buffer, offset + 12);
            if (length < 0) length = 0;
            if (length > 256) length = 256;

            var data = new byte[length];
            Array.Copy(buffer, offset + 16, data, 0, length);

            DateTime timestamp;
            try { timestamp = DateTime.FromFileTimeUtc(fileTime); }
            catch { timestamp = DateTime.MinValue; }

            events.Add(new MacKeyFilterEvent { TimestampUtc = timestamp, Flags = flags, Data = data });
        }

        return events;
    }

    /// <summary>Limpa a fila do driver.</summary>
    public void Clear()
    {
        if (!IsOpen) return;
        if (!DeviceIoControl(_handle, IOCTL_MKF_CLEAR_EVENTS, IntPtr.Zero, 0,
                IntPtr.Zero, 0, out _, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Falha ao limpar a fila do MacKeyFilter.");
        }
    }

    /// <summary>Obtém versão e contadores do driver.</summary>
    public MacKeyFilterInfo GetInfo()
    {
        if (!IsOpen) throw new InvalidOperationException("MacKeyFilter não está aberto.");

        var buffer = new byte[InfoSize];
        if (!DeviceIoControl(_handle, IOCTL_MKF_GET_INFO, IntPtr.Zero, 0,
                buffer, (uint)buffer.Length, out _, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Falha ao obter informações do MacKeyFilter.");
        }

        return new MacKeyFilterInfo(
            BitConverter.ToUInt32(buffer, 0),
            BitConverter.ToUInt32(buffer, 4),
            BitConverter.ToUInt32(buffer, 8),
            BitConverter.ToUInt32(buffer, 12),
            BitConverter.ToUInt32(buffer, 16),
            BitConverter.ToUInt32(buffer, 20));
    }

    /// <summary>
    /// Estado instantâneo do fn. Chamado no gancho de teclado para decidir se
    /// um F1..F12 deve virar atalho de mídia.
    /// </summary>
    public MacKeyFilterState GetState()
    {
        if (!IsOpen) throw new InvalidOperationException("MacKeyFilter não está aberto.");

        var buffer = new byte[StateSize];
        if (!DeviceIoControl(_handle, IOCTL_MKF_GET_STATE, IntPtr.Zero, 0,
                buffer, (uint)buffer.Length, out _, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Falha ao obter o estado do MacKeyFilter.");
        }

        return new MacKeyFilterState(
            BitConverter.ToUInt32(buffer, 0),
            BitConverter.ToUInt32(buffer, 4) != 0,
            BitConverter.ToUInt32(buffer, 8),
            buffer.AsSpan(12, 16).ToArray());
    }

    public void Dispose() => _handle.Dispose();
}
