using Aether.Shell.Core;
using Xunit;

namespace Aether.Shell.Core.Tests;

public class PlannerStatusTests
{
    private static PlannerConfiguration Config(
        bool llm = true,
        string classification = "PUBLIC",
        bool consent = true,
        string provider = "openai",
        string model = "gpt-4o-mini",
        bool cloud = true,
        bool configured = true,
        bool valid = true) =>
        new(llm, classification, consent, provider, model, cloud, configured, valid, valid ? null : "missing configuration");

    [Fact]
    public void RequestedHintReflectsCurrentConfigurationWithoutStalePresetText()
    {
        var deterministic = PlannerStatus.DescribeConfiguration(Config(llm: false));
        Assert.Contains("requested=Deterministic (offline)", deterministic);
        Assert.Contains("no model call", deterministic);
        Assert.DoesNotContain("cloud plan", deterministic, StringComparison.OrdinalIgnoreCase);

        var ready = PlannerStatus.DescribeConfiguration(Config());
        Assert.Contains("requested=LLM-assisted", ready);
        Assert.Contains("classification=PUBLIC", ready);
        Assert.Contains("externalConsent=on", ready);
        Assert.Contains("openai/gpt-4o-mini (ready)", ready);

        var blockedClassification = PlannerStatus.DescribeConfiguration(Config(classification: "RESTRICTED"));
        Assert.Contains("cloud path blocked: PUBLIC classification required", blockedClassification);
        Assert.Contains("provider not called", blockedClassification);

        var blockedConsent = PlannerStatus.DescribeConfiguration(Config(consent: false));
        Assert.Contains("cloud path blocked: external consent off", blockedConsent);
        Assert.Contains("provider not called", blockedConsent);

        var unavailable = PlannerStatus.DescribeConfiguration(Config(valid: false));
        Assert.Contains("not ready", unavailable);
        Assert.DoesNotContain("(ready)", unavailable);

        var local = PlannerStatus.DescribeConfiguration(Config(provider: "local", model: "qwen2.5:7b", cloud: false));
        Assert.Contains("local model, ready", local);
    }

    [Fact]
    public void ActualProvenanceDistinguishesLiveFallbackDeterministic()
    {
        var live = PlannerStatus.DescribeActual("cloud-plan", true, "openai/gpt-4o-mini");
        Assert.Contains("planner=cloud-plan", live);
        Assert.Contains("usedModel=true", live);
        Assert.Contains("providerModel=openai/gpt-4o-mini", live);
        Assert.DoesNotContain("fallback", live);

        var fallback = PlannerStatus.DescribeActual("deterministic-grammar", false, "openai/gpt-4o-mini", fallback: true);
        Assert.Contains("planner=deterministic-grammar", fallback);
        Assert.Contains("usedModel=false", fallback);
        Assert.Contains("providerModel=none", fallback);
        Assert.Contains("fallback=deterministic", fallback);
        Assert.DoesNotContain("providerModel=openai/gpt-4o-mini", fallback);

        Assert.Equal("none", PlannerStatus.ActualProviderModel(false, "openai/gpt-4o-mini"));
        Assert.Equal("openai/gpt-4o-mini", PlannerStatus.ActualProviderModel(true, "openai/gpt-4o-mini"));
    }
}
