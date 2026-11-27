using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moderation.Application;
using Moderation.Domain;

namespace Moderation.Infrastructure.Assessors;

public sealed class ModerationOptions
{
    /// <summary><c>auto</c>, <c>claude</c> or <c>keywords</c> (05 §2).</summary>
    public string Assessor { get; set; } = AssessorChoice.Auto;

    /// <summary>
    /// The Claude model. Claude Haiku 5.5 by default: the Haiku tier is the one meant for
    /// high-volume classification, and a verdict on one post is that.
    /// </summary>
    public string Model { get; set; } = "claude-haiku-5-5";
}

/// <summary>Which assessor <c>Moderation:Assessor</c> selects (the table of 05 §2).</summary>
public static class AssessorChoice
{
    public const string Auto = "auto";
    public const string Claude = AssessorNames.Claude;
    public const string Keywords = AssessorNames.Keywords;

    /// <summary>The configuration key of the API key; also the environment variable Compose passes through.</summary>
    public const string ApiKeySetting = "ANTHROPIC_API_KEY";

    /// <returns><see cref="Claude"/> or <see cref="Keywords"/>.</returns>
    public static string Resolve(string? setting, string? apiKey) =>
        (setting ?? "").Trim().ToLowerInvariant() switch
        {
            Claude => Claude,
            Keywords => Keywords,
            // Compose passes an empty ANTHROPIC_API_KEY when the host has none: empty is "not set".
            Auto or "" => string.IsNullOrWhiteSpace(apiKey) ? Keywords : Claude,
            _ => throw new InvalidOperationException(
                $"Moderation:Assessor is '{setting}'; it must be '{Auto}', '{Claude}' or '{Keywords}'."),
        };

    public static IServiceCollection AddAssessor(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ModerationOptions>(configuration.GetSection("Moderation"));
        services.AddSingleton<KeywordAssessor>();
        services.AddHttpClient(ClaudeAssessor.HttpClientName);
        services.AddTransient<IAssessor>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<ModerationOptions>>().Value;
            var apiKey = configuration[ApiKeySetting];
            var keywords = provider.GetRequiredService<KeywordAssessor>();
            if (Resolve(options.Assessor, apiKey) == Keywords) return keywords;

            return new ClaudeAssessor(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClaudeAssessor.HttpClientName),
                apiKey, options.Model, keywords, provider.GetRequiredService<ILogger<ClaudeAssessor>>());
        });
        services.AddHostedService<AssessorStartupCheck>();
        return services;
    }
}

/// <summary>
/// Refuses to start on a <c>Moderation:Assessor</c> that isn't one of the three values, and says
/// which assessor is in use. The API key itself is never logged (C-07).
/// </summary>
public sealed class AssessorStartupCheck(IOptions<ModerationOptions> options, IConfiguration configuration, ILogger<AssessorStartupCheck> logger)
    : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Assessor: {Assessor}",
            AssessorChoice.Resolve(options.Value.Assessor, configuration[AssessorChoice.ApiKeySetting]));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
