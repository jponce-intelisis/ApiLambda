using ApiLambda.Api.Configuracion;
using ApiLambda.Api.Correo;
using ApiLambda.Api.Linkedin;
using ApiLambda.Api.Mailchimp;
using ApiLambda.Api.Meta;
using ApiLambda.Api.Seguridad;
using ApiLambda.Api.Sistema;
using ApiLambda.Api.Twilio;
using ApiLambda.Application;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(opciones => opciones.AddDocumentTransformer((documento, contexto, _) =>
{
    var informacion = contexto.ApplicationServices.GetRequiredService<IInformacionAplicacion>();
    documento.Info.Title = informacion.Nombre;
    documento.Info.Version = informacion.Version;
    return Task.CompletedTask;
}));
builder.Services.AddHealthChecks();
builder.Services.AddResilienciaEntrante();

builder.Services
    .AddApplication()
    .AddInfrastructure();

var app = builder.Build();

// Excepciones no controladas y códigos de error sin cuerpo se devuelven como ProblemDetails (RFC 9457)
// sin exponer detalles internos; el Middleware registra la excepción mediante ILogger.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseRequestTimeouts();
app.UseRateLimiter();

// Descifra el campo credentials (pgp_sym_encrypt de PostgreSQL) antes del binding de los Endpoints que lo
// exigen; las credenciales en texto plano se rechazan con 400 (ADR-022).
app.UseCredencialesCifradas();

// Liveness: el proceso responde. Readiness: todas las dependencias registradas están sanas.
// Se excluyen del limitador para que el orquestador pueda sondear bajo carga.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
    .DisableRateLimiting();
app.MapHealthChecks("/health/ready")
    .DisableRateLimiting();

var api = app.MapGroup("/api");
api.MapSistemaEndpoints();
api.MapCorreoEndpoints();
api.MapMetaEndpoints();
api.MapMailchimpEndpoints();
api.MapTwilioEndpoints();
api.MapLinkedinEndpoints();

await app.RunAsync();
