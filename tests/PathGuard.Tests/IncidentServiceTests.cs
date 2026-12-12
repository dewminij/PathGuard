using backend.Data;
using backend.Models;
using backend.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace PathGuard.Tests;

public class IncidentServiceTests
{
    private static PathGuardDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<PathGuardDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w =>
                w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        return new PathGuardDbContext(options);
    }

    [Fact]
    public async Task CreateOrUpdateIncidentAsync_ShouldGenerateAttackPathAndRiskScore()
    {
        using var context = CreateInMemoryContext();

        // Arrange: Create two source alerts.
        var alert1 = new Alert
        {
            Source = "Test",
            EventType = "Brute Force",
            Title = "Multiple failed login attempts",
            Severity = "High",
            Timestamp = new DateTime(2026, 11, 26, 10, 0, 0)
        };

        var alert2 = new Alert
        {
            Source = "Test",
            EventType = "Brute Force",
            Title = "Repeated failed login attempts",
            Severity = "Medium",
            Timestamp = new DateTime(2026, 11, 26, 10, 5, 0)
        };

        context.Alerts.AddRange(alert1, alert2);
        await context.SaveChangesAsync();

        // Create two related normalized alerts.
        context.NormalizedAlerts.AddRange(
            new NormalizedAlert
            {
                AlertId = alert1.AlertId,
                Timestamp = alert1.Timestamp,
                SourceIP = "192.168.1.10",
                Event = "Brute Force",
                Severity = "High",
                MITRETechnique = "T1110"
            },
            new NormalizedAlert
            {
                AlertId = alert2.AlertId,
                Timestamp = alert2.Timestamp,
                SourceIP = "192.168.1.10",
                Event = "Brute Force",
                Severity = "Medium",
                MITRETechnique = "T1110"
            }
        );

        await context.SaveChangesAsync();

        var normalizedAlertId = await context.NormalizedAlerts
            .Where(a => a.AlertId == alert2.AlertId)
            .Select(a => a.NormalizedAlertId)
            .FirstAsync();

        // Instantiate the required services.
        var correlationService = new CorrelationService(context);
        var attackPathService = new AttackPathService(context);
        var riskScoringService = new RiskScoringService(context);

        var incidentService = new IncidentService(
            context,
            correlationService,
            attackPathService,
            riskScoringService);

        // Act: Process the second normalized alert.
        var incident = await incidentService.CreateOrUpdateIncidentAsync(
            normalizedAlertId);

        // Assert: An incident was created.
        Assert.NotNull(incident);
        Assert.Equal("High", incident.Severity);

        // Both normalized alerts should belong to the incident.
        var associatedAlerts = await context.NormalizedAlerts
            .Where(a => a.IncidentId == incident.IncidentId)
            .ToListAsync();

        Assert.Equal(2, associatedAlerts.Count);

        // Verify attack-path generation.
        var attackPaths = await context.AttackPaths
            .Where(p => p.IncidentId == incident.IncidentId)
            .OrderBy(p => p.Sequence)
            .ToListAsync();

        Assert.Equal(2, attackPaths.Count);
        Assert.Equal(1, attackPaths[0].Sequence);
        Assert.Equal(2, attackPaths[1].Sequence);

        // Verify risk-score calculation.
        var riskScore = await context.RiskScores
            .FirstOrDefaultAsync(r =>
                r.IncidentId == incident.IncidentId);

        Assert.NotNull(riskScore);
        Assert.Equal(60m, riskScore.RiskScoreValue);
        Assert.Equal("High", riskScore.RiskLevel);
        Assert.Equal("P2", riskScore.Priority);
    }
}
