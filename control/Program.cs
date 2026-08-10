using System.Net.Http.Headers;
using SourceDump.Sentinel;

try { ProjectIdentity.EnsureOfficialInstallation(); }
catch (Exception error) { Console.Error.WriteLine(error.Message); return; }

using var singleInstance = new Mutex(true, @"Global\SourceDumpSentinel.Control", out var ownsMutex);
if (!ownsMutex) return;

IpcCredentials credentials;
try { credentials = IpcCredentials.Load(); }
catch (Exception error) { Console.Error.WriteLine(error.Message); return; }

var configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SourceDumpSentinel", "config.json");
var panelPort = 8090; var bind = "localhost";
try
{
    using var config = System.Text.Json.JsonDocument.Parse(File.ReadAllText(configPath));
    if ((config.RootElement.TryGetProperty("PanelPort", out var port)||config.RootElement.TryGetProperty("panelPort",out port)) && port.TryGetInt32(out var savedPort) && savedPort is >= 1025 and <= 65535) panelPort = savedPort;
    if ((config.RootElement.TryGetProperty("PanelBindMode", out var mode)||config.RootElement.TryGetProperty("panelBindMode",out mode)) && mode.GetString()?.Equals("Lan", StringComparison.OrdinalIgnoreCase) == true) bind = "0.0.0.0";
}
catch { }
if (int.TryParse(Environment.GetEnvironmentVariable("SENTINEL_PANEL_PORT"), out var overridePort) && overridePort is >= 1025 and <= 65535) panelPort = overridePort;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient("engine", client => { client.BaseAddress = new Uri($"http://127.0.0.1:{credentials.InternalPort}"); client.Timeout = TimeSpan.FromSeconds(5); client.DefaultRequestHeaders.Add("X-Sentinel-Control", credentials.ControlToken); });
var app = builder.Build();
const string controlVersion = "0.4.2";
var webRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
if (Directory.Exists(webRoot))
{
    app.UseDefaultFiles();
    app.UseStaticFiles(new StaticFileOptions
    {
        OnPrepareResponse = context =>
        {
            context.Context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
            context.Context.Response.Headers.Pragma = "no-cache";
            context.Context.Response.Headers.Expires = "0";
        }
    });
}

app.MapGet("/api/control-version", () => Results.Ok(new
{
    version = controlVersion,
    processId = Environment.ProcessId,
    executable = Environment.ProcessPath,
    startedAt = DateTimeOffset.UtcNow
}));

app.Map("/api/{**path}", async (HttpContext context, IHttpClientFactory factory, string? path) =>
{
    var target = "/api/" + (path ?? "");
    if (context.Request.QueryString.HasValue) target += context.Request.QueryString.Value;
    using var request = new HttpRequestMessage(new HttpMethod(context.Request.Method), target);
    if (context.Request.ContentLength > 0 || context.Request.Headers.TransferEncoding.Count > 0)
    {
        request.Content = new StreamContent(context.Request.Body);
        if (!string.IsNullOrWhiteSpace(context.Request.ContentType)) request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(context.Request.ContentType);
    }
    try
    {
        using var response = await factory.CreateClient("engine").SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
        context.Response.StatusCode = (int)response.StatusCode;
        if (response.Content.Headers.ContentType is not null) context.Response.ContentType = response.Content.Headers.ContentType.ToString();
        if (response.Content.Headers.ContentDisposition is not null) context.Response.Headers.ContentDisposition = response.Content.Headers.ContentDisposition.ToString();
        await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
    }
    catch
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new { error = "Defense Engine indisponível" }, context.RequestAborted);
    }
});
app.MapFallbackToFile("index.html");
app.Urls.Add($"http://{bind}:{panelPort}");
app.Run();
