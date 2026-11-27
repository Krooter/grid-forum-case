using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using NetArchTest.Rules;

namespace ArchitectureTests;

/// <summary>
/// The dependency rules of the constitution (spec/references/12-constitution.md, C-02, C-09, C-10),
/// checked on the compiled assemblies: a layer that reaches outwards, or a service that reaches
/// into another, fails here whatever the code review missed.
/// </summary>
public class LayerTests
{
    private static readonly string[] Services = ["Users", "Posts", "Reports", "Moderation"];

    public static TheoryData<string> AllServices => new(Services);

    private static Assembly Layer(string service, string layer) => Assembly.Load($"{service}.{layer}");

    /// <summary>The assemblies a layer's assembly references, without the framework's.</summary>
    private static string[] References(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => !name.StartsWith("System", StringComparison.Ordinal) && name != "netstandard" && name != "mscorlib")
            .Order()
            .ToArray();

    private static void AssertNoDependency(Assembly assembly, params string[] namespaces)
    {
        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(namespaces).GetResult();

        Assert.True(result.IsSuccessful,
            $"{assembly.GetName().Name} must not depend on {string.Join(", ", namespaces)}; these types do: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    // ── C-10: dependencies point inwards ─────────────────────────────────────

    [Theory, MemberData(nameof(AllServices))]
    public void The_domain_references_nothing_but_the_shared_domain_base(string service) =>
        Assert.All(References(Layer(service, "Domain")), reference => Assert.Equal("Forum.Common.Domain", reference));

    [Theory, MemberData(nameof(AllServices))]
    public void The_application_references_only_its_domain_and_the_event_bus_abstractions(string service)
    {
        string[] allowed = [$"{service}.Domain", "Forum.Common.Domain", "Forum.EventBus"];

        Assert.All(References(Layer(service, "Application")), reference => Assert.Contains(reference, allowed));
    }

    [Theory, MemberData(nameof(AllServices))]
    public void The_domain_and_the_application_know_nothing_of_the_database_the_web_or_the_broker(string service)
    {
        string[] outside = ["Microsoft.EntityFrameworkCore", "Npgsql", "Microsoft.AspNetCore", "RabbitMQ", "Forum.Persistence", "Forum.EventBus.RabbitMq", "Forum.Web", "Forum.Logging"];

        AssertNoDependency(Layer(service, "Domain"), [.. outside, "Forum.EventBus", "Forum.Contracts", $"{service}.Application", $"{service}.Infrastructure", $"{service}.API"]);
        AssertNoDependency(Layer(service, "Application"), [.. outside, $"{service}.Infrastructure", $"{service}.API"]);
    }

    [Theory, MemberData(nameof(AllServices))]
    public void The_infrastructure_does_not_depend_on_the_api(string service) =>
        AssertNoDependency(Layer(service, "Infrastructure"), $"{service}.API", "Microsoft.AspNetCore.Mvc");

    // ── controllers ──────────────────────────────────────────────────────────

    [Theory, MemberData(nameof(AllServices))]
    public void Controllers_live_in_the_controllers_folder_and_go_through_the_application_layer(string service)
    {
        var controllers = Types.InAssembly(Layer(service, "API")).That().Inherit(typeof(ControllerBase));

        Assert.NotEmpty(controllers.GetTypes());

        var placed = controllers.Should().ResideInNamespace($"{service}.API.Controllers").And().HaveNameEndingWith("Controller").GetResult();
        Assert.True(placed.IsSuccessful, $"Not in {service}.API.Controllers: {string.Join(", ", placed.FailingTypeNames ?? [])}");

        var thin = controllers.ShouldNot().HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Npgsql", $"{service}.Infrastructure", "Forum.Persistence").GetResult();
        Assert.True(thin.IsSuccessful, $"These controllers reach past the application layer: {string.Join(", ", thin.FailingTypeNames ?? [])}");
    }

    // ── C-02: a service knows no other service ───────────────────────────────

    [Theory, MemberData(nameof(AllServices))]
    public void A_service_does_not_reference_another_service(string service)
    {
        var others = Services.Where(other => other != service).ToArray();

        foreach (var layer in new[] { "Domain", "Application", "Infrastructure", "API" })
            Assert.All(References(Layer(service, layer)), reference => Assert.DoesNotContain(reference.Split('.')[0], others));
    }

    // ── C-03 and C-09: the broker and SQL stay where they belong ─────────────

    [Theory, MemberData(nameof(AllServices))]
    public void Only_the_event_bus_building_block_talks_to_the_broker_and_no_service_uses_dapper(string service)
    {
        foreach (var layer in new[] { "Domain", "Application", "Infrastructure", "API" })
        {
            Assert.DoesNotContain("RabbitMQ.Client", References(Layer(service, layer)));
            Assert.DoesNotContain("Dapper", References(Layer(service, layer)));
        }
    }

    [Fact]
    public void The_gateway_has_no_business_code_and_no_database()
    {
        var references = References(Assembly.Load("ApiGateway"));

        Assert.DoesNotContain(references, reference => Services.Contains(reference.Split('.')[0]));
        Assert.DoesNotContain(references, reference => reference.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) || reference == "Forum.Persistence");
    }
}
