using Forum.Logging;
using Forum.Web;

// The API gateway (D-21): the one address a client uses. It routes by path to the four services
// and forwards the request as it is, Authorization header included; each service still checks the
// token itself (D-12). It has no business rules and no database. The routes are in appsettings.json.
var builder = WebApplication.CreateBuilder(args);
builder.AddForumLogging();

builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.UseForumRequestLogging();
// The forum client's files (spec/06 §1, D-25): npm run build in src/Clients/ForumWeb writes them to
// wwwroot. They are matched before the proxy routes; the client's paths (/, /index.html, /assets/)
// clash with no API path, and a path with no file falls through to the routes.
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapForumHealth("api-gateway");
app.MapReverseProxy();

app.Run();

public partial class Program;
