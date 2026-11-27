using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ApiGateway.Tests;

/// <summary>
/// The gateway serves the demo page from its web root and still sends the API paths to the
/// services (spec/06 §1, spec/00 §1, D-23). The web root is a temporary folder with a stub page,
/// so the test doesn't depend on the client having been built; the services' addresses point at a
/// port where nothing listens, so a proxied call is a 502 from YARP, never a file.
/// </summary>
public sealed class GatewayPageTests : IClassFixture<GatewayPageTests.Gateway>
{
    private const string StubPage = "<!doctype html><title>stub demo page</title>";

    private readonly HttpClient _client;

    public GatewayPageTests(Gateway gateway) => _client = gateway.CreateClient();

    [Fact]
    public async Task The_gateway_serves_the_demo_page_at_the_root()
    {
        var response = await _client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(StubPage, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_page_s_assets_are_served_from_the_web_root()
    {
        var response = await _client.GetAsync("/assets/app.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/posts")]
    [InlineData("/replies/x")]
    [InlineData("/users")]
    [InlineData("/reports/mine")]
    [InlineData("/rules")]
    public async Task Api_paths_still_go_to_the_services(string path)
    {
        var response = await _client.GetAsync(path);

        // 502: the proxy tried the (absent) service. A 404 would mean the static files took the path.
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Fact]
    public async Task The_gateway_still_answers_its_own_health_check()
    {
        var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public sealed class Gateway : WebApplicationFactory<Program>
    {
        private readonly string _webRoot = Directory.CreateTempSubdirectory("gateway-wwwroot-").FullName;

        public Gateway()
        {
            File.WriteAllText(Path.Combine(_webRoot, "index.html"), StubPage);
            Directory.CreateDirectory(Path.Combine(_webRoot, "assets"));
            File.WriteAllText(Path.Combine(_webRoot, "assets", "app.js"), "console.log('stub');");
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting(WebHostDefaults.WebRootKey, _webRoot);
            // Port 9 (discard): nothing listens there, so every proxied call fails fast with 502.
            foreach (var cluster in new[] { "users", "posts", "reports", "moderation" })
                builder.UseSetting($"ReverseProxy:Clusters:{cluster}:Destinations:primary:Address", "http://127.0.0.1:9");
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && Directory.Exists(_webRoot)) Directory.Delete(_webRoot, recursive: true);
        }
    }
}
