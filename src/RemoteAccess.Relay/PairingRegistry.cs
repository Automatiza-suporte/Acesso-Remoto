using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Relay;

/// <summary>Host registrado aguardando pareamento.</summary>
public sealed class PendingHost
{
    public required string Code { get; init; }
    public required IFrameTransport Host { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>Concluído quando um viewer reivindica o código.</summary>
    public TaskCompletionSource ViewerArrived { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Concluído quando a sessão pareada termina.</summary>
    public TaskCompletionSource SessionEnded { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private int _sessionBegun;

    /// <summary>
    /// Árbitro atômico entre o timeout do host e o claim do viewer: devolve true
    /// apenas para o primeiro chamador. Garante que só um lado "vence" a corrida.
    /// </summary>
    public bool TryBeginSession() => Interlocked.CompareExchange(ref _sessionBegun, 1, 0) == 0;
}

/// <summary>Registro em memória de hosts pendentes, indexado por código (uso único, TTL).</summary>
public sealed class PairingRegistry
{
    private readonly ConcurrentDictionary<string, PendingHost> _pending = new();
    private readonly TimeSpan _ttl;
    private readonly Func<string> _codeFactory;
    private readonly Func<DateTimeOffset> _now;

    public PairingRegistry(TimeSpan ttl, Func<string>? codeFactory = null, Func<DateTimeOffset>? now = null)
    {
        _ttl = ttl;
        _codeFactory = codeFactory ?? DefaultCode;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public int PendingCount => _pending.Count;

    public TimeSpan Ttl => _ttl;

    /// <summary>Aloca um código único e registra o host. Lança se não achar código livre.</summary>
    public PendingHost Register(IFrameTransport host)
    {
        for (int attempt = 0; attempt < 100; attempt++)
        {
            string code = _codeFactory();
            var pending = new PendingHost { Code = code, Host = host, ExpiresAt = _now() + _ttl };
            if (_pending.TryAdd(code, pending))
                return pending;
        }
        throw new InvalidOperationException("Não foi possível alocar um código livre.");
    }

    /// <summary>Reivindica um código (uso único). False se inexistente ou expirado.</summary>
    public bool TryClaim(string code, out PendingHost? pending)
    {
        if (_pending.TryRemove(code, out var p) && p.ExpiresAt > _now())
        {
            pending = p;
            return true;
        }
        pending = null;
        return false;
    }

    /// <summary>Remove um código pendente (ex.: host desistiu / TTL).</summary>
    public void Remove(string code) => _pending.TryRemove(code, out _);

    private static string DefaultCode()
    {
        Span<byte> b = stackalloc byte[4];
        RandomNumberGenerator.Fill(b);
        uint v = BinaryPrimitives.ReadUInt32BigEndian(b);
        return (v % 1_000_000u).ToString("D6");
    }
}
