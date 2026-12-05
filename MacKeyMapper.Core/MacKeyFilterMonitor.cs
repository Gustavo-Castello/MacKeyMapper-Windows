using System;
using System.Threading;

namespace MacKeyMapper.Core;

/// <summary>
/// Liga o app ao driver MacKeyFilter:
/// <list type="bullet">
/// <item><see cref="IsFnDown"/> responde, de forma síncrona, se o fn está pressionado
/// agora (usado pelo hook de teclado para escolher o mapeamento de F1..F12).</item>
/// <item>Uma thread de fundo lê os relatórios crus e dispara
/// <see cref="SpecialKeyPressed"/> para o botão de bloqueio e o fn sozinho.</item>
/// </list>
/// Sem o driver, tudo continua funcionando: o fn é tratado como solto e nenhuma
/// tecla especial é disparada. A conexão é refeita sozinha se o driver aparecer.
/// </summary>
public sealed class MacKeyFilterMonitor : IDisposable
{
    private static readonly TimeSpan ReconnectInterval = TimeSpan.FromSeconds(3);
    private const int PollIntervalMs = 15;

    // Handles separados: o hook não espera pela leitura de eventos da thread de fundo.
    private readonly object _stateLock = new();
    private MacKeyFilterClient? _stateClient;
    private DateTime _nextStateRetryUtc = DateTime.MinValue;

    private readonly SpecialKeyDetector _detector = new();
    private Thread? _thread;
    private volatile bool _running;

    /// <summary>
    /// Disparado na thread de fundo com o código de <see cref="SpecialKeys"/>.
    /// </summary>
    public event Action<int>? SpecialKeyPressed;

    /// <summary>O driver está conectado (última tentativa teve sucesso).</summary>
    public bool IsConnected
    {
        get { lock (_stateLock) { return EnsureStateClient() != null; } }
    }

    /// <summary>
    /// Estado do fn agora. Seguro para chamar no callback do hook de teclado.
    /// </summary>
    public bool IsFnDown()
    {
        lock (_stateLock)
        {
            var client = EnsureStateClient();
            if (client == null) return false;
            try
            {
                return client.GetState().FnDown;
            }
            catch
            {
                DropStateClient();
                return false;
            }
        }
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        _thread = new Thread(Run) { IsBackground = true, Name = "MacKeyMapper.MacKeyFilterMonitor" };
        _thread.Start();
    }

    public void Stop()
    {
        _running = false;
        _thread?.Join(TimeSpan.FromSeconds(1));
        _thread = null;
    }

    private MacKeyFilterClient? EnsureStateClient()
    {
        if (_stateClient != null) return _stateClient;
        if (DateTime.UtcNow < _nextStateRetryUtc) return null;

        _stateClient = MacKeyFilterClient.TryOpen();
        if (_stateClient == null) _nextStateRetryUtc = DateTime.UtcNow + ReconnectInterval;
        return _stateClient;
    }

    private void DropStateClient()
    {
        _stateClient?.Dispose();
        _stateClient = null;
        _nextStateRetryUtc = DateTime.UtcNow + ReconnectInterval;
    }

    private void Run()
    {
        MacKeyFilterClient? client = null;
        try
        {
            while (_running)
            {
                if (client == null)
                {
                    client = MacKeyFilterClient.TryOpen();
                    if (client == null)
                    {
                        Sleep(ReconnectInterval);
                        continue;
                    }
                    // Descarta o que acumulou antes de o app começar a escutar.
                    try { client.Clear(); } catch { /* ignora */ }
                    _detector.Reset();
                }

                try
                {
                    var events = client.ReadEvents(128);
                    foreach (var ev in events)
                    {
                        if (!ev.IsKeyboard) continue;
                        foreach (int key in _detector.Process(ev.Data, ev.TimestampUtc))
                        {
                            try { SpecialKeyPressed?.Invoke(key); } catch { /* não derruba a leitura */ }
                        }
                    }
                }
                catch
                {
                    client.Dispose();
                    client = null;
                    continue;
                }

                Thread.Sleep(PollIntervalMs);
            }
        }
        finally
        {
            client?.Dispose();
        }
    }

    private void Sleep(TimeSpan total)
    {
        var until = DateTime.UtcNow + total;
        while (_running && DateTime.UtcNow < until) Thread.Sleep(100);
    }

    public void Dispose()
    {
        Stop();
        lock (_stateLock) { DropStateClient(); }
    }
}
