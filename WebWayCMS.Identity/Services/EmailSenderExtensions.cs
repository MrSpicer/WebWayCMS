using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Logging;

namespace WebWayCMS.Identity;

/// <summary>
/// Non-fatal sending for the account pages: an unreachable or misconfigured SMTP server must not turn a
/// registration or password reset into an error page after the account change already happened. The user
/// can retry through "Resend email confirmation" / "Forgot password" once mail works again.
/// </summary>
public static class EmailSenderExtensions
{
    /// <summary>
    /// Sends the message and returns <c>true</c>, or logs the failure (the account id when known, else
    /// the recipient; plus the subject and the thrown error — never the body, which carries a
    /// confirmation or reset token) and returns <c>false</c>. Never throws.
    /// </summary>
    public static async Task<bool> TrySendEmailAsync(
        this IEmailSender sender,
        string email,
        string subject,
        string htmlMessage,
        ILogger logger,
        string? accountId = null)
    {
        ArgumentNullException.ThrowIfNull(sender);
        ArgumentNullException.ThrowIfNull(logger);

        try
        {
            await sender.SendEmailAsync(email, subject, htmlMessage);
            return true;
        }
        catch (Exception ex)
        {
            if (accountId is null)
            {
                logger.LogError(ex, "Failed to send email '{Subject}' to {Email}.", subject, email);
            }
            else
            {
                logger.LogError(ex, "Failed to send email '{Subject}' for account {AccountId}.", subject, accountId);
            }

            return false;
        }
    }
}
