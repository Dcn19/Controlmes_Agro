// Program.cs — Controlmes_Agro (com bind externo, swagger e provider dinâmico do Historiador)

using System;
using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;

using Controlmes_Agro.Infrastructure;                 // CmesDbContext
using Controlmes_Agro.Domain.Repositories;
using Controlmes_Agro.Services.Comum;
using Controlmes_Agro.OpcUa;

using Controlmes_Agro.Services;        // IHistorianConnectionProvider, RuntimeHistorianConnectionProvider
using Controlmes_Agro.Services.Tags;   // ITagsLookup, PgTagsLookup

var builder = WebApplication.CreateBuilder(args);

// ---------- Bind de URLs ----------
var urls =
    builder.Configuration["Urls"] ??
    Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ??
    "http://0.0.0.0:5178";

builder.WebHost.UseUrls(urls);

// ---------- Services ----------
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// CORS (ajuste os hosts do front)
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy.WithOrigins(
                "http://192.168.100.121:5173",
                "http://192.168.100.121:5174",
                "http://localhost:5173",
                "http://localhost:5174",
                "http://127.0.0.1:5173",
                "http://127.0.0.1:5174"
            )
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// PostgreSQL / EF Core
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
builder.Services.AddDbContext<CmesDbContext>(opt =>
    opt.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"))
       .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
);

// ===== Repositórios / AppServices =====
builder.Services.AddScoped<IUsuarioRepository, UsuarioRepository>();
builder.Services.AddScoped<IGrupoAcessoPermissoesRepository, GrupoAcessoPermissoesRepository>();
builder.Services.AddScoped<UsuarioAppService>();

builder.Services.AddScoped<IPerfilEmpresaRepository, PerfilEmpresaRepository>();
builder.Services.AddScoped<IParametrosGeraisRepository, ParametrosGeraisRepository>();
builder.Services.AddScoped<PerfilEmpresaAppService>();

builder.Services.AddScoped<IGrupoAcessoRepository, GrupoAcessoRepository>();
builder.Services.AddScoped<GrupoAcessoAppService>();

// ===== OPC UA =====
builder.Services.AddSingleton<IOpcUaOneShotConnector, OpcUaOneShotConnector>();

var dataRoot = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(dataRoot);
var registryPath = Path.Combine(dataRoot, "Conexoes_CLP.json");
builder.Services.AddSingleton<IClpRegistry>(sp => new JsonClpRegistry(registryPath));

var clientOpts = builder.Configuration.GetSection("OpcUaClient").Get<OpcUaClientOptions>()
                ?? new OpcUaClientOptions
                {
                    ApplicationName = "Controlmes_Agro.PersistentClient",
                    PkiRootPath = Path.Combine(builder.Environment.ContentRootPath, "pki"),
                    AutoAcceptUntrustedCertificates = true,
                    RejectSha1 = false,
                    OperationTimeoutMs = 15000,
                    DefaultSessionTimeoutMs = 120_000
                };
builder.Services.AddSingleton(new OpcUaClientFactory(clientOpts));

builder.Services.AddSingleton<OpcUaRuntime>();
builder.Services.AddSingleton<IOpcUaSessionPool>(sp => sp.GetRequiredService<OpcUaRuntime>());
builder.Services.AddSingleton<IOpcUaRuntimeControl>(sp => sp.GetRequiredService<OpcUaRuntime>());
builder.Services.AddSingleton<IRuntimeSessionAccessor>(sp => sp.GetRequiredService<OpcUaRuntime>());

// ===== Historiador: provider dinâmico (seed: arquivo persistido -> HistorianConnection -> DefaultConnection)
builder.Services.AddSingleton<IHistorianConnectionProvider, RuntimeHistorianConnectionProvider>();

// ===== Tags lookup (Postgres) — NECESSÁRIO para `tabela=` funcionar
builder.Services.AddSingleton<ITagsLookup, PgTagsLookup>();

var app = builder.Build();

// ---------- Pipeline ----------
var swaggerAlwaysOn = builder.Configuration.GetValue<bool>("Swagger:AlwaysOn", true);
if (app.Environment.IsDevelopment() || swaggerAlwaysOn)
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "ControlMES API v1");
        c.RoutePrefix = "swagger";
    });
}

app.UseRouting();
app.UseCors("Frontend");
app.UseAuthorization();

app.MapControllers();

app.Run();
