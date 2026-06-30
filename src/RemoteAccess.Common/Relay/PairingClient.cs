namespace RemoteAccess.Common.Relay;

/// <summary>Lado cliente do pareamento (Host registra, Viewer entra).</summary>
public static class PairingClient
{
    /// <summary>Host: envia Register, aguarda Registered, devolve o código.</summary>
    public static async Task<string> RegisterAsync(IFrameTransport transport, CancellationToken ct)
    {
        await transport.SendAsync(PairingProtocol.EncodeRegister(), ct);
        var (op, text) = await ReceiveControlAsync(transport, ct);
        return op switch
        {
            PairingOp.Registered => text,
            PairingOp.Error => throw new PairingException($"Relay recusou Register: {text}"),
            _ => throw new PairingException($"Resposta inesperada ao Register: {op}"),
        };
    }

    /// <summary>Host: bloqueia até o Viewer entrar (Paired).</summary>
    public static async Task WaitPairedAsync(IFrameTransport transport, CancellationToken ct)
    {
        var (op, text) = await ReceiveControlAsync(transport, ct);
        if (op == PairingOp.Paired) return;
        if (op == PairingOp.Error) throw new PairingException($"Pareamento falhou: {text}");
        throw new PairingException($"Resposta inesperada aguardando Paired: {op}");
    }

    /// <summary>Viewer: envia Join(code), aguarda Paired.</summary>
    public static async Task JoinAsync(IFrameTransport transport, string code, CancellationToken ct)
    {
        await transport.SendAsync(PairingProtocol.EncodeJoin(code), ct);
        var (op, text) = await ReceiveControlAsync(transport, ct);
        if (op == PairingOp.Paired) return;
        if (op == PairingOp.Error) throw new PairingException($"Não foi possível entrar: {text}");
        throw new PairingException($"Resposta inesperada ao Join: {op}");
    }

    private static async Task<(PairingOp, string)> ReceiveControlAsync(
        IFrameTransport transport, CancellationToken ct)
    {
        var frame = await transport.ReceiveAsync(ct);
        if (frame is null)
            throw new PairingException("Conexão fechada durante o pareamento.");
        return PairingProtocol.Decode(frame);
    }
}
