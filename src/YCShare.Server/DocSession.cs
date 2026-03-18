using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Threading;
using YCShare.Orleans.Contracts;
using YDotNet.Protocol;
using YDotNet.Server.WebSockets;

namespace YCShare.Server;

public sealed class DocSession(WebSocket webSocket, ulong connectionId) : IDocObserver, IAsyncDisposable
{
    private readonly SemaphoreSlim sendLock = new(1, 1);
    private readonly ConcurrentQueue<byte[]> pendingUpdates = new();
    private readonly ConcurrentQueue<DocAwarenessState[]> pendingAwareness = new();
    private readonly WebSocketEncoder encoder = new(webSocket);
    private bool isClosed;
    private bool isSynced;

    public ulong ConnectionId { get; } = connectionId;

    public WebSocketDecoder Decoder { get; } = new(webSocket);

    public void OnDocUpdated(byte[] update, ulong sourceConnectionId)
    {
        if (isClosed || sourceConnectionId == ConnectionId)
        {
            return;
        }

        if (!isSynced)
        {
            pendingUpdates.Enqueue(update);
            return;
        }

        _ = SendSyncUpdateAsync(update, CancellationToken.None);
    }

    public void OnAwarenessUpdated(DocAwarenessState[] updates, ulong sourceConnectionId)
    {
        if (isClosed || sourceConnectionId == ConnectionId || updates.Length == 0)
        {
            return;
        }

        if (!isSynced)
        {
            pendingAwareness.Enqueue(updates);
            return;
        }

        _ = SendAwarenessAsync(updates, CancellationToken.None);
    }

    public void OnDocExpired()
    {
        if (isClosed)
        {
            return;
        }

        isClosed = true;
        _ = CloseExpiredAsync();
    }

    public async Task CompleteInitialSyncAsync(byte[] serverStateVector, byte[] serverUpdate, DocAwarenessState[] awarenessSnapshot, CancellationToken cancellationToken)
    {
        await sendLock.WaitAsync(cancellationToken);
        try
        {
            isSynced = false;

            await encoder.WriteAsync(new SyncStep2Message(serverUpdate), cancellationToken);
            await encoder.WriteAsync(new SyncStep1Message(serverStateVector), cancellationToken);

            while (pendingUpdates.TryDequeue(out var pendingUpdate))
            {
                await encoder.WriteAsync(new SyncUpdateMessage(pendingUpdate), cancellationToken);
            }

            if (awarenessSnapshot.Length > 0)
            {
                await encoder.WriteAsync(ToAwarenessMessage(awarenessSnapshot), cancellationToken);
            }

            while (pendingAwareness.TryDequeue(out var awarenessUpdate))
            {
                await encoder.WriteAsync(ToAwarenessMessage(awarenessUpdate), cancellationToken);
            }

            isSynced = true;
        }
        finally
        {
            sendLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        isClosed = true;
        Decoder.Dispose();
        encoder.Dispose();
        sendLock.Dispose();
        if (webSocket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            await webSocket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "closing", CancellationToken.None);
        }
        webSocket.Dispose();
    }

    private async Task SendSyncUpdateAsync(byte[] update, CancellationToken cancellationToken)
    {
        try
        {
            await sendLock.WaitAsync(cancellationToken);
            if (isClosed)
            {
                return;
            }

            await encoder.WriteAsync(new SyncUpdateMessage(update), cancellationToken);
        }
        catch
        {
            isClosed = true;
        }
        finally
        {
            if (sendLock.CurrentCount == 0)
            {
                sendLock.Release();
            }
        }
    }

    private async Task SendAwarenessAsync(DocAwarenessState[] updates, CancellationToken cancellationToken)
    {
        try
        {
            await sendLock.WaitAsync(cancellationToken);
            if (isClosed)
            {
                return;
            }

            await encoder.WriteAsync(ToAwarenessMessage(updates), cancellationToken);
        }
        catch
        {
            isClosed = true;
        }
        finally
        {
            if (sendLock.CurrentCount == 0)
            {
                sendLock.Release();
            }
        }
    }

    private static AwarenessMessage ToAwarenessMessage(DocAwarenessState[] updates)
    {
        return new AwarenessMessage(updates.Select(update =>
            new AwarenessInformation(update.ClientId, update.Clock, update.State)).ToArray());
    }

    private async Task CloseExpiredAsync()
    {
        try
        {
            if (webSocket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                await webSocket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "document expired", CancellationToken.None);
            }
        }
        catch
        {
        }
    }
}
