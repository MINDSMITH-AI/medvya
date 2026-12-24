using Medvya.Audit.Application;
using Medvya.Audit.Domain;
using Medvya.Leads.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Medvya.Leads.Infrastructure;

/// <summary>Leads:RetentionMonths. The default is the privacy notice's promise ("site.notice.retention"): change the two together (MDV-P1-044).</summary>
public sealed record LeadRetentionOptions(int Months = 24);

/// <summary>Deletes demo requests and waitlist entries past the retention period (#872), and records how many in the platform audit chain.</summary>
public sealed class LeadRetentionJob(LeadsDbContext db, LeadRetentionOptions retention, IPlatformAuditLog audit, TimeProvider clock)
{
    public const string JobId = "lead-retention";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        // Zero or less would delete every lead.
        ArgumentOutOfRangeException.ThrowIfLessThan(retention.Months, 1);
        var now = clock.GetUtcNow();
        // No later contact is recorded, so the period runs from the submission: never longer than "after our last contact".
        var cutoff = now.AddMonths(-retention.Months);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var demos = await db.DemoRequests.Where(x => x.ReceivedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
        var waitlist = await db.Waitlist.Where(x => x.ReceivedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
        // Audit before commit: if the row cannot be written, nothing is deleted.
        await audit.WriteAsync(new AuditEvent
        {
            Id = Guid.NewGuid(), Action = "lead.retention.delete", ResourceType = "lead", Purpose = AuditPurpose.Operations,
            Outcome = AuditOutcome.Allowed, OccurredAt = now, Detail = $"demoRequests={demos};waitlist={waitlist}",
        }, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
