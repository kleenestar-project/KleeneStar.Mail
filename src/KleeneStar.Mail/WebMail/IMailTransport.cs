using System;
using System.Collections.Generic;

namespace KleeneStar.Mail.WebMail
{
    /// <summary>
    /// A mail as the transport hands it to the mail server.
    /// </summary>
    public sealed class MailEnvelope
    {
        /// <summary>
        /// Gets the message id, the same on every attempt.
        /// </summary>
        public Guid Id { get; init; }

        /// <summary>
        /// Gets the recipients.
        /// </summary>
        public IReadOnlyList<string> To { get; init; } = [];

        /// <summary>
        /// Gets the subject.
        /// </summary>
        public string Subject { get; init; }

        /// <summary>
        /// Gets the body as plain text.
        /// </summary>
        public string Body { get; init; }

        /// <summary>
        /// Gets the address replies go to, or <c>null</c> for the sender.
        /// </summary>
        public string ReplyTo { get; init; }
    }

    /// <summary>
    /// A transport refused a mail: for the time being, or - <see cref="Permanent"/> - for good,
    /// as a mail server answers a recipient it does not know.
    /// </summary>
    public sealed class MailTransportException : Exception
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        /// <param name="message">What went wrong.</param>
        /// <param name="permanent">Whether trying again cannot help.</param>
        /// <param name="inner">The cause, or <c>null</c>.</param>
        public MailTransportException(string message, bool permanent, Exception inner = null)
            : base(message, inner)
        {
            Permanent = permanent;
        }

        /// <summary>
        /// Gets whether trying again cannot help.
        /// </summary>
        public bool Permanent { get; }
    }

    /// <summary>
    /// Hands mails to a mail server.
    /// </summary>
    public interface IMailTransport
    {
        /// <summary>
        /// Sends a mail.
        /// </summary>
        /// <param name="settings">The mail server and the sender.</param>
        /// <param name="envelope">The mail.</param>
        /// <exception cref="MailTransportException">The mail server refused the mail or could
        /// not be reached.</exception>
        void Send(MailSettings settings, MailEnvelope envelope);
    }
}
