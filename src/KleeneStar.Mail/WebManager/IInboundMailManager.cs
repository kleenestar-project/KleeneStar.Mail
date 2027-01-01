using KleeneStar.Model.Entities;
using System;
using System.Collections.Generic;
using WebExpress.WebCore.WebComponent;

namespace KleeneStar.Mail.WebManager
{
    /// <summary>
    /// The intake of incoming mail.
    /// </summary>
    public interface IInboundMailManager : IComponentManager
    {
        /// <summary>Raised when an intake was added.</summary>
        event EventHandler<MailInbox> InboxAdded;

        /// <summary>Raised when an intake was changed.</summary>
        event EventHandler<MailInbox> InboxUpdated;

        /// <summary>Raised when an intake was removed.</summary>
        event EventHandler<MailInbox> InboxRemoved;

        /// <summary>Records the intakes' changes in the audit log.</summary>
        void Connect();

        /// <summary>Returns the intakes of a workspace.</summary>
        /// <param name="workspaceId">The workspace.</param>
        /// <returns>The intakes.</returns>
        IReadOnlyList<MailInbox> GetInboxes(Guid workspaceId);

        /// <summary>Returns an intake.</summary>
        /// <param name="id">The intake.</param>
        /// <returns>The intake, or <c>null</c>.</returns>
        MailInbox GetInbox(Guid id);

        /// <summary>Checks an intake before it is saved.</summary>
        /// <param name="inbox">The intake.</param>
        /// <returns>The internationalization keys of the problems.</returns>
        IReadOnlyList<string> Validate(MailInbox inbox);

        /// <summary>Saves an intake.</summary>
        /// <param name="inbox">The intake.</param>
        void SaveInbox(MailInbox inbox);

        /// <summary>Removes an intake.</summary>
        /// <param name="id">The intake.</param>
        void RemoveInbox(Guid id);

        /// <summary>Returns the newest mails the intakes of a workspace took.</summary>
        /// <param name="workspaceId">The workspace.</param>
        /// <param name="limit">The most mails.</param>
        /// <returns>The mails, the newest first.</returns>
        IReadOnlyList<InboundMail> GetLog(Guid workspaceId, int limit);

        /// <summary>Offers a refused, ignored or failed mail again.</summary>
        /// <param name="id">The mail.</param>
        /// <returns><see langword="true"/> when it waits again.</returns>
        bool Reprocess(Guid id);

        /// <summary>Signs in to the mailbox and counts the unread mails of the inbox folder.</summary>
        /// <returns>The number of unread mails.</returns>
        int TestConnection();

        /// <summary>Fetches the unread mails of the intakes' folders.</summary>
        /// <returns>How many new mails were recorded.</returns>
        int Fetch();

        /// <summary>Processes the mails that are due.</summary>
        /// <param name="now">The current time (UTC).</param>
        /// <returns>How many mails were tried.</returns>
        int ProcessDue(DateTime now);

        /// <summary>Removes the finished mails fetched before a point in time.</summary>
        /// <param name="before">The point in time (UTC).</param>
        /// <returns>How many mails were removed.</returns>
        int Prune(DateTime before);
    }
}
