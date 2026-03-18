namespace YCShare.Server.Contracts;

public sealed record CreateDocHttpRequest(string? DocumentName, string? Language, int? TabSize);
