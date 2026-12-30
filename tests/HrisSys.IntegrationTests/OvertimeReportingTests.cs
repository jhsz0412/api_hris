using System.Text.Json;
using Overtime.Application;
using Overtime.Domain;

namespace HrisSys.IntegrationTests;

public sealed class OvertimeReportingTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid E1 = Guid.NewGuid();
    private static readonly Guid E2 = Guid.NewGuid();
    private static readonly Guid D1 = Guid.NewGuid();
    private static readonly Guid D2 = Guid.NewGuid();
    private static readonly Guid D3 = Guid.NewGuid();
    private static readonly TimeSpan Manila = TimeSpan.FromHours(8);

    [Fact]
    public async Task OverviewAggregatesScopedSegmentsCountersAndFilters()
    {
        var data = BuildData();
        var store = new FakeStore(data);
        var directory = new FakeDirectory([new(E1, "E-01", "Alice"), new(E2, "E-02", "Bob")],
            new Dictionary<Guid, string> { [D1] = "Operations", [D2] = "Sales" });
        var access = new FakeAccess(new(Company, Guid.NewGuid(), null), OvertimePermissions.OverviewRead);
        var clock = new FixedClock(new DateTimeOffset(2027, 2, 11, 0, 0, 0, TimeSpan.Zero));
        var service = new OvertimeReportingService(access, directory, store, clock);

        var overview = await service.OverviewAsync(new(2027, 1, 31), new(2027, 2, 10), null, null, null, default);

        Assert.Equal(new DateOnly(2027, 1, 31), overview.From);
        Assert.Equal(new DateOnly(2027, 2, 10), overview.To);
        Assert.Equal(265, overview.Total.RequestedMinutes);
        Assert.Equal(105, overview.Total.ApprovedMinutes);
        Assert.Equal(130, overview.Total.VerifiedMinutes);
        Assert.Equal(new OvertimeOverviewCounters(1, 0, 1, 1, 1, 1, 1, 1, 2), overview.Counts);

        var january = Assert.Single(overview.Periods, x => x.Key == "2027-01");
        Assert.Equal((30L, 0L, 30L), (january.RequestedMinutes, january.ApprovedMinutes, january.VerifiedMinutes));
        var february = Assert.Single(overview.Periods, x => x.Key == "2027-02");
        Assert.Equal((235L, 105L, 100L), (february.RequestedMinutes, february.ApprovedMinutes, february.VerifiedMinutes));

        var working = Assert.Single(overview.Classifications, x => x.Key == ((int)OvertimeWorkClass.WorkingDay).ToString());
        Assert.Equal("Working day", working.Label);
        Assert.Equal((195L, 105L, 110L), (working.RequestedMinutes, working.ApprovedMinutes, working.VerifiedMinutes));
        var rest = Assert.Single(overview.Classifications, x => x.Key == ((int)OvertimeWorkClass.RestDay).ToString());
        Assert.Equal((70L, 0L, 0L), (rest.RequestedMinutes, rest.ApprovedMinutes, rest.VerifiedMinutes));
        var holiday = Assert.Single(overview.Classifications, x => x.Key == ((int)OvertimeWorkClass.Holiday).ToString());
        Assert.Equal((0L, 0L, 20L), (holiday.RequestedMinutes, holiday.ApprovedMinutes, holiday.VerifiedMinutes));

        var operations = Assert.Single(overview.Departments, x => x.Key == D1.ToString());
        Assert.Equal("Operations", operations.Label);
        Assert.Equal((265L, 105L, 80L), (operations.RequestedMinutes, operations.ApprovedMinutes, operations.VerifiedMinutes));
        var sales = Assert.Single(overview.Departments, x => x.Key == D2.ToString());
        Assert.Equal((0L, 0L, 30L), (sales.RequestedMinutes, sales.ApprovedMinutes, sales.VerifiedMinutes));
        var historical = Assert.Single(overview.Departments, x => x.Key == D3.ToString());
        Assert.Equal("Historical department", historical.Label);
        Assert.Equal((0L, 0L, 20L), (historical.RequestedMinutes, historical.ApprovedMinutes, historical.VerifiedMinutes));

        var alice = Assert.Single(overview.Employments, x => x.Key == E1.ToString());
        Assert.Equal("Alice", alice.Label);
        Assert.Equal((265L, 105L, 100L), (alice.RequestedMinutes, alice.ApprovedMinutes, alice.VerifiedMinutes));
        var bob = Assert.Single(overview.Employments, x => x.Key == E2.ToString());
        Assert.Equal((0L, 0L, 30L), (bob.RequestedMinutes, bob.ApprovedMinutes, bob.VerifiedMinutes));

        Assert.Equal(new[] { "Historical department", "Operations", "Sales" },
            overview.DepartmentOptions.Select(x => x.Name).ToArray());
        Assert.Equal(new[] { "Alice", "Bob" }, overview.EmployeeOptions.Select(x => x.Name).ToArray());
        Assert.Equal(new[] { OvertimePermissions.OverviewRead }, access.RequestedPermissions);

        var byDepartment = await service.OverviewAsync(new(2027, 1, 31), new(2027, 2, 10), null, D1, null, default);
        Assert.Equal((265L, 105L, 80L), (byDepartment.Total.RequestedMinutes, byDepartment.Total.ApprovedMinutes,
            byDepartment.Total.VerifiedMinutes));
        Assert.Equal(D1.ToString(), Assert.Single(byDepartment.Departments).Key);

        var byEmployee = await service.OverviewAsync(new(2027, 1, 31), new(2027, 2, 10), E2, null, null, default);
        Assert.Equal((0L, 0L, 30L), (byEmployee.Total.RequestedMinutes, byEmployee.Total.ApprovedMinutes,
            byEmployee.Total.VerifiedMinutes));
        Assert.Equal(1, byEmployee.Counts.CtoCredits);
        Assert.Equal(0, byEmployee.Counts.OutstandingCompensation);

        var byClassification = await service.OverviewAsync(new(2027, 1, 31), new(2027, 2, 10), null, null,
            OvertimeWorkClass.RestDay, default);
        Assert.Equal((70L, 0L, 0L), (byClassification.Total.RequestedMinutes, byClassification.Total.ApprovedMinutes,
            byClassification.Total.VerifiedMinutes));

        var defaulted = await service.OverviewAsync(null, null, null, null, null, default);
        Assert.Equal(new DateOnly(2027, 2, 11), defaulted.To);
        Assert.Equal(new DateOnly(2027, 1, 13), defaulted.From);

        await Assert.ThrowsAsync<ArgumentException>(() => service.OverviewAsync(new(2027, 2, 10), new(2027, 1, 31),
            null, null, null, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.OverviewAsync(new(2027, 1, 1), new(2028, 1, 3),
            null, null, null, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.OverviewAsync(new(2027, 1, 31), new(2027, 2, 10),
            null, null, (OvertimeWorkClass)99, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.EmployeeHistoryAsync(E1, default));
    }

    [Fact]
    public async Task EmployeeHistoryUsesVisibleEmploymentAndCurrentCompensation()
    {
        var data = BuildData();
        var store = new FakeStore(data);
        var directory = new FakeDirectory([new(E1, "E-01", "Alice"), new(E2, "E-02", "Bob")],
            new Dictionary<Guid, string> { [D1] = "Operations", [D2] = "Sales" });
        var access = new FakeAccess(new(Company, Guid.NewGuid(), null), OvertimePermissions.HistoryRead);
        var service = new OvertimeReportingService(access, directory, store,
            new FixedClock(new DateTimeOffset(2027, 2, 11, 0, 0, 0, TimeSpan.Zero)));

        var history = await service.EmployeeHistoryAsync(E1, default);

        Assert.Equal(new OvertimeOverviewCounters(1, 0, 1, 1, 1, 0, 1, 1, 2), history.Open);
        Assert.Equal(new[] { new DateOnly(2027, 2, 4), new DateOnly(2027, 2, 2), new DateOnly(2027, 1, 31) },
            history.Requests.Select(x => x.WorkDate).ToArray());
        Assert.Equal(new[] { new DateOnly(2027, 2, 6), new DateOnly(2027, 2, 2), new DateOnly(2027, 1, 31) },
            history.ActualWork.Select(x => x.WorkDate).ToArray());
        var payroll = Assert.Single(history.ActualWork, x => x.VerificationId == data.Verifications[0].RecordId);
        Assert.Equal(80, payroll.VerifiedMinutes);
        var credit = Assert.Single(payroll.Compensation);
        Assert.Equal(OvertimeCompensationKind.Payroll, credit.Kind);
        Assert.Equal(OvertimeCompensationStatus.Pending, credit.Status);
        var reconciliation = Assert.Single(history.ActualWork, x => x.VerificationId == data.Verifications[3].RecordId);
        Assert.Equal(OvertimeCompensationStatus.RequiresReconciliation, Assert.Single(reconciliation.Compensation).Status);
        Assert.Equal(new[] { OvertimePermissions.HistoryRead }, access.RequestedPermissions);

        directory.Visible = [new(E1, "E-01", "Alice")];
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.EmployeeHistoryAsync(E2, default));
    }

    [Fact]
    public async Task VerificationQueueValidatesAndAppliesEmployeeAndViewFilters()
    {
        var data = BuildData();
        var store = new FakeStore(data);
        var directory = new FakeDirectory([new(E1, "E-01", "Alice"), new(E2, "E-02", "Bob")], new Dictionary<Guid, string>());
        var access = new FakeAccess(new(Company, Guid.NewGuid(), null), OvertimePermissions.VerificationRead);
        var service = new OvertimeVerificationService(access, store, directory, new EmptyAttendance(),
            new OvertimeFilingValidator(store, directory, TimeProvider.System),
            new FixedClock(new DateTimeOffset(2027, 2, 11, 0, 0, 0, TimeSpan.Zero)));

        var review = await service.QueueAsync(null, null, 0, default, E1, " Review ");
        Assert.Equal(new[] { data.Verifications[1].RecordId }, review.Select(x => x.Id).ToArray());
        Assert.Equal(new[] { E1 }, store.LastLatestEmployees);
        Assert.Equal(OvertimeVerificationOutcome.RequiresReview, store.LastOutcome);
        Assert.Null(store.LastDisposition);

        var payroll = await service.QueueAsync(null, null, 0, default, null, "payroll");
        Assert.Equal(new[] { data.Verifications[0].RecordId }, payroll.Select(x => x.Id).ToArray());
        Assert.Null(store.LastOutcome);
        Assert.Equal(OvertimeCompensationStatus.Pending, store.LastDisposition);

        var reconciliation = await service.QueueAsync(null, null, 0, default, null, "reconciliation");
        Assert.Equal(new[] { data.Verifications[3].RecordId }, reconciliation.Select(x => x.Id).ToArray());
        Assert.Equal(OvertimeCompensationStatus.RequiresReconciliation, store.LastDisposition);

        store.Awaiting = [data.Requests[3]];
        var callsBeforePending = store.LatestCalls;
        var pending = await service.QueueAsync(null, null, 0, default, E1, "pending");
        Assert.Equal(new[] { data.Requests[3].Id }, pending.Select(x => x.Id).ToArray());
        Assert.Equal(new[] { E1 }, store.LastAwaitingEmployees);
        Assert.Equal(callsBeforePending, store.LatestCalls);

        var all = await service.QueueAsync(null, null, 0, default, null, "  ");
        Assert.Null(store.LastOutcome);
        Assert.Null(store.LastDisposition);
        Assert.Equal(callsBeforePending + 1, store.LatestCalls);
        Assert.Equal(new[] { E1, E2 }, store.LastLatestEmployees);

        await Assert.ThrowsAsync<ArgumentException>(() => service.QueueAsync(null, null, 0, default, null, "unknown"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.QueueAsync(null, null, -1, default));
        Assert.Equal(new[] { OvertimePermissions.VerificationRead, OvertimePermissions.VerificationRead,
            OvertimePermissions.VerificationRead, OvertimePermissions.VerificationRead },
            access.RequestedPermissions.Take(4).ToArray());
    }

    [Fact]
    public async Task RequestListAppliesVisibleEmployeeFilterAndValidation()
    {
        var data = BuildData();
        var store = new FakeStore(data);
        var directory = new FakeDirectory([new(E1, "E-01", "Alice"), new(E2, "E-02", "Bob")], new Dictionary<Guid, string>());
        var access = new FakeAccess(new(Company, Guid.NewGuid(), null), OvertimePermissions.RequestsRead);
        var service = new OvertimeRequestService(access, directory, store,
            new OvertimeFilingValidator(store, directory, TimeProvider.System), TimeProvider.System,
            new MyOvertimeActivity(access, store, directory));

        var filtered = await service.ListAsync(null, null, null, 0, default, employee: E2);
        Assert.Equal(new[] { E2 }, store.LastRequestEmployees);
        Assert.Equal(new[] { data.Requests[2].Id }, filtered.Select(x => x.Id).ToArray());
        var unknown = await service.ListAsync(null, null, null, 0, default, employee: Guid.NewGuid());
        Assert.Empty(unknown);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListAsync(null, null, null, -1, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListAsync(null, null, (OvertimeRequestState)99, 0, default));
    }

    private static Dataset BuildData()
    {
        var e1 = new OvertimeEmployment(E1, "E-01", "Alice", D1, Guid.Empty, Guid.Empty, Guid.Empty, true, Guid.NewGuid());
        var e2 = new OvertimeEmployment(E2, "E-02", "Bob", D2, Guid.Empty, Guid.Empty, Guid.Empty, true, Guid.NewGuid());
        var historical = e1 with { DepartmentId = D3 };

        var requestA = Request(Company, E1, new DateOnly(2027, 1, 31), OvertimeRequestState.Submitted, e1,
        [
            Segment(new DateOnly(2027, 1, 31), 23, 30, 0, 0, OvertimeWorkClass.WorkingDay),
            Segment(new DateOnly(2027, 2, 1), 0, 0, 1, 10, OvertimeWorkClass.RestDay),
        ], 100, exceptions: ["Policy exception"]);
        var requestB = Request(Company, E1, new DateOnly(2027, 2, 2), OvertimeRequestState.Approved, e1,
        [
            Segment(new DateOnly(2027, 2, 2), 10, 0, 12, 0, OvertimeWorkClass.WorkingDay),
        ], 120, partialMinutes: 60);
        var requestC = Request(Company, E2, new DateOnly(2027, 2, 3), OvertimeRequestState.Draft, e2,
        [
            Segment(new DateOnly(2027, 2, 3), 9, 0, 10, 0, OvertimeWorkClass.WorkingDay),
        ], 60);
        var requestD = Request(Company, E1, new DateOnly(2027, 2, 4), OvertimeRequestState.Approved, e1,
        [
            Segment(new DateOnly(2027, 2, 4), 9, 0, 9, 45, OvertimeWorkClass.WorkingDay),
        ], 45);

        var v1 = Verification(Company, E1, requestA.Id, new DateOnly(2027, 1, 31), e1, OvertimeVerificationOutcome.Verified, 80,
        [
            Segment(new DateOnly(2027, 1, 31), 23, 30, 0, 0, OvertimeWorkClass.WorkingDay),
            Segment(new DateOnly(2027, 2, 1), 0, 0, 0, 50, OvertimeWorkClass.WorkingDay),
        ]);
        var v2 = Verification(Company, E1, requestB.Id, new DateOnly(2027, 2, 2), e1, OvertimeVerificationOutcome.RequiresReview, 0,
        [
            Segment(new DateOnly(2027, 2, 2), 10, 0, 11, 0, OvertimeWorkClass.WorkingDay),
        ]);
        var v3 = Verification(Company, E2, null, new DateOnly(2027, 2, 5), e2, OvertimeVerificationOutcome.Verified, 30,
        [
            Segment(new DateOnly(2027, 2, 5), 9, 0, 9, 30, OvertimeWorkClass.WorkingDay),
        ]);
        var v4 = Verification(Company, E1, null, new DateOnly(2027, 2, 6), historical, OvertimeVerificationOutcome.Verified, 20,
        [
            Segment(new DateOnly(2027, 2, 6), 9, 0, 9, 20, OvertimeWorkClass.Holiday),
        ]);

        var p1 = Compensation(Company, E1, v1.RecordId, new DateOnly(2027, 1, 31), OvertimeCompensationKind.Payroll,
            OvertimeCompensationStatus.Pending);
        var p2 = Compensation(Company, E2, v3.RecordId, new DateOnly(2027, 2, 5), OvertimeCompensationKind.Cto,
            OvertimeCompensationStatus.Credited);
        var p3 = Compensation(Company, E1, v4.RecordId, new DateOnly(2027, 2, 6), OvertimeCompensationKind.Cto,
            OvertimeCompensationStatus.RequiresReconciliation);

        return new([requestA, requestB, requestC, requestD], [v1, v2, v3, v4], [p1, p2, p3]);
    }

    private static OvertimeSegment Segment(DateOnly date, int startHour, int startMinute, int endHour, int endMinute,
        OvertimeWorkClass classification)
    {
        var start = new DateTimeOffset(date.Year, date.Month, date.Day, startHour, startMinute, 0, Manila);
        var end = new DateTimeOffset(date.Year, date.Month, date.Day, endHour, endMinute, 0, Manila);
        if (end <= start) end = end.AddDays(1);
        return new(date, start, end, (int)(end - start).TotalMinutes, classification, "rev-1");
    }

    private static OvertimeRequest Request(Guid company, Guid employee, DateOnly workDate, OvertimeRequestState state,
        OvertimeEmployment employment, OvertimeSegment[] segments, int requested, string[]? exceptions = null, int? partialMinutes = null)
    {
        var rules = new OvertimeRules { AllowPartialApproval = partialMinutes.HasValue };
        var plan = new OvertimePlan(employment, "Asia/Manila", Guid.NewGuid(), "Policy", rules,
            new(segments[0].Start, segments[^1].End), 0, requested, false, segments,
            segments.GroupBy(x => x.Date).Select(group =>
            {
                var segment = group.First();
                return new OvertimeScheduleDay(segment.Date, true, segment.Classification, Guid.NewGuid(), "rev-1",
                    "Shift", null, null, null, []);
            }).ToArray());
        var record = OvertimeRequest.Create(company, Guid.NewGuid(), employee, Guid.NewGuid());
        record.SaveDraft(workDate, plan, "Reason", null, []);
        if (state == OvertimeRequestState.Draft) return record;
        record.Submit(plan, exceptions ?? [], Guid.NewGuid(), Guid.NewGuid());
        if (state == OvertimeRequestState.Submitted) return record;
        record.AttachApproval(Guid.NewGuid());
        if (state == OvertimeRequestState.UnderApproval) return record;
        if (partialMinutes is int minutes)
        {
            var start = plan.Window.Start;
            record.ProposePartial(new OvertimeWindow(start, start.AddMinutes(minutes)), 0, "Partial approval", Guid.NewGuid());
        }
        record.ApplyApproval(state, record.ApprovalRequestId);
        return record;
    }

    private static OvertimeVerificationRevision Verification(Guid company, Guid employee, Guid? requestId, DateOnly workDate,
        OvertimeEmployment employment, OvertimeVerificationOutcome outcome, int verifiedMinutes, OvertimeSegment[] segments)
    {
        var snapshot = new OvertimeVerificationSnapshot(employment, "Asia/Manila", Guid.NewGuid(), null,
            new OvertimeWindow(segments[0].Start, segments[^1].End), 0, verifiedMinutes, null, segments, [], [], []);
        return new()
        {
            CompanyId = company, RecordId = Guid.NewGuid(), Version = 1, RequestId = requestId, EmployeeId = employee,
            WorkDate = workDate, VerifiedMinutes = verifiedMinutes, Outcome = outcome, SnapshotJson = JsonSerializer.Serialize(snapshot),
            Remarks = "Verified", OperationId = Guid.NewGuid(), OperationFingerprint = "fp", ActorUserId = Guid.NewGuid(),
            RecordedAt = new DateTimeOffset(2027, 2, 11, 0, 0, 0, TimeSpan.Zero),
            StartsAt = segments[0].Start, EndsAt = segments[^1].End,
        };
    }

    private static OvertimeCompensationRevision Compensation(Guid company, Guid employee, Guid verification, DateOnly workDate,
        OvertimeCompensationKind kind, OvertimeCompensationStatus status)
    {
        var snapshot = new OvertimeCompensationSnapshot(company, employee, verification, 1, null, Guid.NewGuid(), workDate,
            60, [], workDate, null, kind == OvertimeCompensationKind.Cto ? 0.10m : null, kind == OvertimeCompensationKind.Cto ? "Auth" : null);
        return new()
        {
            CompanyId = company, Id = Guid.NewGuid(), VerificationId = verification, VerificationVersion = 1, Version = 1,
            EmployeeId = employee, WorkDate = workDate, Kind = kind, Status = status, SnapshotJson = JsonSerializer.Serialize(snapshot),
            Remarks = "Recorded", OperationId = Guid.NewGuid(), Fingerprint = "fp", RecordedAt = new DateTimeOffset(2027, 2, 11, 0, 0, 0, TimeSpan.Zero),
            ExpiresOn = kind == OvertimeCompensationKind.Cto ? workDate.AddDays(30) : null,
        };
    }

    private sealed record Dataset(OvertimeRequest[] Requests, OvertimeVerificationRevision[] Verifications,
        OvertimeCompensationRevision[] Compensation);

    private sealed class FakeAccess(OvertimeActor actor, string permission) : IOvertimeAccess
    {
        public List<string> RequestedPermissions { get; } = [];
        public OvertimeActor Require(string requested, bool write)
        {
            RequestedPermissions.Add(requested);
            if (requested != permission) throw new UnauthorizedAccessException("Permission denied.");
            return actor;
        }
    }

    private sealed class FakeDirectory(OvertimeEmployeeChoice[] visible, Dictionary<Guid, string> departments) : IOvertimeRequestDirectory
    {
        public OvertimeEmployeeChoice[] Visible { get; set; } = visible;
        public Task<OvertimeEmployeeChoice[]> VisibleAsync(OvertimeActor actor, string permission, CancellationToken ct) =>
            Task.FromResult(Visible);
        public Task<OvertimeEmployment> EmploymentAsync(Guid company, Guid employee, DateOnly date, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<string> TimeZoneAsync(Guid company, CancellationToken ct) => Task.FromResult("Asia/Manila");
        public Task<Dictionary<Guid, string>> DepartmentNamesAsync(Guid company, Guid[] ids, CancellationToken ct) =>
            Task.FromResult(ids.Where(departments.ContainsKey).ToDictionary(x => x, x => departments[x]));
        public Task<OvertimeScheduleDay[]> ScheduleAsync(Guid company, Guid employee, DateOnly from, DateOnly to, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<bool> LeaveConflictAsync(Guid company, Guid employee, DateOnly workDate, OvertimeWindow window,
            TimeZoneInfo zone, CancellationToken ct) => throw new NotSupportedException();
        public Task<OvertimeEvidenceChoice[]> EvidenceAsync(OvertimeActor actor, Guid employee, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class FakeStore(Dataset data) : IOvertimeStore
    {
        public OvertimeRequest[] Awaiting { get; set; } = [];
        public Guid[] LastRequestEmployees { get; private set; } = [];
        public Guid[] LastAwaitingEmployees { get; private set; } = [];
        public Guid[] LastLatestEmployees { get; private set; } = [];
        public OvertimeVerificationOutcome? LastOutcome { get; private set; }
        public OvertimeCompensationStatus? LastDisposition { get; private set; }
        public int LatestCalls { get; private set; }

        public Task<OvertimeReportRecords> ReportRecordsAsync(Guid company, Guid[] employees, DateOnly? from, DateOnly? to, CancellationToken ct) =>
            Task.FromResult(new OvertimeReportRecords(
                data.Requests.Where(x => x.CompanyId == company && employees.Contains(x.EmployeeId) &&
                    (from == null || x.WorkDate >= from) && (to == null || x.WorkDate <= to)).ToArray(),
                data.Verifications.Where(x => x.CompanyId == company && employees.Contains(x.EmployeeId) &&
                    (from == null || x.WorkDate >= from) && (to == null || x.WorkDate <= to)).ToArray(),
                data.Compensation.Where(x => x.CompanyId == company && employees.Contains(x.EmployeeId) &&
                    (from == null || x.WorkDate >= from) && (to == null || x.WorkDate <= to)).ToArray()));

        public Task<OvertimeRequest[]> RequestsAsync(Guid company, Guid[] visible, DateOnly? from, DateOnly? to,
            OvertimeRequestState? state, int offset, CancellationToken ct)
        {
            LastRequestEmployees = visible;
            return Task.FromResult(data.Requests.Where(x => x.CompanyId == company && visible.Contains(x.EmployeeId) &&
                (from == null || x.WorkDate >= from) && (to == null || x.WorkDate <= to) && (state == null || x.State == state))
                .OrderByDescending(x => x.WorkDate).Skip(offset).Take(50).ToArray());
        }

        public Task<OvertimeRequest[]> AwaitingVerificationAsync(Guid company, Guid[] employees, DateOnly? from, DateOnly? to,
            int take, CancellationToken ct)
        {
            LastAwaitingEmployees = employees;
            return Task.FromResult(Awaiting.Where(x => x.CompanyId == company && employees.Contains(x.EmployeeId)).Take(take).ToArray());
        }

        public Task<OvertimeVerificationRevision[]> LatestVerificationsAsync(Guid company, Guid[] employees, DateOnly? from,
            DateOnly? to, int take, CancellationToken ct, OvertimeVerificationOutcome? outcome = null,
            OvertimeCompensationStatus? disposition = null)
        {
            LatestCalls++;
            LastLatestEmployees = employees;
            LastOutcome = outcome;
            LastDisposition = disposition;
            return Task.FromResult(data.Verifications.Where(x => x.CompanyId == company && employees.Contains(x.EmployeeId) &&
                    (from == null || x.WorkDate >= from) && (to == null || x.WorkDate <= to) &&
                    (outcome == null || x.Outcome == outcome) &&
                    (disposition == null || data.Compensation.Any(c => c.VerificationId == x.RecordId && c.Status == disposition &&
                        (disposition != OvertimeCompensationStatus.Pending || c.Kind == OvertimeCompensationKind.Payroll))))
                .OrderByDescending(x => x.WorkDate).ThenBy(x => x.RecordId).Take(take).ToArray());
        }

        public Task<OvertimeRequest?> RequestAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
            Task.FromResult(data.Requests.SingleOrDefault(x => x.CompanyId == company && x.Id == id));
        public Task<OvertimeRequest[]> ConflictsAsync(Guid company, Guid employee, Guid? ignore, DateOnly from, DateOnly to, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<OvertimeRequestEvent[]> EventsAsync(Guid company, Guid request, CancellationToken ct) => throw new NotSupportedException();
        public void Add(OvertimeRequest request) => throw new NotSupportedException();
        public void Add(OvertimeRequestEvent entry) => throw new NotSupportedException();
        public Task<OvertimePolicyRevision[]> PoliciesAsync(Guid company, CancellationToken ct) => throw new NotSupportedException();
        public Task<OvertimePolicyRevision?> PolicyAtAsync(Guid company, DateOnly date, CancellationToken ct) => throw new NotSupportedException();
        public Task<T> WriteAsync<T>(Guid company, Func<Task<T>> action, CancellationToken ct) => action();
        public void Add(OvertimePolicyRevision revision) => throw new NotSupportedException();
        public Task<OvertimeVerificationRevision[]> VerificationHistoryAsync(Guid company, Guid id, CancellationToken ct) =>
            Task.FromResult(data.Verifications.Where(x => x.CompanyId == company && x.RecordId == id).ToArray());
        public Task<bool> HasVerifiedOverlapAsync(Guid company, Guid employee, Guid ignore, OvertimeWindow window, CancellationToken ct) =>
            throw new NotSupportedException();
        public void Add(OvertimeVerificationRevision revision) => throw new NotSupportedException();
        public Task<OvertimeCompensationRevision[]> CompensationHistoryAsync(Guid company, Guid verification, CancellationToken ct) =>
            Task.FromResult(data.Compensation.Where(x => x.CompanyId == company && x.VerificationId == verification).ToArray());
        public Task<OvertimeCompensationRevision[]> PendingPayrollAsync(Guid company, Guid[] employees, int offset, CancellationToken ct) =>
            throw new NotSupportedException();
        public void Add(OvertimeCompensationRevision revision) => throw new NotSupportedException();
        public Task<OvertimeCompensationRevision[]> CompensationForVerificationsAsync(Guid company, Guid[] verifications, CancellationToken ct) =>
            Task.FromResult(data.Compensation.Where(x => x.CompanyId == company && verifications.Contains(x.VerificationId)).ToArray());
    }

    private sealed class EmptyAttendance : IOvertimeAttendanceEvidence
    {
        public Task<OvertimePunch[]> ReadAsync(Guid employee, DateOnly from, DateOnly to, CancellationToken ct) =>
            Task.FromResult<OvertimePunch[]>([]);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
