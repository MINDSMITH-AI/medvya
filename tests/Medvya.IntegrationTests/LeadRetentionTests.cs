using Medvya.Audit.Infrastructure;
using Medvya.Leads.Domain;
using Medvya.Leads.Infrastructure;
using Medvya.Leads.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Medvya.IntegrationTests;

/// <summary>#872: leads past the retention period are deleted, as the application role, with one counts-only audit row per run.</summary>
public sealed class LeadRetentionTests(PostgresFixture sql) : IClassFixture<PostgresFixture>
{
    static DemoRequest Demo(DateTimeOffset at) => new()
    {
        Name = "Synthetic Person", Organisation = "Synthetic Clinic", Role = "Owner", Country = "IN", Email = "lead@example.com", ReceivedAt = at,
    };

    static WaitlistEntry Wait(DateTimeOffset at) => new() { Name = "Synthetic Person", Country = "AE", Email = "lead@example.com", ReceivedAt = at };

    ServiceProvider Services(LeadRetentionOptions? retention = null) =>
        new ServiceCollection().AddLogging().AddAuditModule(sql.ConnectionString).AddLeadsModule(sql.ConnectionString, new(), retention).BuildServiceProvider();

    static async Task Run(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LeadRetentionJob>().RunAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ExpiredLeadsAreDeletedFreshOnesKeptAndEachRunIsAuditedWithCountsOnly()
    {
        await using var services = Services();
        var now = DateTimeOffset.UtcNow;
        DemoRequest oldDemo = Demo(now.AddMonths(-24).AddDays(-1)), freshDemo = Demo(now.AddMonths(-24).AddDays(1));
        WaitlistEntry oldWait = Wait(now.AddMonths(-25)), freshWait = Wait(now);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeadsDbContext>();
        db.AddRange(oldDemo, freshDemo, oldWait, freshWait);
        await db.SaveChangesAsync();

        await Run(services);
        await Run(services);

        // SAFETY: mutation check: the ReceivedAt cutoff filter on DemoRequests was removed -> this test failed
        Assert.Equal([freshDemo.Id], await db.DemoRequests.Select(x => x.Id).ToListAsync());
        Assert.Equal([freshWait.Id], await db.Waitlist.Select(x => x.Id).ToListAsync());

        await using var admin = new NpgsqlConnection(sql.AdminConnectionString);
        await admin.OpenAsync();
        await using var audit = new NpgsqlCommand("""
            SELECT string_agg("Detail", '|' ORDER BY "OccurredAt") FROM audit."AuditEvents"
            WHERE "Action" = 'lead.retention.delete' AND "TenantId" = '00000000-0000-0000-0000-000000000000'
            """, admin);
        Assert.Equal("demoRequests=1;waitlist=1|demoRequests=0;waitlist=0", await audit.ExecuteScalarAsync());
    }

    [Fact]
    public async Task APeriodBelowOneMonthDeletesNothing()
    {
        await using var services = Services(new LeadRetentionOptions(0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Run(services));
    }
}
