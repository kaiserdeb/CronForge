using System.Diagnostics;

namespace CronForge.Metrics;

public static class CronForgeActivitySource
{
    public static readonly ActivitySource Source = new("CronForge", "1.0.0");
}
