using System.Text.RegularExpressions;

namespace IGMS.Application.DTOs;

/// <summary>
/// Quy tắc tên vườn và lô dùng chung cho WebApi, WebAdmin và form: chuẩn hóa khoảng trắng, độ dài,
/// chặn tên rác và câu báo trùng tên. Kiểm tra trùng trong CSDL do controller làm (không phân biệt hoa thường).
/// </summary>
public static class EntityNameRules
{
    public const int GardenNameMin = 3;
    public const int GardenNameMax = 150;
    public const int ParcelNameMin = 2;
    public const int ParcelNameMax = 100;
    public const double ElevationMin = 0;
    public const double ElevationMax = 3500;

    /// <summary>Bỏ khoảng trắng đầu cuối và gộp nhiều khoảng trắng liền nhau thành một.</summary>
    public static string Normalize(string? value) => Regex.Replace((value ?? string.Empty).Trim(), @"\s+", " ");

    public static string? ValidateGardenName(string? name)
    {
        var value = Normalize(name);
        if (value.Length == 0) return "Hãy nhập tên vườn.";
        if (value.Length < GardenNameMin) return $"Tên vườn cần ít nhất {GardenNameMin} ký tự.";
        if (value.Length > GardenNameMax) return $"Tên vườn tối đa {GardenNameMax} ký tự.";
        // Chặn tên rác như "123", "---": tên vườn phải có ít nhất một chữ cái.
        if (!value.Any(char.IsLetter)) return "Tên vườn cần có chữ cái, không chỉ gồm số hoặc ký hiệu.";
        return null;
    }

    public static string? ValidateParcelName(string? name)
    {
        var value = Normalize(name);
        if (value.Length == 0) return "Hãy nhập tên lô.";
        if (value.Length < ParcelNameMin) return $"Tên lô cần ít nhất {ParcelNameMin} ký tự.";
        if (value.Length > ParcelNameMax) return $"Tên lô tối đa {ParcelNameMax} ký tự.";
        if (!value.Any(char.IsLetterOrDigit)) return "Tên lô cần có chữ hoặc số.";
        return null;
    }

    public static string? ValidateElevation(double? elevationMeters) =>
        elevationMeters is double value && (value < ElevationMin || value > ElevationMax)
            ? $"Độ cao ASL phải nằm trong khoảng {ElevationMin:N0} – {ElevationMax:N0} m."
            : null;

    public static string GardenDuplicateMessage(string name) => $"Tên vườn '{Normalize(name)}' đã tồn tại trong hệ thống";

    public static string ParcelDuplicateMessage(string name) => $"Lô '{Normalize(name)}' đã tồn tại trong vườn này";
}
