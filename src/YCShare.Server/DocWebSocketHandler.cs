using System.Net.WebSockets;
using System.Threading;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using YCShare.Orleans.Contracts;
using YDotNet.Protocol;

namespace YCShare.Server;

public sealed class DocWebSocketHandler(IGrainFactory grainFactory, ILogger<DocWebSocketHandler> logger)
{
    private static long _nextConnectionId;

    public async Task HandleAsync(HttpContext context, string documentName)
    {
        var docGrain = grainFactory.GetGrain<IDocGrain>(documentName);
        var metadata = await docGrain.GetMetadataAsync();
        if (metadata is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsJsonAsync(new { error = "document_not_found" });
            return;
        }

        if (metadata.IsExpired(DateTimeOffset.UtcNow))
        {
            context.Response.StatusCode = StatusCodes.Status410Gone;
            await context.Response.WriteAsJsonAsync(new { error = "document_expired" });
            return;
        }

        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var webSocket = await context.WebSockets.AcceptWebSocketAsync();
        var connectionId = (ulong)Interlocked.Increment(ref _nextConnectionId);
        var session = new DocSession(webSocket, connectionId);
        var observer = grainFactory.CreateObjectReference<IDocObserver>(session);

        await docGrain.SubscribeAsync(observer, connectionId);

        try
        {
            while (session.Decoder.CanRead && !context.RequestAborted.IsCancellationRequested)
            {
                var message = await session.Decoder.ReadNextMessageAsync(context.RequestAborted);
                switch (message)
                {
                    case SyncStep1Message syncStep1:
                    {
                        var serverStateVector = await docGrain.GetStateVectorAsync();
                        var serverUpdate = await docGrain.GetUpdateAsync(syncStep1.StateVector);
                        var awareness = await docGrain.GetAwarenessAsync();
                        await session.CompleteInitialSyncAsync(serverStateVector, serverUpdate, awareness, context.RequestAborted);
                        break;
                    }
                    case SyncStep2Message syncStep2:
                        await docGrain.ApplyUpdateAsync(syncStep2.Update, connectionId);
                        break;
                    case SyncUpdateMessage syncUpdate:
                        await docGrain.ApplyUpdateAsync(syncUpdate.Update, connectionId);
                        break;
                    case AwarenessMessage awareness:
                        await docGrain.UpdateAwarenessAsync(awareness.Clients
                            .Select(client => new DocAwarenessState(client.ClientId, client.Clock, client.State))
                            .ToArray(), connectionId);
                        break;
                    case QueryAwarenessMessage:
                    {
                        var awareness = await docGrain.GetAwarenessAsync();
                        session.OnAwarenessUpdated(awareness, 0);
                        break;
                    }
                    default:
                        logger.LogDebug("Ignoring unsupported websocket message for document {DocumentName}", documentName);
                        break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            logger.LogDebug("WebSocket request canceled for document {DocumentName}", documentName);
        }
        catch (WebSocketException ex)
        {
            logger.LogDebug(ex, "WebSocket closed for document {DocumentName}", documentName);
        }
        finally
        {
            await docGrain.RemoveConnectionAwarenessAsync(connectionId);
            await docGrain.UnsubscribeAsync(observer, connectionId);
            grainFactory.DeleteObjectReference<IDocObserver>(observer);
            await session.DisposeAsync();
        }
    }
}
