using DevHabit.Api.Database;
using DevHabit.Api.DTOs.GitHub;
using DevHabit.Api.Entities;
using DevHabit.Api.Services;

using Microsoft.EntityFrameworkCore;

using Quartz;

namespace DevHabit.Api.Jobs;
/*"""
From an abstraction point of view, GitHubHabitProcessorJob is the worker that processes one habit (habitId) through a 5-step pipeline:

Validate & Load Credentials: Re-checks that the habit is still active and retrieves the user's decrypted GitHub token.

Resolve GitHub Username: Calls GitHub /user to get profile.Login.

Paginate GitHub Events: Pulls up to 10 pages (100 events/page), stopping early when no more events exist.

Filter & Deduplicate: Keeps only PushEvents and skips any event already recorded via ExternalId (your filtered unique index!).

Batch Save: Stages new Entry rows with commit notes and commits once via SaveChangesAsync.
"""*/

/// <summary>
///     Quartz worker job that syncs GitHub push events into automated habit entries
///     for a single habit identified by <c>habitId</c> in <see cref="JobDataMap" />.
/// </summary>
[DisallowConcurrentExecution]
public sealed class GitHubHabitProcessorJob(
    ApplicationDbContext dbContext,
    GitHubAccessTokenService gitHubAccessTokenService,
    GitHubService gitHubService,
    ILogger<GitHubHabitProcessorJob> logger) : IJob
{
    private const string PushEventType = "PushEvent";

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        // Read the target habitId passed by GitHubAutomationSchedulerJob
        string habitId = context.JobDetail.JobDataMap.GetString("habitId")
                         ?? throw new InvalidOperationException("HabitId not found in job data");

        try
        {
            logger.LogInformation("Processing GitHub events for habit {HabitId}", habitId);

            // 1. Re-verify the habit is still active and configured for GitHub automation
            Habit? habit = await dbContext.Habits
                .FirstOrDefaultAsync(h => h.Id == habitId &&
                                          h.AutomationSource == AutomationSource.GitHub &&
                                          !h.IsArchived,
                    cancellationToken);

            if (habit is null)
            {
                logger.LogWarning("Habit {HabitId} not found or no longer configured for GitHub automation", habitId);
                return;
            }

            // 2. Load the user's decrypted GitHub access token
            string? accessToken = await gitHubAccessTokenService.GetAsync(habit.UserId, cancellationToken);

            if (string.IsNullOrWhiteSpace(accessToken))
            {
                logger.LogWarning("No GitHub access token found for user {UserId}", habit.UserId);
                return;
            }

            // 3. Fetch the user's GitHub profile to get their username (Login)
            GitHubUserProfileDto? profile = await gitHubService.GetUserProfileAsync(
                accessToken,
                cancellationToken);

            if (profile is null)
            {
                logger.LogWarning("Couldn't retrieve GitHub profile for user {UserId}", habit.UserId);
                return;
            }

            // 4. Paginate through up to 10 pages of recent GitHub events (stopping early if empty)
            List<GitHubEventDto> gitHubEvents = [];
            const int perPage = 100;
            const int pagesToFetch = 10;

            for (int page = 1; page <= pagesToFetch; page++)
            {
                IReadOnlyList<GitHubEventDto>? pageEvents = await gitHubService.GetUserEventsAsync(
                    profile.Login,
                    accessToken,
                    page,
                    perPage,
                    cancellationToken);

                if (pageEvents is null || !pageEvents.Any())
                {
                    break;
                }

                gitHubEvents.AddRange(pageEvents);
            }

            if (!gitHubEvents.Any())
            {
                logger.LogWarning("Couldn't retrieve GitHub events for user {UserId}", habit.UserId);
                return;
            }

            // 5. Keep only PushEvents and convert unseen ones into automated Habit Entries
            List<GitHubEventDto> pushEvents = gitHubEvents
                .Where(a => a.Type == PushEventType)
                .ToList();

            logger.LogInformation("Found {Count} push events for habit {HabitId}", pushEvents.Count, habitId);

            foreach (GitHubEventDto gitHubEventDto in pushEvents)
            {
                // Skip events already imported (idempotency check backed by unique ExternalId index)
                bool exists = await dbContext.Entries.AnyAsync(
                    e => e.HabitId == habitId &&
                         e.ExternalId == gitHubEventDto.Id,
                    cancellationToken);

                if (exists)
                {
                    if (logger.IsEnabled(LogLevel.Debug))
                    {
                        logger.LogDebug("Entry already exists for event {EventId}", gitHubEventDto.Id);
                    }

                    continue;
                }

                Entry entry = new()
                {
                    Id = $"e_{Guid.CreateVersion7()}",
                    HabitId = habit.Id,
                    UserId = habit.UserId,
                    Value = 1, // Each push counts as 1
                    Notes =
                        $"""
                         {gitHubEventDto.Actor.Login} pushed:

                         {string.Join(
                             Environment.NewLine,
                             gitHubEventDto.Payload.Commits?.Select(c => $"- {c.Message}") ?? [])}
                         """,
                    Date = DateOnly.FromDateTime(gitHubEventDto.CreatedAt),
                    Source = EntrySource.Automation,
                    ExternalId = gitHubEventDto.Id,
                    CreatedAtUtc = DateTime.UtcNow
                };

                dbContext.Entries.Add(entry);
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation(
                        "Created entry for event {EventId} on habit {HabitId}",
                        gitHubEventDto.Id,
                        habitId);
                }
            }

            // 6. Persist all newly created entries in a single database transaction
            await dbContext.SaveChangesAsync(cancellationToken);
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Completed processing GitHub events for habit {HabitId}", habitId);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Error processing GitHub events for habit {HabitId}",
                habitId);
            throw;
        }
    }
}