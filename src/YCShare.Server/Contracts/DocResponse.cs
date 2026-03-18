namespace YCShare.Server.Contracts;

public sealed record DocResponse(
    string DocumentName,
    string Language,
    int TabSize,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    bool IsExpired,
    string WebSocketPath);
