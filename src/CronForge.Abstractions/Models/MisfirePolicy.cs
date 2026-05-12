namespace CronForge.Abstractions.Models;

public enum MisfirePolicy
{
    FireNow = 0,
    Skip = 1,
    CatchUp = 2
}
