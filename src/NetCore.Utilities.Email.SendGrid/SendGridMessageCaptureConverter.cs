using System;
using System.Collections.Generic;
using System.Linq;
using SendGrid.Helpers.Mail;

namespace ICG.NetCore.Utilities.Email.SendGrid;

/// <summary>
///     Converts a <see cref="SendGridMessage" /> into a provider-neutral <see cref="CapturedEmail" />
/// </summary>
public static class SendGridMessageCaptureConverter
{
    /// <summary>
    ///     The provider name recorded on captured messages
    /// </summary>
    public const string ProviderName = "SendGrid";

    /// <summary>
    ///     Creates a <see cref="CapturedEmail" /> from the message, including the SendGrid JSON payload as raw content
    /// </summary>
    public static CapturedEmail ToCapturedEmail(SendGridMessage message)
    {
        var personalizations = message.Personalizations ?? new List<Personalization>();
        var captured = new CapturedEmail
        {
            Provider = ProviderName,
            From = ToAddress(message.From),
            ReplyTo = ToAddress(message.ReplyTo),
            Subject = message.Subject ?? personalizations.Select(p => p.Subject).FirstOrDefault(s => s != null),
            HtmlBody = message.HtmlContent ?? ContentOfType(message, "text/html"),
            TextBody = message.PlainTextContent ?? ContentOfType(message, "text/plain"),
            RawContent = message.Serialize(),
            RawContentType = "application/json"
        };
        captured.To.AddRange(personalizations.SelectMany(p => p.Tos ?? new List<EmailAddress>()).Select(ToAddress));
        captured.Cc.AddRange(personalizations.SelectMany(p => p.Ccs ?? new List<EmailAddress>()).Select(ToAddress));
        captured.Bcc.AddRange(personalizations.SelectMany(p => p.Bccs ?? new List<EmailAddress>()).Select(ToAddress));

        foreach (var attachment in message.Attachments ?? new List<Attachment>())
        {
            byte[] content;
            try
            {
                content = string.IsNullOrEmpty(attachment.Content)
                    ? Array.Empty<byte>()
                    : Convert.FromBase64String(attachment.Content);
            }
            catch (FormatException)
            {
                content = Array.Empty<byte>();
            }

            captured.Attachments.Add(
                CapturedEmailAttachment.FromContent(attachment.Filename, attachment.Type, content));
        }

        return captured;
    }

    //MailHelper (and SendGridMessage.Serialize) keep the bodies in Contents rather than HtmlContent/PlainTextContent
    private static string ContentOfType(SendGridMessage message, string mimeType) =>
        message.Contents?.FirstOrDefault(c => string.Equals(c.Type, mimeType, StringComparison.OrdinalIgnoreCase))?.Value;

    private static CapturedEmailAddress ToAddress(EmailAddress address) =>
        address == null ? null : new CapturedEmailAddress(address.Email, address.Name);
}
