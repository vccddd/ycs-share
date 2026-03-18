using Orleans;

namespace YCShare.Orleans.Contracts;

[GenerateSerializer]
[Alias("YCShare.Orleans.Contracts.ApplyUpdateResult")]
public sealed record ApplyUpdateResult(
    [property: Id(0)] bool Applied,
    [property: Id(1)] byte[]? Diff);
