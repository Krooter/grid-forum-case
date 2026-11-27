using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Moderation.Tests;

/// <summary>
/// The Claude API as the tests see it: an HTTP handler that records each request and answers with
/// what the test set up. No test talks to the real API.
/// </summary>
public sealed class FakeClaude(Func<CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    /// <summary>Not a real key: it only has to show up where the key belongs, and nowhere else.</summary>
    public const string ApiKey = "test-key-not-a-real-one";

    public sealed record Call(HttpMethod Method, Uri? Uri, IReadOnlyDictionary<string, string> Headers, JsonElement Body)
    {
        public string System => Body.GetProperty("system").ValueKind == JsonValueKind.String
            ? Body.GetProperty("system").GetString()!
            : string.Concat(Body.GetProperty("system").EnumerateArray().Select(block => block.GetProperty("text").GetString()));

        /// <summary>The text of the one user message, whether the SDK sent it as a string or as blocks.</summary>
        public string UserText
        {
            get
            {
                var message = Assert.Single(Body.GetProperty("messages").EnumerateArray());
                Assert.Equal("user", message.GetProperty("role").GetString());
                var content = message.GetProperty("content");
                return content.ValueKind == JsonValueKind.String
                    ? content.GetString()!
                    : string.Concat(content.EnumerateArray().Select(block => block.GetProperty("text").GetString()));
            }
        }
    }

    public List<Call> Calls { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "{}" : await request.Content.ReadAsStringAsync(cancellationToken);
        var headers = request.Headers.ToDictionary(header => header.Key, header => string.Join(",", header.Value), StringComparer.OrdinalIgnoreCase);
        Calls.Add(new Call(request.Method, request.RequestUri, headers, JsonDocument.Parse(body).RootElement.Clone()));
        return await respond(cancellationToken);
    }

    /// <summary>Answers with a message whose text is the given verdict, after an empty thinking block as the API sends it.</summary>
    public static FakeClaude Answering(object verdict, string stopReason = "end_turn") =>
        AnsweringText(JsonSerializer.Serialize(verdict), stopReason);

    public static FakeClaude AnsweringText(string text, string stopReason = "end_turn") => new(_ => Task.FromResult(Json(HttpStatusCode.OK, new
    {
        id = "msg_test",
        type = "message",
        role = "assistant",
        model = "claude-haiku-5-5",
        content = new object[]
        {
            new { type = "thinking", thinking = "", signature = "sig" },
            new { type = "text", text },
        },
        stop_reason = stopReason,
        stop_sequence = (string?)null,
        usage = new { input_tokens = 400, output_tokens = 40 },
    })));

    public static FakeClaude Failing(HttpStatusCode status) => new(_ => Task.FromResult(Json(status, new
    {
        type = "error",
        error = new { type = "api_error", message = "Something went wrong." },
        request_id = "req_test",
    })));

    /// <summary>Never answers: the call ends when the caller gives up.</summary>
    public static FakeClaude Hanging() => new(async cancellationToken =>
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new InvalidOperationException("unreachable");
    });

    public static FakeClaude Unreachable() => new(_ => throw new HttpRequestException("Connection refused"));

    private static HttpResponseMessage Json(HttpStatusCode status, object body) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
    };
}

/// <summary>Keeps what was logged, so a test can read it.</summary>
public sealed class RecordingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception) + exception));
}
