using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Serilog.Context;
using Shared.Correlation;

namespace Shared.Middleware;

public class CorrelationIdMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers[CorrelationHeaders.HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            correlationId = Guid.NewGuid().ToString("N");
        }

        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationHeaders.HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        var previous = CorrelationContext.Current;
        CorrelationContext.Current = correlationId;

        Activity.Current?.SetTag("correlation.id", correlationId);
        Activity.Current?.SetBaggage("correlation.id", correlationId);

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            try
            {
                await next(context);
            }
            finally
            {
                CorrelationContext.Current = previous;
            }
        }
    }
}