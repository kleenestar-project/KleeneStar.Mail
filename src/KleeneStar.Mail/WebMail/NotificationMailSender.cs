using KleeneStar.Core.WebManager;
using KleeneStar.Mail.WebManager;

namespace KleeneStar.Mail.WebMail
{
    /// <summary>
    /// Sends the notifications of the core through the outbox of this plugin, with its retries.
    /// </summary>
    public sealed class NotificationMailSender : INotificationMailSender
    {
        /// <summary>
        /// Initializes a new instance of the class. Invoked by WebExpress via reflection.
        /// </summary>
        public NotificationMailSender()
        {
        }

        /// <summary>
        /// Gets whether a mail server is configured.
        /// </summary>
        public bool IsAvailable => MailHub.Settings?.IsConfigured == true;

        /// <summary>
        /// Puts a mail into the outbox.
        /// </summary>
        /// <param name="key">Identifies the mail, so that it is sent once.</param>
        /// <param name="recipient">The address.</param>
        /// <param name="subject">The subject.</param>
        /// <param name="body">The text.</param>
        public void Send(string key, string recipient, string subject, string body)
        {
            MailHub.MailManager.Enqueue(new MailRequest
            {
                Key = key,
                Recipients = [recipient],
                Subject = subject,
                Body = body,
                Source = "notification"
            });
        }
    }
}
