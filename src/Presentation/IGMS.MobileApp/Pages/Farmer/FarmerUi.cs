using System.Globalization;
using System.Text;
using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

internal static class FarmerUi
{
    public static readonly Color Green = Color.FromArgb("#2E7D32");
    public static readonly Color GreenDark = Color.FromArgb("#1B5E20");
    public static readonly Color GreenSoft = Color.FromArgb("#E8F5E9");
    public static readonly Color Surface = Color.FromArgb("#F6F9F6");
    public static readonly Color Text = Color.FromArgb("#24352A");
    public static readonly Color Muted = Color.FromArgb("#66756B");

    public static bool ContainsVietnamese(string? value, string query)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (string.IsNullOrWhiteSpace(query)) return true;
        return NormalizeVietnamese(value).Contains(NormalizeVietnamese(query), StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeVietnamese(string value)
    {
        var normalized = value.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var result = new StringBuilder(normalized.Length);
        foreach (var character in normalized)
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                result.Append(character);
        return result.ToString().Normalize(NormalizationForm.FormC);
    }

    public static Label Label(string text, double size = 14, Color? color = null, FontAttributes attributes = FontAttributes.None) =>
        new() { Text = text, FontSize = size, TextColor = color ?? Text, FontAttributes = attributes };

    public static Border Card(View content, Color? stroke = null, Thickness? padding = null) => new()
    {
        Stroke = stroke ?? Color.FromArgb("#E2E8E0"),
        StrokeThickness = 1,
        StrokeShape = new RoundRectangle { CornerRadius = 12 },
        BackgroundColor = Colors.White,
        Padding = padding ?? new Thickness(12),
        Content = content
    };

    public static Border Card(View content, Color? stroke, double padding) => Card(content, stroke, new Thickness(padding));

    public static VerticalStackLayout PageHeader(string heading, string subtitle) => new()
    {
        Spacing = 3,
        Children =
        {
            new Label { Text = heading, FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = GreenDark },
            new Label { Text = subtitle, FontSize = 13, TextColor = Muted }
        }
    };

    public static RefreshView Refresh(ScrollView scroll, EventHandler refreshing)
    {
        var view = new RefreshView { RefreshColor = Green, Content = scroll };
        view.Refreshing += refreshing;
        return view;
    }

    public static RefreshView Refresh(CollectionView collection, EventHandler refreshing)
    {
        var view = new RefreshView { RefreshColor = Green, Content = collection };
        view.Refreshing += refreshing;
        return view;
    }
}
