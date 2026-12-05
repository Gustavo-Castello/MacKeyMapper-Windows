using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace MacKeyMapper.Core;

/// <summary>
/// Motor de remapeamento de teclas. Avalia se um código virtual de tecla tem um
/// mapeamento ativo e, em caso positivo, indica se a tecla original deve ser suprimida
/// e dispara a ação correspondente.
/// </summary>
public class KeyRemapper
{
    private readonly List<KeyMap> _maps;
    private readonly bool _logKeyEvents;

    public event EventHandler<KeyMappedEventArgs>? KeyMapped;

    public KeyRemapper(IEnumerable<KeyMap> maps, bool logKeyEvents = false)
    {
        _maps = maps?.Where(m => m.Enabled).OrderBy(m => m.VirtualKey).ToList() ?? new List<KeyMap>();
        _logKeyEvents = logKeyEvents;
    }

    /// <summary>
    /// Recarrega os mapeamentos a partir de uma nova lista (útil após salvar a configuração).
    /// Apenas mapeamentos habilitados são mantidos.
    /// </summary>
    public void Reload(IEnumerable<KeyMap> maps)
    {
        lock (_maps)
        {
            _maps.Clear();
            foreach (var m in maps?.Where(m => m.Enabled).OrderBy(m => m.VirtualKey) ?? Enumerable.Empty<KeyMap>())
            {
                _maps.Add(m);
            }
        }
    }

    /// <summary>
    /// Avalia uma tecla pressionada. Retorna true se a tecla original deve ser suprimida.
    /// A ação associada é disparada de forma assíncrona para não bloquear o hook.
    /// </summary>
    public bool HandleKeyDown(int vkCode) => HandleKeyDown(vkCode, fnDown: null);

    /// <summary>
    /// Avalia uma tecla considerando o estado do fn. <paramref name="fnDown"/> só é
    /// consultado quando existe mapeamento que depende do fn para essa tecla, para
    /// não pagar a chamada ao driver em toda tecla digitada.
    /// </summary>
    public bool HandleKeyDown(int vkCode, Func<bool>? fnDown)
    {
        var map = FindMap(vkCode, fnDown);
        if (map is null) return false;

        if (_logKeyEvents)
        {
            Console.WriteLine($"[MacKeyMapper] Tecla 0x{vkCode:X2} ({map.Name}) -> {map.Action}");
        }

        // Dispara ação em background para não travar o hook de teclado.
        _ = Task.Run(() =>
        {
            try
            {
                ActionFactory.Get(map.Action).Execute(map);
                KeyMapped?.Invoke(this, new KeyMappedEventArgs(map, succeeded: true));
            }
            catch (Exception ex)
            {
                KeyMapped?.Invoke(this, new KeyMappedEventArgs(map, succeeded: false, error: ex));
            }
        });

        return map.SuppressOriginal;
    }

    /// <summary>
    /// Escolhe o mapeamento da tecla. Um mapeamento específico do estado do fn
    /// (<see cref="FnMode.WithFn"/> ou <see cref="FnMode.WithoutFn"/>) tem prioridade
    /// sobre um <see cref="FnMode.Any"/> da mesma tecla.
    /// </summary>
    public KeyMap? FindMap(int vkCode, Func<bool>? fnDown)
    {
        KeyMap? any = null, without = null, with = null;
        lock (_maps)
        {
            foreach (var m in _maps)
            {
                if (m.VirtualKey != vkCode) continue;
                switch (m.Fn)
                {
                    case FnMode.WithFn: with ??= m; break;
                    case FnMode.WithoutFn: without ??= m; break;
                    default: any ??= m; break;
                }
            }
        }

        if (with is null && without is null) return any;

        bool fn = false;
        try { fn = fnDown?.Invoke() ?? false; }
        catch { /* driver indisponível: trata como fn solto */ }

        return (fn ? with : without) ?? any;
    }

    /// <summary>
    /// Retorna uma cópia somente-leitura dos mapas carregados.
    /// </summary>
    public IReadOnlyList<KeyMap> Maps => _maps.AsReadOnly();
}

public class KeyMappedEventArgs : EventArgs
{
    public KeyMap Map { get; }
    public bool Succeeded { get; }
    public Exception? Error { get; }

    public KeyMappedEventArgs(KeyMap map, bool succeeded, Exception? error = null)
    {
        Map = map;
        Succeeded = succeeded;
        Error = error;
    }
}

/// <summary>
/// Coleção observável útil para vincular a uma interface de configuração.
/// </summary>
public class ObservableKeyMapCollection : ObservableCollection<KeyMap> { }
