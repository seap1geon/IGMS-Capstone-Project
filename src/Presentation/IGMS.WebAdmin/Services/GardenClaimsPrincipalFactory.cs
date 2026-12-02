using System.Security.Claims;
using IGMS.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace IGMS.WebAdmin.Services;

public sealed class GardenClaimsPrincipalFactory : UserClaimsPrincipalFactory<ApplicationUser, ApplicationRole>
{
    public GardenClaimsPrincipalFactory(UserManager<ApplicationUser> users, RoleManager<ApplicationRole> roles,
        IOptions<IdentityOptions> options) : base(users, roles, options) { }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        if (user.AssignedGardenId.HasValue)
            identity.AddClaim(new Claim("garden_id", user.AssignedGardenId.Value.ToString()));
        return identity;
    }
}
