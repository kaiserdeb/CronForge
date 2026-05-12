namespace CronForge.Abstractions.Configuration;

using CronForge.Abstractions.Models;

public interface ITriggerConfigurator
{
    ITriggerConfigurator WithIdentity(string triggerId);
    ITriggerConfigurator StartAt(DateTimeOffset startTime);
    ITriggerConfigurator EndAt(DateTimeOffset endTime);
    ITriggerConfigurator WithMisfirePolicy(MisfirePolicy misfirePolicy);
}
