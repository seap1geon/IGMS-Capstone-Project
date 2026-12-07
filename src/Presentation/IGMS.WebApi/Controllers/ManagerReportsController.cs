using System.Security.Claims;
using IGMS.Application.DTOs;
using IGMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IGMS.WebApi.Controllers;

/// <summary>
/// Microclimate and irrigation analytics for FarmManagers (every managed garden, one garden or one parcel),
/// and the alert inbox of a parcel's devices. Used by the web portal and mobile clients.
/// </summary>
[ApiController]
[Route("api/manager")]
[Authorize(Roles = "SystemAdmin,FarmManager")]
public sealed class ManagerReportsController(IManagerReportService reports) : ControllerBase
{
    [HttpGet("reports/scope")]
    public async Task<ActionResult<ManagerReportScopeDto>> Scope(CancellationToken ct) =>
        Ok(await reports.GetScopeAsync(Actor, ct));

    [HttpGet("monitoring/overview")]
    public async Task<ActionResult<MonitoringTotalsDto>> MonitoringOverview(CancellationToken ct) =>
        Ok((await reports.GetMonitoringOverviewAsync(Actor, ct)).Totals);

    [HttpGet("reports/summary")]
    public async Task<ActionResult<ManagerReportSummaryDto>> Summary(DateTime from, DateTime to, int? gardenId, int? parcelId, CancellationToken ct)
    {
        var query = new ManagerReportQuery(from, to, gardenId, parcelId);
        if (query.Validate() is string error) return BadRequest(new { message = error });
        var result = await reports.GetSummaryAsync(Actor, query, ct);
        return result == null ? NotFound() : Ok(result);
    }

    [HttpGet("reports/series")]
    public async Task<ActionResult<ManagerReportSeriesDto>> Series(DateTime from, DateTime to, int? gardenId, int? parcelId, CancellationToken ct)
    {
        var query = new ManagerReportQuery(from, to, gardenId, parcelId);
        if (query.Validate() is string error) return BadRequest(new { message = error });
        var result = await reports.GetSeriesAsync(Actor, query, ct);
        return result == null ? NotFound() : Ok(result);
    }

    [HttpGet("parcels/{parcelId:int}/alerts")]
    public async Task<ActionResult<ManagerAlertPageDto>> ParcelAlerts(int parcelId, bool? acknowledged, string? q,
        int page = 1, int pageSize = 10, CancellationToken ct = default)
    {
        var result = await reports.GetParcelAlertsAsync(Actor, parcelId, acknowledged, q, page, pageSize, ct);
        return result == null ? NotFound() : Ok(result);
    }

    [HttpPost("parcels/{parcelId:int}/alerts/{alertId:long}/acknowledge")]
    public async Task<IActionResult> Acknowledge(int parcelId, long alertId, bool resolved = true, CancellationToken ct = default) =>
        await reports.SetParcelAlertAcknowledgedAsync(Actor, parcelId, alertId, resolved, ct) ? NoContent() : NotFound();

    private ManagerScopeActor Actor => new(
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
        User.IsInRole("SystemAdmin"));
}
