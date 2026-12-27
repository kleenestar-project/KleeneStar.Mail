using KleeneStar.Core;
using KleeneStar.Mail.WebMail;
using KleeneStar.Model;
using KleeneStar.Model.Entities;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using WebExpress.WebCore;
using WebExpress.WebCore.WebComponent;

namespace KleeneStar.Mail.WebManager
{
    /// <summary>
    /// The outbox: records mails, sends them through <see cref="MailHub.Transport"/> with the
    /// settings of <see cref="MailHub.Settings"/>, and tries again after 1, 5, 15, 60 and 240
    /// minutes while the mail server is not reachable.
    /// </summary>
    /// <remarks>
    /// Without a mail server nothing is tried: the mails wait, and go out once one is
    /// configured. A permanent refusal - an unknown recipient - gives a mail up at once.
    /// </remarks>
    public sealed class MailManager : IMailManager
    {
        /// <summary>
        /// The most mails one pass tries.
        /// </summary>
        public const int BatchSize = 20;

        /// <summary>
        /// The longest body kept, in characters.
        /// </summary>
        public const int MaxBody = 1_000_000;

        private static readonly TimeSpan[] _backoff =
        [
            TimeSpan.FromMinutes(1),
            TimeSpan.FromMinutes(5),
            TimeSpan.FromMinutes(15),
            TimeSpan.FromMinutes(60),
            TimeSpan.FromMinutes(240)
        ];

        private readonly string _worker = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";
        private readonly IHttpServerContext _httpServerContext;

        /// <summary>
        /// Initializes a new instance of the manager. Invoked by WebExpress via reflection.
        /// </summary>
        /// <param name="componentHub">The component hub.</param>
        /// <param name="httpServerContext">The HTTP server context, for the log.</param>
        [SuppressMessage("CodeQuality", "IDE0051:Remove unused private members", Justification = "Used via reflection.")]
        private MailManager(IComponentHub componentHub, IHttpServerContext httpServerContext)
        {
            _httpServerContext = httpServerContext;
        }

        /// <summary>
        /// Records a mail in the outbox; the worker sends it.
        /// </summary>
        /// <param name="request">The mail.</param>
        /// <returns>The mail recorded - for a known key the one recorded before.</returns>
        /// <exception cref="ArgumentException">The request names no valid recipient.</exception>
        public MailMessage Enqueue(MailRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);

            var recipients = MailAddresses.Normalize(request.Recipients);

            if (recipients.Count == 0)
            {
                throw new ArgumentException("The mail names no valid recipient.", nameof(request));
            }

            if (recipients.Count > MailAddresses.MaxRecipients)
            {
                throw new ArgumentException($"A mail goes to {MailAddresses.MaxRecipients} recipients at most.", nameof(request));
            }

            var body = request.Body ?? string.Empty;
            var now = DateTime.UtcNow;

            return ModelHub.AddMailMessage(new MailMessage
            {
                Id = Guid.NewGuid(),
                Key = string.IsNullOrWhiteSpace(request.Key) ? null : request.Key.Trim(),
                Recipients = string.Join(", ", recipients),
                Subject = MailAddresses.OneLine(WithKey(request), 998),
                Body = body.Length > MaxBody ? body[..MaxBody] : body,
                Source = MailAddresses.OneLine(request.Source, 64),
                WorkspaceId = request.WorkspaceId,
                ObjectId = request.ObjectId,
                State = MailMessageState.Pending,
                NextAttempt = now,
                Created = now
            });
        }

        /// <summary>
        /// Names the object in the subject, so a reply finds it even when its references are gone.
        /// </summary>
        private static string WithKey(MailRequest request)
        {
            var subject = request.Subject ?? string.Empty;

            if (request.ObjectId is not Guid objectId || MailHub.Imap?.IsConfigured != true)
            {
                return subject;
            }

            var key = CoreHub.ObjectManager.GetObject(objectId)?.Key;

            return key is null || subject.Contains($"[{key}]", StringComparison.OrdinalIgnoreCase) ? subject : $"{subject} [{key}]";
        }

        /// <summary>
        /// Sends the mails that are due.
        /// </summary>
        /// <param name="now">The current time (UTC).</param>
        /// <returns>How many mails were tried.</returns>
        public int ProcessDue(DateTime now)
        {
            var settings = MailHub.Settings;

            if (settings?.IsConfigured != true)
            {
                return 0;
            }

            // the transport gives up after the timeout, so a claim always outlives its attempt
            var lease = (2 * settings.Timeout) + TimeSpan.FromMinutes(5);
            var elapsed = Stopwatch.StartNew();
            var tried = 0;

            foreach (var candidate in ModelHub.GetDueMailMessages(now, BatchSize))
            {
                // claimed one by one, right before it is sent: the wait behind slow mails does
                // not use up the lease, and a mail another replica took meanwhile is left to it
                if (ModelHub.ClaimMailMessage(candidate.Id, _worker, now + elapsed.Elapsed, lease) is { } message)
                {
                    Send(message, settings, now);
                    tried++;
                }
            }

            return tried;
        }

        /// <summary>
        /// Sends a test mail right away, past the outbox.
        /// </summary>
        /// <param name="address">The recipient.</param>
        /// <exception cref="ArgumentException">The address is none.</exception>
        /// <exception cref="MailTransportException">The mail server refused the mail or could
        /// not be reached.</exception>
        public void SendTest(string address)
        {
            if (!MailAddresses.IsAddress(address))
            {
                throw new ArgumentException($"'{address}' is no e-mail address.", nameof(address));
            }

            MailHub.Transport.Send(MailHub.Settings, new MailEnvelope
            {
                Id = Guid.NewGuid(),
                To = [address.Trim()],
                Subject = "KleeneStar test mail",
                Body = "This mail was sent from the settings of KleeneStar to check the mail server. It needs no answer."
            });
        }

        /// <summary>
        /// Offers a given up mail again.
        /// </summary>
        /// <param name="id">The mail.</param>
        /// <returns>The mail, or <see langword="null"/> when it is unknown or not given up.</returns>
        public MailMessage Retry(Guid id)
        {
            var message = ModelHub.GetMailMessage(id);

            if (message?.State != MailMessageState.Failed)
            {
                return null;
            }

            message.State = MailMessageState.Pending;
            message.Attempts = 0;
            message.NextAttempt = DateTime.UtcNow;

            return ModelHub.UpdateMailMessage(message) ? message : null;
        }

        /// <summary>
        /// Returns the newest mails of the outbox.
        /// </summary>
        /// <param name="state">Only mails in this state, or <c>null</c>.</param>
        /// <param name="limit">The most mails.</param>
        /// <returns>The mails, the newest first.</returns>
        public IReadOnlyList<MailMessage> GetMessages(MailMessageState? state, int limit)
        {
            return ModelHub.GetMailMessages(state, Math.Clamp(limit, 1, 500));
        }

        /// <summary>
        /// Counts the mails of the outbox by state.
        /// </summary>
        /// <returns>The number of mails per state.</returns>
        public IReadOnlyDictionary<MailMessageState, int> Count()
        {
            return ModelHub.CountMailMessages();
        }

        /// <summary>
        /// Removes the mails sent or given up before a point in time.
        /// </summary>
        /// <param name="before">The point in time (UTC).</param>
        /// <returns>How many mails were removed.</returns>
        public int Prune(DateTime before)
        {
            return ModelHub.PruneMailMessages(before);
        }

        /// <summary>
        /// Tries one mail and writes the outcome.
        /// </summary>
        /// <param name="message">The mail.</param>
        /// <param name="settings">The mail server.</param>
        /// <param name="now">The current time (UTC).</param>
        private void Send(MailMessage message, MailSettings settings, DateTime now)
        {
            message.Attempts++;

            try
            {
                MailHub.Transport.Send(settings, new MailEnvelope
                {
                    Id = message.Id,
                    To = [.. message.Recipients.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
                    Subject = message.Subject,
                    Body = message.Body,
                    ReplyTo = MailHub.Imap?.IsConfigured == true ? MailHub.Imap.Address : null
                });

                message.State = MailMessageState.Sent;
                message.Sent = DateTime.UtcNow;
                message.LastError = null;
            }
            catch (Exception ex)
            {
                var permanent = ex is MailTransportException { Permanent: true };
                var text = ex.Message ?? ex.GetType().Name;

                message.LastError = text.Length > 2048 ? text[..2048] : text;

                if (permanent || message.Attempts >= settings.MaxAttempts)
                {
                    message.State = MailMessageState.Failed;
                    _httpServerContext?.Log?.Warning($"The mail {message.Id} was given up after {message.Attempts} attempt(s): {message.LastError}");
                }
                else
                {
                    message.NextAttempt = now + _backoff[Math.Min(message.Attempts - 1, _backoff.Length - 1)];
                }
            }

            if (!ModelHub.UpdateMailMessage(message))
            {
                _httpServerContext?.Log?.Warning($"The outcome of the mail {message.Id} ({message.State}) was not recorded: the mail was removed or taken over meanwhile.");
            }
        }

        /// <summary>
        /// Releases the manager.
        /// </summary>
        public void Dispose()
        {
        }
    }
}
