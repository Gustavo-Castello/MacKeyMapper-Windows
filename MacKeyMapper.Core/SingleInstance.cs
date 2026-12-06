using System;
using System.Threading;

namespace MacKeyMapper.Core;

/// <summary>
/// Garante uma única cópia do app por sessão do Windows. Duas cópias instalariam dois
/// hooks de teclado e cada tecla mapeada dispararia duas vezes (volume pulando de 2 em 2,
/// dois painéis de emoji...). A segunda cópia avisa a primeira, que abre a janela, e sai.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    public const string DefaultName = "MacKeyMapper";

    private readonly Mutex? _mutex;
    private readonly EventWaitHandle? _activate;
    private RegisteredWaitHandle? _registration;
    private bool _disposed;

    /// <summary>True quando esta é a primeira cópia (dona do mutex).</summary>
    public bool IsFirst { get; }

    private SingleInstance(Mutex? mutex, EventWaitHandle? activate, bool isFirst)
    {
        _mutex = mutex;
        _activate = activate;
        IsFirst = isFirst;
    }

    /// <summary>
    /// Tenta virar a cópia principal. Espera até <paramref name="wait"/> caso a cópia
    /// anterior esteja fechando (atualização ou reinício pelo instalador).
    /// </summary>
    public static SingleInstance Acquire(string name = DefaultName, TimeSpan? wait = null)
    {
        string baseName = @"Local\" + name;
        EventWaitHandle? activate = null;
        try { activate = new EventWaitHandle(false, EventResetMode.AutoReset, baseName + ".Activate"); }
        catch { /* sem o evento só perdemos o "abrir a janela da outra cópia" */ }

        Mutex mutex;
        try
        {
            mutex = new Mutex(false, baseName + ".Instance");
        }
        catch (UnauthorizedAccessException)
        {
            // Existe e pertence a uma cópia elevada: há outra cópia rodando.
            return new SingleInstance(null, activate, isFirst: false);
        }

        bool owned;
        try
        {
            owned = mutex.WaitOne(wait ?? TimeSpan.FromSeconds(3));
        }
        catch (AbandonedMutexException)
        {
            // A cópia anterior foi encerrada à força (ex.: instalador). O mutex agora é nosso.
            owned = true;
        }

        if (!owned)
        {
            mutex.Dispose();
            return new SingleInstance(null, activate, isFirst: false);
        }
        return new SingleInstance(mutex, activate, isFirst: true);
    }

    /// <summary>Pede à cópia principal que mostre a janela. Usado pela segunda cópia antes de sair.</summary>
    public bool SignalFirst()
    {
        try { return _activate?.Set() ?? false; }
        catch { return false; }
    }

    /// <summary>Na cópia principal: chama <paramref name="onActivate"/> sempre que outra cópia for aberta.</summary>
    public void ListenForActivation(Action onActivate)
    {
        if (!IsFirst || _activate == null || _registration != null) return;
        _registration = ThreadPool.RegisterWaitForSingleObject(
            _activate, (_, _) => { try { onActivate(); } catch { /* nunca derruba o pool */ } },
            null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _registration?.Unregister(null); } catch { /* ignora */ }
        if (_mutex != null)
        {
            try { _mutex.ReleaseMutex(); } catch { /* outra thread ou já liberado */ }
            _mutex.Dispose();
        }
        _activate?.Dispose();
    }
}
