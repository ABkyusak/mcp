// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azure.Mcp.Tools.AzureMigrate.Commands.Inventory;
using Azure.Mcp.Tools.AzureMigrate.Helpers;
using Xunit;
using Azure.Mcp.Tools.AzureMigrate.Services;

namespace Azure.Mcp.Tools.AzureMigrate.Tests.Inventory;

public class InventoryCommandTests
{
    private const string Sas = "https://acct.blob.core.windows.net/c/inv/input.zip?sv=2022-11-02&sp=w&sr=b&sig=abc%3D";

    [Fact]
    public void BuildUploadCommand_QuotesSasAndDisablesLengthCheck()
    {
        string? cmd = CreateOrUpdateInventoryCommand.BuildUploadCommand(Sas);

        Assert.Equal(
            $"azcopy copy \"<path to your file>\" \"{Sas}\" --from-to=LocalBlob --blob-type=BlockBlob --overwrite=true --check-length=false",
            cmd);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("ftp://acct/x")]
    [InlineData("https://acct/x?sig=\"bad")]
    public void BuildUploadCommand_RejectsInvalidUrl(string? url) =>
        Assert.Null(CreateOrUpdateInventoryCommand.BuildUploadCommand(url));

    [Theory]
    [InlineData(null, false, "{}")]
    [InlineData("only prod", false, "{\"message\":\"only prod\"}")]
    [InlineData("set web-01 OS", true, "{\"inputType\":\"Text\",\"message\":\"set web-01 OS\"}")]
    public void BuildInvokeBody_SelectsBlobOrTextInput(string? message, bool textOnly, string expected) =>
        Assert.Equal(expected, CreateOrUpdateInventoryCommand.BuildInvokeBody(message, textOnly));

    [Theory]
    [InlineData(false, null, null, false)]
    [InlineData(true, "inventory-29nov-409", "memory is in GB", false)]
    [InlineData(true, null, "add WS2025-01", false)]
    [InlineData(true, "new", "add WS2025-01", true)]
    [InlineData(true, "inventory-29nov-409", null, true)]
    public void ValidateTextOnly_RequiresMessageAndExistingWorkspace(bool textOnly, string? workspaceArg, string? message, bool expectError) =>
        Assert.Equal(expectError, CreateOrUpdateInventoryCommand.ValidateTextOnly(textOnly, workspaceArg, message) is not null);

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ChooseInstructions_OffersNewWorkspaceOnlyForFiles(bool textOnly, bool expectNewOption)
    {
        string text = CreateOrUpdateInventoryCommand.ChooseInstructions(othersOnly: false, hasCurrent: true, textOnly);
        Assert.Equal(expectNewOption, text.Contains("a last option 'Create a new workspace'"));
        Assert.Equal(expectNewOption, text.Contains("'workspace-id' 'new'"));
    }

    [Fact]
    public void TextOnlyResult_HasNoUploadCommand()
    {
        var result = CreateOrUpdateInventoryCommand.TextOnlyResult("inv-1", "op-1", "req-1", 202);

        Assert.True(result.Success);
        Assert.Equal("inv-1", result.SessionId);
        Assert.Equal("op-1", result.OperationId);
        Assert.Null(result.UploadCommand);
        Assert.Null(result.UploadWindowMinutes);
        Assert.Contains("nothing needs to be uploaded", result.Instructions);
    }

    [Theory]
    [InlineData("inv-0123456789abcdef", true)]
    [InlineData("a_b-C", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("has space", false)]
    [InlineData("abcdefghijklmnopqrstu", false)]
    public void IsValidSessionId(string? id, bool expected) =>
        Assert.Equal(expected, DiscoveryServiceApi.IsValidSessionId(id));

    [Fact]
    public void OperationStatusUrl_IsBuiltFromWorkspaceSessionAndOperation()
    {
        Guid op = Guid.Parse("11111111-2222-3333-4444-555555555555");

        Assert.Equal(
            "https://ds/mcprestapi/workspaces/w1/sessions/s1/operationstatus/11111111-2222-3333-4444-555555555555?api-version=2026-11-11-preview",
            DiscoveryServiceApi.WorkspaceOperationStatusUrl("https://ds", "w1", "s1", op));
    }

    [Theory]
    [InlineData("inventory-29nov-a3f", "Migration workspace – Nov 29")]
    [InlineData("inventory-1jan-0b9", "Migration workspace – Jan 1")]
    [InlineData("migrate-ws-20261129-a3f9", "Migration workspace – Nov 29, 2026")]
    [InlineData("migrate-ws-20261399-a3f9", "migrate-ws-20261399-a3f9")]
    [InlineData("inventory-29xyz-a3f", "inventory-29xyz-a3f")]
    [InlineData("team-ws", "team-ws")]
    public void WorkspaceDisplayName_DecodesGeneratedIds(string id, string expected) =>
        Assert.Equal(expected, DiscoveryServiceApi.WorkspaceDisplayName(id));

    [Fact]
    public void NewWorkspaceId_IsValidAndDisplaysDate()
    {
        string id = DiscoveryServiceApi.NewWorkspaceId(new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero));

        Assert.True(DiscoveryServiceApi.IsValidWorkspaceId(id));
        Assert.Matches("^migrate-ws-20261129-[0-9a-f]{4}$", id);
        Assert.Equal("Migration workspace – Nov 29, 2026", DiscoveryServiceApi.WorkspaceDisplayName(id));
    }

    [Theory]
    [InlineData("{\"upn\":\"alice@contoso.com\",\"preferred_username\":\"x@y\"}", "alice@contoso.com")]
    [InlineData("{\"preferred_username\":\"bob@contoso.com\"}", "bob@contoso.com")]
    [InlineData("{\"oid\":\"1\"}", null)]
    public void ReadCallerUpn_PrefersUpnThenPreferredUsername(string payload, string? expected)
    {
        string b64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(payload)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        Assert.Equal(expected, DiscoveryServiceApi.ReadCallerUpn($"h.{b64}.s"));
        Assert.Null(DiscoveryServiceApi.ReadCallerUpn("not-a-jwt"));
    }

    [Fact]
    public void ReadWorkspaces_KeepsOrderAndMatchesCreator()
    {
        const string body = "{\"value\":[" +
            "{\"id\":\"Inventory-29nov-a3f\",\"state\":\"Active\",\"createdBy\":\"Alice@Contoso.com\",\"creationTime\":\"2026-11-29T10:00:00Z\"}," +
            "{\"id\":\"inventory-1nov-b00\",\"state\":\"Deleting\",\"createdBy\":\"bob@contoso.com\"}," +
            "{\"id\":\"bad id!\"}]}";

        var list = DiscoveryServiceApi.ReadWorkspaces(body);

        Assert.Equal(2, list.Count);
        Assert.Equal("inventory-29nov-a3f", list[0].Id);
        Assert.True(list[0].IsCreatedBy("alice@contoso.com"));
        Assert.False(list[0].IsCreatedBy(null));
        Assert.False(list[0].IsGone);
        Assert.True(list[1].IsGone);
        Assert.Empty(DiscoveryServiceApi.ReadWorkspaces("not json"));
    }

    [Theory]
    [InlineData("{\"error\":{\"code\":\"WorkspaceDeleting\"}}", true)]
    [InlineData("{\"error\":{\"code\":\"WorkspaceNotFound\"}}", true)]
    [InlineData("{\"error\":{\"code\":\"SessionBusy\"}}", false)]
    [InlineData(null, false)]
    public void IsWorkspaceGone_DetectsDeletedWorkspace(string? error, bool expected) =>
        Assert.Equal(expected, DiscoveryServiceApi.IsWorkspaceGone(error));

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("new", null, false)]
    [InlineData("choose", null, false)]
    [InlineData("inventory-29nov-a3f", "inv-1", false)]
    [InlineData(null, "inv-1", true)]
    [InlineData("new", "inv-1", true)]
    [InlineData("bad id!", null, true)]
    public void ValidateWorkspace_RequiresWorkspaceWithSession(string? workspace, string? sessionId, bool expectError) =>
        Assert.Equal(expectError, CreateOrUpdateInventoryCommand.ValidateWorkspace(workspace, sessionId) is not null);

    [Fact]
    public void IsArchivedSession_DetectsArchivedSessionError()
    {
        Assert.True(CreateOrUpdateInventoryCommand.IsArchivedSession("{\"error\":{\"code\":\"ArchivedSessionCannotBeReactivated\"}}"));
        Assert.False(CreateOrUpdateInventoryCommand.IsArchivedSession(null));
    }

    [Fact]
    public void ChooseResult_ListsChoicesWithoutStartingAnything()
    {
        var choices = new List<DiscoveryServiceApi.WorkspaceInfo>
        {
            new("inventory-29nov-a3f", "Active", "alice@contoso.com", new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero)),
            new("inventory-1nov-b00", "Active", "bob@contoso.com", null),
        };

        var r = CreateOrUpdateInventoryCommand.ChooseResult(choices, "alice@contoso.com", othersOnly: false, "req");

        Assert.True(r.Success);
        Assert.Null(r.SessionId);
        Assert.Equal("chooseWorkspace", r.ResultType);
        Assert.Equal(2, r.WorkspaceChoices!.Count);
        Assert.Equal("Migration workspace – Nov 29", r.WorkspaceChoices[0].Name);
        Assert.Equal("Nov 29, 2026", r.WorkspaceChoices[0].CreatedOn);
        Assert.True(r.WorkspaceChoices[0].CreatedByYou);
        Assert.False(r.WorkspaceChoices[1].CreatedByYou);
        Assert.Contains("Create a new workspace", r.Instructions);
    }

    [Fact]
    public void ChooseResult_NumbersSameDayWorkspacesInCreationOrder()
    {
        var choices = new List<DiscoveryServiceApi.WorkspaceInfo>
        {
            new("inventory-29nov-c0b", "Active", "alice@contoso.com", new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero)),
            new("inventory-29nov-a3f", "Active", "alice@contoso.com", new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero)),
            new("inventory-28nov-d11", "Active", "alice@contoso.com", new DateTimeOffset(2026, 11, 28, 9, 0, 0, TimeSpan.Zero)),
        };

        var r = CreateOrUpdateInventoryCommand.ChooseResult(choices, "alice@contoso.com", othersOnly: false, "req");

        Assert.Equal(["Migration workspace – Nov 29 (2)", "Migration workspace – Nov 29", "Migration workspace – Nov 28"], r.WorkspaceChoices!.Select(c => c.Name));
    }

    [Fact]
    public void ChooseResult_NumbersAmongAllWorkspaces_NotOnlyTheChoicesShown()
    {
        var older = new DiscoveryServiceApi.WorkspaceInfo("inventory-29nov-a3f", "Active", "bob@contoso.com", new DateTimeOffset(2026, 11, 29, 9, 0, 0, TimeSpan.Zero));
        var mine = new DiscoveryServiceApi.WorkspaceInfo("inventory-29nov-c0b", "Active", "alice@contoso.com", new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));

        var r = CreateOrUpdateInventoryCommand.ChooseResult([mine], "alice@contoso.com", othersOnly: false, "req", mine.Id, [mine, older]);

        Assert.Equal("Migration workspace – Nov 29 (2)", Assert.Single(r.WorkspaceChoices!).Name);
    }

    [Fact]
    public void BuildChoices_ExplicitWorkspace_ComesFirstThenOwnWorkspaces()
    {
        var live = new List<DiscoveryServiceApi.WorkspaceInfo>
        {
            new("inventory-29nov-c0b", "Active", "alice@contoso.com", null),
            new("inventory-28nov-d11", "Active", "bob@contoso.com", null),
            new("inventory-27nov-e22", "Active", "alice@contoso.com", null),
        };

        var choices = CreateOrUpdateInventoryCommand.BuildChoices(live, "alice@contoso.com", "inventory-27nov-e22");

        Assert.Equal(["inventory-27nov-e22", "inventory-29nov-c0b"], choices.Select(c => c.Id));
        Assert.Empty(CreateOrUpdateInventoryCommand.BuildChoices(live, "alice@contoso.com", "inventory-1nov-gone"));
        Assert.Equal(["inventory-29nov-c0b", "inventory-27nov-e22"], CreateOrUpdateInventoryCommand.BuildChoices(live, "alice@contoso.com", null).Select(c => c.Id));
    }

    [Fact]
    public void ChooseResult_WithCurrent_OffersContinueAndNewWorkspace()
    {
        var choices = new List<DiscoveryServiceApi.WorkspaceInfo>
        {
            new("inventory-29nov-c0b", "Active", "alice@contoso.com", new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero)),
            new("inventory-28nov-d11", "Active", "alice@contoso.com", new DateTimeOffset(2026, 11, 28, 9, 0, 0, TimeSpan.Zero)),
        };

        var r = CreateOrUpdateInventoryCommand.ChooseResult(choices, "alice@contoso.com", othersOnly: false, "req", "inventory-29nov-c0b");

        Assert.Equal("chooseWorkspace", r.ResultType);
        Assert.True(r.WorkspaceChoices![0].IsCurrent);
        Assert.False(r.WorkspaceChoices[1].IsCurrent);
        Assert.Contains("'Continue in <name>'", r.Instructions);
        Assert.Contains("Create a new workspace", r.Instructions);
        Assert.Contains("'workspace-confirmed' true", r.Instructions);
    }

    [Fact]
    public void ConfirmSharedResult_AsksBeforeUpdatingSharedWorkspace()
    {
        var r = CreateOrUpdateInventoryCommand.ConfirmSharedResult("inventory-29nov-a3f", null, "req");

        Assert.True(r.Success);
        Assert.Equal("confirmSharedUpdate", r.ResultType);
        Assert.True(r.SharedWorkspace);
        Assert.Contains("Update Migration workspace – Nov 29", r.Instructions);
        Assert.DoesNotContain("(a3f)", r.Instructions);
    }

    [Fact]
    public void ReadActiveSessionId_ParsesConflictError()
    {
        const string body = "{\"error\":{\"code\":\"ActiveSessionAlreadyExists\",\"message\":\"An active Session 'inv-abc' already exists.\"}}";

        Assert.Equal("inv-abc", DiscoveryServiceApi.ReadActiveSessionId(body));
        Assert.Null(DiscoveryServiceApi.ReadActiveSessionId("{\"error\":{\"code\":\"Other\"}}"));
    }

    [Fact]
    public void ParseStatus_Running_IsNotCompleted()
    {
        var r = GetInventoryStatusCommand.Parse("s1", "op", new(200, "{\"id\":\"op\",\"status\":\"Running\"}", null, 30));

        Assert.True(r.Success);
        Assert.Equal("Running", r.Status);
        Assert.False(r.IsCompleted);
        Assert.Equal(30, r.RetryAfterSeconds);
    }

    [Fact]
    public void ParseStatus_Succeeded_ReturnsResult()
    {
        var r = GetInventoryStatusCommand.Parse("s1", "op",
            new(200, "{\"status\":\"Succeeded\",\"properties\":{\"result\":{\"servers\":3}}}", null, null));

        Assert.True(r.IsCompleted);
        Assert.Equal("{\"servers\":3}", r.Result);
        Assert.Null(r.RetryAfterSeconds);
    }

    [Fact]
    public void ParseStatus_Failed_ReturnsError()
    {
        var r = GetInventoryStatusCommand.Parse("s1", "op",
            new(200, "{\"status\":\"Failed\",\"error\":{\"code\":\"NoFileUploadedForImport\",\"message\":\"No file.\"}}", null, null));

        Assert.True(r.Success);
        Assert.True(r.IsCompleted);
        Assert.Equal("NoFileUploadedForImport", r.ErrorCode);
        Assert.Equal("No file.", r.ErrorMessage);
        Assert.Contains("not uploaded within the upload window", r.Instructions);
    }

    [Fact]
    public void ParseStatus_NotFound_Fails()
    {
        var r = GetInventoryStatusCommand.Parse("s1", "op", new(404, "{}", "x", null));

        Assert.False(r.Success);
        Assert.Equal(404, r.HttpStatus);
    }

    [Fact]
    public void ParseStatus_WithHaSubject_UsesItInMessages()
    {
        var running = GetInventoryStatusCommand.Parse("ha-1", "op", new(200, "{\"status\":\"Running\"}", null, null), "HA assessment");
        var notFound = GetInventoryStatusCommand.Parse("ha-1", "op", new(404, "{}", "x", null), "HA assessment");

        Assert.Contains("the HA assessment is still in progress", running.Instructions);
        Assert.Contains("No HA assessment operation was found", notFound.Error);
    }

    [Theory]
    [InlineData(false, "Inventory started.")]
    [InlineData(true, "Updating your existing inventory (not a new one).")]
    public void FileInstructions_StartTrackingWithoutWaitingForUser(bool reused, string opening)
    {
        string instructions = CreateOrUpdateInventoryCommand.FileInstructions(reused);

        Assert.Contains(opening, instructions);
        Assert.Contains("do not wait for the user to say the upload has finished", instructions);
    }

    [Theory]
    [InlineData("validation", null, false, "ask for the correct value")]
    [InlineData("auth", null, false, "sign in again")]
    [InlineData("invokeSession", 404, true, "Inventory not found.")]
    [InlineData("invokeSession", 400, true, "upload the inventory file first")]
    [InlineData("invokeSession", 503, true, "temporary service problem")]
    [InlineData("createSession", null, false, "temporary service problem")]
    [InlineData("invokeSession", 404, false, "Inventory could not be started.")]
    [InlineData("createSession", 403, false, "Inventory could not be started.")]
    public void GetFailureInstructions_SelectsByStepAndStatus(string step, int? status, bool textOnly, string expected) =>
        Assert.Contains(expected, CreateOrUpdateInventoryCommand.GetFailureInstructions(step, status, textOnly));

    [Theory]
    [InlineData(400, "{\"error\":{\"fdsErrorCode\":\"BadRequest\",\"message\":\"An invalid parameter SessionState was passed.\"}}", true)]
    [InlineData(400, "{\"error\":{\"fdsErrorCode\":\"BadRequest\",\"message\":\"An invalid parameter InputType was passed.\"}}", false)]
    [InlineData(400, "{\"error\":{\"code\":\"SessionBusy\"}}", true)]
    [InlineData(500, "SessionState", false)]
    [InlineData(400, null, false)]
    public void IsSessionBusy_DetectsInvokeRejectedWhileSessionRuns(int? status, string? error, bool expected) =>
        Assert.Equal(expected, CreateOrUpdateInventoryCommand.IsSessionBusy(status, error));

    [Fact]
    public void Fail_UsesExplicitInstructionsWhenGiven()
    {
        var r = CreateOrUpdateInventoryCommand.Fail("createSession", "inv-1", "req", 409, "conflict",
            instructions: CreateOrUpdateInventoryCommand.BusyInstructions("Inventory 29 Nov (a3f)"));

        Assert.False(r.Success);
        Assert.Equal("failed", r.ResultType);
        Assert.Contains("Inventory 29 Nov (a3f)", r.Instructions);
    }

    [Fact]
    public void ParseStatus_NotFound_InventoryOffersNewInventory_HaUnchanged()
    {
        var inventory = GetInventoryStatusCommand.Parse("s1", "op", new(404, "{}", "x", null));
        var ha = GetInventoryStatusCommand.Parse("ha-1", "op", new(404, "{}", "x", null), "HA assessment");

        Assert.Contains("offer to start a new inventory", inventory.Instructions);
        Assert.Null(ha.Instructions);
    }

    [Fact]
    public void GetInstructions_Succeeded_InventoryOffersNextSteps_HaUnchanged()
    {
        Assert.Contains("create the business case and ROI summary",
            GetInventoryStatusCommand.GetInstructions("Succeeded", true, null));
        Assert.DoesNotContain("offer to export", GetInventoryStatusCommand.GetInstructions("Succeeded", true, null, "HA assessment"));
    }

    [Fact]
    public void ParseStatus_SucceededWithWarnings_AsksToFixOrContinueBeforeTheBusinessCase()
    {
        const string Body =
            "{\"status\":\"Succeeded\",\"properties\":{\"result\":\"**Import completed with warnings.**\\n\\nData-quality items:\\n" +
            "- **1 server** has no usable storage capacity.\"}}";

        var warned = GetInventoryStatusCommand.Parse("s1", "op", new(200, Body, null, null));
        var clean = GetInventoryStatusCommand.Parse("s1", "op", new(200, "{\"status\":\"Succeeded\",\"properties\":{\"result\":\"Inventory ready.\"}}", null, null));

        Assert.Contains("'Fix first' and 'Continue anyway'", warned.Instructions);
        Assert.Contains("do not create it yet", warned.Instructions);
        Assert.DoesNotContain("Continue anyway", clean.Instructions);
    }

    [Theory]
    [InlineData("**Import completed with warnings.** Rows imported.", true)]
    [InlineData("Data-quality items:\n- **2 servers** have missing memory.", true)]
    [InlineData("Inventory ready: 12 servers. No issues were found.", false)]
    [InlineData(null, false)]
    public void InventoryIssues_HasWarnings_DetectsTheAgentsWarningWording(string? result, bool expected) =>
        Assert.Equal(expected, InventoryIssues.HasWarnings(result));

    [Fact]
    public void ParseStatus_InventoryRunning_TellsAgentToKeepTracking()
    {
        var r = GetInventoryStatusCommand.Parse("s1", "op", new(200, "{\"status\":\"Running\"}", null, null));

        Assert.Contains("keep calling it until isCompleted is true", r.Instructions);
        Assert.Contains("never tell them to upload their file or that you are waiting for it", r.Instructions);
        Assert.Contains("Call the inventory wait tool again quietly", r.Instructions);
        Assert.DoesNotContain("wait for them to confirm the upload", r.Instructions);
    }

    private static readonly DiscoveryServiceApi.DsResponse s_running = new(200, "{\"status\":\"Running\"}", null, null);
    private static readonly DiscoveryServiceApi.DsResponse s_succeeded = new(200, "{\"status\":\"Succeeded\",\"properties\":{\"result\":\"ok\"}}", null, null);

    private static async Task<(GetInventoryStatusCommand.GetInventoryStatusCommandResult Result, int Calls, List<TimeSpan> Delays)> WaitAsync(
        params DiscoveryServiceApi.DsResponse[] responses)
    {
        int calls = 0;
        List<TimeSpan> delays = [];
        var result = await GetInventoryStatusCommand.WaitForCompletionAsync(
            "s1", "op",
            _ => Task.FromResult(responses[Math.Min(calls++, responses.Length - 1)]),
            (d, _) => { delays.Add(d); return Task.CompletedTask; },
            CancellationToken.None);
        return (result, calls, delays);
    }

    [Fact]
    public async Task WaitForCompletion_PollsUntilSucceeded()
    {
        var (result, calls, delays) = await WaitAsync(s_running, s_running, s_succeeded);

        Assert.True(result.IsCompleted);
        Assert.Equal("ok", result.Result);
        Assert.Equal(3, calls);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], delays);
    }

    [Fact]
    public async Task WaitForCompletion_StillRunningAfterAllChecks_ReturnsRunning()
    {
        var (result, calls, delays) = await WaitAsync(s_running);

        Assert.True(result.Success);
        Assert.False(result.IsCompleted);
        Assert.Equal(GetInventoryStatusCommand.s_pollDelays.Length + 1, calls);
        Assert.Equal(GetInventoryStatusCommand.MaxWaitSeconds, (int)delays.Sum(d => d.TotalSeconds));
    }

    [Fact]
    public async Task WaitForCompletion_RetriesTransientError()
    {
        var (result, calls, _) = await WaitAsync(s_running, new(503, "{}", "busy", null), s_succeeded);

        Assert.True(result.IsCompleted);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task WaitForCompletion_NotFound_ReturnsImmediately()
    {
        var (result, calls, delays) = await WaitAsync(new DiscoveryServiceApi.DsResponse(404, "{}", "x", null));

        Assert.False(result.Success);
        Assert.Equal(1, calls);
        Assert.Empty(delays);
    }

    private const string ReadSas = "https://acct.blob.core.windows.net/c/inv/output.csv?sv=2022-11-02&sp=r&sr=b&sig=abc%3D";

    [Fact]
    public void ExportUrl_IsBuiltFromWorkspaceAndSession() =>
        Assert.Equal(
            "https://ds/mcprestapi/workspaces/w1/sessions/s1/export?api-version=2026-11-11-preview&artifacts=internal",
            DiscoveryServiceApi.WorkspaceExportUrl("https://ds", "w1", "s1", "internal"));

    [Fact]
    public void BuildDownloadCommand_QuotesSas()
    {
        Assert.Equal(
            $"azcopy copy \"{ReadSas}\" \"<path to save the file>\" --from-to=BlobLocal",
            ExportInventoryCommand.BuildDownloadCommand(ReadSas));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a url")]
    [InlineData("ftp://acct/x")]
    [InlineData("https://acct/x?sig=\"bad")]
    public void BuildDownloadCommand_RejectsInvalidUrl(string? url) =>
        Assert.Null(ExportInventoryCommand.BuildDownloadCommand(url));

    [Theory]
    [InlineData("uri")]
    [InlineData("Uri")]
    public void ParseExport_Success_ReturnsLinkAndCommand(string propertyName)
    {
        var r = ExportInventoryCommand.Parse("s1", "refined", new(200, $"{{\"{propertyName}\":\"{ReadSas}\"}}", null, null));

        Assert.True(r.Success);
        Assert.Equal(ReadSas, r.DownloadUrl);
        Assert.Equal(ExportInventoryCommand.BuildDownloadCommand(ReadSas), r.DownloadCommand);
        Assert.Contains("clickable Markdown link", r.Instructions);
    }

    [Fact]
    public void ParseExport_MissingUri_Fails()
    {
        var r = ExportInventoryCommand.Parse("s1", "refined", new(200, "{}", null, null));

        Assert.False(r.Success);
        Assert.Null(r.DownloadUrl);
    }

    [Fact]
    public void ParseExport_NotReady_TellsUserToCheckStatus()
    {
        var r = ExportInventoryCommand.Parse("s1", "refined", new(400, "{\"error\":{\"code\":\"InvalidParameter\"}}", "bad", null));

        Assert.False(r.Success);
        Assert.Equal(400, r.HttpStatus);
        Assert.Contains("refined inventory file is not available yet", r.Instructions);
    }

    [Fact]
    public void ParseExport_NotFound_Fails()
    {
        var r = ExportInventoryCommand.Parse("s1", "refined", new(404, "{}", "x", null));

        Assert.False(r.Success);
        Assert.Equal(404, r.HttpStatus);
        Assert.Contains("No inventory was found", r.Error);
    }

    [Theory]
    [InlineData(null, "refined", "external")]
    [InlineData("", "refined", "external")]
    [InlineData("Refined", "refined", "external")]
    [InlineData(" OFFLINE ", "offline", "internal")]
    public void NormalizeOutput_MapsToArtifacts(string? input, string expectedOutput, string expectedArtifacts)
    {
        string? output = ExportInventoryCommand.NormalizeOutput(input);

        Assert.Equal(expectedOutput, output);
        Assert.Equal(expectedArtifacts, DiscoveryServiceApi.ToArtifacts(output!));
    }

    [Theory]
    [InlineData("internal")]
    [InlineData("external")]
    [InlineData("zip")]
    public void NormalizeOutput_RejectsUnknownValue(string input) =>
        Assert.Null(ExportInventoryCommand.NormalizeOutput(input));

    [Fact]
    public void ParseExport_Offline_NamesOfflinePackage()
    {
        var r = ExportInventoryCommand.Parse("s1", "offline", new(200, $"{{\"uri\":\"{ReadSas}\"}}", null, null));

        Assert.True(r.Success);
        Assert.Equal("offline", r.Output);
        Assert.Contains("offline zip package is ready", r.Instructions);
    }

    [Fact]
    public void ReadActiveSessionIds_ReturnsOnlyActiveSessionsOfSkill()
    {
        const string json = """
            {"value":[
              {"id":"inv-a","skillType":"Discovery","sessionState":"InvocationSucceeded"},
              {"id":"inv-b","skillType":"Discovery","sessionState":"Archived"},
              {"id":"bc-c","skillType":"Unknown","sessionState":"InvocationSucceeded"},
              {"id":"inv-d","skillType":"discovery","sessionState":"Invoking"}
            ]}
            """;

        Assert.Equal(["inv-a", "inv-d"], Azure.Mcp.Tools.AzureMigrate.Commands.Session.ArchiveSessionCommand.ReadActiveSessionIds(json, "Discovery"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("{\"value\":{}}")]
    public void ReadActiveSessionIds_InvalidBody_ReturnsEmpty(string? json) =>
        Assert.Empty(Azure.Mcp.Tools.AzureMigrate.Commands.Session.ArchiveSessionCommand.ReadActiveSessionIds(json, "Discovery"));

    [Fact]
    public void ArchiveSession_BuildResult_BusinessCaseFails_ReportsPartialClose()
    {
        var r = Azure.Mcp.Tools.AzureMigrate.Commands.Session.ArchiveSessionCommand.BuildResult(
            new(true, true, null), new(false, true, "timeout"));

        Assert.False(r.Success);
        Assert.True(r.InventoryArchived);
        Assert.False(r.BusinessCaseArchived);
        Assert.Equal("Business case: timeout", r.Error);
        Assert.Contains("inventory was closed, but your business case could not be closed", r.Instructions);
    }

    [Fact]
    public void ArchiveSession_BuildResult_BothClosed_Succeeds()
    {
        var r = Azure.Mcp.Tools.AzureMigrate.Commands.Session.ArchiveSessionCommand.BuildResult(
            new(true, true, null), new(true, false, null));

        Assert.True(r.Success);
        Assert.Contains("Previous session closed", r.Instructions);
    }
}