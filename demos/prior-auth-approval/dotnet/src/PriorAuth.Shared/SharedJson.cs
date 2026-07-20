using System.Text.Json;

namespace PriorAuth.Shared;

/// <summary>
/// Shared JSON options (web defaults = camelCase, case-insensitive) matching contract/CONTRACT.md.
/// The API installs these on its HTTP layer so the React frontend and a future Python vertical see a
/// consistent camelCase wire format. (DTS payloads between the .NET worker and client use the SDK's
/// default converter, which round-trips correctly; no override is required.)
/// </summary>
public static class SharedJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
