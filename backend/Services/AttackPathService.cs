// update to new version because this will check new normalized alerts and rebuild the attack path accordingly and delete previous attackpath
using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Services;

public class AttackPathService
{
    private readonly PathGuardDbContext _context;

    public AttackPathService(PathGuardDbContext context)
    {
        _context = context;
    }

    public async Task<List<AttackPath>> GenerateAttackPathAsync(
        int incidentId)
    {
        // Check whether the incident exists.
        var incidentExists = await _context.Incidents
            .AnyAsync(i => i.IncidentId == incidentId);

        if (!incidentExists)
        {
            throw new KeyNotFoundException(
                $"Incident with ID {incidentId} was not found.");
        }

        // Retrieve the latest normalized alerts.
        var alerts = await _context.NormalizedAlerts
            .Where(a => a.IncidentId == incidentId)
            .OrderBy(a => a.Timestamp)
            .ThenBy(a => a.NormalizedAlertId)
            .ToListAsync();

        // Retrieve previously generated attack paths.
        var existingPaths = await _context.AttackPaths
            .Where(p => p.IncidentId == incidentId)
            .OrderBy(p => p.Sequence)
            .ToListAsync();

        var attackPaths = new List<AttackPath>();

        for (int i = 0; i < alerts.Count; i++)
        {
            var currentAlert = alerts[i];

            if (i < existingPaths.Count)
            {
                // Update an existing attack-path record.
                var existingPath = existingPaths[i];

                existingPath.AttackStage = currentAlert.Event;
                existingPath.MITRETechnique = currentAlert.MITRETechnique;              
                existingPath.MITRETactic = currentAlert.MITRETactic;

                existingPath.PreviousNode = i > 0
                    ? alerts[i - 1].Event
                    : null;

                existingPath.NextNode = i < alerts.Count - 1
                    ? alerts[i + 1].Event
                    : null;

                existingPath.Sequence = i + 1;

                attackPaths.Add(existingPath);
            }
            else
            {
                // Create a record for a newly associated alert.
                var newPath = new AttackPath
                {
                    IncidentId = incidentId,
                    AttackStage = currentAlert.Event,
                    MITRETechnique = currentAlert.MITRETechnique,
                    MITRETactic = currentAlert.MITRETactic,

                    PreviousNode = i > 0
                        ? alerts[i - 1].Event
                        : null,

                    NextNode = i < alerts.Count - 1
                        ? alerts[i + 1].Event
                        : null,

                    Sequence = i + 1,
                    ConfidenceScore = null
                };

                attackPaths.Add(newPath);
            }
        }

        // Remove obsolete attack-path records.
        if (existingPaths.Count > alerts.Count)
        {
            var obsoletePaths = existingPaths
                .Skip(alerts.Count)
                .ToList();

            _context.AttackPaths.RemoveRange(obsoletePaths);
        }

        // Add only newly created records.
        var newPaths = attackPaths
            .Where(p => p.AttackPathId == 0)
            .ToList();

        _context.AttackPaths.AddRange(newPaths);

        await _context.SaveChangesAsync();

        return attackPaths;
    }
}
