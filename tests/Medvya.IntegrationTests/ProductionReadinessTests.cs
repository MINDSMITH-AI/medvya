using Medvya.DbMigrate;
using Medvya.Identity.Domain;
using Medvya.Tenancy.Domain;

namespace Medvya.IntegrationTests;

/// <summary>MDV-P1-039: the two production checks that code can prove (docs/runbooks/production-launch.md has the rest).</summary>
public sealed class ProductionReadinessTests(PostgresFixture sql) : IClassFixture<PostgresFixture>
{
    // The database job runs this after migrating, as the migrator login, in every environment but dev and test.
    // SAFETY: mutation check: the WHERE on "Issuer" changed to a value no account has -> this test failed (count stayed the same).
    [Fact]
    public async Task TheProductionCheckCountsSeededSyntheticAccounts()
    {
        async Task<long> Found()
        {
            await using var migrator = await sql.OpenAs("migrator_user");
            return await DatabaseMigrator.SyntheticAccountsAsync(migrator);
        }
        var before = await Found();
        await using (var db = sql.Identity())
        {
            // What the seeders write (SyntheticSeed, SyntheticPractice), and beside it an account as a real sign-in makes it.
            db.Users.Add(new StaffUser { Id = Guid.NewGuid(), Issuer = IdentityProviders.Development, Subject = Guid.NewGuid().ToString(), DisplayName = "Dr. Arjun Rao (synthetic)" });
            db.Users.Add(new StaffUser { Id = Guid.NewGuid(), Issuer = "https://login.example.invalid/v2.0", Subject = Guid.NewGuid().ToString(), DisplayName = "A. Joseph (synthetic)" });
            await db.SaveChangesAsync();
        }
        Assert.Equal(before + 1, await Found());
    }

    // Production sets no Features:InternalOrganisations (infra/bicep/prod.bicepparam) and starts with no release rows. Then Medvya's release
    // reaches a clinic with nurse intake only, which the launch runbook turns Off in the console before the first clinic is approved.
    // A feature added later that starts at Everyone fails this test: decide its production stage, then add it to the runbook and here.
    [Fact]
    public void AFreshProductionDeploymentReleasesNoBillingAndNoDentalToAnyClinic()
    {
        var clinic = Guid.NewGuid();
        bool Reached(Feature f, FeatureRelease? release = null) => FeatureRelease.Reaches(f, release, clinic, "IN", new HashSet<Guid>());

        Assert.Equal([Features.NurseIntake.Key], Features.All.Where(f => !f.AlwaysOn && Reached(f)).Select(f => f.Key));
        Assert.False(Reached(Features.NurseIntake, new FeatureRelease { Country = "IN", Key = Features.NurseIntake.Key, Stage = ReleaseStage.Off }));
    }
}
