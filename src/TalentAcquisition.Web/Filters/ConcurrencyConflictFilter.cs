using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace TalentAcquisition.Web.Filters;

/// <summary>
/// Turns an optimistic-concurrency failure (two people changed the same record) into a friendly message on the page
/// the user came from, instead of an error page. Nothing is overwritten: the user reloads and repeats the change.
/// </summary>
public sealed class ConcurrencyConflictFilter(ITempDataDictionaryFactory tempDataFactory, ILogger<ConcurrencyConflictFilter> logger) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not DbUpdateConcurrencyException) return;
        var http = context.HttpContext;
        logger.LogWarning(context.Exception, "Concurrency conflict on {Method} {Path}", http.Request.Method, http.Request.Path);
        tempDataFactory.GetTempData(http)["Error"] = "Someone else changed this record while you were working. The latest version is shown; please review it and repeat your change.";

        var target = "/";
        if (Uri.TryCreate(http.Request.Headers.Referer.ToString(), UriKind.Absolute, out var referer)
            && string.Equals(referer.Host, http.Request.Host.Host, StringComparison.OrdinalIgnoreCase))
            target = referer.PathAndQuery;
        context.Result = new LocalRedirectResult(target);
        context.ExceptionHandled = true;
    }
}
