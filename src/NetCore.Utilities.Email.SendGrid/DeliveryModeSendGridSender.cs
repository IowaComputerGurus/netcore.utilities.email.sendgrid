using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SendGrid.Helpers.Mail;

namespace ICG.NetCore.Utilities.Email.SendGrid;

/// <summary>
///     An <see cref="ISendGridSender" /> that honors <see cref="EmailDeliveryOptions" />, capturing and/or redirecting
///     messages before handing them to the live <see cref="SendGridSender" />.
/// </summary>
public class DeliveryModeSendGridSender : ISendGridSender
{
    private readonly ISendGridSender _liveSender;
    private readonly IOptions<EmailDeliveryOptions> _deliveryOptions;
    private readonly IEmailDeliveryModeResolver _modeResolver;
    private readonly IEmailOutbox _outbox;
    private readonly IHostEnvironment _hostEnvironment;
    private readonly ILogger<DeliveryModeSendGridSender> _logger;

    /// <summary>
    ///     Creates the sender
    /// </summary>
    /// <param name="liveSender">The sender used for live delivery, normally <see cref="SendGridSender" /></param>
    /// <param name="deliveryOptions">Delivery options</param>
    /// <param name="modeResolver">Resolves the effective delivery mode</param>
    /// <param name="outbox">Where captured messages are stored</param>
    /// <param name="hostEnvironment">The host environment (optional)</param>
    /// <param name="logger">Logger (optional)</param>
    public DeliveryModeSendGridSender(ISendGridSender liveSender, IOptions<EmailDeliveryOptions> deliveryOptions,
        IEmailDeliveryModeResolver modeResolver, IEmailOutbox outbox, IHostEnvironment hostEnvironment = null,
        ILogger<DeliveryModeSendGridSender> logger = null)
    {
        _liveSender = liveSender;
        _deliveryOptions = deliveryOptions;
        _modeResolver = modeResolver;
        _outbox = outbox;
        _hostEnvironment = hostEnvironment;
        _logger = logger ?? NullLogger<DeliveryModeSendGridSender>.Instance;
    }

    /// <inheritdoc />
    public async Task<bool> SendMessage(string apiKey, SendGridMessage message)
    {
        var configured = !string.IsNullOrWhiteSpace(apiKey);
        var mode = _modeResolver.Resolve(SendGridMessageCaptureConverter.ProviderName, configured);

        switch (mode)
        {
            case EmailDeliveryMode.Capture:
                await CaptureAsync(message, mode, false);
                return true;
            case EmailDeliveryMode.CaptureAndLive:
                await CaptureAsync(message, mode, true);
                return await SendLiveAsync(apiKey, message);
            case EmailDeliveryMode.Redirect:
                Redirect(message);
                return await SendLiveAsync(apiKey, message);
            default:
                return await SendLiveAsync(apiKey, message);
        }
    }

    private Task<bool> SendLiveAsync(string apiKey, SendGridMessage message)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException(
                "SendGrid API key is not configured (SendGridServiceOptions:SendGridApiKey or the requested AdditionalApiKeys entry). " +
                "For local development, CI or AI agents set EmailDeliveryOptions:Mode to 'Capture' to run without secrets.");
        return _liveSender.SendMessage(apiKey, message);
    }

    private async Task CaptureAsync(SendGridMessage message, EmailDeliveryMode mode, bool sentLive)
    {
        var captured = SendGridMessageCaptureConverter.ToCapturedEmail(message);
        captured.DeliveryMode = mode;
        captured.SentLive = sentLive;
        captured.EnvironmentName = _hostEnvironment?.EnvironmentName;
        await _outbox.SaveAsync(captured);
        _logger.LogWarning("Captured email {EmailId} '{Subject}' to {To} ({Mode}); see the email outbox",
            captured.Id, captured.Subject, string.Join(", ", captured.To.Select(t => t.Email)), mode);
    }

    private void Redirect(SendGridMessage message)
    {
        var redirectTo = _deliveryOptions.Value.RedirectTo;
        var personalizations = message.Personalizations ?? new List<Personalization>();
        var subject = message.Subject ?? personalizations.Select(p => p.Subject).FirstOrDefault(s => s != null);

        message.Subject = EmailRedirectHelper.BuildRedirectedSubject(subject,
            personalizations.SelectMany(p => p.Tos ?? new List<EmailAddress>()).Select(a => a.Email),
            personalizations.SelectMany(p => p.Ccs ?? new List<EmailAddress>()).Select(a => a.Email),
            personalizations.SelectMany(p => p.Bccs ?? new List<EmailAddress>()).Select(a => a.Email));
        message.Personalizations = new List<Personalization>
        {
            new() { Tos = new List<EmailAddress> { new(redirectTo) } }
        };
        _logger.LogWarning("Redirecting email '{Subject}' to {RedirectTo}", message.Subject, redirectTo);
    }
}
