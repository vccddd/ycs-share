using Orleans;
using Orleans.Runtime;
using YCShare.Orleans.Contracts;
using YDotNet.Document;
using YDotNet.Document.Transactions;

namespace YCShare.Orleans.Grains;

public sealed class DocGrain : Grain, IDocGrain, IDisposable
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);
    private Doc _doc = new();
    private readonly Dictionary<ulong, IDocObserver> _observers = new();
    private readonly Dictionary<ulong, DocAwarenessState> _awarenessByClientId = new();
    private readonly Dictionary<ulong, HashSet<ulong>> _clientIdsByConnectionId = new();
    private DocMetadata? _metadata;
    private IGrainTimer? _expirationTimer;

    public Task<DocMetadata> CreateIfNotExistsAsync(CreateDocRequest request)
    {
        ExpireIfNeeded();

        if (_metadata is not null)
        {
            return Task.FromResult(_metadata);
        }

        var now = DateTimeOffset.UtcNow;
        _metadata = new DocMetadata(
            DocumentName: string.IsNullOrWhiteSpace(request.DocumentName) ? this.GetPrimaryKeyString() : request.DocumentName,
            Language: NormalizeLanguage(request.Language),
            TabSize: NormalizeTabSize(request.TabSize),
            CreatedAt: now,
            ExpiresAt: now.Add(Lifetime));

        ScheduleExpiration(_metadata.ExpiresAt - now);

        return Task.FromResult(_metadata);
    }

    public Task<DocMetadata?> GetMetadataAsync()
    {
        ExpireIfNeeded();
        return Task.FromResult(_metadata);
    }

    public Task<byte[]> GetStateVectorAsync()
    {
        if (_metadata is null)
        {
            return Task.FromResult(Array.Empty<byte>());
        }

        using var transaction = _doc.ReadTransaction();
        return Task.FromResult(transaction.StateVectorV1());
    }

    public Task<byte[]> GetUpdateAsync(byte[] stateVector)
    {
        if (_metadata is null)
        {
            return Task.FromResult(Array.Empty<byte>());
        }

        using var transaction = _doc.ReadTransaction();
        return Task.FromResult(transaction.StateDiffV1(stateVector));
    }

    public Task<DocAwarenessState[]> GetAwarenessAsync()
    {
        ExpireIfNeeded();
        return Task.FromResult(_awarenessByClientId.Values.ToArray());
    }

    public Task<ApplyUpdateResult> ApplyUpdateAsync(byte[] update, ulong sourceConnectionId)
    {
        ExpireIfNeeded();
        if (_metadata is null)
        {
            return Task.FromResult(new ApplyUpdateResult(false, null));
        }

        using var transaction = _doc.WriteTransaction();
        var result = transaction.ApplyV1(update);

        if (result != TransactionUpdateResult.Ok)
        {
            return Task.FromResult(new ApplyUpdateResult(false, null));
        }

        foreach (var observer in _observers.Values)
        {
            observer.OnDocUpdated(update, sourceConnectionId);
        }

        return Task.FromResult(new ApplyUpdateResult(true, update));
    }

    public Task UpdateAwarenessAsync(DocAwarenessState[] updates, ulong sourceConnectionId)
    {
        ExpireIfNeeded();
        if (_metadata is null)
        {
            return Task.CompletedTask;
        }

        var appliedUpdates = new List<DocAwarenessState>(updates.Length);

        foreach (var update in updates)
        {
            var isRemoval = IsRemoval(update.State);
            if (_awarenessByClientId.TryGetValue(update.ClientId, out var current) && update.Clock <= current.Clock)
            {
                continue;
            }

            if (!_clientIdsByConnectionId.TryGetValue(sourceConnectionId, out var clientIds))
            {
                clientIds = new HashSet<ulong>();
                _clientIdsByConnectionId[sourceConnectionId] = clientIds;
            }

            if (isRemoval)
            {
                _awarenessByClientId.Remove(update.ClientId);
                clientIds.Remove(update.ClientId);
            }
            else
            {
                _awarenessByClientId[update.ClientId] = update;
                clientIds.Add(update.ClientId);
            }

            appliedUpdates.Add(update);
        }

        if (appliedUpdates.Count <= 0) return Task.CompletedTask;
        var payload = appliedUpdates.ToArray();
        foreach (var observer in _observers.Values)
        {
            observer.OnAwarenessUpdated(payload, sourceConnectionId);
        }

        return Task.CompletedTask;
    }

    public Task RemoveConnectionAwarenessAsync(ulong connectionId)
    {
        ExpireIfNeeded();
        if (!_clientIdsByConnectionId.Remove(connectionId, out var clientIds) || clientIds.Count == 0)
        {
            return Task.CompletedTask;
        }

        var removals = new List<DocAwarenessState>(clientIds.Count);
        foreach (var clientId in clientIds)
        {
            if (!_awarenessByClientId.Remove(clientId, out var state))
            {
                continue;
            }

            removals.Add(state with { Clock = state.Clock + 1, State = "null" });
        }

        if (removals.Count <= 0) return Task.CompletedTask;
        var payload = removals.ToArray();
        foreach (var observer in _observers.Values)
        {
            observer.OnAwarenessUpdated(payload, connectionId);
        }

        return Task.CompletedTask;
    }

    public Task SubscribeAsync(IDocObserver observer, ulong connectionId)
    {
        ExpireIfNeeded();
        _observers[connectionId] = observer;
        return Task.CompletedTask;
    }

    public Task UnsubscribeAsync(IDocObserver observer, ulong connectionId)
    {
        _observers.Remove(connectionId);
        return Task.CompletedTask;
    }

    private static bool IsRemoval(string? state)
    {
        return string.IsNullOrWhiteSpace(state) || string.Equals(state, "null", StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        _expirationTimer?.Dispose();
        _doc.Dispose();
    }

    private void ScheduleExpiration(TimeSpan dueTime)
    {
        _expirationTimer?.Dispose();
        _expirationTimer = this.RegisterGrainTimer(
            static (grain, cancellationToken) => grain.ExpireAsync(cancellationToken),
            this,
            new GrainTimerCreationOptions
            {
                DueTime = dueTime <= TimeSpan.Zero ? TimeSpan.Zero : dueTime,
                Period = Timeout.InfiniteTimeSpan,
                KeepAlive = true,
            });
    }

    private Task ExpireAsync(CancellationToken cancellationToken)
    {
        if (_metadata is null || !_metadata.IsExpired(DateTimeOffset.UtcNow))
        {
            return Task.CompletedTask;
        }

        foreach (var observer in _observers.Values)
        {
            observer.OnDocExpired();
        }

        ResetState();
        return Task.CompletedTask;
    }

    private void ExpireIfNeeded()
    {
        if (_metadata is null || !_metadata.IsExpired(DateTimeOffset.UtcNow))
        {
            return;
        }

        ResetState();
    }

    private void ResetState()
    {
        _expirationTimer?.Dispose();
        _expirationTimer = null;
        _metadata = null;
        _observers.Clear();
        _awarenessByClientId.Clear();
        _clientIdsByConnectionId.Clear();
        _doc.Dispose();
        _doc = new Doc();
    }

    private static string NormalizeLanguage(string? language)
    {
        return string.IsNullOrWhiteSpace(language) ? "plaintext" : language.Trim().ToLowerInvariant();
    }

    private static int NormalizeTabSize(int tabSize)
    {
        return tabSize is < 1 or > 8 ? 2 : tabSize;
    }
}
