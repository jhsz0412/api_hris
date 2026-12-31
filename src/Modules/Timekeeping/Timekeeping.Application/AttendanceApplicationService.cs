using System.Text.Json;
using Approvals.Application;
using Organization.Application.Interfaces;
using Timekeeping.Domain;

namespace Timekeeping.Application;

public sealed class AttendanceApplicationService(IAttendanceApplicationAccess access, IAttendanceApplicationStore store,
    ITimekeepingOrganizationDirectory scope, IEmployeeReadScopeResolver scopes, ILeaveOrganizationDirectory employments,
    IAttendanceEvidence evidence, IEnumerable<IAttendanceTypeRules> rules, IApprovalConsumerService approvals,
    AttendanceApprovalAttempt attempt, AttendanceApprovalProcessor processor, TimeProvider clock, AttendanceWorkContextService workContext,
    IAttendanceCategoryCatalog categories, IApprovalOrganizationDirectory departments)
{
    public async Task<AttendanceApplicationOptions> OptionsAsync(bool mine, CancellationToken ct)
    {
        var permission = mine ? AttendanceApplicationPermissions.Mine : AttendanceApplicationPermissions.Read;
        var actor = access.Require(permission, false);
        var today = await TodayAsync(actor.CompanyId, ct);
        var ids = await VisibleAsync(actor, permission, mine, ct);
        var roster = await employments.EmploymentsAsync(actor.CompanyId, today, ids, ct);
        var departmentIds = roster.Select(employee => employee.DepartmentId).OfType<Guid>().Distinct().ToArray();
        var choices = mine || departmentIds.Length == 0 ? [] :
            await departments.DepartmentsAsync(actor.CompanyId, departmentIds, ct);
        return new(actor.EmployeeId, today, roster.Where(employee => employee.IsEligible)
            .Select(employee => new AttendanceApplicant(employee.EmployeeId, employee.EmployeeNumber, employee.Name, employee.DepartmentId)).ToArray(),
            rules.Select(rule => rule.Type).ToArray(), rules.ToDictionary(rule => rule.Type, rule => categories.List(actor.CompanyId, rule.Type)),
            choices.Select(department => new AttendanceDepartment(department.Id, department.Name)).ToArray());
    }

    public async Task<AttendanceOverview> OverviewAsync(AttendanceApplicationFilter filter, CancellationToken ct)
    {
        var actor = access.Require(AttendanceApplicationPermissions.Read, false);
        if (filter.From is not { } from || filter.To is not { } to || to < from || to.DayNumber - from.DayNumber >= 31 ||
            (filter.Type is { } type && !Enum.IsDefined(type)))
            throw new ArgumentException("Select a calendar range of 1 to 31 work dates.");
        var ids = await VisibleAsync(actor, AttendanceApplicationPermissions.Read, false, ct);
        return await store.OverviewAsync(actor.CompanyId, ids, filter with { Status = null }, ct);
    }

    public async Task<EmployeeAttendanceHistory> EmployeeHistoryAsync(Guid employee, CancellationToken ct)
    {
        var permission = AttendanceApplicationPermissions.Read;
        var actor = access.Require(permission, false);
        await RequireEmployeeAsync(actor, employee, permission, ct);
        var count = await store.OutstandingAsync(actor.CompanyId, employee, ct);
        var rows = await store.ListAsync(actor.CompanyId, [employee], new(null, null, employee, null, null, null), ct);
        return new(count, rows.Select(Row).ToArray());
    }

    public async Task<AttendanceApplicationRow[]> ListAsync(bool mine, AttendanceApplicationFilter filter, CancellationToken ct)
    {
        var permission = mine ? AttendanceApplicationPermissions.Mine : AttendanceApplicationPermissions.Read;
        var actor = access.Require(permission, false);
        if (filter.Offset < 0 || filter.From > filter.To ||
            (filter.Type is { } type && !Enum.IsDefined(type)) || (filter.Status is { } status && !Enum.IsDefined(status)))
            throw new ArgumentException("Select valid application filters.");
        var ids = await VisibleAsync(actor, permission, mine, ct);
        return (await store.ListAsync(actor.CompanyId, ids, filter, ct)).Select(Row).ToArray();
    }

    public async Task<AttendanceApplicationView> DetailsAsync(Guid id, bool mine, CancellationToken ct)
    {
        var permission = mine ? AttendanceApplicationPermissions.Mine : AttendanceApplicationPermissions.Read;
        var actor = access.Require(permission, false);
        var row = await RequiredAsync(actor, id, permission, mine, false, ct);
        attempt.ReadPermission = permission;
        try
        {
            var progress = row.SubmissionKey.HasValue && row.ApprovalRequestId.HasValue
                ? await approvals.GetStatusAsync(AttendanceApproval.Cycle(row), ct) : null;
            return await DescribeAsync(row, actor, progress, ct);
        }
        finally { attempt.ReadPermission = null; }
    }

    public async Task<AttendanceEvidence[]> EvidenceAsync(Guid? employeeId, CancellationToken ct)
    {
        var actor = access.Require(AttendanceApplicationPermissions.Manage, false);
        var employee = Applicant(actor, employeeId);
        await RequireEmployeeAsync(actor, employee, AttendanceApplicationPermissions.Manage, ct);
        return await evidence.ListAsync(employee, actor.EmployeeId == employee, ct);
    }

    public async Task<AttendanceWorkContext> WorkContextAsync(Guid? employeeId, DateOnly workDate, CancellationToken ct)
    {
        var actor = access.Require(AttendanceApplicationPermissions.Manage, false);
        var employee = Applicant(actor, employeeId);
        await RequireEmployeeAsync(actor, employee, AttendanceApplicationPermissions.Manage, ct);
        return await workContext.EvidenceAsync(actor.CompanyId, employee, workDate, ct);
    }

    public async Task<object> PreviewAsync(AttendanceApplicationInput input, CancellationToken ct)
    {
        var actor = access.Require(AttendanceApplicationPermissions.Manage, false);
        var employee = Applicant(actor, input.EmployeeId);
        await RequireEmployeeAsync(actor, employee, AttendanceApplicationPermissions.Manage, ct);
        var row = new AttendanceApplication { CompanyId = actor.CompanyId, EmployeeId = employee, Type = input.Type };
        row.Edit(null, input.From, input.To, input.Reason, input.Remarks, null, ApplicationDetails(input));
        var snapshot = await Rule(row).PreviewAsync(row, ct);
        if (await store.HasConflictAsync(row, (snapshot as IAttendanceWindowSnapshot)?.Windows ?? [], ct))
            throw new InvalidOperationException("An active attendance application overlaps the requested work.");
        return snapshot;
    }

    public async Task<AttendanceApplicationView> SaveAsync(Guid? id, AttendanceApplicationInput input, CancellationToken ct)
    {
        var actor = access.Require(AttendanceApplicationPermissions.Manage, true);
        var employee = Applicant(actor, input.EmployeeId);
        await RequireEmployeeAsync(actor, employee, AttendanceApplicationPermissions.Manage, ct);
        var today = await TodayAsync(actor.CompanyId, ct);
        var employment = (await employments.EmploymentsAsync(actor.CompanyId, today, [employee], ct)).SingleOrDefault();
        if (employment is not { IsEligible: true }) throw new ArgumentException("Select an eligible company employment.");
        var files = input.Evidence ?? [];
        if (files.Length > 3 || files.Distinct().Count() != files.Length)
            throw new ArgumentException("Select up to three distinct supporting files.");
        var chosen = files.Length == 0 ? [] : (await evidence.ListAsync(employee, employee == actor.EmployeeId, ct))
            .Where(file => files.Contains(new AttendanceEvidenceInput(file.DocumentId, file.VersionId))).ToArray();
        if (files.Length != chosen.Length) throw new ArgumentException("A selected supporting file is unavailable.");
        var details = ApplicationDetails(input);

        var row = await store.WriteAsync(actor.CompanyId, async () =>
        {
            var app = id is Guid key ? await RequiredAsync(actor, key, AttendanceApplicationPermissions.Manage, false, true, ct)
                : new AttendanceApplication { CompanyId = actor.CompanyId, EmployeeId = employee, AuthorUserId = actor.UserId,
                    ApplicationDate = today, Type = input.Type };
            if (app.Type != input.Type || app.EmployeeId != employee)
                throw new ArgumentException("The application type and employment cannot be changed.");
            if (id.HasValue) CheckVersion(app, input.Version);
            app.Edit(employment.DepartmentId, input.From, input.To, input.Reason, input.Remarks,
                chosen.Length == 0 ? null : JsonSerializer.Serialize(chosen), details);
            if (id is null) store.Add(app);
            Record(app, id is null ? "Draft created" : "Draft saved", actor.UserId);
            return app;
        }, ct);
        return await DescribeAsync(row, actor, null, ct);
    }

    public async Task<AttendanceApplicationView> SubmitAsync(Guid id, int version, CancellationToken ct)
    {
        var actor = access.Require(AttendanceApplicationPermissions.Manage, true);
        await store.WriteAsync(actor.CompanyId, async () =>
        {
            var row = await RequiredAsync(actor, id, AttendanceApplicationPermissions.Manage, false, true, ct);
            if (row.Status is AttendanceApplicationStatus.Submitted or AttendanceApplicationStatus.UnderApproval) return false;
            CheckVersion(row, version);
            if (!row.IsEditable) throw new InvalidOperationException("This application is already closed.");
            var snapshot = await Rule(row).PreviewAsync(row, ct);
            if (await store.HasConflictAsync(row, (snapshot as IAttendanceWindowSnapshot)?.Windows ?? [], ct))
                throw new InvalidOperationException("An active attendance application overlaps the requested work.");
            row.Submit(actor.UserId, actor.EmployeeId, JsonSerializer.Serialize(snapshot, AttendanceRuleInput.Json), clock.GetUtcNow().UtcDateTime);
            Record(row, "Submitted", actor.UserId);
            return true;
        }, ct);
        await processor.ProcessAsync(actor.CompanyId, id, ct);
        var current = await RequiredAsync(actor, id, AttendanceApplicationPermissions.Manage, false, false, ct);
        return await DescribeAsync(current, actor, null, ct);
    }

    public async Task CancelAsync(Guid id, AttendanceApplicationAction input, CancellationToken ct)
    {
        var target = input.Target ?? AttendanceApplicationStatus.Withdrawn;
        var permission = target == AttendanceApplicationStatus.Withdrawn
            ? AttendanceApplicationPermissions.Manage : AttendanceApplicationPermissions.Review;
        var actor = access.Require(permission, true);
        var row = await store.WriteAsync(actor.CompanyId, async () =>
        {
            var app = await RequiredAsync(actor, id, permission, false, true, ct);
            if (app.Status == target || app.CancellationTarget == target && pending(app.Status)) return app;
            CheckVersion(app, input.Version);
            if (app.Status == AttendanceApplicationStatus.Approved && target == AttendanceApplicationStatus.Cancelled)
            {
                var reason = input.Reason?.Trim() ?? "";
                if (reason.Length is < 1 or > 500) throw new ArgumentException("Enter a cancellation reason of up to 500 characters.");
                app.CancelApproved();
                store.Add(new AttendanceApplicationEvent(app.CompanyId, app.Id, app.Version, "Approved authorization cancelled",
                    app.Status, clock.GetUtcNow().UtcDateTime, actor.UserId, reason));
                return app;
            }
            app.RequestCancellation(target);
            Record(app, app.Status == target ? target.ToString() : $"{target} requested", actor.UserId);
            return app;
        }, ct);
        if (row.Status == target) return;
        attempt.CancellationPermission = permission;
        try { await approvals.CancelAsync(AttendanceApproval.Cycle(row), ct); }
        finally { attempt.CancellationPermission = null; }

        static bool pending(AttendanceApplicationStatus status) =>
            status is AttendanceApplicationStatus.Submitted or AttendanceApplicationStatus.UnderApproval;
    }

    private async Task<AttendanceApplication> RequiredAsync(TimekeepingActor actor, Guid id, string permission, bool mine,
        bool track, CancellationToken ct)
    {
        var row = await store.FindAsync(actor.CompanyId, id, track, ct);
        if (row is null || !(await VisibleAsync(actor, permission, mine, ct)).Contains(row.EmployeeId))
            throw new KeyNotFoundException("Attendance application not found.");
        return row;
    }

    private async Task RequireEmployeeAsync(TimekeepingActor actor, Guid employee, string permission, CancellationToken ct)
    {
        if (!(await VisibleAsync(actor, permission, false, ct)).Contains(employee))
            throw new KeyNotFoundException("Employment not found in your company scope.");
    }

    private Task<Guid[]> VisibleAsync(TimekeepingActor actor, string permission, bool mine, CancellationToken ct) =>
        mine ? Task.FromResult(actor.EmployeeId is Guid employee ? new[] { employee } : []) :
            scope.VisibleEmployeeIdsAsync(actor.CompanyId, scopes.Resolve(permission), ct);

    private async Task<DateOnly> TodayAsync(Guid company, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await scope.TimeZoneAsync(company, ct));
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }

    private static Guid Applicant(TimekeepingActor actor, Guid? requested) =>
        requested ?? actor.EmployeeId ?? throw new ArgumentException("Select a company employment.");

    private static void CheckVersion(AttendanceApplication row, int? supplied)
    {
        if (row.Version != supplied) throw new InvalidOperationException("The application changed. Reload and retry.");
    }

    private void Record(AttendanceApplication app, string action, Guid actor) =>
        store.Add(new AttendanceApplicationEvent(app.CompanyId, app.Id, app.Version, action, app.Status, clock.GetUtcNow().UtcDateTime, actor));

    private static AttendanceApplicationRow Row(AttendanceApplication app) => new(app.Id, app.Number, app.EmployeeId,
        app.DepartmentId, app.ApplicationDate, app.Type, app.From, app.To, app.Status.ToString());

    private async Task<AttendanceApplicationView> DescribeAsync(AttendanceApplication row, TimekeepingActor actor,
        ApprovalConsumerStatus? progress, CancellationToken ct)
    {
        AttendanceEvidence[] files = [];
        if (row.EvidenceJson is not null)
        {
            var attached = JsonSerializer.Deserialize<AttendanceEvidence[]>(row.EvidenceJson) ?? [];
            var allowed = (await evidence.ListAsync(row.EmployeeId, actor.EmployeeId == row.EmployeeId, ct))
                .Select(file => (file.DocumentId, file.VersionId)).ToHashSet();
            files = attached.Where(file => allowed.Contains((file.DocumentId, file.VersionId))).ToArray();
        }
        return new(Row(row), row.Reason, row.Remarks, row.Version, files,
            Json(row.DetailsJson), Json(row.SubmittedSnapshotJson), row.RoutingError, await store.HistoryAsync(row.CompanyId, row.Id, ct), progress);
    }

    private static JsonElement? Json(string? json) => json is null ? null : JsonSerializer.Deserialize<JsonElement>(json);

    private IAttendanceTypeRules Rule(AttendanceApplication row) => rules.SingleOrDefault(item => item.Type == row.Type)
        ?? throw new InvalidOperationException("Filing for this type is unavailable.");

    private static string? ApplicationDetails(AttendanceApplicationInput input)
    {
        var details = input.Details?.GetRawText();
        if (details is { Length: > 24000 }) throw new ArgumentException("Application details exceed the supported size.");
        return details;
    }
}
