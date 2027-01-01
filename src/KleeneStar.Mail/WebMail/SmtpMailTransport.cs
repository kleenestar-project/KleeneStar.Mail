using System;
using System.IO;
using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;

namespace KleeneStar.Mail.WebMail
{
    /// <summary>
    /// Hands mails to an SMTP server through the framework's <see cref="SmtpClient"/>, one
    /// connection per mail.
    /// </summary>
    /// <remarks>
    /// A refusal of a recipient or of the mail with a 5xx code is permanent; everything else -
    /// a server that is down, a timeout, a 4xx code, a refused sign-in an administrator can
    /// still correct - is tried again.
    /// </remarks>
    public sealed class SmtpMailTransport : IMailTransport
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public SmtpMailTransport()
        {
        }

        /// <summary>
        /// Sends a mail.
        /// </summary>
        /// <param name="settings">The mail server and the sender.</param>
        /// <param name="envelope">The mail.</param>
        /// <exception cref="MailTransportException">The mail server refused the mail or could
        /// not be reached.</exception>
        public void Send(MailSettings settings, MailEnvelope envelope)
        {
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(envelope);

            if (!settings.IsConfigured)
            {
                throw new MailTransportException("No mail server is configured.", false);
            }

            using var message = Build(settings, envelope);

            try
            {
                using var client = new SmtpClient(settings.Host, settings.EffectivePort)
                {
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    EnableSsl = settings.Security == MailSecurity.StartTls,
                    Timeout = (int)settings.Timeout.TotalMilliseconds,
                    UseDefaultCredentials = false
                };

                if (!string.IsNullOrWhiteSpace(settings.UserName))
                {
                    client.Credentials = new NetworkCredential(settings.UserName, settings.Password ?? string.Empty);
                }

                client.Send(message);
            }
            catch (SmtpFailedRecipientException ex)
            {
                // the server will not take the mail for this recipient, however often it is offered
                throw new MailTransportException($"The mail server refused the recipient: {(int)ex.StatusCode} {ex.Message}", IsPermanent(ex.StatusCode), ex);
            }
            catch (SmtpException ex)
            {
                throw new MailTransportException($"The mail server refused the mail: {Describe(ex)}", IsPermanent(ex.StatusCode), ex);
            }
            catch (Exception ex) when (ex is SocketException or IOException or TimeoutException or AuthenticationException or InvalidOperationException)
            {
                throw new MailTransportException($"The mail server could not be reached: {ex.Message}", false, ex);
            }
        }

        /// <summary>
        /// Builds the message.
        /// </summary>
        /// <param name="settings">The sender.</param>
        /// <param name="envelope">The mail.</param>
        /// <returns>The message; the caller disposes it.</returns>
        internal static MailMessage Build(MailSettings settings, MailEnvelope envelope)
        {
            var domain = settings.From[(settings.From.LastIndexOf('@') + 1)..];
            var message = new MailMessage
            {
                From = new MailAddress(settings.From, settings.FromName, Encoding.UTF8),
                Subject = MailAddresses.OneLine(envelope.Subject, 998),
                SubjectEncoding = Encoding.UTF8,
                Body = envelope.Body ?? string.Empty,
                BodyEncoding = Encoding.UTF8,
                IsBodyHtml = false
            };

            foreach (var to in envelope.To)
            {
                message.To.Add(new MailAddress(to));
            }

            if (MailAddresses.IsAddress(envelope.ReplyTo))
            {
                message.ReplyToList.Add(new MailAddress(envelope.ReplyTo));
            }

            // the same id on every attempt, so a mail that reached the server before a timeout
            // can be recognized as the same mail
            message.Headers.Add("Message-ID", $"<{envelope.Id:N}@{domain}>");
            message.Headers.Add("Auto-Submitted", "auto-generated");

            return message;
        }

        /// <summary>
        /// Determines whether a status code refuses the mail for good.
        /// </summary>
        /// <param name="code">The status code.</param>
        /// <returns><see langword="true"/> for a refusal of the recipient or the mail.</returns>
        internal static bool IsPermanent(SmtpStatusCode code)
        {
            return code is SmtpStatusCode.MailboxUnavailable
                or SmtpStatusCode.UserNotLocalTryAlternatePath
                or SmtpStatusCode.ExceededStorageAllocation
                or SmtpStatusCode.MailboxNameNotAllowed
                or SmtpStatusCode.TransactionFailed;
        }

        /// <summary>
        /// Describes an SMTP failure with the cause the framework wraps.
        /// </summary>
        private static string Describe(SmtpException ex)
        {
            return ex.InnerException is null
                ? $"{(int)ex.StatusCode} {ex.Message}"
                : $"{(int)ex.StatusCode} {ex.Message} ({ex.InnerException.Message})";
        }
    }
}
