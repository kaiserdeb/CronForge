using CronForge.Abstractions.Models;
using Cronos;

namespace CronForge.Core.Scheduling;

public sealed class TriggerEvaluator
{
    public DateTimeOffset? ComputeNextFireTime(TriggerDefinition trigger, DateTimeOffset fromUtc)
    {
        var cronExpression = CronExpression.Parse(trigger.CronExpression, CronFormat.IncludeSeconds);

        TimeZoneInfo tz = TimeZoneInfo.Utc;
        if (!string.IsNullOrEmpty(trigger.TimeZoneId))
        {
            tz = TimeZoneInfo.FindSystemTimeZoneById(trigger.TimeZoneId);
        }

        var next = cronExpression.GetNextOccurrence(fromUtc, tz);

        if (next is null)
            return null;

        // Respect StartAt
        if (trigger.StartAt.HasValue && next < trigger.StartAt.Value)
        {
            next = cronExpression.GetNextOccurrence(trigger.StartAt.Value, tz);
        }

        // Respect EndAt
        if (trigger.EndAt.HasValue && next > trigger.EndAt.Value)
        {
            return null;
        }

        return next;
    }
}
