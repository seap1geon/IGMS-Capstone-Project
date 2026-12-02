using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebApi.Controllers;

/// <summary>
/// Garden staffing for the web portal and mobile clients.
/// SystemAdmin: every garden, FarmManagers and Farmers. FarmManager: Farmers of the gardens they manage.
/// </summary>
[ApiController]
[Route("api/gardens")]
[Authorize(Roles = "SystemAdmin,FarmManager")]
public sealed class GardenStaffController(IGardenStaffService staff) : ControllerBase
{
    [HttpGet("staff")]
    public async Task<ActionResult<IReadOnlyList<GardenStaffSummaryDto>>> Overview(CancellationToken ct) =>
        Ok(await staff.GetOverviewAsync(Actor, ct));

    [HttpGet("{gardenId:int}/staff")]
    public async Task<ActionResult<GardenStaffDto>> Get(int gardenId, CancellationToken ct)
    {
        var result = await staff.GetStaffAsync(gardenId, Actor, ct);
        return result == null ? NotFound() : Ok(result);
    }

    [HttpGet("{gardenId:int}/staff/farmer-candidates")]
    public async Task<ActionResult<IReadOnlyList<StaffCandidateDto>>> FarmerCandidates(int gardenId, string? search, CancellationToken ct) =>
        Ok(await staff.GetFarmerCandidatesAsync(gardenId, Actor, search, ct));

    [HttpGet("{gardenId:int}/staff/manager-candidates")]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<ActionResult<IReadOnlyList<StaffCandidateDto>>> ManagerCandidates(int gardenId, string? search, CancellationToken ct) =>
        Ok(await staff.GetManagerCandidatesAsync(gardenId, Actor, search, ct));

    [HttpPost("{gardenId:int}/farmers")]
    public async Task<IActionResult> AddFarmer(int gardenId, StaffMemberRequest request, CancellationToken ct) =>
        ToResponse(await staff.AddFarmerAsync(gardenId, request.UserId, Actor, ct));

    [HttpDelete("{gardenId:int}/farmers/{userId}")]
    public async Task<IActionResult> RemoveFarmer(int gardenId, string userId, CancellationToken ct) =>
        ToResponse(await staff.RemoveFarmerAsync(gardenId, userId, Actor, ct));

    [HttpPost("{gardenId:int}/farmers/invite")]
    public async Task<IActionResult> InviteFarmer(int gardenId, InviteFarmerRequest request, CancellationToken ct) =>
        ToResponse(await staff.InviteFarmerAsync(gardenId, request, Actor, ct));

    [HttpPost("{gardenId:int}/managers")]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> AddManager(int gardenId, StaffMemberRequest request, CancellationToken ct) =>
        ToResponse(await staff.AddManagerAsync(gardenId, request.UserId, Actor, ct));

    [HttpDelete("{gardenId:int}/managers/{userId}")]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> RemoveManager(int gardenId, string userId, CancellationToken ct) =>
        ToResponse(await staff.RemoveManagerAsync(gardenId, userId, Actor, ct));

    private StaffActor Actor => new(
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "Unknown",
        User.IsInRole("SystemAdmin"),
        HttpContext.Connection.RemoteIpAddress?.ToString());

    private IActionResult ToResponse(StaffResult result) => result.Status switch
    {
        StaffResultStatus.Ok => Ok(new { message = result.Message }),
        StaffResultStatus.NotFound => NotFound(new { message = result.Message }),
        StaffResultStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { message = result.Message }),
        StaffResultStatus.Conflict => Conflict(new { message = result.Message }),
        _ => UnprocessableEntity(new { message = result.Message })
    };
}
