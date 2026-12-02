using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using Platform.Identity.Services.Accounts;
using Platform.Identity.Helpers.Accounts;

namespace Platform.Identity.Tests.Services.Accounts;

[TestFixture]
[Category("IDN-10")]
[Category("IDN-13")]
public sealed class SmtpEmailSenderTests
{
    [Test]
    public async Task SendAsync_ProductionWithPlaintext_ShouldReturnFalse()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var sender = CreateSender(
            "Production",
            port: port,
            enableSsl: false,
            allowInsecureLocalMailpit: true,
            host: "127.0.0.1");

        // Act
        var sent = await sender.SendAsync(
            "to@example.test", "subject", "body");

        // Assert
        Assert.That(sent, Is.False);
        Assert.That(listener.Pending(), Is.False);
    }

    [Test]
    public async Task SendAsync_DevelopmentWithoutMailpitOptIn_ShouldReturnFalse()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var sender = CreateSender(
            "Development",
            port: port,
            enableSsl: false,
            host: "127.0.0.1");
        // Act
        var sent = await sender.SendAsync(
            "to@example.test", "subject", "body");

        // Assert
        Assert.That(sent, Is.False);
        Assert.That(listener.Pending(), Is.False);
    }

    [Test]
    public async Task SendAsync_DevelopmentWithNonLoopbackHost_ShouldReturnFalse()
    {
        // Arrange
        var sender = CreateSender(
            "Development",
            port: 1025,
            enableSsl: false,
            allowInsecureLocalMailpit: true,
            host: "smtp.example.test");

        // Act
        var sent = await sender.SendAsync(
            "to@example.test", "subject", "body");

        // Assert
        Assert.That(sent, Is.False);
    }

    [Test]
    public async Task SendAsync_DevelopmentPlaintextWithCredentials_ShouldReturnFalse()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var sender = CreateSender(
            "Development",
            port: port,
            enableSsl: false,
            allowInsecureLocalMailpit: true,
            host: "127.0.0.1",
            userName: "smtp-user",
            password: "smtp-password");

        // Act
        var sent = await sender.SendAsync(
            "to@example.test", "subject", "body");

        // Assert
        Assert.That(sent, Is.False);
        Assert.That(listener.Pending(), Is.False);
    }

    [Test]
    public async Task SendAsync_DevelopmentWithMailpitOptIn_ShouldConnectToLocalSmtp()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = RejectMailFromAsync(listener);

        var sender = CreateSender(
            "Development",
            port,
            enableSsl: false,
            allowInsecureLocalMailpit: true,
            host: "127.0.0.1");

        // Act
        var sent = await sender.SendAsync(
            "to@example.test", "subject", "body");

        await server;

        // Assert
        Assert.That(sent, Is.False);
    }

    [Test]
    public async Task SendAsync_ProductionWithTls_ShouldRequestStartTls()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = RequireStartTlsAsync(listener);

        var sender = CreateSender(
            "Production",
            port,
            enableSsl: true,
            host: "127.0.0.1");

        // Act
        var sent = await sender.SendAsync(
            "to@example.test", "subject", "body");

        var startTlsRequested = await server;

        // Assert
        Assert.That(sent, Is.False);
        Assert.That(startTlsRequested, Is.True);
    }

    [Test]
    public async Task SendAsync_ServerClosesConnection_ShouldReturnFalse()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = CloseConnectionWithoutGreetingAsync(listener);

        var sender = CreateSender(
            "Production",
            port,
            enableSsl: true,
            host: "127.0.0.1");

        // Act
        var sent = await sender.SendAsync(
            "to@example.test", "subject", "body");

        await server;

        // Assert
        Assert.That(sent, Is.False);
    }

    [Test]
    public async Task SendAsync_ServerRejectsMail_ShouldReturnFalse()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = RejectMailFromAsync(listener);

        var sender = CreateSender(
            "Development",
            port,
            enableSsl: false,
            allowInsecureLocalMailpit: true,
            host: "127.0.0.1");

        // Act
        var sent = await sender.SendAsync(
            "to@example.test", "subject", "body");

        await server;

        // Assert
        Assert.That(sent, Is.False);
    }

    [Test]
    public void ConfirmationFailed_WhenDeliveryFails_ShouldLogOnlySafeInformation()
    {
        // Arrange
        var accountId = Guid.NewGuid();
        var logger = new Mock<ILogger<SmtpEmailSender>>();

        // Act
        EmailDeliveryLogging.ConfirmationFailed(
            logger.Object, accountId);

        // Assert
        logger.Verify(
            x => x.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) =>
                state != null &&
                state.ToString() ==
                $"Email confirmation delivery failed for account {accountId}."),
                It.Is<Exception?>(exception => exception == null),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);

        logger.VerifyNoOtherCalls();
    }

    private static SmtpEmailSender CreateSender(
        string environment,
        int port,
        bool enableSsl,
        bool allowInsecureLocalMailpit = false,
        string host = "localhost",
        string? userName = null,
        string? password = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Email:Smtp:Host"] = host,
            ["Email:Smtp:Port"] = port.ToString(),
            ["Email:Smtp:EnableSsl"] = enableSsl.ToString(),
            ["Email:Smtp:AllowInsecureLocalMailpit"] = allowInsecureLocalMailpit.ToString(),
            ["Email:Smtp:User"] = userName,
            ["Email:Smtp:Password"] = password,
            ["Email:FromAddress"] = "sender@example.test"
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var hostEnvironment = new Mock<IHostEnvironment>();
        hostEnvironment.SetupGet(environment => environment.EnvironmentName).Returns(environment);

        return new SmtpEmailSender(configuration, hostEnvironment.Object);
    }

    private static async Task RejectMailFromAsync(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
        await using var writer = new StreamWriter(stream, Encoding.ASCII, 1024, true)
        {
            AutoFlush = true,
            NewLine = "\r\n"
        };

        await writer.WriteLineAsync("220 localhost");
        var greeting = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(greeting, Does.StartWith("EHLO "));
        await writer.WriteLineAsync("250 localhost");

        var mailFrom = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(mailFrom, Does.StartWith("MAIL FROM:"));
        await writer.WriteLineAsync("550 sender rejected");
    }

    private static async Task<bool> RequireStartTlsAsync(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
        await using var writer = new StreamWriter(stream, Encoding.ASCII, 1024, true)
        {
            AutoFlush = true,
            NewLine = "\r\n"
        };

        await writer.WriteLineAsync("220 localhost");
        var greeting = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(greeting, Does.StartWith("EHLO "));
        await writer.WriteLineAsync("250-localhost");
        await writer.WriteLineAsync("250-STARTTLS");
        await writer.WriteLineAsync("250 SIZE 100000");

        var startTls = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
        if (!string.Equals(startTls, "STARTTLS", StringComparison.OrdinalIgnoreCase))
            return false;

        await writer.WriteLineAsync("220 Begin TLS negotiation");
        return true;
    }

    private static async Task CloseConnectionWithoutGreetingAsync(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
    }
}
