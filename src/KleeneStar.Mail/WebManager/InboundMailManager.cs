using KleeneStar.Automation;
using KleeneStar.Automation.WebAutomation;
using KleeneStar.Core;
using KleeneStar.Core.WebDataImport;
using KleeneStar.Core.WebManager;
using KleeneStar.Core.WebPermission;
using KleeneStar.Core.WebPermissions;
using KleeneStar.Core.WebRestApi;
using KleeneStar.Mail.WebAutomation;
using KleeneStar.Mail.WebMail;
using KleeneStar.Mail.WebMail.Inbound;
using KleeneStar.Model;
using KleeneStar.Model.Entities;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using WebExpress.WebCore;
using WebExpress.WebCore.Internationalization;
using WebExpress.WebCore.WebComponent;
using ObjectEntity = KleeneStar.Model.Entities.Object;

namespace KleeneStar.Mail.WebManager
{
    /// <summary>
    /// The intake of incoming mail: it fetches unread mails of the folders the intakes name,
    /// records each once, and turns it into an object, or a reply into a comment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Who writes.</b> A sender the mail server authenticated
    /// (<see cref="SenderAuthentication"/>) and who has exactly one active account writes as that
    /// account, with its permissions. Everyone else is unknown: refused, unless the intake
    /// accepts unknown senders; then the account that saved the intake writes, and the text names
    /// the address. An unknown sender comments only on what their own mail created or what was
    /// mailed to them, never on an object they merely name by its key.
    /// </para>
    /// <para>
    /// <b>Once.</b> A mail is recorded once per message id. The ids of the object and the comment
    /// are recorded before they are written, so a repeated attempt finds what an earlier one did.
    /// </para>
    /// </remarks>
    public sealed partial class InboundMailManager : IInboundMailManager
    {
        private const int FetchLimit = 50;
        private const int MaxAttempts = 5;
        private const int MaxText = 100_000;
        private const int MaxSummary = 64;

        /// <summary>
        /// The reason of a mail a person offered again; its sender is not limited a second time.
        /// </summary>
        private const string Again = "again";

        private readonly IHttpServerContext _httpServerContext;
        private bool _connected;

        /// <summary>
        /// Raised when an intake was added.
        /// </summary>
        public event EventHandler<MailInbox> InboxAdded;

        /// <summary>
        /// Raised when an intake was changed.
        /// </summary>
        public event EventHandler<MailInbox> InboxUpdated;

        /// <summary>
        /// Raised when an intake was removed.
        /// </summary>
        public event EventHandler<MailInbox> InboxRemoved;

        [SuppressMessage("CodeQuality", "IDE0051:Remove unused private members", Justification = "Used via reflection.")]
        private InboundMailManager(IComponentHub componentHub, IHttpServerContext httpServerContext)
        {
            _httpServerContext = httpServerContext;
        }

        /// <summary>
        /// Returns the intakes of a workspace.
        /// </summary>
        /// <param name="workspaceId">The workspace.</param>
        /// <returns>The intakes.</returns>
        public IReadOnlyList<MailInbox> GetInboxes(Guid workspaceId)
        {
            return ModelHub.GetMailInboxes(workspaceId);
        }

        /// <summary>
        /// Returns an intake.
        /// </summary>
        /// <param name="id">The intake.</param>
        /// <returns>The intake, or <c>null</c>.</returns>
        public MailInbox GetInbox(Guid id)
        {
            return ModelHub.GetMailInbox(id);
        }

        /// <summary>
        /// Checks an intake before it is saved. The problems are told as internationalization keys.
        /// </summary>
        /// <param name="inbox">The intake.</param>
        /// <returns>The keys of the problems; empty when it may be saved.</returns>
        public IReadOnlyList<string> Validate(MailInbox inbox)
        {
            ArgumentNullException.ThrowIfNull(inbox);

            var problems = new List<string>();
            var all = ModelHub.GetMailInboxes().Where(x => x.Id != inbox.Id).ToList();

            if (string.IsNullOrWhiteSpace(inbox.Name) || inbox.Name.Length > 64
                || all.Any(x => x.WorkspaceId == inbox.WorkspaceId && x.Name.Equals(inbox.Name, StringComparison.OrdinalIgnoreCase)))
            {
                problems.Add("kleenestar.mail:inbox.problem.name");
            }

            if (string.IsNullOrWhiteSpace(inbox.Folder) || inbox.Folder.Length > 256 || inbox.Folder.Any(char.IsControl))
            {
                problems.Add("kleenestar.mail:inbox.problem.folder");
            }

            if (inbox.Address is not null && !MailAddresses.IsAddress(inbox.Address))
            {
                problems.Add("kleenestar.mail:inbox.problem.address");
            }

            if (CoreHub.ClassManager.GetClass(inbox.ClassId)?.WorkspaceId != inbox.WorkspaceId)
            {
                problems.Add("kleenestar.mail:inbox.problem.class");
            }

            // a mapping names fields of one class
            if (MailMapping.Problems(inbox.Mapping, inbox.ClassId).Count > 0)
            {
                problems.Add("kleenestar.mail:inbox.problem.mapping");
            }

            // two intakes for the same mails would leave it to chance which one takes them
            if (all.Any(x => x.Folder.Equals(inbox.Folder, StringComparison.OrdinalIgnoreCase)
                && string.Equals(x.Address, inbox.Address, StringComparison.OrdinalIgnoreCase)))
            {
                problems.Add("kleenestar.mail:inbox.problem.taken");
            }

            return problems;
        }

        /// <summary>
        /// Saves an intake. The caller has checked it (<see cref="Validate"/>).
        /// </summary>
        /// <param name="inbox">The intake.</param>
        public void SaveInbox(MailInbox inbox)
        {
            ArgumentNullException.ThrowIfNull(inbox);

            var added = ModelHub.GetMailInbox(inbox.Id) is null;

            ModelHub.SaveMailInbox(inbox);
            (added ? InboxAdded : InboxUpdated)?.Invoke(this, inbox);
        }

        /// <summary>
        /// Removes an intake.
        /// </summary>
        /// <param name="id">The intake.</param>
        public void RemoveInbox(Guid id)
        {
            if (ModelHub.GetMailInbox(id) is not { } inbox)
            {
                return;
            }

            ModelHub.RemoveMailInbox(id);
            InboxRemoved?.Invoke(this, inbox);
        }

        /// <summary>
        /// Records the intakes' changes in the audit log, here because the core cannot name this
        /// manager. Called once at start-up; calling it again does nothing.
        /// </summary>
        public void Connect()
        {
            if (_connected)
            {
                return;
            }

            _connected = true;

            void Record(AuditAction action, MailInbox inbox)
            {
                try
                {
                    CoreHub.AuditManager?.RecordChange(AuditCategory.Configuration, action, inbox, AuditSeverity.Notice);
                }
                catch (Exception ex)
                {
                    // the change was legitimate and is written; only its record failed
                    _httpServerContext?.Log?.Exception(ex);
                }
            }

            InboxAdded += (_, x) => Record(AuditAction.Created, x);
            InboxUpdated += (_, x) => Record(AuditAction.Updated, x);
            InboxRemoved += (_, x) => Record(AuditAction.Deleted, x);
        }

        /// <summary>
        /// Returns the newest mails the intakes of a workspace took.
        /// </summary>
        /// <param name="workspaceId">The workspace.</param>
        /// <param name="limit">The most mails.</param>
        /// <returns>The mails, the newest first.</returns>
        public IReadOnlyList<InboundMail> GetLog(Guid workspaceId, int limit)
        {
            return ModelHub.GetInboundMails([.. GetInboxes(workspaceId).Select(x => x.Id)], Math.Clamp(limit, 1, 500));
        }

        /// <summary>
        /// Offers a refused, ignored or failed mail again.
        /// </summary>
        /// <param name="id">The mail.</param>
        /// <returns><see langword="true"/> when it waits again.</returns>
        public bool Reprocess(Guid id)
        {
            var mail = ModelHub.GetInboundMail(id);

            if (mail?.Raw is null || mail.State is InboundMailState.Pending or InboundMailState.Processed)
            {
                return false;
            }

            mail.State = InboundMailState.Pending;
            mail.Reason = Again;
            mail.Attempts = 0;
            mail.NextAttempt = DateTime.UtcNow;

            return ModelHub.UpdateInboundMail(mail);
        }

        /// <summary>
        /// Signs in to the mailbox and counts the unread mails of the inbox folder.
        /// </summary>
        /// <returns>The number of unread mails.</returns>
        /// <exception cref="MailTransportException">The server refused or could not be
        /// reached.</exception>
        public int TestConnection()
        {
            using var mailbox = MailHub.Mailbox.Open(MailHub.Imap);
            mailbox.Select("INBOX");

            return mailbox.Unread().Count;
        }

        /// <summary>
        /// Fetches the unread mails of every folder an enabled intake names.
        /// </summary>
        /// <returns>How many new mails were recorded.</returns>
        public int Fetch()
        {
            var settings = MailHub.Imap;
            var folders = ModelHub.GetMailInboxes()
                .Where(x => x.Enabled)
                .Select(x => x.Folder)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (settings?.IsConfigured != true || folders.Count == 0)
            {
                return 0;
            }

            using var mailbox = MailHub.Mailbox.Open(settings);
            var recorded = 0;

            foreach (var folder in folders)
            {
                try
                {
                    mailbox.Select(folder);

                    foreach (var id in mailbox.Unread().Take(FetchLimit))
                    {
                        var large = mailbox.Size(id) > settings.MaxBytes;
                        var raw = mailbox.Fetch(id, large);

                        if (Record(folder, raw, large))
                        {
                            recorded++;
                        }

                        // marked only once it is recorded: a crash before offers it again
                        mailbox.MarkRead(id);
                    }
                }
                catch (MailTransportException ex)
                {
                    // one folder that cannot be read does not stop the others
                    _httpServerContext?.Log?.Warning($"The folder '{folder}' was not read: {ex.Message}");
                }
            }

            return recorded;
        }

        /// <summary>
        /// Processes the mails that are due.
        /// </summary>
        /// <param name="now">The current time (UTC).</param>
        /// <returns>How many mails were tried.</returns>
        public int ProcessDue(DateTime now)
        {
            var tried = 0;

            foreach (var id in ModelHub.GetDueInboundMails(now, FetchLimit))
            {
                if (ModelHub.ClaimInboundMail(id, now, TimeSpan.FromMinutes(10)) is not { } mail)
                {
                    continue;
                }

                tried++;
                mail.Attempts++;

                try
                {
                    Process(mail);
                }
                catch (Exception ex)
                {
                    _httpServerContext?.Log?.Exception(ex);

                    var reason = "error: " + ex.Message;
                    mail.Reason = reason.Length > 512 ? reason[..512] : reason;

                    if (mail.Attempts >= MaxAttempts)
                    {
                        mail.State = InboundMailState.Failed;
                    }
                    else
                    {
                        mail.NextAttempt = now + TimeSpan.FromMinutes(Math.Pow(4, mail.Attempts - 1));
                    }
                }

                ModelHub.UpdateInboundMail(mail);
            }

            return tried;
        }

        /// <summary>
        /// Removes the finished mails kept past their retention.
        /// </summary>
        /// <param name="before">The point in time (UTC).</param>
        /// <returns>How many mails were removed.</returns>
        public int Prune(DateTime before)
        {
            return ModelHub.PruneInboundMails(before);
        }

        /// <summary>
        /// Releases the manager.
        /// </summary>
        public void Dispose()
        {
        }

        private static bool Record(string folder, byte[] raw, bool large)
        {
            var message = MimeMessage.Parse(raw);
            var messageId = message.MessageId ?? "sha256:" + Convert.ToHexString(SHA256.HashData(raw));
            var now = DateTime.UtcNow;

            return ModelHub.AddInboundMail(new InboundMail
            {
                Id = Guid.NewGuid(),
                MessageId = messageId.Length > 512 ? messageId[..512] : messageId,
                Folder = folder,
                Sender = message.From,
                Subject = MailAddresses.OneLine(message.Subject, 998),
                Raw = large ? null : raw,
                State = large ? InboundMailState.Rejected : InboundMailState.Pending,
                Reason = large ? "size" : null,
                // a refused mail still shows in the log of the intake it was meant for
                InboxId = large ? MatchInbox(folder, message)?.Id : null,
                NextAttempt = now,
                Received = now
            });
        }

        private static MailInbox MatchInbox(string folder, MimeMessage message)
        {
            var recipients = message.Recipients;

            return ModelHub.GetMailInboxes()
                .Where(x => x.Enabled && x.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase))
                .Where(x => x.Address is null || recipients.Contains(x.Address, StringComparer.OrdinalIgnoreCase))
                .OrderBy(x => x.Address is null)
                .FirstOrDefault();
        }

        private static void Finish(InboundMail mail, InboundMailState state, string reason)
        {
            mail.State = state;
            mail.Reason = reason;

            if (state == InboundMailState.Processed)
            {
                mail.Raw = null;
            }
        }

        private void Process(InboundMail mail)
        {
            var settings = MailHub.Imap ?? new ImapSettings();
            var message = MimeMessage.Parse(mail.Raw);
            var inbox = MatchInbox(mail.Folder, message);
            var sender = message.From;

            mail.InboxId = inbox?.Id;

            if (message.IsAutomatic)
            {
                Finish(mail, InboundMailState.Ignored, "automatic");

                return;
            }

            if (sender is null)
            {
                Finish(mail, InboundMailState.Rejected, "sender");

                return;
            }

            if (sender.Equals(settings.Address, StringComparison.OrdinalIgnoreCase)
                || sender.Equals(MailHub.Settings?.From, StringComparison.OrdinalIgnoreCase))
            {
                Finish(mail, InboundMailState.Ignored, "own");

                return;
            }

            if (mail.Reason != Again
                && ModelHub.CountInboundMails(sender, mail.Received.AddHours(-1), mail.Received, mail.Id) >= settings.PerSenderPerHour)
            {
                Finish(mail, InboundMailState.Rejected, "limit");

                return;
            }

            var account = default(Identity);

            if (SenderAuthentication.IsVerified(message, settings.AuthservId))
            {
                var ids = ModelHub.GetIdentityIdsByEmail(sender);
                account = ids.Count == 1 ? CoreHub.IdentityManager.GetIdentity(ids[0]) : null;

                if (account is not null && account.State != IdentityState.Active)
                {
                    Finish(mail, InboundMailState.Rejected, "inactive");

                    return;
                }
            }

            var (target, trusted) = FindTarget(message, sender);

            if (target is null && inbox is null)
            {
                Finish(mail, InboundMailState.Ignored, "nointake");

                return;
            }

            var actor = account?.Id ?? (inbox?.AcceptUnknown == true ? inbox.OwnerId : Guid.Empty);

            if (actor == Guid.Empty || (account is null && target is not null && (!trusted || target.WorkspaceId != inbox.WorkspaceId)))
            {
                Finish(mail, InboundMailState.Rejected, "unknown");

                return;
            }

            if (account is null && !AccountAuthorization.IsAdministrator(actor))
            {
                Finish(mail, InboundMailState.Rejected, "owner");

                return;
            }

            using (CoreHub.SessionManager.BeginIdentity(actor))
            {
                var (state, reason) = target is not null
                    ? Comment(mail, message, target.Id, actor, account is null)
                    : Create(mail, message, inbox, actor, account is null);

                if (state != InboundMailState.Processed)
                {
                    Finish(mail, state, reason);

                    return;
                }
            }

            Finish(mail, InboundMailState.Processed, null);
            Announce(mail, inbox, actor, target is null);
        }

        /// <summary>
        /// Finds the object a mail answers: by the mails it references, else by a key in its
        /// subject.
        /// </summary>
        private static (ObjectEntity Object, bool Trusted) FindTarget(MimeMessage message, string sender)
        {
            using var unrestricted = CoreHub.SecurityLevelManager.BeginUnrestricted(); // only finds the target; the writer is judged afterwards

            foreach (var reference in message.References)
            {
                if (ModelHub.GetInboundMailByMessageId(reference) is { State: InboundMailState.Processed, ObjectId: Guid taken } earlier
                    && CoreHub.ObjectManager.GetObject(taken) is { } own)
                {
                    return (own, sender.Equals(earlier.Sender, StringComparison.OrdinalIgnoreCase));
                }

                // the id of a mail this installation sent: the mail's own guid
                if (OutgoingPattern().Match(reference) is { Success: true } match
                    && ModelHub.GetMailMessage(Guid.ParseExact(match.Groups[1].Value, "N")) is { ObjectId: Guid about } sent
                    && CoreHub.ObjectManager.GetObject(about) is { } mailed)
                {
                    var recipients = (sent.Recipients ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);

                    return (mailed, recipients.Contains(sender, StringComparer.OrdinalIgnoreCase));
                }
            }

            foreach (Match match in KeyPattern().Matches(message.Subject))
            {
                if (CoreHub.ObjectManager.GetObjectByKey(match.Groups[1].Value) is { } named)
                {
                    return (named, false);
                }
            }

            return (null, false);
        }

        private (InboundMailState State, string Reason) Comment(InboundMail mail, MimeMessage message, Guid objectId, Guid actor, bool unknown)
        {
            var target = CoreHub.ObjectManager.GetObject(objectId);

            if (target is null || !CoreHub.PermissionManager.IsGranted(actor, typeof(ObjectCommentPermission), PageAuthorization.ChainOf(target)))
            {
                return (InboundMailState.Rejected, "permission");
            }

            if (mail.CommentId is null)
            {
                mail.ObjectId = objectId;
                mail.CommentId = Guid.NewGuid();
                Keep(mail);
            }

            if (CoreHub.CommentManager.GetComment(mail.CommentId.Value) is null)
            {
                var now = DateTime.UtcNow;

                CoreHub.CommentManager.Add(new Comment(mail.CommentId.Value)
                {
                    ObjectId = objectId,
                    AuthorId = actor,
                    Content = Text(message, ReplyText.Strip(message.Text), unknown),
                    Visibility = CommentVisibility.Public,
                    Created = now,
                    Updated = now
                });
            }

            // files change the object, which commenting alone does not allow
            if (CoreHub.PermissionManager.IsGranted(actor, typeof(ObjectUpdatePermission), PageAuthorization.ChainOf(target)))
            {
                Attach(message, objectId, actor, mail.Received);
            }

            return (InboundMailState.Processed, null);
        }

        private (InboundMailState State, string Reason) Create(InboundMail mail, MimeMessage message, MailInbox inbox, Guid actor, bool unknown)
        {
            var @class = CoreHub.ClassManager.GetClass(inbox.ClassId);

            if (@class is null || !CoreHub.PermissionManager.IsGranted(actor, typeof(ObjectUpdatePermission), PageAuthorization.ChainOf(@class)))
            {
                return (InboundMailState.Rejected, "permission");
            }

            var mapped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var values = new List<(Field Field, string Value)>();
            var assignee = default(Guid?);

            using var held = ObjectWriteRules.HoldUnique(@class.Id);

            // the mail is judged by its mapping before anything is written: a refused one leaves
            // no trace
            try
            {
                if (inbox.Mapping is not null)
                {
                    if (MailMapping.Problems(inbox.Mapping, @class.Id) is [var problem, ..])
                    {
                        return (InboundMailState.Rejected, Bounded("mapping: " + problem.Text(Translate)));
                    }

                    var result = ImportMapping.Parse(inbox.Mapping).Apply(MailMapping.Row(message, !unknown), MailMapping.Columns, inbox.WorkspaceId);

                    if (result.Skipped)
                    {
                        return (InboundMailState.Ignored, Bounded(string.IsNullOrEmpty(result.Message) ? "skipped" : "skipped: " + result.Message));
                    }

                    foreach (var (target, value) in result.Values)
                    {
                        mapped[target] = value.Trim();
                    }
                }

                if (mapped.GetValueOrDefault(ImportManager.AssigneeTarget) is { Length: > 0 } name)
                {
                    assignee = IdentityResolver.Resolve(name)?.Id
                        ?? throw new ImportException("value", ImportManager.AssigneeTarget, name);
                }

                foreach (var field in ClassFields.Active(@class.Id).Where(ImportValueConverter.Supports))
                {
                    if (!mapped.TryGetValue(ImportManager.FieldTarget + field.Id, out var cell))
                    {
                        continue;
                    }

                    var value = ImportValueConverter.Convert(field, cell);

                    if (value.Length == 0)
                    {
                        continue;
                    }

                    if (ObjectWriteRules.IsTaken(field, value, mail.ObjectId ?? Guid.Empty))
                    {
                        throw new ImportException("unique", field.Name, value);
                    }

                    values.Add((field, value));
                }
            }
            catch (ImportException ex)
            {
                return (InboundMailState.Rejected, Bounded("mapping: " + ex.Problem.Text(Translate)));
            }

            if (mail.ObjectId is null)
            {
                mail.ObjectId = Guid.NewGuid();
                Keep(mail);
            }

            var id = mail.ObjectId.Value;
            var exists = false;

            using (CoreHub.SecurityLevelManager.BeginUnrestricted()) // whether an earlier attempt wrote it
            {
                exists = CoreHub.ObjectManager.GetObject(id) is not null;
            }

            using (CoreHub.CommitManager.BeginCommit(id, exists ? CommitType.Updated : CommitType.Created, actor))
            {
                if (!exists)
                {
                    // the class's default level applies whoever writes: a mail never opens more
                    // than the class does
                    var level = CoreHub.SecurityLevelManager.GetDefaultSecurityLevel(@class.Id);
                    var now = DateTime.UtcNow;

                    // what the mapping leaves blank comes from the mail itself
                    var subject = mapped.GetValueOrDefault(ImportManager.SummaryTarget) is { Length: > 0 } composed ? composed : message.Subject;
                    var summary = MailAddresses.OneLine(subject, MaxSummary);
                    var description = mapped.GetValueOrDefault(ImportManager.DescriptionTarget) is { Length: > 0 } body ? body : message.Text;

                    CoreHub.ObjectManager.Add(new ObjectEntity(id)
                    {
                        Key = CoreHub.ObjectManager.NextObjectKey(inbox.WorkspaceId),
                        WorkspaceId = inbox.WorkspaceId,
                        ClassId = @class.Id,
                        Summary = summary.Length > 0 ? summary : Translate("kleenestar.mail:inbound.nosubject"),
                        Description = Text(message, description, unknown),
                        AssigneeId = assignee,
                        CreatorId = actor,
                        SecurityLevelId = level?.Id,
                        Created = now,
                        Updated = now
                    });
                }

                // the object's own values, also after an attempt that stopped half way
                using (CoreHub.SecurityLevelManager.BeginUnrestricted())
                {
                    foreach (var (field, value) in values)
                    {
                        if (CoreHub.ValueManager.GetValue(id, field.Id) is null)
                        {
                            CoreHub.ValueManager.Add(new Value { ObjectId = id, FieldId = field.Id, Data = value, Created = DateTime.UtcNow, Updated = DateTime.UtcNow });
                        }
                    }

                    // fills only what is missing, so an attempt that stopped before it is made good
                    WorkflowStart.Apply(CoreHub.ObjectManager.GetObject(id));
                }
            }

            // the values are written; the files need not keep other writers waiting
            held?.Dispose();
            Attach(message, id, actor, mail.Received);

            return (InboundMailState.Processed, null);
        }

        private static string Bounded(string reason)
        {
            return reason.Length > 512 ? reason[..512] : reason;
        }

        /// <summary>
        /// Writes down what is about to be written, so a repeated attempt finds it.
        /// </summary>
        private static void Keep(InboundMail mail)
        {
            if (!ModelHub.UpdateInboundMail(mail))
            {
                throw new InvalidOperationException("The mail was taken over meanwhile.");
            }
        }

        private static void Attach(MimeMessage message, Guid objectId, Guid actor, DateTime received)
        {
            foreach (var file in message.Attachments)
            {
                var versions = CoreHub.AttachmentManager.GetVersions(objectId, file.FileName).ToList();

                // the list carries no content; it is read only where the size could match
                bool Same(Attachment version) => version.Size == file.Content.Length
                    && CoreHub.AttachmentManager.GetAttachment(version.Id)?.Content is { } content
                    && content.AsSpan().SequenceEqual(file.Content);

                // the file the object already shows (a signature picture sent again), or one an
                // earlier attempt at this mail wrote
                if (!(versions.LastOrDefault() is { } latest && Same(latest)) && !versions.Where(x => x.Created >= received).Any(Same))
                {
                    CoreHub.AttachmentManager.Add(objectId, file.FileName, file.ContentType, file.Content, null, actor);
                }
            }
        }

        private static string Text(MimeMessage message, string text, bool unknown)
        {
            text ??= string.Empty;
            text = text.Length > MaxText ? text[..MaxText] : text;

            return unknown
                ? $"{Translate("kleenestar.mail:inbound.from")} {message.From}\n\n{text}".TrimEnd()
                : text;
        }

        private static string Translate(string key)
        {
            return I18N.Translate(CoreHub.HttpServerContext?.Culture ?? CultureInfo.InvariantCulture, key);
        }

        private void Announce(InboundMail mail, MailInbox inbox, Guid actor, bool created)
        {
            try
            {
                AutomationHub.AutomationManager?.Raise(new AutomationEvent
                {
                    Trigger = MailReceivedTrigger.TriggerKey,
                    ObjectId = mail.ObjectId.Value,
                    Subjects = [created ? "created" : "replied", inbox?.Name ?? string.Empty],
                    Occurrence = $"mail:{mail.Id:N}",
                    ActorId = actor
                });
            }
            catch (Exception ex)
            {
                // the mail is written; a rule that could not be queued does not write it again
                _httpServerContext?.Log?.Exception(ex);
            }
        }

        [GeneratedRegex(@"^([0-9a-f]{32})@")]
        private static partial Regex OutgoingPattern();

        [GeneratedRegex(@"\[([^\[\]\s]{1,64})\]")]
        private static partial Regex KeyPattern();
    }
}
