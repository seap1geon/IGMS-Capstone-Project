using IGMS.Application.DTOs.Auth;
using Microsoft.AspNetCore.Identity;

namespace IGMS.Application.Interfaces;

public record InvitationResponseDto(string UserId, bool EmailSent, string Message);

public interface IAccountInvitationService
{
    Task<InvitationResponseDto> CreateAsync(RegisterUserDto request, string actor);
    Task<InvitationResponseDto> ResendAsync(string userId, string actor);
    Task<bool> IsValidAsync(string userId, string token);
    Task<IdentityResult> ActivateAsync(string userId, string token, string password);
}
