using DevHabit.Api.Database;
using DevHabit.Api.Entities;

using Microsoft.EntityFrameworkCore;

using Quartz;

namespace DevHabit.Api.Jobs;

/// <summary>
///     Periodic Quartz background job that discovers all active GitHub-automated habits
///     and queues an individual <see cref="GitHubHabitProcessorJob" /> for each one.
/// </summary>
[DisallowConcurrentExecution] // Prevents overlapping runs if the previous execution is still active
public sealed class GitHubAutomationSchedulerJob(
    ApplicationDbContext dbContext,
    ILogger<GitHubAutomationSchedulerJob> logger) : IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            logger.LogInformation("Starting GitHub automation scheduler job");

            // 1. Fetch all active (non-archived) habits linked to GitHub automation.
            List<Habit> habitsToProcess = await dbContext.Habits
                .Where(h => h.AutomationSource == AutomationSource.GitHub && !h.IsArchived)
                .ToListAsync(cancellationToken);

            logger.LogInformation("Found {Count} habits with GitHub automation", habitsToProcess.Count);

            // 2. Fan out: schedule a separate processor job per habit for parallel execution and fault isolation.
            foreach (Habit habit in habitsToProcess)
            {
                // Run immediately once scheduled.
                ITrigger trigger = TriggerBuilder.Create()
                    .WithIdentity($"github-habit-{habit.Id}", "github-habits")
                    .StartNow()
                    .Build();

                // Pass only the habitId so the processor job loads fresh data in its own scope.
                IJobDetail jobDetail = JobBuilder.Create<GitHubHabitProcessorJob>()
                    .WithIdentity($"github-habit-{habit.Id}", "github-habits")
                    .UsingJobData("habitId", habit.Id)
                    .Build();

                await context.Scheduler.ScheduleJob(jobDetail, trigger, cancellationToken: cancellationToken);

                logger.LogInformation("Scheduled processor job for habit {HabitId}", habit.Id);
            }

            logger.LogInformation("Completed GitHub automation scheduler job");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error executing GitHub automation scheduler job");
            throw;
        }
    }
}