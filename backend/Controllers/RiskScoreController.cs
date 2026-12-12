using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class RiskScoreController : ControllerBase
{
    private readonly RiskScoringService _riskScoringService;

    public RiskScoreController(RiskScoringService riskScoringService)
    {
        _riskScoringService = riskScoringService;
    }

    [HttpPost("{incidentId:int}/calculate")]
    public async Task<IActionResult> CalculateRiskScore(int incidentId)
    {
        try
        {
            var riskScore =
                await _riskScoringService.CalculateRiskScoreAsync(incidentId);

            return Ok(riskScore);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new
            {
                message = ex.Message
            });
        }
    }
}
