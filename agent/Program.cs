using SourceDump.Sentinel;
using System.Net;
using System.Text;
using System.Security.Cryptography;

try { ProjectIdentity.EnsureOfficialInstallation(); }
catch (Exception error) { Console.Error.WriteLine(error.Message); return; }

using var singleInstance = new Mutex(true, @"Global\SourceDumpSentinel.Engine", out var ownsMutex);
if (!ownsMutex) { Console.Error.WriteLine("Já existe uma instância do SourceDump Sentinel em execução."); return; }

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddSimpleConsole(x => x.TimestampFormat = "yyyy-MM-dd HH:mm:ss ");
builder.Services.AddSingleton<SentinelState>();
builder.Services.AddSingleton<ConfigStore>();
builder.Services.AddSingleton<NativeWfpFirewall>();
builder.Services.AddSingleton<FirewallManager>();
builder.Services.AddSingleton<DefenseEngineService>();
builder.Services.AddHostedService(x=>x.GetRequiredService<DefenseEngineService>());

var app = builder.Build();
var state = app.Services.GetRequiredService<SentinelState>();
var store = app.Services.GetRequiredService<ConfigStore>();
var credentials = IpcCredentials.Load(createIfMissing:true);
static bool TokenMatches(string supplied,string expected)=>!string.IsNullOrWhiteSpace(supplied)&&CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied),Encoding.UTF8.GetBytes(expected));
app.Use(async (context,next)=>{
    var sensorPath=context.Request.Path.StartsWithSegments("/internal",StringComparison.OrdinalIgnoreCase);
    var supplied=context.Request.Headers[sensorPath?"X-Sentinel-Sensor":"X-Sentinel-Control"].ToString();
    var expected=sensorPath?credentials.SensorToken:credentials.ControlToken;
    if(!TokenMatches(supplied,expected)){context.Response.StatusCode=StatusCodes.Status401Unauthorized;await context.Response.WriteAsJsonAsync(new{error="Canal local não autorizado"});return;}
    await next();
});

app.MapPost("/internal/snapshot",async(SensorSnapshot snapshot,DefenseEngineService engine,CancellationToken ct)=>{await engine.IngestAsync(snapshot,ct);return Results.Accepted();});

object StatusPayload()
{
    var events = state.Events.Reverse().Take(8).Select(e => new { at=e.At, level=e.Level, title=e.Title, source=e.Source, value=e.Value, ago=e.Ago });
    var elapsed = DateTimeOffset.UtcNow - state.LearningStartedAt;
    var learningComplete = elapsed.TotalMinutes >= store.Current.LearningMinutes;
    return new {
        mode = state.ProtectionActive ? "active" : "learning", @protected = state.ProtectionActive,
        admin = state.IsAdministrator, firewall = state.FirewallReady, firewallBackend=state.FirewallBackend, firewallDetail=state.FirewallDetail,
        nativeFiltersApplied=state.NativeFiltersApplied, learningComplete,
        agents=new { sensor=(DateTimeOffset.UtcNow-state.LastSensorAt)<TimeSpan.FromSeconds(3), engine=true, control=true },
        learningRemainingSeconds = Math.Max(0, (int)(TimeSpan.FromMinutes(store.Current.LearningMinutes)-elapsed).TotalSeconds),
        hostName=state.HostName, os=state.Os, interfaceName=state.InterfaceName, localAddress=state.LocalAddress,
        receivedMbps=Math.Round(state.ReceivedMbps,2), sentMbps=Math.Round(state.SentMbps,2), blockedMbps=Math.Round(state.BlockedMbps,2),
        receivedPps=Math.Round(state.ReceivedPps,1), sentPps=Math.Round(state.SentPps,1), metricMode=state.MetricMode,
        activeConnections=state.ActiveConnections, blockedHosts=state.Blocked.Count,
        uptime=$"{(DateTimeOffset.UtcNow-state.StartedAt).Days:00}d {(DateTimeOffset.UtcNow-state.StartedAt).Hours:00}h {(DateTimeOffset.UtcNow-state.StartedAt).Minutes:00}m",
        updatedSeconds=0, allowedPercent=state.FirewallReady?98:72, monitoredHosts=state.Sources.Count,
        exposedServices=state.ExposedServices, events, topSources=TopSourcesPayload(),
        history=state.Telemetry.TakeLast(180)
    };
}

object[] TopSourcesPayload() => state.Sources.Select(x => { lock(x.Value) return new { address=x.Key, events=x.Value.Connections,
    ports=x.Value.LocalPorts.Count, lastSeen=x.Value.LastSeen }; }).Where(x=>DateTimeOffset.UtcNow-x.lastSeen<TimeSpan.FromSeconds(30))
    .OrderByDescending(x=>x.events).Take(4).Select(x=>(object)new { x.address, x.events,
        risk=x.events>=store.Current.ConnectionsPerSecond?"ALTO":x.ports>=Math.Max(5,store.Current.DistinctPortsPerWindow/2)?"MÉDIO":"BAIXO" }).ToArray();

app.MapGet("/api/status", StatusPayload);
app.MapGet("/api/telemetry", () => state.Telemetry.TakeLast(900));
app.MapGet("/api/engine", () => new { backend=state.FirewallBackend, detail=state.FirewallDetail, ready=state.FirewallReady,
    native=state.FirewallBackend=="WFP nativo", dynamicSession=state.FirewallBackend=="WFP nativo", filtersApplied=state.NativeFiltersApplied,
    activeFilters=state.Blocked.Count, sampleIntervalMs=250, platform=OperatingSystem.IsWindows()?"Windows":"Unsupported" });
app.MapGet("/api/events", (int? limit) => state.Events.Reverse().Take(Math.Clamp(limit ?? 100, 1, 250)));
app.MapGet("/api/config", () => store.Current);
app.MapPut("/api/config", (SentinelConfig c) => {
    c.BanMinutes=Math.Max(5,c.BanMinutes); c.PanelPort=Math.Clamp(c.PanelPort,1025,65535);
    c.LearningMinutes=Math.Clamp(c.LearningMinutes,0,120); c.ConnectionsPerSecond=Math.Clamp(c.ConnectionsPerSecond,20,100000);
    c.DistinctPortsPerWindow=Math.Clamp(c.DistinctPortsPerWindow,5,65535); c.HistoryRetentionDays=Math.Clamp(c.HistoryRetentionDays,1,90);
    c.AlertMinimumLevel=(c.AlertMinimumLevel??"MEDIA").ToUpperInvariant(); c.AllowList=(c.AllowList??[]).Where(x=>IPAddress.TryParse(x,out _)).Distinct().ToList();
    store.Save(c); state.AddEvent(new(DateTimeOffset.UtcNow,"BAIXA","Configuração guardada",Environment.MachineName,"valores validados")); return Results.Ok(c);
});
app.MapGet("/api/health", () => {
    var elapsed=DateTimeOffset.UtcNow-state.LearningStartedAt; var learning=elapsed.TotalMinutes>=store.Current.LearningMinutes;
    var sensorReady=DateTimeOffset.UtcNow-state.LastSensorAt<TimeSpan.FromSeconds(3);
    return Results.Ok(new { ready=state.IsAdministrator&&state.FirewallReady&&state.LocalAddress!="A detetar"&&learning&&sensorReady,
        checks=new[]{new{name="Administrador",ok=state.IsAdministrator,detail=state.IsAdministrator?"Confirmado":"Reinicia como administrador"},new{name="Firewall do Windows",ok=state.FirewallReady,detail=state.FirewallReady?"Operacional":"Serviço indisponível"},new{name="Sentinel Sensor",ok=sensorReady,detail=sensorReady?"Telemetria recebida":"Agente indisponível"},new{name="Interface de rede",ok=state.LocalAddress!="A detetar",detail=state.LocalAddress},new{name="Linha de base",ok=learning,detail=learning?"Concluída":$"Faltam {Math.Max(0,(int)(TimeSpan.FromMinutes(store.Current.LearningMinutes)-elapsed).TotalSeconds)} segundos"}} });
});
app.MapPost("/api/control/activate", () => {
    var elapsed=DateTimeOffset.UtcNow-state.LearningStartedAt;
    if(!state.IsAdministrator||!state.FirewallReady||state.LocalAddress=="A detetar"||elapsed.TotalMinutes<store.Current.LearningMinutes||DateTimeOffset.UtcNow-state.LastSensorAt>=TimeSpan.FromSeconds(3)) return Results.Conflict(new{error="Pré-verificação incompleta"});
    state.ProtectionActive=true; state.AddEvent(new(DateTimeOffset.UtcNow,"BAIXA","Proteção ativada",Environment.MachineName,"motor adaptativo")); return Results.Ok(StatusPayload());
});
app.MapPost("/api/control/standby", () => { state.ProtectionActive=false; state.AddEvent(new(DateTimeOffset.UtcNow,"BAIXA","Modo seguro",Environment.MachineName,"sem novos bloqueios")); return Results.Ok(StatusPayload()); });

app.MapGet("/api/blocks", () => state.Blocked.Values.OrderByDescending(x=>x.BlockedAt));
app.MapPost("/api/blocks", async (ManualBlockRequest request, FirewallManager fw, CancellationToken ct) => {
    if(!IPAddress.TryParse(request.Address,out _)) return Results.BadRequest(new{error="Endereço IP inválido"});
    var ok=await fw.BlockAsync(request.Address,Math.Max(5,request.Minutes??store.Current.BanMinutes),request.Reason??"Bloqueio manual",state,ct);
    return ok?Results.Ok(state.Blocked[request.Address]):Results.BadRequest(new{error="O endereço é local, seguro ou não pôde ser bloqueado"});
});
app.MapDelete("/api/blocks/{address}", async (string address, FirewallManager fw, CancellationToken ct) => { if(!state.Blocked.TryRemove(address,out var item))return Results.NotFound(); await fw.RemoveAsync(item,ct); state.AddEvent(new(DateTimeOffset.UtcNow,"BAIXA","Bloqueio removido",address,"ação manual")); return Results.NoContent(); });

app.MapGet("/api/interfaces", () => state.Interfaces);
app.MapGet("/api/services", () => state.Services.OrderBy(x=>x.Port));

app.MapGet("/api/reports/summary", () => new { generatedAt=DateTimeOffset.UtcNow, uptime=DateTimeOffset.UtcNow-state.StartedAt,
    totalEvents=state.Events.Count, highEvents=state.Events.Count(x=>x.Level=="ALTA"), mediumEvents=state.Events.Count(x=>x.Level=="MEDIA"||x.Level=="MÉDIA"),
    activeSources=state.Sources.Count, activeConnections=state.ActiveConnections, blockedHosts=state.Blocked.Count, exposedServices=state.ExposedServices,
    averageReceivedMbps=state.Telemetry.Count==0?0:Math.Round(state.Telemetry.Average(x=>x.ReceivedMbps),2), peakReceivedMbps=state.Telemetry.Count==0?0:Math.Round(state.Telemetry.Max(x=>x.ReceivedMbps),2)
});
app.MapGet("/api/reports/export", () => {
    var csv=new StringBuilder("timestamp,level,title,source,value\r\n"); foreach(var e in state.Events) csv.AppendLine($"{e.At:O},\"{e.Level}\",\"{e.Title.Replace("\"","\"\"")}\",\"{e.Source}\",\"{e.Value.Replace("\"","\"\"")}\"");
    return Results.File(Encoding.UTF8.GetBytes(csv.ToString()),"text/csv","sentinel-security-report.csv");
});

app.Urls.Add($"http://127.0.0.1:{credentials.InternalPort}");
app.Run();
