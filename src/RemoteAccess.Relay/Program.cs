using RemoteAccess.Common.Relay;
using RemoteAccess.Relay;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(new PairingRegistry(TimeSpan.FromMinutes(3)));
builder.Services.AddSingleton(new RateLimiter(maxPerWindow: 30, window: TimeSpan.FromMinutes(1)));
builder.Services.AddSingleton<RelayMetrics>();

var app = builder.Build();

app.UseWebSockets();

var registry = app.Services.GetRequiredService<PairingRegistry>();
var rateLimiter = app.Services.GetRequiredService<RateLimiter>();
var metrics = app.Services.GetRequiredService<RelayMetrics>();

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    pendingPairings = registry.PendingCount,
    activeSessions = metrics.ActiveSessions,
}));

app.Map("/ws", async (HttpContext ctx) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    var clientIp = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    if (!rateLimiter.TryAcquire(clientIp))
    {
        ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        return;
    }

    using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
    using var transport = new WebSocketFrameTransport(socket);
    await RelayConnection.HandleAsync(transport, registry, metrics, ctx.RequestAborted);
});

app.Run();

public partial class Program { } // exposto para testes de integração (Plano 4)
