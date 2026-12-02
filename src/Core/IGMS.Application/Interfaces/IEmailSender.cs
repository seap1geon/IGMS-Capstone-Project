namespace IGMS.Application.Interfaces;

/// <summary>
/// Interface for sending transactional emails (password reset, notifications, account verification).
/// </summary>
public interface IEmailSender
{
    /// <summary>
    /// Sends an email with HTML content to the specified recipient.
    /// </summary>
    Task SendEmailAsync(string toEmail, string subject, string htmlMessage);
}
