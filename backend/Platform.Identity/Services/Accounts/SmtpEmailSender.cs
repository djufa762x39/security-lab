using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Platform.Identity.Interfaces.Accounts;

namespace Platform.Identity.Services.Accounts;

public sealed class SmtpEmailSender(
    IConfiguration configuration,
    IHostEnvironment environment) : IEmailSender
{
    public async Task<bool> SendAsync(
        string recipient,
        string subject,
        string body,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var host = configuration["Email:Smtp:Host"];
        var fromAddress = configuration["Email:FromAddress"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(fromAddress))
            return false;

        var port = configuration.GetValue("Email:Smtp:Port", 587);
        var enableSsl = configuration.GetValue("Email:Smtp:EnableSsl", true);
        var userName = configuration["Email:Smtp:User"];
        var password = configuration["Email:Smtp:Password"];

        if (!enableSsl && !IsInsecureLocalMailpitAllowed(host, userName, password))
            return false;
        try
        {
            using var message = new MailMessage(fromAddress, recipient, subject, body);
            using var client = new SmtpClient(host, port)
            {
                EnableSsl = enableSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network
            };

            if (!string.IsNullOrEmpty(userName))
                client.Credentials = new NetworkCredential(userName, password);

            await client.SendMailAsync(message, ct);

            return true;
        }
        catch (Exception ex) when (ex is SmtpException or InvalidOperationException or ArgumentException or SocketException)
        {
            ct.ThrowIfCancellationRequested();
            return false;
        }
    }

    private bool IsInsecureLocalMailpitAllowed(
        string host,
        string? userName,
        string? password)
    {
        if (!environment.IsDevelopment()
            || !configuration.GetValue("Email:Smtp:AllowInsecureLocalMailpit", false)
            || !string.IsNullOrEmpty(userName)
            || !string.IsNullOrEmpty(password))
        {
            return false;
        }

        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        return IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
    }
}
