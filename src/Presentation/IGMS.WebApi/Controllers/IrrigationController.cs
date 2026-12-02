using System.Security.Claims;
using IGMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SystemAdmin,FarmManager,Farmer")]
public class IrrigationController(IIrrigationCommandService commands) : ControllerBase
{
    [HttpPost("trigger")]
    [Authorize(Roles = "SystemAdmin,FarmManager")]
    public async Task<IActionResult> TriggerIrrigation(TriggerIrrigationRequest request, CancellationToken ct)
    {
        var result = await commands.SubmitAsync(User, new(request.GardenId, request.DeviceId, request.RelayId,
            request.Action, request.DurationSec), Request.Headers["Idempotency-Key"].FirstOrDefault(), ct);
        return Reply(result);
    }

    [HttpGet("targets")]
    public Task<IrrigationTargets> Targets(CancellationToken ct) => commands.GetTargetsAsync(User, ct);

    [HttpGet("commands/{commandId}")]
    public async Task<IActionResult> Status(string commandId, CancellationToken ct) =>
        Reply(await commands.GetAsync(User, commandId, ct));

    [HttpPost("light-threshold")]
    [Authorize(Roles = "SystemAdmin,FarmManager,Farmer")]
    public async Task<IActionResult> UpdateLightThreshold([FromBody] LightThresholdRequest request, CancellationToken ct)
    {
        var result = await commands.UpdateLightThresholdAsync(User, request, ct);
        return StatusCode(result.StatusCode, new { message = result.Message, low = result.Low, high = result.High });
    }

    private IActionResult Reply(IrrigationResult result)
    {
        if (result.Command is { } command)
            Response.Headers.Location = Url.Action(nameof(Status), new { commandId = command.CommandId });
        return StatusCode(result.StatusCode, new
        {
            commandId = result.Command?.CommandId, status = result.Command?.Status,
            message = result.Message, command = result.Command
        });
    }
}

public class TriggerIrrigationRequest
{
    public int GardenId { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public int RelayId { get; set; } = 1;
    public string Action { get; set; } = "ON";
    public int DurationSec { get; set; } = 10;
}
