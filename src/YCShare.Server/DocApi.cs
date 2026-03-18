using YCShare.Orleans.Contracts;
using YCShare.Server.Contracts;

namespace YCShare.Server;

public static class DocApi
{
    public static void MapDocApi(this WebApplication app)
    {
        app.MapPost("/docs", CreateDocAsync);
        app.MapGet("/docs/{documentName}", GetDocAsync);
    }

    private static async Task<IResult> CreateDocAsync(CreateDocHttpRequest? request, IGrainFactory grainFactory)
    {
        var normalizedName = NormalizeDocumentName(request?.DocumentName);
        var grain = grainFactory.GetGrain<IDocGrain>(normalizedName);

        var metadata = await grain.CreateIfNotExistsAsync(new CreateDocRequest(
            normalizedName,
            request?.Language ?? "plaintext",
            request?.TabSize ?? 2));

        return Results.Created($"/docs/{metadata.DocumentName}", ToResponse(metadata));
    }

    private static async Task<IResult> GetDocAsync(string documentName, IGrainFactory grainFactory)
    {
        var grain = grainFactory.GetGrain<IDocGrain>(documentName);
        var metadata = await grain.GetMetadataAsync();
        return metadata is null ? Results.NotFound(new { error = "document_not_found" }) : Results.Ok(ToResponse(metadata));
    }

    private static DocResponse ToResponse(DocMetadata metadata)
    {
        return new DocResponse(
            metadata.DocumentName,
            metadata.Language,
            metadata.TabSize,
            metadata.CreatedAt,
            metadata.ExpiresAt,
            metadata.IsExpired(DateTimeOffset.UtcNow),
            $"/ws/{metadata.DocumentName}");
    }

    private static string NormalizeDocumentName(string? documentName)
    {
        return string.IsNullOrWhiteSpace(documentName)
            ? DocNameGenerator.Generate()
            : documentName.Trim().ToLowerInvariant();
    }
}
