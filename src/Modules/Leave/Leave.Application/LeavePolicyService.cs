using Leave.Domain;
using Organization.Application.Interfaces;

namespace Leave.Application;

public sealed class LeavePolicyService(ILeaveAccess access, ILeavePolicyRepository repository,
    ILeaveOrganizationDirectory organization, ILeaveCalendarProvider calendars)
{
    public async Task<LeaveTypeResponse[]> ListAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.PoliciesRead, write: false);
        var types = await repository.ListTypesAsync(actor.CompanyId, ct);
        return types.Select(type => ToResponse(type, EligibilityRows(type))).ToArray();
    }

    public async Task<LeaveTypeResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.PoliciesRead, write: false);
        var type = await repository.GetTypeAsync(actor.CompanyId, id, track: false, ct)
            ?? throw new KeyNotFoundException("Leave type not found.");
        return ToResponse(type, EligibilityRows(type));
    }

    public async Task<LeavePolicyOptions> OptionsAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.PoliciesRead, write: false);
        var clock = await calendars.GetClockAsync(actor.CompanyId, ct);
        var employmentTypes = await organization.EmploymentTypesAsync(actor.CompanyId, ct);
        return new(employmentTypes.Select(x => new LeaveEmploymentTypeOption(x.Id, x.Code, x.Name, x.IsActive)).ToArray(),
            clock.LocalToday, clock.TimeZoneId, await organization.JobClassificationsAsync(actor.CompanyId, ct));
    }

    public async Task<LeaveTypeResponse> SaveAsync(Guid? id, LeaveTypeInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.PoliciesManage, write: true);
        ArgumentNullException.ThrowIfNull(input);
        var overrides = (input.Eligibility ?? []).ToArray();
        var desired = new Dictionary<Guid, bool>();
        foreach (var overrideRow in overrides)
        {
            if (!desired.TryAdd(overrideRow.EmploymentTypeId, overrideRow.IsEligible))
                throw new ArgumentException("Each employment type can appear only once in eligibility overrides.");
        }
        var employmentTypes = await organization.EmploymentTypesAsync(actor.CompanyId, ct);
        var validEmploymentTypes = employmentTypes.Select(x => x.Id).ToHashSet();
        if (desired.Keys.Any(employmentTypeId => !validEmploymentTypes.Contains(employmentTypeId)))
            throw new ArgumentException("One or more selected employment types do not belong to the selected company.");

        var saved = await repository.WriteAsync(actor.CompanyId, LeaveWriteResources.Policies, async () =>
        {
            LeaveType? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetTypeAsync(actor.CompanyId, key, track: true, ct)
                    ?? throw new KeyNotFoundException("Leave type not found.");
                CheckVersion(existing.RowVersion, input.RowVersion);
            }

            var type = existing ?? new LeaveType { CompanyId = actor.CompanyId };
            type.Code = input.Code;
            type.Name = input.Name;
            type.Description = input.Description;
            type.IsPaid = input.IsPaid;
            type.RequiresBalance = input.RequiresBalance;
            type.RequiresAttachment = input.RequiresAttachment;
            type.MinimumNoticeDays = input.MinimumNoticeDays;
            type.MaximumDaysPerRequest = input.MaximumDaysPerRequest;
            type.DefaultEligible = input.DefaultEligible ?? throw new ArgumentException("Select a default leave eligibility rule.");
            type.IsActive = input.IsActive;
            if (input.Settings is { } settings)
            {
                if (!string.IsNullOrWhiteSpace(settings.JobClassification) &&
                    !string.Equals(settings.JobClassification.Trim(), type.JobClassification, StringComparison.OrdinalIgnoreCase) &&
                    !(await organization.JobClassificationsAsync(actor.CompanyId, ct))
                        .Contains(settings.JobClassification.Trim(), StringComparer.OrdinalIgnoreCase))
                    throw new ArgumentException("Select a job classification in the selected company.");
                type.Configure(settings);
            }
            type.Validate();
            type.ValidateSettings();

            if (await repository.CodeExistsAsync(actor.CompanyId, type.NormalizedCode, id, ct))
                throw new InvalidOperationException("A leave type with this code already exists.");

            if (existing is null)
            {
                repository.AddType(type);
            }
            else
            {
                foreach (var removed in existing.EmploymentTypeEligibilities
                    .Where(row => !desired.ContainsKey(row.EmploymentTypeId)).ToArray())
                {
                    repository.RemoveEligibility(removed);
                    existing.EmploymentTypeEligibilities.Remove(removed);
                }
            }

            foreach (var (employmentTypeId, isEligible) in desired)
            {
                var row = existing?.EmploymentTypeEligibilities
                    .FirstOrDefault(item => item.EmploymentTypeId == employmentTypeId);
                if (row is null)
                {
                    var created = new LeaveTypeEligibility
                    {
                        CompanyId = actor.CompanyId,
                        LeaveTypeId = type.Id,
                        EmploymentTypeId = employmentTypeId,
                        IsEligible = isEligible
                    };
                    repository.AddEligibility(created);
                }
                else
                {
                    row.IsEligible = isEligible;
                }
            }

            return type;
        }, ct);

        return ToResponse(saved, desired.Select(pair => new LeaveTypeEligibilityResponse(pair.Key, pair.Value)).ToArray());
    }

    public async Task<LeaveTypeResponse> SetStatusAsync(Guid id, LeaveTypeStatusInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.PoliciesManage, write: true);
        ArgumentNullException.ThrowIfNull(input);
        var active = input.IsActive ?? throw new ArgumentException("An active status is required.");
        var saved = await repository.WriteAsync(actor.CompanyId, LeaveWriteResources.Policies, async () =>
        {
            var type = await repository.GetTypeAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Leave type not found.");
            CheckVersion(type.RowVersion, input.RowVersion);
            type.IsActive = active;
            return type;
        }, ct);
        return ToResponse(saved, EligibilityRows(saved));
    }

    public async Task<LeavePreviewResult> PreviewAsync(Guid id, LeavePreviewInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var actor = access.RequireCompany(LeavePermissions.PoliciesRead, write: false);
        var type = await repository.GetTypeAsync(actor.CompanyId, id, track: false, ct)
            ?? throw new KeyNotFoundException("Leave type not found.");
        var calendar = await calendars.GetCalendarAsync(actor.CompanyId, ct);

        bool? eligible = null;
        if (input.EmploymentTypeId is Guid employmentTypeId)
        {
            var employmentTypes = await organization.EmploymentTypesAsync(actor.CompanyId, ct);
            if (employmentTypes.All(x => x.Id != employmentTypeId))
                throw new ArgumentException("The selected employment type does not belong to the selected company.");
            eligible = type.IsEligibleFor(employmentTypeId);
            if (!eligible.Value)
                throw new ArgumentException("This leave type is not available for the selected employment type.");
        }

        LeaveCalculator.ValidateNotice(type, input.StartDate, calendar);
        var calculation = LeaveCalculator.Calculate(calendar, input.StartDate, input.EndDate, input.Days,
            type.MaximumDaysPerRequest, type);
        var workingDaysInRange = 0;
        for (var day = input.StartDate.DayNumber; day <= input.EndDate.DayNumber; day++)
            if (calendar.IsWorkingDay(DateOnly.FromDayNumber(day))) workingDaysInRange++;
        return new(type.Id, calculation.StartDate, calculation.EndDate, calculation.TotalDays, calculation.Days,
            calendar.TimeZoneId, calendar.LocalToday, calendar.LocalToday.AddDays(type.MinimumNoticeDays),
            type.MinimumNoticeDays, type.MaximumDaysPerRequest, workingDaysInRange,
            calendar.HolidaysIn(input.StartDate, input.EndDate), input.EmploymentTypeId, eligible);
    }

    private static LeaveTypeEligibilityResponse[] EligibilityRows(LeaveType type) =>
        type.EmploymentTypeEligibilities.OrderBy(x => x.EmploymentTypeId)
            .Select(x => new LeaveTypeEligibilityResponse(x.EmploymentTypeId, x.IsEligible)).ToArray();

    private static LeaveTypeResponse ToResponse(LeaveType type, LeaveTypeEligibilityResponse[] eligibility) =>
        new(type.Id, type.Code, type.Name, type.Description, type.IsPaid, type.RequiresBalance,
            type.RequiresAttachment, type.MinimumNoticeDays, type.MaximumDaysPerRequest, type.DefaultEligible,
            type.IsActive, eligibility, type.CreatedAtUtc, type.UpdatedAtUtc, type.RowVersion, type.Settings());

    internal static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null) throw new ArgumentException("The row version is required.");
        if (!current.SequenceEqual(supplied))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}
