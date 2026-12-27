using KleeneStar.Core;
using KleeneStar.Mail.WebMail;
using KleeneStar.Mail.WebMail.Inbound;
using KleeneStar.Mail.WebManager;
using WebExpress.WebCore.WebComponent;

namespace KleeneStar.Mail
{
    /// <summary>
    /// The plugin's own entry to what its pages, endpoints, action and worker share: the mail
    /// manager, the settings in effect and the transport. Set up by the plugin; tests replace
    /// the settings and the transport.
    /// </summary>
    public static class MailHub
    {
        private static MailManager _mailManager;
        private static InboundMailManager _inboundMailManager;

        /// <summary>
        /// Gets the component hub the plugin's manager is registered with.
        /// </summary>
        public static IComponentHub ComponentHub { get; internal set; }

        /// <summary>
        /// Gets the manager of the outbox.
        /// </summary>
        public static IMailManager MailManager => _mailManager ??= (ComponentHub ?? CoreHub.ComponentHub)?.GetComponentManager<MailManager>();

        /// <summary>
        /// Gets the intake of incoming mail.
        /// </summary>
        public static IInboundMailManager InboundMailManager => _inboundMailManager ??= (ComponentHub ?? CoreHub.ComponentHub)?.GetComponentManager<InboundMailManager>();

        /// <summary>
        /// Gets or sets the mailbox the intake reads.
        /// </summary>
        public static ImapSettings Imap { get; set; } = new();

        /// <summary>
        /// Gets or sets what opens the mailbox.
        /// </summary>
        public static IMailboxClient Mailbox { get; set; } = new ImapClient();

        /// <summary>
        /// Gets or sets the settings in effect: the mail server and the retry policy.
        /// </summary>
        public static MailSettings Settings { get; set; } = new();

        /// <summary>
        /// Gets or sets the transport that hands a mail to the mail server.
        /// </summary>
        public static IMailTransport Transport { get; set; } = new SmtpMailTransport();
    }
}
