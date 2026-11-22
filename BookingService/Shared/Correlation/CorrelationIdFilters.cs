using System.Diagnostics;
using MassTransit;
using LogContext = Serilog.Context.LogContext;

namespace Shared.Correlation;

public static class CorrelationHeaders
{
    public const string HeaderName = "X-Correlation-ID";
}

public class CorrelationIdPublishFilter<T> : IFilter<PublishContext<T>> where T : class
{
    public void Probe(ProbeContext context) => context.CreateFilterScope("correlationIdPublish");

    public async Task Send(PublishContext<T> context, IPipe<PublishContext<T>> next)
    {
        var correlationId = CorrelationContext.Current
            ?? Activity.Current?.GetBaggageItem("correlation.id")
            ?? Guid.NewGuid().ToString("N");

        context.Headers.Set(CorrelationHeaders.HeaderName, correlationId);
        if (Guid.TryParse(correlationId, out var guid))
        {
            context.CorrelationId ??= guid;
        }

        await next.Send(context);
    }
}

public class CorrelationIdSendFilter<T> : IFilter<SendContext<T>> where T : class
{
    public void Probe(ProbeContext context) => context.CreateFilterScope("correlationIdSend");

    public async Task Send(SendContext<T> context, IPipe<SendContext<T>> next)
    {
        var correlationId = CorrelationContext.Current
            ?? Activity.Current?.GetBaggageItem("correlation.id")
            ?? Guid.NewGuid().ToString("N");

        context.Headers.Set(CorrelationHeaders.HeaderName, correlationId);
        if (Guid.TryParse(correlationId, out var guid))
        {
            context.CorrelationId ??= guid;
        }

        await next.Send(context);
    }
}

public class CorrelationIdConsumeFilter<T> : IFilter<ConsumeContext<T>> where T : class
{
    public void Probe(ProbeContext context) => context.CreateFilterScope("correlationIdConsume");

    public async Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
    {
        var correlationId = context.Headers.Get<string>(CorrelationHeaders.HeaderName)
            ?? context.CorrelationId?.ToString("N")
            ?? Guid.NewGuid().ToString("N");

        var previous = CorrelationContext.Current;
        CorrelationContext.Current = correlationId;

        Activity.Current?.SetTag("correlation.id", correlationId);
        Activity.Current?.SetBaggage("correlation.id", correlationId);

        using (LogContext.PushProperty("CorrelationId", correlationId))
        using (LogContext.PushProperty("MessageId", context.MessageId))
        {
            try
            {
                await next.Send(context);
            }
            finally
            {
                CorrelationContext.Current = previous;
            }
        }
    }
}