using Microsoft.AspNetCore.Diagnostics;

namespace EstrichOne.Api.Modules.Notices;

/// <summary>
/// Unerwarteter Fehler, während ein Kunde Webformular oder Kundenportal im Browser aufruft: Er sieht die Störungsseite mit den
/// Kontaktdaten des Betriebs. Aufrufe des Portal-Containers und der Apps bekommen weiter Problem-JSON; der Container zeigt die Seite selbst.
/// </summary>
internal sealed partial class CustomerOutage(CustomerNotice notice, ILogger<CustomerOutage> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is BadHttpRequestException || !CustomerNotice.IsCustomerPage(httpContext.Request.Path)
            || !httpContext.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Von hier behandelte Fehler protokolliert ASP.NET Core nicht mehr selbst.
        LogFailed(logger, exception);
        await notice.WriteOutageAsync(httpContext);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unerwarteter Fehler auf einer Kundenseite.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
