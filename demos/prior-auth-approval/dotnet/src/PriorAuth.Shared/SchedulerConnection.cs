namespace PriorAuth.Shared;

/// <summary>
/// Resolves the Durable Task Scheduler connection string from configuration so the same application code runs
/// against the local emulator or a provisioned (Azure) scheduler by changing configuration only — never code.
/// </summary>
/// <remarks>
/// Resolution order (first match wins):
/// <list type="number">
///   <item>
///     <c>DURABLE_TASK_SCHEDULER_CONNECTION_STRING</c> — a full connection string, used verbatim. Use this for
///     managed identity in Azure, e.g.
///     <c>Endpoint=https://&lt;name&gt;.&lt;region&gt;.durabletask.io;Authentication=ManagedIdentity;ClientID=&lt;id&gt;</c>.
///   </item>
///   <item>
///     <c>DTS_ENDPOINT</c> — build the string from parts. The task hub comes from <c>TASKHUB_NAME</c>
///     (default <c>default</c>) and the auth mode from <c>DTS_AUTHENTICATION</c>, which defaults to
///     <c>None</c> for a localhost endpoint and <c>DefaultAzure</c> otherwise (local dev against a provisioned
///     scheduler, using your <c>az login</c> credential via <c>DefaultAzureCredential</c>).
///   </item>
///   <item>Neither set — the local emulator default.</item>
/// </list>
/// </remarks>
public static class SchedulerConnection
{
    /// <summary>Default local emulator connection string (no authentication).</summary>
    public const string EmulatorConnectionString = "Endpoint=http://localhost:8080;TaskHub=default;Authentication=None";

    /// <summary>Resolves the connection string using the given configuration accessor.</summary>
    /// <param name="getSetting">
    /// Reads a configuration value by key (environment variables + appsettings), e.g.
    /// <c>key =&gt; builder.Configuration[key]</c>. Returns <see langword="null"/> when the key is unset.
    /// </param>
    public static string Resolve(Func<string, string?> getSetting)
    {
        ArgumentNullException.ThrowIfNull(getSetting);

        string? explicitConnectionString = Trimmed(getSetting("DURABLE_TASK_SCHEDULER_CONNECTION_STRING"));
        if (explicitConnectionString is not null)
        {
            return explicitConnectionString;
        }

        string? endpoint = Trimmed(getSetting("DTS_ENDPOINT"));
        if (endpoint is not null)
        {
            string taskHub = Trimmed(getSetting("TASKHUB_NAME")) ?? "default";
            string authentication = Trimmed(getSetting("DTS_AUTHENTICATION")) ?? DefaultAuthenticationFor(endpoint);
            return $"Endpoint={endpoint};TaskHub={taskHub};Authentication={authentication}";
        }

        return EmulatorConnectionString;
    }

    /// <summary>True when the connection string targets the local emulator (no Azure credential required).</summary>
    public static bool IsEmulator(string connectionString) =>
        connectionString.Contains("Authentication=None", StringComparison.OrdinalIgnoreCase);

    private static string DefaultAuthenticationFor(string endpoint) =>
        IsLocalEndpoint(endpoint) ? "None" : "DefaultAzure";

    private static bool IsLocalEndpoint(string endpoint) =>
        endpoint.Contains("localhost", StringComparison.OrdinalIgnoreCase)
        || endpoint.Contains("127.0.0.1", StringComparison.Ordinal)
        || endpoint.Contains("://emulator", StringComparison.OrdinalIgnoreCase);

    private static string? Trimmed(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
