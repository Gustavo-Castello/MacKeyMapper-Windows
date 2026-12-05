using System;
using System.Threading;

namespace MacKeyMapper.Core;

/// <summary>
/// Vigia, em segundo plano, o aparecimento de um Magic Keyboard Apple pareado que
/// ainda não teve o descritor ajustado (fn→F24). Isso acontece ao parear um teclado
/// novo ou re-parear o atual: o cache do Bluetooth é recriado sem o patch.
///
/// Dispara <see cref="UnpatchedKeyboardDetected"/> uma vez por "episódio" (enquanto o
/// teclado seguir sem patch não repete; volta a armar quando o patch é aplicado). A
/// verificação é só leitura de registro (barata); quem aplica o patch é o chamador.
/// </summary>
public sealed class AppleKeyboardWatcher : IDisposable
{
    private readonly Timer _timer;
    private readonly TimeSpan _interval;
    private bool _armed = true;
    private int _ticking;
    private bool _disposed;

    /// <summary>Disparado quando um teclado Apple pareado sem patch é detectado.</summary>
    public event Action? UnpatchedKeyboardDetected;

    public AppleKeyboardWatcher(TimeSpan? interval = null)
    {
        _interval = interval ?? TimeSpan.FromSeconds(15);
        _timer = new Timer(_ => Tick(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Começa a vigiar (faz uma checagem inicial após um pequeno atraso).</summary>
    public void Start() => _timer.Change(TimeSpan.FromSeconds(4), _interval);

    /// <summary>Para de vigiar.</summary>
    public void Stop() => _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    /// <summary>Rearma manualmente (ex.: depois de concluir uma aplicação do patch).</summary>
    public void Rearm() => _armed = true;

    private void Tick()
    {
        // Evita reentrância se uma varredura demorar mais que o intervalo.
        if (Interlocked.Exchange(ref _ticking, 1) == 1) return;
        try
        {
            bool unpatched = FnDescriptorPatch.HasUnpatchedKeyboard();
            if (unpatched && _armed)
            {
                _armed = false;
                UnpatchedKeyboardDetected?.Invoke();
            }
            else if (!unpatched)
            {
                // Já patcheado (ou nenhum teclado): rearma para o próximo episódio.
                _armed = true;
            }
        }
        catch { /* leitura de registro falhou; tenta de novo no próximo tick */ }
        finally { Interlocked.Exchange(ref _ticking, 0); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _timer.Dispose(); } catch { }
    }
}
