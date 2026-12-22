using KleeneStar.Model.Entities;
using System;
using System.Collections.Generic;
using WebExpress.WebCore.WebComponent;

namespace KleeneStar.Mail.WebManager
{
    /// <summary>
    /// What a writer asks to be sent.
    /// </summary>
    public sealed class MailRequest
    {
        /// <summary>
        /// Gets the recipients; items that are no address are left out.
        /// </summary>
        public IReadOnlyCollection<string> Recipients { get; init; } = [];

        /// <summary>
        /// Gets the subject.
        /// </summary>
        public string Subject { get; init; }

        /// <summary>
        /// Gets the body as plain text.
        /// </summary>
        public string Body { get; init; }

        /// <summary>
        /// Gets what makes the mail unique to its writer, or <c>null</c>: a mail whose key is
        /// recorded already is not recorded again.
        /// </summary>
        public string Key { get; init; }

        /// <summary>
        /// Gets who writes the mail: <c>automation</c>, <c>test</c> or a plugin's word.
        /// </summary>
        public string Source { get; init; }

        /// <summary>
        /// Gets the workspace the mail is written for, or <c>null</c>.
        /// </summary>
        public Guid? WorkspaceId { get; init; }

        /// <summary>
        /// Gets the object the mail is about, or <c>null</c>.
        /// </summary>
        public Guid? ObjectId { get; init; }
    }

    /// <summary>
    /// The outbox: records mails, sends them through the transport, tries again while the
    /// mail server is not reachable and gives up after the last attempt.
    /// </summary>
    public interface IMailManager : IComponentManager
    {
        /// <summary>
        /// Records a mail in the outbox; the worker sends it.
        /// </summary>
        /// <param name="request">The mail.</param>
        /// <returns>The mail recorded - for a known key the one recorded before.</returns>
        /// <exception cref="ArgumentException">The request names no valid recipient.</exception>
        MailMessage Enqueue(MailRequest request);

        /// <summary>
        /// Sends the mails that are due.
        /// </summary>
        /// <param name="now">The current time (UTC).</param>
        /// <returns>How many mails were tried.</returns>
        int ProcessDue(DateTime now);

        /// <summary>
        /// Sends a test mail right away, past the outbox.
        /// </summary>
        /// <param name="address">The recipient.</param>
        /// <exception cref="ArgumentException">The address is none.</exception>
        /// <exception cref="WebMail.MailTransportException">The mail server refused the mail
        /// or could not be reached.</exception>
        void SendTest(string address);

        /// <summary>
        /// Offers a given up mail again.
        /// </summary>
        /// <param name="id">The mail.</param>
        /// <returns>The mail, or <see langword="null"/> when it is unknown or not given up.</returns>
        MailMessage Retry(Guid id);

        /// <summary>
        /// Returns the newest mails of the outbox.
        /// </summary>
        /// <param name="state">Only mails in this state, or <c>null</c>.</param>
        /// <param name="limit">The most mails.</param>
        /// <returns>The mails, the newest first.</returns>
        IReadOnlyList<MailMessage> GetMessages(MailMessageState? state, int limit);

        /// <summary>
        /// Counts the mails of the outbox by state.
        /// </summary>
        /// <returns>The number of mails per state.</returns>
        IReadOnlyDictionary<MailMessageState, int> Count();

        /// <summary>
        /// Removes the mails sent or given up before a point in time.
        /// </summary>
        /// <param name="before">The point in time (UTC).</param>
        /// <returns>How many mails were removed.</returns>
        int Prune(DateTime before);
    }
}
