using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Forum.Logging;

public static class ForumLogging
{
    /// <summary>
    /// The same console logging for every service: one line per entry with a UTC timestamp.
    /// <c>Logging:Format=json</c> switches to one JSON object per line with the scopes, for a log
    /// collector. The correlation id of a handled message is in the line itself, so both formats have it.
    /// </summary>
    public static WebApplicationBuilder AddForumLogging(this WebApplicationBuilder builder)
    {
        builder.Logging.ClearProviders();
        // EF Core logs a failed command and a failed save as errors with a stack trace. Here a unique
        // index refusing a row is an expected answer (a duplicate report, a taken username), and a
        // real failure still surfaces as the exception. Both categories are raised to Critical.
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Critical);
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Update", LogLevel.Critical);
        if (string.Equals(builder.Configuration["Logging:Format"], "json", StringComparison.OrdinalIgnoreCase))
            builder.Logging.AddJsonConsole(options =>
            {
                options.IncludeScopes = true;
                options.UseUtcTimestamp = true;
                options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
            });
        else
            builder.Logging.AddSimpleConsole(options =>
            {
                options.SingleLine = true;
                options.IncludeScopes = false; // the framework's own scopes would triple every line; JSON keeps them
                options.UseUtcTimestamp = true;
                options.TimestampFormat = "HH:mm:ss.fff ";
            });
        return builder;
    }

    /// <summary>One line per request: method, path, status, time taken, and the caller's id when there is a token.</summary>
    public static IApplicationBuilder UseForumRequestLogging(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var started = Stopwatch.GetTimestamp();
            try
            {
                await next(context);
            }
            finally
            {
                if (context.Request.Path != "/health")
                {
                    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Forum.Http");
                    logger.LogInformation(
                        "{Method} {Path} -> {Status} in {Elapsed:0} ms (caller {Caller})",
                        context.Request.Method, context.Request.Path.Value, context.Response.StatusCode,
                        Stopwatch.GetElapsedTime(started).TotalMilliseconds, context.User.FindFirstValue("sub") ?? "anonymous");
                }
            }
        });
}
