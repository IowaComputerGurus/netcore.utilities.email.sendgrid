using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using SendGrid.Helpers.Mail;
using Xunit;

namespace ICG.NetCore.Utilities.Email.SendGrid.Tests
{
    public class DeliveryModeSendGridSenderTests
    {
        private readonly Mock<ISendGridSender> _live = new();
        private readonly InMemoryEmailOutbox _outbox = new();

        private DeliveryModeSendGridSender Create(EmailDeliveryOptions delivery, string environment = "Development")
        {
            var env = new Mock<IHostEnvironment>();
            env.Setup(e => e.EnvironmentName).Returns(environment);
            var options = Options.Create(delivery);
            _live.Setup(l => l.SendMessage(It.IsAny<string>(), It.IsAny<SendGridMessage>())).ReturnsAsync(true);
            return new DeliveryModeSendGridSender(_live.Object, options, new EmailDeliveryModeResolver(options, env.Object),
                _outbox, env.Object);
        }

        private static SendGridMessage Message()
        {
            var message = new SendGridMessage
            {
                From = new EmailAddress("from@test.com", "Sender"),
                Subject = "Welcome",
                HtmlContent = "<p>Hello</p>"
            };
            message.AddTo("to@test.com");
            message.AddCc("cc@test.com");
            message.Attachments = new List<Attachment>
            {
                new() { Filename = "file.txt", Type = "text/plain", Content = Convert.ToBase64String(new byte[] { 1, 2, 3 }) }
            };
            return message;
        }

        [Fact]
        public async Task Live_ShouldSend()
        {
            var message = Message();

            var result = await Create(new EmailDeliveryOptions()).SendMessage("key", message);

            Assert.True(result);
            _live.Verify(l => l.SendMessage("key", message), Times.Once);
            Assert.Empty(await _outbox.ListAsync());
        }

        [Fact]
        public async Task Capture_ShouldCaptureMessage_AndNotSend()
        {
            var result = await Create(new EmailDeliveryOptions { Mode = EmailDeliveryMode.Capture })
                .SendMessage("key", Message());

            Assert.True(result);
            _live.Verify(l => l.SendMessage(It.IsAny<string>(), It.IsAny<SendGridMessage>()), Times.Never);
            var captured = Assert.Single(await _outbox.ListAsync());
            Assert.Equal("SendGrid", captured.Provider);
            Assert.Equal("from@test.com", captured.From.Email);
            Assert.Equal("Sender", captured.From.Name);
            Assert.Equal("to@test.com", captured.To.Single().Email);
            Assert.Equal("cc@test.com", captured.Cc.Single().Email);
            Assert.Equal("Welcome", captured.Subject);
            Assert.Equal("<p>Hello</p>", captured.HtmlBody);
            Assert.Equal(3, Assert.Single(captured.Attachments).SizeBytes);
            Assert.Equal("application/json", captured.RawContentType);
            Assert.Contains("\"subject\":\"Welcome\"", captured.RawContent);
        }

        [Fact]
        public async Task Capture_ShouldCaptureBodies_FromMailHelperMessages()
        {
            //MailHelper stores the bodies in Contents rather than HtmlContent/PlainTextContent
            var message = MailHelper.CreateSingleEmail(new EmailAddress("from@test.com"), new EmailAddress("to@test.com"),
                "Welcome", "Hello in text", "<p>Hello in HTML</p>");

            await Create(new EmailDeliveryOptions { Mode = EmailDeliveryMode.Capture }).SendMessage("key", message);

            var captured = Assert.Single(await _outbox.ListAsync());
            Assert.Equal("<p>Hello in HTML</p>", captured.HtmlBody);
            Assert.Equal("Hello in text", captured.TextBody);
        }

        [Fact]
        public async Task CaptureAndLive_ShouldSendTheFullMessage_AfterCapturing()
        {
            var message = MailHelper.CreateSingleEmail(new EmailAddress("from@test.com"), new EmailAddress("to@test.com"),
                "Welcome", "Hello in text", "<p>Hello in HTML</p>");

            await Create(new EmailDeliveryOptions { Mode = EmailDeliveryMode.CaptureAndLive }).SendMessage("key", message);

            _live.Verify(l => l.SendMessage("key", It.Is<SendGridMessage>(m =>
                m.Serialize().Contains("Hello in HTML") && m.Serialize().Contains("Hello in text"))), Times.Once);
            Assert.Equal("<p>Hello in HTML</p>", Assert.Single(await _outbox.ListAsync()).HtmlBody);
        }

        [Fact]
        public async Task MissingApiKey_ShouldAutoCapture_OutsideProduction()
        {
            var result = await Create(new EmailDeliveryOptions()).SendMessage(null, Message());

            Assert.True(result);
            _live.Verify(l => l.SendMessage(It.IsAny<string>(), It.IsAny<SendGridMessage>()), Times.Never);
            Assert.Single(await _outbox.ListAsync());
        }

        [Fact]
        public async Task MissingApiKey_InProduction_ShouldThrowClearError()
        {
            var sender = Create(new EmailDeliveryOptions(), "Production");

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendMessage(null, Message()));

            Assert.Contains("EmailDeliveryOptions:Mode", ex.Message);
            Assert.Empty(await _outbox.ListAsync());
        }

        [Fact]
        public async Task Capture_InProduction_ShouldThrow()
        {
            var sender = Create(new EmailDeliveryOptions { Mode = EmailDeliveryMode.Capture }, "Production");

            await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendMessage("key", Message()));
            _live.Verify(l => l.SendMessage(It.IsAny<string>(), It.IsAny<SendGridMessage>()), Times.Never);
        }

        [Fact]
        public async Task CaptureAndLive_ShouldCaptureAndSend()
        {
            var message = Message();

            await Create(new EmailDeliveryOptions { Mode = EmailDeliveryMode.CaptureAndLive }).SendMessage("key", message);

            _live.Verify(l => l.SendMessage("key", message), Times.Once);
            Assert.True(Assert.Single(await _outbox.ListAsync()).SentLive);
        }

        [Fact]
        public async Task Redirect_ShouldReplaceRecipients_AndSend()
        {
            var message = Message();

            await Create(new EmailDeliveryOptions { Mode = EmailDeliveryMode.Redirect, RedirectTo = "qa@test.com" })
                .SendMessage("key", message);

            _live.Verify(l => l.SendMessage("key", message), Times.Once);
            var personalization = Assert.Single(message.Personalizations);
            Assert.Equal("qa@test.com", Assert.Single(personalization.Tos).Email);
            Assert.Null(personalization.Ccs);
            Assert.Equal("[Redirected | To: to@test.com | Cc: cc@test.com] Welcome", message.Subject);
        }
    }
}
