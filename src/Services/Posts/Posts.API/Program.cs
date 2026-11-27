using System.Text.Json.Serialization;
using Forum.Logging;
using Forum.Web;
using Posts.Application;
using Posts.Infrastructure;

// posts-service: the posts, its own list of blocked authors, and the saga's first answer,
// "is this post by the reported user?" (spec/features/02-posts.md).
var builder = WebApplication.CreateBuilder(args);
builder.AddForumLogging();

builder.Services.AddPostsInfrastructure(builder.Configuration);
builder.Services.AddScoped<PostService>();
builder.Services.AddScoped<ReplyService>();

builder.Services.AddForumAuth(builder.Configuration);
builder.Services.AddControllers()
    .AddJsonOptions(json => json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseForumRequestLogging();
app.UseAuthentication();
app.UseAuthorization();
app.MapForumHealth("posts-service");
app.MapControllers();

app.Run();

public partial class Program;
