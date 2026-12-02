namespace Platform.Identity.Interfaces.Accounts;

public interface IEmailSender
{
    Task<bool> SendAsync(
        string recipient,
        string subject,
        string body,
        CancellationToken ct = default);
}
