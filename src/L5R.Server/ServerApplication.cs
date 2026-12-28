using System.Net;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Text.Json;
using System.Threading.RateLimiting;
using Azure.Data.Tables;
using Azure.Identity;
using L5R.Core;
using Microsoft.AspNetCore.RateLimiting;

namespace L5R.Server;

public static class ServerApplication
{
    public static async Task<WebApplication> BuildAsync(string[] args) => await BuildAsync(args, null);

    internal static async Task<WebApplication> BuildAsync(string[] args, IRoomStore? storeForTests)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            // Startup configuration is immutable; avoid recursive file watchers over asset/tool folders.
            Args = [.. args, "--hostBuilder:reloadConfigOnChange=false"],
            ApplicationName = typeof(ServerApplication).Assembly.FullName
        });
        builder.WebHost.UseUrls(builder.Configuration["urls"] ?? "http://127.0.0.1:5210");
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 4096);
        var storagePath = builder.Configuration["L5R:StoragePath"] ?? Path.Combine(builder.Environment.ContentRootPath, "data", "rooms");
        // Issue #1731: on Azure, matches are kept in Table Storage, reached by the web app's own identity: there is no storage password to keep.
        if (builder.Configuration["L5R:TablesEndpoint"] is { Length: > 0 } tables)
        {
            if (string.IsNullOrWhiteSpace(builder.Configuration["L5R:RefereeKey"])) throw new InvalidOperationException("Set L5R:RefereeKey: a server that stores matches in Azure must keep one key across restarts.");
            var options = new TableClientOptions();
            // A player is waiting on every save, so a silent request is given up quickly and sent again. A repeated save cannot count twice (TableRoomStore.SaveAsync).
            options.Retry.NetworkTimeout = TimeSpan.FromSeconds(5); options.Retry.MaxRetries = 2; options.Retry.Delay = TimeSpan.FromMilliseconds(200); options.Retry.MaxDelay = TimeSpan.FromSeconds(1);
            var credential = new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned);
            builder.Services.AddSingleton<IRoomStore>(new TableRoomStore(new TableClient(new Uri(tables), "matches", credential, options)));
        }
        else builder.Services.AddSingleton(storeForTests ?? new RoomStore(storagePath));
        var referee = new RefereeKey(builder.Configuration["L5R:RefereeKey"], storagePath);
        builder.Services.AddSingleton(_ => referee); // through a factory, so the container disposes it
        builder.Services.AddSingleton<RoomManager>();
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;
            options.AddPolicy("room-writes", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
        });

        var app = builder.Build();
        var manager = app.Services.GetRequiredService<RoomManager>();
        await manager.LoadAsync();
        // Issue #1394 (V2): ended rooms are removed hourly, not only at start-up.
        var sweep = new PeriodicTimer(TimeSpan.FromHours(1));
        app.Lifetime.ApplicationStopping.Register(sweep.Dispose);
        _ = Task.Run(async () =>
        {
            try { while (await sweep.WaitForNextTickAsync()) { try { await manager.SweepAsync(); } catch (Exception e) when (e is not OutOfMemoryException) { app.Logger.LogError(e, "Room sweep failed"); } } }
            catch (ObjectDisposedException) { }
        });
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            try { await next(context); }
            catch (RoomException exception) when (!context.Response.HasStarted)
            {
                context.Response.StatusCode = exception.StatusCode;
                await context.Response.WriteAsJsonAsync(new ErrorMessage("error",
                    new ServerError(exception.Code, exception.Message)), Protocol.Json);
            }
        });
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20), KeepAliveTimeout = TimeSpan.FromSeconds(30) }); // issue #1394 (V5): a peer that vanishes without closing is dropped after 30 s of silence, not when TCP gives up
        app.UseRateLimiter();

        app.MapGet("/health", () => Results.Json(new
        {
            status = "ok",
            protocolVersion = Protocol.Version,
            contentVersion = Protocol.ContentVersion,
            refereeId = referee.Id // public: the game trusts it from here only when the server is on the same computer
        }, Protocol.Json));
        app.MapPost("/rooms", async (HttpContext context, RoomManager manager, string? scenario, CancellationToken cancellationToken)
            => Results.Json(await manager.CreateAsync(cancellationToken, scenario ?? "starter", DeviceId(context)), Protocol.Json, statusCode: 201))
            .RequireRateLimiting("room-writes");
        app.MapPost("/rooms/{code}/join", async (HttpContext context, string code, RoomManager manager, CancellationToken cancellationToken)
            => Results.Json(await manager.JoinAsync(code, cancellationToken, DeviceId(context)), Protocol.Json, statusCode: 201))
            .RequireRateLimiting("room-writes");
        app.MapGet("/rooms/{code}/play", (HttpContext context, string code, RoomManager manager, ILogger<RoomManager> logger)
            => HandleWebSocketAsync(context, code, manager, logger, referee, isSealed: false));
        app.MapGet("/rooms/{code}/sealed", (HttpContext context, string code, RoomManager manager, ILogger<RoomManager> logger)
            => HandleWebSocketAsync(context, code, manager, logger, referee, isSealed: true));
        return app;
    }

    private static string? DeviceId(HttpContext context) => context.Request.Headers[SealedConnection.DeviceHeader].FirstOrDefault();

    private static async Task HandleWebSocketAsync(HttpContext context, string code, RoomManager manager,
        ILogger<RoomManager> logger, RefereeKey referee, bool isSealed)
    {
        if (!context.WebSockets.IsWebSocketRequest)
            throw new RoomException("websocket_required", "This endpoint requires a WebSocket upgrade.", 400);
        var authorization = context.Request.Headers.Authorization.ToString();
        var token = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorization[7..].Trim() : null;
        var seat = await manager.AuthorizeAsync(code, token, context.RequestAborted);
        // Issue #1729: unsealed play stays possible only on the computer the server runs on, never on a hosted server or through a proxy (whose visitors look local), and never for a seat that belongs to a device key.
        if (!isSealed && (referee.Configured || seat.DeviceId is not null || context.Request.Headers.ContainsKey("X-Forwarded-For") || context.Connection.RemoteIpAddress is not { } address || !IPAddress.IsLoopback(address)))
            throw new RoomException("sealed_required", "This seat must be played over a sealed connection.", 403);
        if (isSealed && seat.DeviceId is null) throw new RoomException("device_required", "This seat was reserved without a device key.", 403);
        using var outer = await context.WebSockets.AcceptWebSocketAsync();
        WebSocket socket;
        try { socket = isSealed ? await SealedConnection.AcceptAsync(outer, referee.Identity, seat.DeviceId!, context.RequestAborted) : outer; }
        catch (Exception exception) when (exception is AuthenticationException or IOException or WebSocketException or OperationCanceledException)
        {
            logger.LogInformation("Refused a sealed connection to room {RoomCode}, player {PlayerId}: {Reason}", seat.RoomCode, seat.PlayerId, exception.GetType().Name);
            return;
        }
        using var connection = new ClientConnection(socket, seat.PlayerId);
        var attached = false;
        try
        {
            using (var helloTimeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted))
            {
                helloTimeout.CancelAfter(TimeSpan.FromSeconds(10));
                var bytes = await ClientConnection.ReceiveAsync(socket, helloTimeout.Token);
                if (bytes is null) return;
                var hello = JsonSerializer.Deserialize<ClientHello>(bytes, Protocol.Json);
                if (hello is null || hello.Type != "hello" || hello.ProtocolVersion != Protocol.Version
                    || hello.ContentVersion != Protocol.ContentVersion)
                {
                    await connection.SendAsync(new ErrorMessage("error", new ServerError("version_mismatch",
                        "Send a hello with the server protocolVersion and contentVersion before playing.")));
                    return;
                }
                connection.EventDeltas = hello.EventDeltas;
            }

            attached = true; // issue #1394 (V4): set first, so a failed attach is still detached in the finally and never left listed as connected
            await manager.AttachAsync(seat, connection, context.RequestAborted);
            while (socket.State == WebSocketState.Open && !context.RequestAborted.IsCancellationRequested)
            {
                var bytes = await ClientConnection.ReceiveAsync(socket, context.RequestAborted);
                if (bytes is null) break;
                CommandEnvelope? envelope;
                try { envelope = JsonSerializer.Deserialize<CommandEnvelope>(bytes, Protocol.Json); }
                catch (JsonException)
                {
                    await connection.SendAsync(new ErrorMessage("error", new ServerError("invalid_json",
                        "Expected a command envelope; unknown fields, including playerId, are rejected.")));
                    continue;
                }
                if (envelope is null)
                {
                    await connection.SendAsync(new ErrorMessage("error", new ServerError("invalid_json", "Expected a JSON object.")));
                    continue;
                }
                await manager.SubmitAsync(seat, connection, envelope, context.RequestAborted);
            }
        }
        catch (JsonException)
        {
            await connection.SendAsync(new ErrorMessage("error", new ServerError("invalid_hello", "A valid hello message is required.")));
        }
        catch (RoomException exception)
        {
            await connection.SendAsync(new ErrorMessage("error", new ServerError(exception.Code, exception.Message)));
        }
        catch (Exception exception) when (exception is WebSocketException or IOException or OperationCanceledException or ObjectDisposedException)
        {
            logger.LogDebug("Player {PlayerId} disconnected from room {RoomCode}", seat.PlayerId, seat.RoomCode);
        }
        finally
        {
            // Cleanup must run even though context.RequestAborted is typically already canceled here.
            if (attached) await manager.DetachAsync(seat, connection, CancellationToken.None);
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Session ended", timeout.Token); }
                catch (Exception exception) when (exception is WebSocketException or IOException or OperationCanceledException) { }
            }
        }
    }
}
