using Identity.Application.Interfaces;
using Scheduling.Application;

namespace HrisSys.Api.Integrations;

internal sealed class SchedulingBackgroundCompany(CurrentAccess current, IHttpContextAccessor http)
    : IScheduleChangeBackgroundCompany, Timekeeping.Application.IAttendanceBackgroundCompany
{
    public IDisposable Enter(Guid companyId)
    {
        if (companyId == Guid.Empty || http.HttpContext is not null || current.CompanyId is not null)
            throw new InvalidOperationException("Schedule delivery requires a background company scope.");
        current.CompanyId = companyId;
        current.SelectedCompanyIds = [companyId];
        current.GroupRead = true;
        return new Reset(current);
    }

    private sealed class Reset(CurrentAccess current) : IDisposable
    {
        public void Dispose()
        {
            current.CompanyId = null;
            current.SelectedCompanyIds = [];
            current.GroupRead = false;
        }
    }
}
