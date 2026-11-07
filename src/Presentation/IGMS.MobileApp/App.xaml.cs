namespace IGMS.MobileApp;

public partial class App : Application
{
	public App(MainPage mainPage)
	{
		InitializeComponent();

		MainPage = new NavigationPage(mainPage)
		{
			BarBackgroundColor = Color.FromArgb("#1B5E20"),
			BarTextColor = Colors.White
		};
	}
}
