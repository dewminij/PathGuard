using backend.Data;
using backend.Models;
using backend.Services;
using Microsoft.EntityFrameworkCore;

namespace PathGuard.Tests;

public class RiskScoringServiceTests
{
    private static PathGuardDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<PathGuardDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new PathGuardDbContext(options);
    }

    [Fact]
    public async Task CalculateRiskScoreAsync_ShouldCalculateExpectedScore()
    {
        using var context = CreateInMemoryContext();

        var incident = new Incident
        {
            Title = "High Risk Test Incident",
            Severity = "High",
            Status = "Open"
        };

        context.Incidents.Add(incident);
        await context.SaveChangesAsync();

        var techniques = new[] { "T1110", "T1059.001", "T1110" };

        for (int i = 0; i < 3; i++)
        {
            var alert = new Alert
            {
                Source = "Test",
                EventType = "Security Event",
                Title = $"Test Alert {i + 1}",
                Severity = "High",
                Timestamp = DateTime.UtcNow.AddMinutes(i)
            };

            context.Alerts.Add(alert);
            await context.SaveChangesAsync();

            context.NormalizedAlerts.Add(new NormalizedAlert
            {
                AlertId = alert.AlertId,
                IncidentId = incident.IncidentId,
                Timestamp = alert.Timestamp,
                Event = alert.EventType,
                Severity = alert.Severity,
                MITRETechnique = techniques[i]
            });
        }

        await context.SaveChangesAsync();

        var service = new RiskScoringService(context);

        var result = await service.CalculateRiskScoreAsync(
            incident.IncidentId);

        // 45 severity + 15 alert volume + 10 MITRE = 70.
        Assert.Equal(70, result.RiskScoreValue);
        Assert.Equal("High", result.RiskLevel);
        Assert.Equal("P2", result.Priority);
    }

    [Fact]
    public async Task CalculateRiskScoreAsync_ShouldClassifyCriticalRisk()
    {
        using var context = CreateInMemoryContext();

        var incident = new Incident
        {
            Title = "Critical Incident",
            Severity = "Critical",
            Status = "Open"
        };

        context.Incidents.Add(incident);
        await context.SaveChangesAsync();

        for (int i = 0; i < 4; i++)
        {
            var alert = new Alert
            {
                Source = "Test",
                EventType = "Security Event",
                Title = $"Critical Alert {i + 1}",
                Severity = "Critical",
                Timestamp = DateTime.UtcNow.AddMinutes(i)
            };

            context.Alerts.Add(alert);
            await context.SaveChangesAsync();

            context.NormalizedAlerts.Add(new NormalizedAlert
            {
                AlertId = alert.AlertId,
                IncidentId = incident.IncidentId,
                Timestamp = alert.Timestamp,
                Event = alert.EventType,
                Severity = alert.Severity,
                MITRETechnique = $"T1059.{i + 1:000}"
            });
        }

        await context.SaveChangesAsync();

        var service = new RiskScoringService(context);

        var result = await service.CalculateRiskScoreAsync(
            incident.IncidentId);

        Assert.Equal(100, result.RiskScoreValue);
        Assert.Equal("Critical", result.RiskLevel);
        Assert.Equal("P1", result.Priority);
    }

    [Fact]
    public async Task CalculateRiskScoreAsync_ShouldClassifyLowRiskWithoutAlerts()
    {
        using var context = CreateInMemoryContext();

        var incident = new Incident
        {
            Title = "Low Risk Incident",
            Severity = "Low",
            Status = "Open"
        };

        context.Incidents.Add(incident);
        await context.SaveChangesAsync();

        var service = new RiskScoringService(context);

        var result = await service.CalculateRiskScoreAsync(
            incident.IncidentId);

        Assert.Equal(15, result.RiskScoreValue);
        Assert.Equal("Low", result.RiskLevel);
        Assert.Equal("P4", result.Priority);

        Assert.Empty(context.NormalizedAlerts);
        Assert.Single(context.RiskScores);
    }

    [Fact]
    public async Task CalculateRiskScoreAsync_ShouldThrow_WhenIncidentDoesNotExist()
    {
        using var context = CreateInMemoryContext();

        var service = new RiskScoringService(context);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CalculateRiskScoreAsync(999));

        Assert.Empty(context.RiskScores);
    }
}
