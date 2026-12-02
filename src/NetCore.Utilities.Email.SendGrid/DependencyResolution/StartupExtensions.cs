using ICG.NetCore.Utilities.Email;
using ICG.NetCore.Utilities.Email.SendGrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>
    /// Extension methods to make DI easier
    /// </summary>
    public static class StartupExtensions
    {
        /// <summary>
        ///     Registers the items included in the ICG AspNetCore Utilities project for Dependency Injection
        /// </summary>
        /// <param name="services">Your existing services collection</param>
        /// <param name="configuration">The configuration instance to load settings</param>
        public static void UseIcgNetCoreUtilitiesEmailSendGrid(this IServiceCollection services, IConfiguration configuration)
        {
            //Register internal services
            services.UseIcgNetCoreUtilitiesEmail(configuration);

            //Bind additional services
            services.AddTransient<IEmailService, SendGridService>();
            services.AddTransient<ISendGridMessageBuilder, SendGridMessageBuilder>();
            services.AddTransient<SendGridSender>();
            services.AddTransient<ISendGridSender>(sp => new DeliveryModeSendGridSender(
                sp.GetRequiredService<SendGridSender>(),
                sp.GetRequiredService<IOptions<EmailDeliveryOptions>>(),
                sp.GetRequiredService<IEmailDeliveryModeResolver>(),
                sp.GetRequiredService<IEmailOutbox>(),
                sp.GetService<IHostEnvironment>(),
                sp.GetService<ILogger<DeliveryModeSendGridSender>>()));
            services.Configure<SendGridServiceOptions>(configuration.GetSection(nameof(SendGridServiceOptions)));
        }
    }
}