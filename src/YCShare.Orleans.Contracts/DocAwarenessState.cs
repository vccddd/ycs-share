using Orleans;

namespace YCShare.Orleans.Contracts;

[GenerateSerializer]
[Alias("YCShare.Orleans.Contracts.DocAwarenessState")]
public sealed record DocAwarenessState(
    [property: Id(0)] ulong ClientId,
    [property: Id(1)] ulong Clock,
    [property: Id(2)] string? State);
