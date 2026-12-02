using Microsoft.Extensions.Logging;

namespace Platform.Identity.Helpers.Accounts;

public static class EmailDeliveryLogging
{
    // SMTP exceptions can contain transport details; keep them out of logs because mail bodies carry bearer tokens.
    public static void ConfirmationFailed(
        ILogger logger, Guid? accountId)
    {
        logger.LogError(
            "Email confirmation delivery failed for account {AccountId}.",
            accountId);
    }

    public static void ConfirmationRequestFailed(ILogger logger)
    {
        logger.LogError("Email confirmation delivery failed.");
    }

    public static void SessionNotificationFailed(
         ILogger logger, Guid accountId)
    {
        logger.LogError(
            "New-session notification delivery failed for account {AccountId}.",
            accountId);
    }
}
