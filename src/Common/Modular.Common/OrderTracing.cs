using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Modular.Common;

public static class OrderTracing
{
    public const string SourceName = "Modular.Common.OrderTracing";
    public const string OrderIdKey = "order.id";

    private static readonly ActivitySource Source = new(SourceName);

    public static IDisposable? BeginLogScope(ILogger logger, Guid orderId) =>
        logger.BeginScope(new Dictionary<string, object> { [OrderIdKey] = orderId });

    public static IDisposable? Continue(ILogger logger, Guid orderId)
    {
        Activity.Current?.SetTag(OrderIdKey, orderId.ToString());

        return BeginLogScope(logger, orderId);
    }

    public static IDisposable Start(ILogger logger, string name, Guid orderId)
    {
        Activity? activity = Source.StartActivity(name);
        activity?.SetTag(OrderIdKey, orderId.ToString());

        return new Step(activity, BeginLogScope(logger, orderId));
    }

    public static RouteHandlerBuilder TraceOrder(this RouteHandlerBuilder builder, string routeParameter) =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            HttpContext http = context.HttpContext;

            if (!Guid.TryParse(http.GetRouteValue(routeParameter)?.ToString(), out Guid orderId))
            {
                return await next(context);
            }

            ILogger logger = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(SourceName);
            using IDisposable? order = Continue(logger, orderId);

            return await next(context);
        });

    private sealed class Step(Activity? activity, IDisposable? logScope) : IDisposable
    {
        public void Dispose()
        {
            logScope?.Dispose();
            activity?.Dispose();
        }
    }
}
