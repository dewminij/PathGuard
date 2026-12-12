using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Services;

public class RiskScoringService
{
    private readonly PathGuardDbContext _context;

    public RiskScoringService(PathGuardDbContext context)
    {
        _context = context;
    }

    public async Task<RiskScore> CalculateRiskScoreAsync(int incidentId)
    {
        // Retrieve the incident.
        var incident = await _context.Incidents
            .FirstOrDefaultAsync(i => i.IncidentId == incidentId);

        if (incident == null)
        {
            throw new KeyNotFoundException(
                $"Incident with ID {incidentId} was not found.");
        }

        // Retrieve normalized alerts associated with the incident.
        var alerts = await _context.NormalizedAlerts
            .Where(a => a.IncidentId == incidentId)
            .ToListAsync();

        // 1. Calculate severity points.
        var severityPoints = incident.Severity.Trim().ToLowerInvariant() switch
        {
            "critical" => 60,
            "high" => 45,
            "medium" => 30,
            "low" => 15,
            _ => 15
        };

        // 2. Calculate alert volume points.
        var alertVolumePoints = Math.Min(alerts.Count * 5, 20);

        // 3. Calculate MITRE mapping points.
        var distinctTechniques = alerts
            .Where(a => !string.IsNullOrWhiteSpace(a.MITRETechnique))
            .Select(a => a.MITRETechnique!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var mitrePoints = Math.Min(distinctTechniques * 5, 20);

        // Calculate total risk score.
        var totalScore = severityPoints
                         + alertVolumePoints
                         + mitrePoints;

        // Determine risk classification.
        var (riskLevel, priority) = totalScore switch
        {
            >= 75 => ("Critical", "P1"),
            >= 50 => ("High", "P2"),
            >= 25 => ("Medium", "P3"),
            _ => ("Low", "P4")
        };

        // Create the risk assessment.
        var riskScore = new RiskScore
        {
            IncidentId = incidentId,
            RiskScoreValue = totalScore,
            RiskLevel = riskLevel,
            Priority = priority,
            BusinessImpact = null,
            Likelihood = null,
            ConfidenceScore = null,
            CalculatedAt = DateTime.UtcNow
        };

        // Save the risk assessment.
        _context.RiskScores.Add(riskScore);

        await _context.SaveChangesAsync();

        return riskScore;
    }
}
