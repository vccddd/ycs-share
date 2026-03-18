using Orleans;

namespace YCShare.Orleans.Contracts;

[GenerateSerializer]
[Alias("YCShare.Orleans.Contracts.CreateDocRequest")]
public sealed record CreateDocRequest(
    [property: Id(0)] string? DocumentName,
    [property: Id(1)] string Language,
    [property: Id(2)] int TabSize);
