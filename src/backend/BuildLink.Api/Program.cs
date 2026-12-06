var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseExceptionHandler();
app.UseHttpsRedirection();

app.MapHealthChecks("/health").AllowAnonymous();
app.MapGet("/api/v1", () => Results.Ok(new { service = "BuildLink API", version = "v1" }))
    .AllowAnonymous();

app.Run();

public partial class Program;
