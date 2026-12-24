using System.Runtime.CompilerServices;
using Quartz.Logging;

namespace Modular.WebApi.IntegrationTests;

internal static class QuartzLogging
{
    [ModuleInitializer]
    internal static void DisableBecauseHostsShareOneStaticLogger() => LogProvider.IsDisabled = true;
}
