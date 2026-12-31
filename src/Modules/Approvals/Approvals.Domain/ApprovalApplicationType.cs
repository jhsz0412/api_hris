namespace Approvals.Domain;

public sealed class ApprovalApplicationType
{
    public const string PerformanceEvaluation = "PERFORMANCE_EVALUATION";
    public const string BenefitRequest = "BENEFIT_REQUEST";
    public const string Overtime = "OVERTIME";
    private ApprovalApplicationType() { }

    public Guid Id { get; private init; }
    public string Code { get; private init; } = null!;
    public string Name { get; private init; } = null!;
    public string OwningModule { get; private init; } = null!;
    public bool IsEnabled { get; private init; }

    // A registered type may be configured before its submission integration ships.
    public bool IsConsumerAvailable { get; private init; }

    public static IReadOnlyList<ApprovalApplicationType> Registered { get; } = Array.AsReadOnly(new[]
    {
        Register("a6300077-3285-49aa-a524-1d7c34273201", Overtime, "Overtime", "Overtime"),
        Register("a6300077-3285-49aa-a524-1d7c34273202", "LEAVE", "Leave", "Leave"),
        Register("a6300077-3285-49aa-a524-1d7c34273203", "OFFICIAL_BUSINESS", "Official Business", "OfficialBusiness"),
        Register("a6300077-3285-49aa-a524-1d7c34273204", "CHANGE_SCHEDULE", "Change Schedule", "Scheduling"),
        Register("a6300077-3285-49aa-a524-1d7c34273205", "EMPLOYMENT_CONTRACT", "Employment Contract", "PersonnelManagement"),
        Register("a6300077-3285-49aa-a524-1d7c34273206", "EMPLOYEE_MOVEMENT", "Employee Movement", "PersonnelManagement"),
        Register("a6300077-3285-49aa-a524-1d7c34273207", "NOTICE_TO_EXPLAIN", "Notice to Explain", "EmployeeRelations"),
        Register("a6300077-3285-49aa-a524-1d7c34273208", "NOTICE_OF_DECISION", "Notice of Decision", "EmployeeRelations"),
        Register("a6300077-3285-49aa-a524-1d7c34273209", "MANPOWER_REQUEST", "Manpower Request", "Recruitment"),
        Register("a6300077-3285-49aa-a524-1d7c3427320a", "FINAL_CANDIDATE_SELECTION", "Final Candidate Selection", "Recruitment"),
        Register("a6300077-3285-49aa-a524-1d7c3427320b", "RECRUITMENT_JOB_OFFER", "Recruitment Job Offer", "Recruitment"),
        Register("a6300077-3285-49aa-a524-1d7c3427320c", "EMPLOYMENT_SEPARATION", "Employment Separation", "Offboarding"),
        Register("a6300077-3285-49aa-a524-1d7c3427320d", PerformanceEvaluation, "Performance Evaluation", "Performance"),
        Register("a6300077-3285-49aa-a524-1d7c3427320e", BenefitRequest, "Benefit Request", "Benefits"),
        Register("a6300077-3285-49aa-a524-1d7c3427320f", "ATTENDANCE_APPLICATION", "Attendance Application", "Timekeeping")
    });

    private static ApprovalApplicationType Register(string id, string code, string name, string module) => new()
    {
        Id = Guid.Parse(id), Code = code, Name = name, OwningModule = module, IsEnabled = true,
        IsConsumerAvailable = false
    };
}
