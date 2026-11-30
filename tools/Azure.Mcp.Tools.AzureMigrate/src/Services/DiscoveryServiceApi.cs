// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Azure.Mcp.Tools.AzureMigrate.Services;

/// <summary>
/// POC helpers shared by the inventory commands to call the Discovery Service MCP backdoor
/// (/mcprestapi/...). The caller's bearer token is forwarded unchanged and is never logged, nor is any
/// SAS query string.
/// </summary>
internal static partial class DiscoveryServiceApi
{
    internal const string SkillTypeSettingName = "AZUREMIGRATE_INVENTORY_SKILL_TYPE";
    internal const string ApiVersion = "2026-11-11-preview";

    internal const string BaseUrlSettingName = "AZUREMIGRATE_DS_BASE_URL";

    // Discovery Service backdoor endpoint (private Stamp04); override with AZUREMIGRATE_DS_BASE_URL (e.g. local OneBox).
    internal const string DefaultBaseUrl = "https://discoverysrv-pvt-stamp04.ecy.prod.migration.windowsazure.com";

    internal static string BaseUrl =>
        (Environment.GetEnvironmentVariable(BaseUrlSettingName) is { Length: > 0 } s ? s.Trim() : DefaultBaseUrl).TrimEnd('/');

    private const string DefaultSkillType = "Discovery";

    private static readonly HttpClient s_http = new() { Timeout = TimeSpan.FromSeconds(60) };

    internal static string SkillType =>
        Environment.GetEnvironmentVariable(SkillTypeSettingName) is { Length: > 0 } s ? s.Trim() : DefaultSkillType;

    // Discovery Service limit: 1-20 characters from [A-Za-z0-9-_].
    [GeneratedRegex("^[A-Za-z0-9_-]{1,20}$")]
    internal static partial Regex SessionIdRegex();

    [GeneratedRegex(@"Session '([A-Za-z0-9_\-]{1,20})'")]
    private static partial Regex ActiveSessionRegex();

    internal static bool IsValidSessionId(string? sessionId) =>
        !string.IsNullOrEmpty(sessionId) && SessionIdRegex().IsMatch(sessionId);

    // Discovery Service workspace ID limit: 1-64 characters from [A-Za-z0-9-_], stored lower case.
    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex WorkspaceIdRegex();

    // Generated workspace IDs encode their creation date: migrate-ws-{yyyyMMdd}-{suffix}, for example migrate-ws-20261129-a3f9.
    [GeneratedRegex("^migrate-ws-([0-9]{4})([0-9]{2})([0-9]{2})-([a-z0-9]+)$")]
    private static partial Regex GeneratedWorkspaceIdRegex();

    // Earlier generated IDs: inventory-{day}{month}-{suffix}, for example inventory-29nov-a3f.
    [GeneratedRegex("^inventory-([0-9]{1,2})([a-z]{3})-([a-z0-9]+)$")]
    private static partial Regex LegacyWorkspaceIdRegex();

    internal const string WorkspaceDisplayPrefix = "Migration workspace";

    private static readonly string[] s_months = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    internal static bool IsValidWorkspaceId(string? workspaceId) =>
        !string.IsNullOrEmpty(workspaceId) && WorkspaceIdRegex().IsMatch(workspaceId);

    /// <summary>Returns a new workspace ID that encodes the UTC creation date, for example 'migrate-ws-20261129-a3f9'.</summary>
    internal static string NewWorkspaceId(DateTimeOffset now) =>
        $"migrate-ws-{now.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{Guid.NewGuid().ToString("N")[..4]}";

    /// <summary>
    /// Returns the name shown to users: 'Migration workspace – Nov 29, 2026' for a generated ID, otherwise the ID itself.
    /// </summary>
    internal static string WorkspaceDisplayName(string workspaceId)
    {
        string id = workspaceId.ToLowerInvariant();
        Match match = GeneratedWorkspaceIdRegex().Match(id);
        if (match.Success
            && DateTime.TryParseExact(match.Groups[1].Value + match.Groups[2].Value + match.Groups[3].Value, "yyyyMMdd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
        {
            return $"{WorkspaceDisplayPrefix} – {date.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)}";
        }

        Match legacy = LegacyWorkspaceIdRegex().Match(id);
        int month = legacy.Success ? Array.IndexOf(s_months, legacy.Groups[2].Value) : -1;
        if (month < 0)
        {
            return workspaceId;
        }

        string monthName = CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(month + 1);
        return $"{WorkspaceDisplayPrefix} – {monthName} {legacy.Groups[1].Value}";
    }

    internal static string WorkspacesUrl(string baseUrl) =>
        $"{baseUrl}/mcprestapi/workspaces?api-version={ApiVersion}";

    internal static string WorkspaceUrl(string baseUrl, string workspaceId) =>
        $"{baseUrl}/mcprestapi/workspaces/{workspaceId}?api-version={ApiVersion}";

    internal static string WorkspaceSessionsUrl(string baseUrl, string workspaceId) =>
        $"{baseUrl}/mcprestapi/workspaces/{workspaceId}/sessions?api-version={ApiVersion}";

    internal static string WorkspaceSessionUrl(string baseUrl, string workspaceId, string sessionId) =>
        $"{baseUrl}/mcprestapi/workspaces/{workspaceId}/sessions/{sessionId}?api-version={ApiVersion}";

    internal static string WorkspaceInvokeUrl(string baseUrl, string workspaceId, string sessionId) =>
        $"{baseUrl}/mcprestapi/workspaces/{workspaceId}/sessions/{sessionId}/invoke?api-version={ApiVersion}";

    internal static string WorkspaceArchiveUrl(string baseUrl, string workspaceId, string sessionId) =>
        $"{baseUrl}/mcprestapi/workspaces/{workspaceId}/sessions/{sessionId}/archive?api-version={ApiVersion}";

    internal static string WorkspaceExportUrl(string baseUrl, string workspaceId, string sessionId, string artifacts = "external") =>
        $"{baseUrl}/mcprestapi/workspaces/{workspaceId}/sessions/{sessionId}/export?api-version={ApiVersion}&artifacts={artifacts}";

    internal static string WorkspaceOperationStatusUrl(string baseUrl, string workspaceId, string sessionId, Guid operationId) =>
        $"{baseUrl}/mcprestapi/workspaces/{workspaceId}/sessions/{sessionId}/operationstatus/{operationId:D}?api-version={ApiVersion}";

    /// <summary>Returns whether a Discovery Service error says the workspace no longer exists or is being deleted.</summary>
    internal static bool IsWorkspaceGone(string? error) =>
        error is not null && (error.Contains("WorkspaceDeleted", StringComparison.Ordinal)
            || error.Contains("WorkspaceDeleting", StringComparison.Ordinal)
            || error.Contains("WorkspaceNotFound", StringComparison.Ordinal));

    /// <summary>Returns whether a Discovery Service error says the tenant reached its workspace limit.</summary>
    internal static bool IsWorkspaceLimitExceeded(string? error) =>
        error is not null && error.Contains("WorkspaceLimitExceeded", StringComparison.Ordinal);

    /// <summary>
    /// Returns the caller's user principal name from the token's 'upn' claim, else 'preferred_username', or null. The token is
    /// already validated by the Discovery Service; this only reads it to tell the caller's own workspaces apart.
    /// </summary>
    internal static string? ReadCallerUpn(string? token)
    {
        string[]? parts = token?.Split('.');
        if (parts is not { Length: 3 })
        {
            return null;
        }

        try
        {
            string payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');
            string json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
            return ReadValue(json, "upn") is { Length: > 0 } upn ? upn
                : ReadValue(json, "preferred_username") is { Length: > 0 } name ? name
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Reads the workspaces from a 'GET /workspaces' response, in the order returned (newest first).</summary>
    internal static List<WorkspaceInfo> ReadWorkspaces(string? listJson)
    {
        List<WorkspaceInfo> workspaces = [];
        if (string.IsNullOrWhiteSpace(listJson))
        {
            return workspaces;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(listJson);
            if (!doc.RootElement.TryGetProperty("value", out JsonElement value) || value.ValueKind != JsonValueKind.Array)
            {
                return workspaces;
            }

            foreach (JsonElement item in value.EnumerateArray())
            {
                if (ReadWorkspace(item.GetRawText()) is { } workspace)
                {
                    workspaces.Add(workspace);
                }
            }
        }
        catch (JsonException)
        {
        }

        return workspaces;
    }

    /// <summary>Reads one workspace from its JSON, or returns null when it has no valid ID.</summary>
    internal static WorkspaceInfo? ReadWorkspace(string? json)
    {
        string? id = ReadValue(json, "id");
        if (!IsValidWorkspaceId(id))
        {
            return null;
        }

        DateTimeOffset? created = DateTimeOffset.TryParse(
            ReadValue(json, "creationTime"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset value)
            ? value : null;
        return new(id!.ToLowerInvariant(), ReadValue(json, "state"), ReadValue(json, "createdBy"), created);
    }

    /// <summary>A workspace as listed by the Discovery Service.</summary>
    internal sealed record WorkspaceInfo(string Id, string? State, string? CreatedBy, DateTimeOffset? CreationTime)
    {
        /// <summary>Returns whether the given user created this workspace (case-insensitive UPN match).</summary>
        internal bool IsCreatedBy(string? upn) =>
            !string.IsNullOrEmpty(upn) && string.Equals(CreatedBy, upn, StringComparison.OrdinalIgnoreCase);

        /// <summary>Returns whether the workspace is being deleted or was deleted.</summary>
        internal bool IsGone =>
            string.Equals(State, "Deleting", StringComparison.OrdinalIgnoreCase) || string.Equals(State, "Deleted", StringComparison.OrdinalIgnoreCase);
    }

    internal static string SessionUrl(string baseUrl, string sessionId) =>
        $"{baseUrl}/mcprestapi/sessions/{sessionId}?api-version={ApiVersion}";

    internal static string InvokeUrl(string baseUrl, string sessionId) =>
        $"{baseUrl}/mcprestapi/sessions/{sessionId}/invoke?api-version={ApiVersion}";

    internal static string ExportUrl(string baseUrl, string sessionId, string artifacts = "external") =>
        $"{baseUrl}/mcprestapi/sessions/{sessionId}/export?api-version={ApiVersion}&artifacts={artifacts}";

    /// <summary>User-facing export output of the offline zip package.</summary>
    internal const string OfflineExportOutput = "offline";

    /// <summary>
    /// Maps the user-facing output to the Discovery Service 'artifacts' value: refined is the external output, offline the internal one.
    /// </summary>
    internal static string ToArtifacts(string output) => output == OfflineExportOutput ? "internal" : "external";

    internal static string OperationStatusUrl(string baseUrl, string sessionId, Guid operationId) =>
        $"{baseUrl}/mcprestapi/sessions/{sessionId}/operationstatus/{operationId:D}?api-version={ApiVersion}";

    /// <summary>
    /// Returns the caller's bearer token, or an error explaining why it is missing.
    /// </summary>
    internal static (string? Token, string? Error) GetBearerToken(IHttpContextAccessor accessor)
    {
        string? header = accessor.HttpContext?.Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(header) || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return (null, accessor.HttpContext is null
                ? "No HTTP request context (server is running over stdio)."
                : "No bearer token on the inbound request.");
        }

        return (header["Bearer ".Length..].Trim(), null);
    }

    internal static async Task<DsResponse> SendAsync(
        ILogger logger, HttpMethod method, string url, string token, string? body, string clientRequestId, string step, CancellationToken cancellationToken)
    {
        string logUrl = url.Split('?')[0];
        try
        {
            using HttpRequestMessage req = new(method, url);
            if (body is not null)
            {
                req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            }

            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.Add("x-ms-client-request-id", clientRequestId);

            using HttpResponseMessage resp = await s_http.SendAsync(req, cancellationToken);
            int status = (int)resp.StatusCode;
            string text = await resp.Content.ReadAsStringAsync(cancellationToken);
            int? retryAfter = resp.Headers.RetryAfter?.Delta is { } delta ? (int)delta.TotalSeconds : null;
            logger.LogInformation("AzureMigrate inventory: {Step} {Url} returned {Status} (request {RequestId}).", step, logUrl, status, clientRequestId);
            return resp.IsSuccessStatusCode
                ? new(status, text, null, retryAfter)
                : new(status, text, $"Discovery Service {step} failed (HTTP {status}): {(text.Length > 1000 ? text[..1000] : text)}", retryAfter);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("AzureMigrate inventory: {Step} {Url} failed: {Error} (request {RequestId}).", step, logUrl, ex.Message, clientRequestId);
            return new(null, null, $"Discovery Service {step} failed: {ex.GetType().Name}: {ex.Message}", null);
        }
    }

    /// <summary>
    /// Reads the caller's active session id from a Discovery Service 'ActiveSessionAlreadyExists' error, whose
    /// message names it as "An active Session '{id}' already exists ...".
    /// </summary>
    internal static string? ReadActiveSessionId(string? errorJson)
    {
        if (string.IsNullOrWhiteSpace(errorJson) || !errorJson.Contains("ActiveSessionAlreadyExists", StringComparison.Ordinal))
        {
            return null;
        }

        Match match = ActiveSessionRegex().Match(errorJson);
        return match.Success ? match.Groups[1].Value : null;
    }

    internal static string NewSessionId() => "inv-" + Guid.NewGuid().ToString("N")[..16];

    /// <summary>
    /// Reads a property by case-insensitive path. Strings are returned as-is; objects and arrays as raw JSON.
    /// </summary>
    internal static string? ReadValue(string? json, params string[] path)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement current = doc.RootElement;
            foreach (string name in path)
            {
                if (current.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                JsonElement? next = null;
                foreach (JsonProperty property in current.EnumerateObject())
                {
                    if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        next = property.Value;
                        break;
                    }
                }

                if (next is null)
                {
                    return null;
                }

                current = next.Value;
            }

            return current.ValueKind switch
            {
                JsonValueKind.String => current.GetString(),
                JsonValueKind.Object or JsonValueKind.Array => current.GetRawText(),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static string WriteJson(Action<Utf8JsonWriter> writeProperties)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream))
        {
            writer.WriteStartObject();
            writeProperties(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    internal sealed record DsResponse(int? Status, string? Body, string? Error, int? RetryAfterSeconds);
}
