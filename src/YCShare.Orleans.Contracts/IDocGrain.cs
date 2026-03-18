using Orleans;

namespace YCShare.Orleans.Contracts;

[Alias("YCShare.Orleans.Contracts.IDocGrain")]
public interface IDocGrain : IGrainWithStringKey
{
    [Alias("CreateIfNotExistsAsync")]
    Task<DocMetadata> CreateIfNotExistsAsync(CreateDocRequest request);

    [Alias("GetMetadataAsync")]
    Task<DocMetadata?> GetMetadataAsync();

    [Alias("GetStateVectorAsync")]
    Task<byte[]> GetStateVectorAsync();

    [Alias("GetUpdateAsync")]
    Task<byte[]> GetUpdateAsync(byte[] stateVector);

    [Alias("GetAwarenessAsync")]
    Task<DocAwarenessState[]> GetAwarenessAsync();

    [Alias("ApplyUpdateAsync")]
    Task<ApplyUpdateResult> ApplyUpdateAsync(byte[] update, ulong sourceConnectionId);

    [Alias("UpdateAwarenessAsync")]
    Task UpdateAwarenessAsync(DocAwarenessState[] updates, ulong sourceConnectionId);

    [Alias("RemoveConnectionAwarenessAsync")]
    Task RemoveConnectionAwarenessAsync(ulong connectionId);

    [Alias("SubscribeAsync")]
    Task SubscribeAsync(IDocObserver observer, ulong connectionId);

    [Alias("UnsubscribeAsync")]
    Task UnsubscribeAsync(IDocObserver observer, ulong connectionId);
}
