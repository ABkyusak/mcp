// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Microsoft.Mcp.Core.Options;

namespace Azure.Mcp.Tools.AzureMigrate.Options.Inventory;

/// <summary>
/// Options for the inventory create-or-update command.
/// </summary>
public sealed class CreateOrUpdateInventoryOptions
{
    /// <summary>
    /// Gets or sets the workspace: omitted for the default, 'new' to create one, 'choose' to pick one, or a workspace ID.
    /// </summary>
    [Option(Description = "Optional. The inventory workspace. Omit when the chat has no earlier result: the user is asked which of " +
        "their workspaces to use, or a new one is created if they have none. 'new' creates a new workspace (the user said 'new " +
        "workspace' or picked 'Create a new workspace'). 'choose' lists the user's workspaces to switch to (the user asked to switch " +
        "workspace). Otherwise the 'workspaceId' from an earlier result or picker choice; for a new file the user is asked first " +
        "whether to continue in it unless 'workspace-confirmed' is true.")]
    public string? WorkspaceId { get; set; }

    /// <summary>
    /// Gets or sets whether the user picked <see cref="WorkspaceId"/> from a workspace choice.
    /// </summary>
    [Option(Description = "Optional. Set true only when calling again after the user picked a workspace from an earlier " +
        "chooseWorkspace result, with 'workspace-id' set to the chosen workspaceId.")]
    public bool WorkspaceConfirmed { get; set; }

    /// <summary>
    /// Gets or sets whether the user confirmed updating a workspace someone else created.
    /// </summary>
    [Option(Description = "Optional. Set true only after the user confirmed updating a shared workspace that someone else created, " +
        "when an earlier result asked for that confirmation.")]
    public bool ConfirmShared { get; set; }

    /// <summary>
    /// Gets or sets the session to update. When omitted, a new session is created, or the caller's active one is reused.
    /// </summary>
    [Option(Description = "Optional. ID of the inventory session to update, as returned by an earlier call (1-20 characters: letters, digits, '-' or '_'); pass it with the 'workspace-id' from the same result. Omit to create a new inventory; if the workspace already has an active inventory it is reused.")]
    public string? SessionId { get; set; }

    /// <summary>
    /// Gets or sets optional instructions passed to the skill with the invocation.
    /// </summary>
    [Option(Description = "Optional instructions for the inventory build, for example 'only include production servers'. Omit when the user gave none.")]
    public string? Message { get; set; }

    /// <summary>
    /// Gets or sets whether the update is driven by <see cref="Message"/> alone, without uploading a file.
    /// </summary>
    [Option(Description = "Set true to update an existing inventory from 'message' alone, without uploading a file: a correction such as " +
        "'set server web-01's OS to Windows Server 2025', adding a server the user describes, guidance such as 'memory is in GB', " +
        "or a question about the inventory. Requires 'message'; pass 'workspace-id' and 'session-id' from an earlier result in " +
        "this chat, or omit both in a new chat to ask the user which workspace to change. Leave false when the user provides a new or edited file.")]
    public bool TextOnly { get; set; }
}
