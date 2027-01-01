using System;
using System.Collections.Generic;

namespace KleeneStar.Mail.WebMail.Inbound
{
    /// <summary>
    /// An open mailbox the intake reads from.
    /// </summary>
    public interface IMailbox : IDisposable
    {
        /// <summary>
        /// Selects a folder.
        /// </summary>
        /// <param name="folder">The folder.</param>
        void Select(string folder);

        /// <summary>
        /// Returns the unread mails of the selected folder.
        /// </summary>
        /// <returns>Their ids within the folder.</returns>
        IReadOnlyList<long> Unread();

        /// <summary>
        /// Returns the size of a mail in bytes.
        /// </summary>
        /// <param name="id">The mail.</param>
        /// <returns>The size.</returns>
        long Size(long id);

        /// <summary>
        /// Reads a mail, or its headers alone, without marking it read.
        /// </summary>
        /// <param name="id">The mail.</param>
        /// <param name="headersOnly">Whether the body is left out.</param>
        /// <returns>The bytes.</returns>
        byte[] Fetch(long id, bool headersOnly);

        /// <summary>
        /// Marks a mail read, so it is not offered again.
        /// </summary>
        /// <param name="id">The mail.</param>
        void MarkRead(long id);
    }

    /// <summary>
    /// Opens the mailbox. Tests replace it.
    /// </summary>
    public interface IMailboxClient
    {
        /// <summary>
        /// Connects and signs in.
        /// </summary>
        /// <param name="settings">The mail server.</param>
        /// <returns>The open mailbox.</returns>
        /// <exception cref="MailTransportException">The server refused or could not be
        /// reached.</exception>
        IMailbox Open(ImapSettings settings);
    }
}
