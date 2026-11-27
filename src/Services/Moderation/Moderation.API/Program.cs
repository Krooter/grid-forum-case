using System.Text.Json.Serialization;
using Forum.Logging;
using Forum.Web;
using Moderation.Application;
using Moderation.Infrastructure;

// moderation-service: the forum rules, and the assessment of each reported post against them
// (spec/features/05-moderation.md; step 3 of the saga in spec/references/10-report-saga.md).
var builder = WebApplication.CreateBuilder(args);
builder.AddForumLogging();

builder.Services.AddModerationInfrastructure(builder.Configuration);
builder.Services.AddScoped<RuleService>();
builder.Services.AddScoped<AssessmentService>();

builder.Services.AddForumAuth(builder.Configuration);
builder.Services.AddControllers()
    .AddJsonOptions(json => json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseForumRequestLogging();
app.UseAuthentication();
app.UseAuthorization();
app.MapForumHealth("moderation-service");
app.MapControllers();

app.Run();

public partial class Program;
