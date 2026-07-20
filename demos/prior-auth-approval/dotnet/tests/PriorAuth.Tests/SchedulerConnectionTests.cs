using PriorAuth.Shared;

namespace PriorAuth.Tests;

public sealed class SchedulerConnectionTests
{
    private static Func<string, string?> Settings(params (string Key, string? Value)[] pairs)
    {
        var map = pairs.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
        return key => map.TryGetValue(key, out var value) ? value : null;
    }

    [Fact]
    public void Resolve_WithNothingSet_ReturnsEmulatorDefault()
    {
        string result = SchedulerConnection.Resolve(Settings());

        Assert.Equal(SchedulerConnection.EmulatorConnectionString, result);
        Assert.True(SchedulerConnection.IsEmulator(result));
    }

    [Fact]
    public void Resolve_WithFullConnectionString_ReturnsItVerbatim()
    {
        const string cloud = "Endpoint=https://s.westus2.durabletask.io;Authentication=ManagedIdentity;ClientID=abc";
        string result = SchedulerConnection.Resolve(Settings(
            ("DURABLE_TASK_SCHEDULER_CONNECTION_STRING", $"  {cloud}  ")));

        Assert.Equal(cloud, result);
        Assert.False(SchedulerConnection.IsEmulator(result));
    }

    [Fact]
    public void Resolve_FullConnectionString_TakesPrecedenceOverParts()
    {
        const string cloud = "Endpoint=https://s.westus2.durabletask.io;TaskHub=hub;Authentication=ManagedIdentity";
        string result = SchedulerConnection.Resolve(Settings(
            ("DURABLE_TASK_SCHEDULER_CONNECTION_STRING", cloud),
            ("DTS_ENDPOINT", "https://ignored.durabletask.io"),
            ("TASKHUB_NAME", "ignored")));

        Assert.Equal(cloud, result);
    }

    [Fact]
    public void Resolve_FromParts_RemoteEndpoint_DefaultsToDefaultAzure()
    {
        string result = SchedulerConnection.Resolve(Settings(
            ("DTS_ENDPOINT", "https://myscheduler.westus2.durabletask.io"),
            ("TASKHUB_NAME", "prior-auth")));

        Assert.Equal(
            "Endpoint=https://myscheduler.westus2.durabletask.io;TaskHub=prior-auth;Authentication=DefaultAzure",
            result);
    }

    [Fact]
    public void Resolve_FromParts_WithoutTaskHub_UsesDefaultHub()
    {
        string result = SchedulerConnection.Resolve(Settings(
            ("DTS_ENDPOINT", "https://myscheduler.westus2.durabletask.io")));

        Assert.Contains("TaskHub=default", result);
        Assert.Contains("Authentication=DefaultAzure", result);
    }

    [Theory]
    [InlineData("http://localhost:8080")]
    [InlineData("http://127.0.0.1:8080")]
    [InlineData("http://emulator:8080")]
    public void Resolve_FromParts_LocalEndpoint_DefaultsToNone(string endpoint)
    {
        string result = SchedulerConnection.Resolve(Settings(("DTS_ENDPOINT", endpoint)));

        Assert.Equal($"Endpoint={endpoint};TaskHub=default;Authentication=None", result);
        Assert.True(SchedulerConnection.IsEmulator(result));
    }

    [Fact]
    public void Resolve_FromParts_ExplicitAuthentication_Overrides()
    {
        string result = SchedulerConnection.Resolve(Settings(
            ("DTS_ENDPOINT", "https://myscheduler.westus2.durabletask.io"),
            ("DTS_AUTHENTICATION", "ManagedIdentity")));

        Assert.EndsWith("Authentication=ManagedIdentity", result);
    }
}
