using System.Net;
using System.Net.Mail;

using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Settings;

namespace WebWayCMS.Identity;

/// <summary>
/// Real <see cref="IEmailSender"/> built on the BCL's <see cref="SmtpClient"/> (no extra package).
/// Registered unconditionally; it only fails if a send is attempted while <c>Smtp:Host</c> is unset.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly SmtpOptions _options;
    private readonly Func<SmtpClient> _clientFactory;
    private readonly ISiteSettings? _siteSettings;

    public SmtpEmailSender(IOptions<SmtpOptions> options)
        : this(options, static () => new SmtpClient(), null)
    {
    }

    public SmtpEmailSender(IOptions<SmtpOptions> options, Func<SmtpClient>? clientFactory)
        : this(options, clientFactory ?? throw new ArgumentNullException(nameof(clientFactory)), null)
    {
    }

    internal SmtpEmailSender(IOptions<SmtpOptions> options, Func<SmtpClient>? clientFactory, ISiteSettings? siteSettings)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _clientFactory = clientFactory ?? (static () => new SmtpClient());
        _siteSettings = siteSettings;
    }

    private SmtpOptions Effective()
    {
        if (_siteSettings == null)
            return _options;
        var options = new SmtpOptions
        {
            Host = _siteSettings.Get("Smtp:Host") ?? _options.Host,
            EnableSsl = bool.TryParse(_siteSettings.Get("Smtp:EnableSsl"), out var ssl) ? ssl : _options.EnableSsl,
            UserName = _siteSettings.Get("Smtp:UserName") ?? _options.UserName,
            Password = _siteSettings.Get("Smtp:Password") ?? _options.Password,
            FromAddress = _siteSettings.Get("Smtp:FromAddress") ?? _options.FromAddress,
            FromName = _siteSettings.Get("Smtp:FromName") ?? _options.FromName,
            Port = int.TryParse(_siteSettings.Get("Smtp:Port"), out var port) ? port : _options.Port
        };
        return options;
    }

    public async Task SendEmailAsync(string email, string subject, string htmlMessage)
    {
        var options = Effective();
        if (string.IsNullOrWhiteSpace(options.Host))
        {
            throw new InvalidOperationException(
                "SMTP is not configured. Set the 'Smtp:Host' configuration key to enable email delivery.");
        }

        if (string.IsNullOrWhiteSpace(options.FromAddress))
        {
            throw new InvalidOperationException(
                "SMTP 'FromAddress' is not configured. Set the 'Smtp:FromAddress' configuration key to enable email delivery.");
        }

        using var message = new MailMessage
        {
            From = new MailAddress(options.FromAddress!, options.FromName),
            Subject = subject,
            Body = htmlMessage,
            IsBodyHtml = true,
        };
        message.To.Add(email);

        using var client = _clientFactory();
        client.Host = options.Host;
        client.Port = options.Port;
        client.EnableSsl = options.EnableSsl;

        if (!string.IsNullOrEmpty(options.UserName))
        {
            client.Credentials = new NetworkCredential(options.UserName, options.Password);
        }

        await client.SendMailAsync(message);
    }
}
