using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Forum.Web;

/// <summary>
/// What every controller shares: errors as RFC 9457 problem details with a stable <c>code</c> that
/// clients and tests match on, and the caller as the token names them.
/// </summary>
[ApiController]
public abstract class ForumControllerBase : ControllerBase
{
    protected Guid CallerId => User.UserId();

    protected IActionResult BadRequest(string code, string detail) => Error(StatusCodes.Status400BadRequest, code, detail);
    protected IActionResult Unauthorized(string code, string detail) => Error(StatusCodes.Status401Unauthorized, code, detail);
    protected IActionResult Forbidden(string code, string detail) => Error(StatusCodes.Status403Forbidden, code, detail);
    protected IActionResult NotFound(string code, string detail) => Error(StatusCodes.Status404NotFound, code, detail);
    protected IActionResult Conflict(string code, string detail, object? details = null) => Error(StatusCodes.Status409Conflict, code, detail, details);

    private ObjectResult Error(int status, string code, string detail, object? details = null)
    {
        // The factory fills in "type" and "traceId", as the framework does for its own errors.
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, statusCode: status, title: code, detail: detail);
        problem.Extensions["code"] = code;
        if (details is not null) problem.Extensions["details"] = details;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}

public static class ForumWeb
{
    /// <summary>
    /// PostgreSQL's text type can't hold the NUL character. Text from a request is checked with this
    /// before it reaches the database, so it is refused as invalid input instead of failing as a 500.
    /// </summary>
    public static bool IsStorable(string text) => !text.Contains('\0');

    /// <summary><c>GET /health</c>, the same on every service.</summary>
    public static IEndpointRouteBuilder MapForumHealth(this IEndpointRouteBuilder app, string serviceName)
    {
        app.MapGet("/health", () => Results.Ok(new { service = serviceName, status = "ok" }));
        return app;
    }
}
