using Orleans;

namespace YCShare.Orleans.Contracts;

[Alias("YCShare.Orleans.Contracts.IDocObserver")]
public interface IDocObserver : IGrainObserver
{
    [Alias("OnDocUpdated")]
    void OnDocUpdated(byte[] update, ulong sourceConnectionId);

    [Alias("OnAwarenessUpdated")]
    void OnAwarenessUpdated(DocAwarenessState[] updates, ulong sourceConnectionId);

    [Alias("OnDocExpired")]
    void OnDocExpired();
}
