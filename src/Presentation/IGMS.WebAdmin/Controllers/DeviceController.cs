using IGMS.Domain.Entities;
using IGMS.Persistence;
using IGMS.WebAdmin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
namespace IGMS.WebAdmin.Controllers;
[Authorize(Roles = "SystemAdmin")]
public class DeviceController(IGMSDbContext db, AdminDeviceService devices) : Controller
{
    public async Task<IActionResult> Index(string? q, string? status)
    {
        var list = await devices.ListAsync();
        if (!string.IsNullOrWhiteSpace(q)) list = list.Where(d => $"{d.DeviceCode} {d.DeviceType} {d.AssignedGardenName}".Contains(q.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrEmpty(status)) list = list.Where(d => d.Status == status).ToList();
        return View(new DevicePageViewModel { Devices = list, Query = q, Status = status });
    }
    [HttpGet] public async Task<IActionResult> Create() => EditorForm(await Populate(new()));
    [HttpGet] public async Task<IActionResult> Edit(int id)
    {
        var d = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id && !d.IsDeleted && !d.Garden.IsDeleted);
        if (d == null) return NotFound();
        return EditorForm(await Populate(new() { Id = d.Id, DeviceCode = d.DeviceCode, DeviceType = d.DeviceType ?? "SensorNode", AssignedGardenId = d.GardenId, Description = d.Description, Disabled = d.Status == "Disabled" }));
    }
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Create(DeviceCreateViewModel model) => Save(model, false);
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Edit(DeviceCreateViewModel model) => Save(model, true);
    private async Task<IActionResult> Save(DeviceCreateViewModel model, bool edit)
    {
        if (!edit) model.Id = 0;
        var d = edit ? await db.Devices.FirstOrDefaultAsync(d => d.Id == model.Id && !d.IsDeleted) : new Device();
        if (d == null) return NotFound();
        if (!await db.Gardens.AnyAsync(g => g.Id == model.AssignedGardenId && !g.IsDeleted)) ModelState.AddModelError(nameof(model.AssignedGardenId), "Vườn không tồn tại hoặc đã ngừng sử dụng.");
        if (await db.Devices.AnyAsync(x => x.DeviceCode == model.DeviceCode && (!edit || x.Id != model.Id)))
        {
            const string message = "Mã thiết bị đã tồn tại (kể cả thiết bị đã xóa).";
            ModelState.AddModelError(nameof(model.DeviceCode), message);
            ModelState.AddModelError(string.Empty, message);
        }
        if (edit && d.DeviceCode != model.DeviceCode)
        {
            const string message = "Không đổi mã sau đăng ký để bảo toàn lịch sử dữ liệu.";
            ModelState.AddModelError(nameof(model.DeviceCode), message);
            ModelState.AddModelError(string.Empty, message);
        }
        if (edit && d.ParcelId.HasValue && d.GardenId != model.AssignedGardenId) ModelState.AddModelError(nameof(model.AssignedGardenId), "Thiết bị đang gắn với lô. Cần tháo khỏi lô trước khi đổi vườn.");
        if (!ModelState.IsValid) return EditorForm(await Populate(model));
        await using var transaction = await db.Database.BeginTransactionAsync();
        d.DeviceCode = model.DeviceCode; d.DeviceType = model.DeviceType.Trim(); d.GardenId = model.AssignedGardenId;
        d.Description = model.Description?.Trim(); d.Status = model.Disabled ? "Disabled" : edit && d.Status != "Disabled" ? d.Status : "Pending";
        d.UpdatedAt = DateTime.UtcNow; d.UpdatedBy = User.Identity?.Name;
        if (!edit) { d.CreatedBy = User.Identity?.Name; db.Devices.Add(d); }
        try
        {
            await HttpContext.RecordAuditAsync(edit ? "UPDATE" : "CREATE", User.Identity?.Name ?? "Unknown", $"{(edit ? "Cập nhật" : "Đăng ký")} thiết bị {d.DeviceCode}; vườn #{d.GardenId}; {(model.Disabled ? "ngừng sử dụng" : "cho phép kết nối")}.");
            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(); db.ChangeTracker.Clear();
            ModelState.AddModelError("", "Không lưu được thiết bị. Kiểm tra mã trùng hoặc dữ liệu vừa thay đổi và thử lại.");
            return EditorForm(await Populate(model));
        }
        TempData["SuccessMessage"] = "Đã lưu thiết bị. Trạng thái kết nối được xác định từ dữ liệu thực nhận.";
        return IsEditorRequest ? NoContent() : RedirectToAction(nameof(Index));
    }
    private bool IsEditorRequest => Request.Headers["X-IGMS-Editor"] == "1";

    private IActionResult EditorForm(DeviceCreateViewModel model) =>
        IsEditorRequest ? PartialView("_DeviceForm", model) : View("Create", model);

    private async Task<DeviceCreateViewModel> Populate(DeviceCreateViewModel m)
    {
        m.Gardens = await db.Gardens.Where(g => !g.IsDeleted).OrderBy(g => g.Name).Select(g => new SelectListItem(g.Name, g.Id.ToString())).ToListAsync(); return m;
    }
}
