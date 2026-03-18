using Orleans;

namespace YCShare.Orleans.Contracts;

[GenerateSerializer]
[Alias("YCShare.Orleans.Contracts.DocMetadata")]
public sealed record DocMetadata(
    [property: Id(0)] string DocumentName,
    [property: Id(1)] string Language,
    [property: Id(2)] int TabSize,
    [property: Id(3)] DateTimeOffset CreatedAt,
    [property: Id(4)] DateTimeOffset ExpiresAt)
{
    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;
}
