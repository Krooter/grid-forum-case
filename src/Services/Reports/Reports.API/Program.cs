using System.Text.Json.Serialization;
using Forum.Logging;
using Forum.Web;
using Reports.Application;
using Reports.Infrastructure;

// reports-service: the reports, the count per reported user, and the saga that handles a report
// across the services (spec/features/03-reporting.md, 04-blocking.md, spec/references/10-report-saga.md).
var builder = WebApplication.CreateBuilder(args);
builder.AddForumLogging();

builder.Services.AddReportsInfrastructure(builder.Configuration);
builder.Services.AddSingleton(builder.Configuration.GetSection("Reports").Get<ReportsOptions>() ?? new ReportsOptions());
builder.Services.AddScoped<ReportService>();

builder.Services.AddForumAuth(builder.Configuration);
builder.Services.AddControllers()
    .AddJsonOptions(json => json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseForumRequestLogging();
app.UseAuthentication();
app.UseAuthorization();
app.MapForumHealth("reports-service");
app.MapControllers();

app.Run();

public partial class Program;
