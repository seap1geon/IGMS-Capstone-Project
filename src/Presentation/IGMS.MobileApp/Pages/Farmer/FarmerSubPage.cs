using Microsoft.Maui.Controls.Shapes;

namespace IGMS.MobileApp;

public abstract class FarmerSubPage : ContentPage
{
    protected VerticalStackLayout PageBody { get; }

    protected FarmerSubPage(string title, string subtitle, string icon = "🌿")
    {
        Title = title;
        BackgroundColor = FarmerUi.Surface;
        NavigationPage.SetHasNavigationBar(this, false);

        var backButton = new Border
        {
            Stroke = Color.FromArgb("#81C784"),
            BackgroundColor = Color.FromArgb("#2E7D32"),
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(12, 8),
            VerticalOptions = LayoutOptions.Center,
            Content = new Label
            {
                Text = "←  Quay lại",
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White
            }
        };
        backButton.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await GoBackAsync()) });

        var header = new Border
        {
            Stroke = Colors.Transparent,
            BackgroundColor = FarmerUi.GreenDark,
            Padding = new Thickness(14, 10),
            Content = new HorizontalStackLayout
            {
                Spacing = 12,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    backButton,
                    new VerticalStackLayout
                    {
                        Spacing = 2,
                        VerticalOptions = LayoutOptions.Center,
                        Children =
                        {
                            new Label { Text = $"{icon}  {title}", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 },
                            new Label { Text = subtitle, FontSize = 11, TextColor = Color.FromArgb("#C8E6C9"), LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 }
                        }
                    }
                }
            }
        };

        PageBody = new VerticalStackLayout
        {
            Padding = new Thickness(20, 18, 20, 28),
            Spacing = 14
        };
        Content = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children =
            {
                header,
                new ScrollView { Content = PageBody }
            }
        };
        ((Grid)Content).SetRow(((Grid)Content).Children[1], 1);
    }

    protected async Task GoBackAsync()
    {
        if (Navigation.NavigationStack.Count > 1)
            await Navigation.PopAsync();
    }

    protected override bool OnBackButtonPressed()
    {
        _ = GoBackAsync();
        return true;
    }
}
