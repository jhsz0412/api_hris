using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HrisSys.Api;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception error, CancellationToken ct)
    {
        var (status, title) = error switch
        {
            ArgumentException e => (400, e.Message),
            InvalidOperationException e => (409, e.Message),
            UnauthorizedAccessException => (403, "Access denied."),
            KeyNotFoundException => (404, "Record not found."),
            DbUpdateConcurrencyException or Identity.Application.Services.StaleUserException or
                Organization.Application.Services.StaleRecordException or
                Navigation.Application.Services.StaleNavigationRecordException => (409, "Record changed. Reload and try again."),
            DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } } =>
                (409, "That record already exists."),
            _ => (500, "Unable to complete this request.")
        };
        if (status == 500) logger.LogError("Request {TraceId} failed with {Type}", context.TraceIdentifier, error.GetType().Name);
        await Results.Problem(statusCode: status, title: title).ExecuteAsync(context);
        return true;
    }
}
