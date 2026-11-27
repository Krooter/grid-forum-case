using System.Text.Json.Serialization;
using Forum.Logging;
using Forum.Web;
using Users.API;
using Users.Application;
using Users.Infrastructure;

// users-service: the accounts, sign-in and the blocked status (spec/features/01-accounts.md).
var builder = WebApplication.CreateBuilder(args);
builder.AddForumLogging();

builder.Services.AddUsersInfrastructure(builder.Configuration);
builder.Services.AddScoped<AccountService>();
// After the infrastructure: hosted services start in the order they are added, so the migrations
// have created the table when the seed writes to it (D-20).
builder.Services.AddHostedService<SupportSeed>();

builder.Services.AddForumAuth(builder.Configuration);
builder.Services.AddControllers()
    .AddJsonOptions(json => json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseForumRequestLogging();
app.UseAuthentication();
app.UseAuthorization();
app.MapForumHealth("users-service");
app.MapControllers();

app.Run();

public partial class Program;
