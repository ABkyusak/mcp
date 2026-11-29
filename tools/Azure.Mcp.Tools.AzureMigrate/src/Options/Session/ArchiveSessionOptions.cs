// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Microsoft.Mcp.Core.Options;

namespace Azure.Mcp.Tools.AzureMigrate.Options.Session;

/// <summary>
/// Options for the session archive (start a new session) command.
/// </summary>
public sealed class ArchiveSessionOptions
{
    /// <summary>
    /// Gets or sets the workspace whose active inventory is closed; when omitted, no inventory is closed.
    /// </summary>
    [Option(Description = "Optional. The 'workspaceId' from the latest inventory result in the conversation; its active inventory is " +
        "closed. Omit when there is none.")]
    public string? WorkspaceId { get; set; }
}
