using YCShare.Server;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Host.UseOrleans(siloBuilder =>
{
    siloBuilder.UseLocalhostClustering();
    siloBuilder.AddMemoryGrainStorageAsDefault();
});

builder.Services.AddSingleton<DocWebSocketHandler>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseWebSockets();

app.MapGet("/health", () => Results.Ok(new { ok = true }));
app.MapDocApi();

app.Map("/ws/{documentName}",
    async (HttpContext context, string documentName, DocWebSocketHandler handler) =>
    {
        await handler.HandleAsync(context, documentName);
    });

app.Run();