using IGMS.MobileApp.Services;

namespace IGMS.MobileApp;

// Keep the existing entry point while using the shared role workspace shell.
public sealed class FarmManagerWorkspacePage : FarmManagerTabbedPage
{
    public FarmManagerWorkspacePage(AuthService authService, FarmerService farmerService)
        : base(authService, farmerService)
    {
    }
}
