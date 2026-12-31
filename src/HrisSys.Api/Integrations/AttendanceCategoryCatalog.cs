using Timekeeping.Application;
using Timekeeping.Domain;

namespace HrisSys.Api.Integrations;

internal sealed class AttendanceCategoryCatalog(IConfiguration configuration) : IAttendanceCategoryCatalog
{
    public string[] List(Guid company, AttendanceApplicationType type)
    {
        var configured = configuration.GetSection($"AttendanceCategories:{company:D}:{type}").GetChildren()
            .Select(item => item.Value?.Trim()).Where(value => value is { Length: > 0 and <= 100 })
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Take(50).ToArray();
        if (configured.Length > 0) return configured;
        return type switch
        {
            AttendanceApplicationType.OfficialBusiness => ["Client Meeting", "Field Work", "Site Visit", "Government Transaction",
                "Training or Seminar", "Business Travel", "Company Errand", "Other Official Business"],
            AttendanceApplicationType.RemoteWork => ["Work From Home", "Hybrid Work", "Temporary Remote Work",
                "Emergency Remote Work", "Other Authorized Remote Work"],
            _ => []
        };
    }
}
