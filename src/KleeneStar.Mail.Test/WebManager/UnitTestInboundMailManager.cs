using KleeneStar.Mail.Test.Fixture;
using KleeneStar.Mail.WebMail;
using KleeneStar.Mail.WebMail.Inbound;
using KleeneStar.Mail.WebManager;
using KleeneStar.Model;
using KleeneStar.Model.Entities;
using System.Text;
using WebExpress.WebIndex.Queries;

namespace KleeneStar.Mail.Test.WebManager
{
    /// <summary>
    /// Tests the intake: who writes, what a mail becomes, and that it becomes it once.
    /// </summary>
    [Collection("NonParallelTests")]
    public class UnitTestInboundMailManager
    {
        private static readonly Guid WorkspaceId = Guid.Parse("3A11E000-0000-4000-8000-000000000011");
        private static readonly Guid ClassId = Guid.Parse("3A11E000-0000-4000-8000-000000000012");
        private static readonly Guid AgentId = Guid.Parse("3A11E000-0000-4000-8000-000000000013");
        private static readonly Guid AdminId = Guid.Parse("3A11E000-0000-4000-8000-000000000014");

        private sealed class FakeMailbox : IMailbox, IMailboxClient
        {
            public List<byte[]> Mails { get; } = [];
            public HashSet<long> Read { get; } = [];

            public IMailbox Open(ImapSettings settings) => this;
            public void Select(string folder) { }
            public IReadOnlyList<long> Unread() => [.. Enumerable.Range(1, Mails.Count).Select(x => (long)x).Where(x => !Read.Contains(x))];
            public long Size(long id) => Mails[(int)id - 1].Length;
            public byte[] Fetch(long id, bool headersOnly) => Mails[(int)id - 1];
            public void MarkRead(long id) => Read.Add(id);
            public void Dispose() { }
        }

        private static FakeMailbox Seed(string database, bool acceptUnknown = false)
        {
            MailHubFixture.Initialize(database);

            using (var db = MailHubFixture.CreateDbContext(database))
            {
                var administrators = new Group { Id = Group.AdministratorsId, Name = "Admin" };
                var admin = new Identity { Id = AdminId, Name = "Boss", UserName = "boss", Email = "boss@example.com", PasswordHash = "x" };

                admin.GroupMemberships.Add(new IdentityGroupMembership { Identity = admin, Group = administrators });
                db.Groups.Add(administrators);
                db.Identities.Add(admin);
                db.Identities.Add(new Identity { Id = AgentId, Name = "Agent", UserName = "agent", Email = "agent@example.com", PasswordHash = "x" });
                db.Workspaces.Add(new Workspace { Id = WorkspaceId, Key = "MAIL", Name = "Mail" });
                db.Classes.Add(new Class { Id = ClassId, Name = "Incident", WorkspaceId = WorkspaceId });
                db.SaveChanges();
            }

            var mailbox = new FakeMailbox();

            MailHub.Mailbox = mailbox;
            MailHub.Imap = new ImapSettings { Host = "imap.example.com", UserName = "support", Address = "support@example.com", AuthservId = "mx.local", PerSenderPerHour = 3 };
            MailHub.InboundMailManager.SaveInbox(new MailInbox { Id = Guid.NewGuid(), WorkspaceId = WorkspaceId, ClassId = ClassId, Name = "Support", Folder = "INBOX", AcceptUnknown = acceptUnknown, Enabled = true, OwnerId = AdminId });

            return mailbox;
        }

        private static byte[] Mail(string from, string subject, string body = "It is broken.", bool verified = true, string extra = null, string id = null)
        {
            var lines = new List<string>
            {
                "From: " + from,
                "To: support@example.com",
                "Subject: " + subject,
                "Message-ID: <" + (id ?? Guid.NewGuid().ToString("N")) + "@sender>"
            };

            if (verified)
            {
                lines.Insert(0, "Authentication-Results: mx.local; dmarc=pass header.from=" + from[(from.IndexOf('@') + 1)..]);
            }

            if (extra is not null)
            {
                lines.Add(extra);
            }

            lines.Add("");
            lines.Add(body);

            return Encoding.UTF8.GetBytes(string.Join("\r\n", lines));
        }

        private static InboundMail Run(FakeMailbox mailbox, byte[] raw)
        {
            mailbox.Mails.Add(raw);
            MailHub.InboundMailManager.Fetch();
            MailHub.InboundMailManager.ProcessDue(DateTime.UtcNow.AddSeconds(1));

            var messageId = MimeMessage.Parse(raw).MessageId;

            return ModelHub.GetInboundMailByMessageId(messageId);
        }

        /// <summary>
        /// Adding, changing and removing an intake are each recorded in the audit log.
        /// </summary>
        [Fact]
        public void Inbox_ChangesAreAudited()
        {
            Seed(nameof(Inbox_ChangesAreAudited));
            MailHub.InboundMailManager.Connect();
            MailHub.InboundMailManager.Connect();

            var inbox = new MailInbox { Id = Guid.NewGuid(), WorkspaceId = WorkspaceId, ClassId = ClassId, Name = "Sales", Folder = "Sales", Enabled = true, OwnerId = AdminId };

            MailHub.InboundMailManager.SaveInbox(inbox);
            inbox.AcceptUnknown = true;
            MailHub.InboundMailManager.SaveInbox(inbox);
            MailHub.InboundMailManager.RemoveInbox(inbox.Id);
            MailHub.InboundMailManager.RemoveInbox(inbox.Id);

            var events = CoreHub.AuditManager.GetEvents(new Query<AuditEvent>())
                .Where(x => x.TargetId == inbox.Id)
                .OrderBy(x => x.Sequence)
                .ToList();

            Assert.Equal([AuditAction.Created, AuditAction.Updated, AuditAction.Deleted], events.Select(x => x.Action));
            Assert.All(events, x => Assert.Equal("Sales", x.TargetKey));
            Assert.Contains(events[1].Deltas, x => x.Attribute.Equals(nameof(MailInbox.AcceptUnknown), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Sets the mapping of the intake.
        /// </summary>
        private static void Map(params System.Text.Json.Nodes.JsonNode[] blocks)
        {
            var inbox = Assert.Single(MailHub.InboundMailManager.GetInboxes(WorkspaceId));

            inbox.Mapping = new System.Text.Json.Nodes.JsonArray(blocks).ToJsonString();
            MailHub.InboundMailManager.SaveInbox(inbox);
        }

        private static System.Text.Json.Nodes.JsonObject Block(string type, params (string Name, string Value)[] fields)
        {
            var values = new System.Text.Json.Nodes.JsonObject();

            foreach (var (name, value) in fields)
            {
                values[name] = value;
            }

            return new System.Text.Json.Nodes.JsonObject { ["type"] = type, ["fields"] = values, ["branches"] = new System.Text.Json.Nodes.JsonArray() };
        }

        /// <summary>
        /// A mapping fills the assignee and composes the summary; what no block fills comes from
        /// the mail.
        /// </summary>
        [Fact]
        public void Mapping_FillsTheObject()
        {
            var mailbox = Seed(nameof(Mapping_FillsTheObject));

            Map
            (
                Block("compose", ("target", "summary"), ("value", "{{row.domain}}: {{row.subject}}")),
                Block("assign", ("target", "assignee"), ("column", "from"))
            );

            var mail = Run(mailbox, Mail("agent@example.com", "Printer"));
            var created = CoreHub.ObjectManager.GetObject(mail.ObjectId.Value);

            Assert.Equal("example.com: Printer", created.Summary);
            Assert.Equal(AgentId, created.AssigneeId);
            Assert.Contains("It is broken.", created.Description);
        }

        /// <summary>
        /// A mapping can leave a mail out or refuse it, and a value that is none refuses it too;
        /// nothing is created.
        /// </summary>
        [Theory]
        [InlineData("skip", "message", "no", InboundMailState.Ignored)]
        [InlineData("reject", "message", "no", InboundMailState.Rejected)]
        [InlineData("assign", "column", "subject", InboundMailState.Rejected)]
        public void Mapping_CreatesNothing(string type, string field, string value, InboundMailState expected)
        {
            var mailbox = Seed(nameof(Mapping_CreatesNothing) + type);

            Map(Block(type, ("target", "assignee"), (field, value)));

            var mail = Run(mailbox, Mail("agent@example.com", "Printer"));

            Assert.Equal(expected, mail.State);
            Assert.Null(mail.ObjectId);
        }

        /// <summary>
        /// A mapping naming a column or attribute that does not exist is not saved.
        /// </summary>
        [Fact]
        public void Mapping_IsChecked()
        {
            Seed(nameof(Mapping_IsChecked));

            Assert.Empty(MailMapping.Problems(MailMapping.Default(), ClassId));
            Assert.Equal(2, MailMapping.Problems($"[{Block("assign", ("target", "field:" + Guid.NewGuid()), ("column", "nope")).ToJsonString()}]", ClassId).Count);
        }

        /// <summary>
        /// The mail of a confirmed account becomes an object of that account, with its files,
        /// once.
        /// </summary>
        [Fact]
        public void Process_CreatesAnObject()
        {
            var mailbox = Seed(nameof(Process_CreatesAnObject));
            var raw = Mail("agent@example.com", "Printer on fire", "--b\r\n\r\nHelp\r\n--b\r\nContent-Type: text/csv\r\nContent-Disposition: attachment; filename=a.csv\r\n\r\n1;2\r\n--b--", extra: "Content-Type: multipart/mixed; boundary=b");

            var mail = Run(mailbox, raw);

            Assert.Equal(InboundMailState.Processed, mail.State);
            Assert.Null(mail.Raw);

            var created = CoreHub.ObjectManager.GetObject(mail.ObjectId.Value);

            Assert.Equal("Printer on fire", created.Summary);
            Assert.Equal(AgentId, created.CreatorId);
            Assert.Equal("a.csv", Assert.Single(CoreHub.AttachmentManager.GetAttachments(created.Id)).FileName);
            Assert.Single(mailbox.Read);

            mailbox.Mails.Add(raw);

            Assert.Equal(0, MailHub.InboundMailManager.Fetch());
        }

        /// <summary>
        /// A reply's file of the same name and size but other content is a new version; the same
        /// file sent again is not.
        /// </summary>
        [Fact]
        public void Process_KeepsAChangedFile()
        {
            var mailbox = Seed(nameof(Process_KeepsAChangedFile));

            byte[] WithFile(string subject, string content) => Mail("agent@example.com", subject, "--b\r\n\r\nHelp\r\n--b\r\nContent-Type: text/csv\r\nContent-Disposition: attachment; filename=a.csv\r\n\r\n" + content + "\r\n--b--", extra: "Content-Type: multipart/mixed; boundary=b");

            var id = Run(mailbox, WithFile("Printer", "1;2")).ObjectId.Value;
            var key = CoreHub.ObjectManager.GetObject(id).Key;

            Run(mailbox, WithFile($"Re: [{key}]", "3;4"));
            Run(mailbox, WithFile($"Re: [{key}]", "3;4"));

            var versions = CoreHub.AttachmentManager.GetVersions(id, "a.csv").ToList();

            Assert.Equal(["1;2", "3;4"], versions.Select(x => Encoding.UTF8.GetString(CoreHub.AttachmentManager.GetAttachment(x.Id).Content).Trim()));
        }

        /// <summary>
        /// An attempt that stops after the object is written still ends with its workflow started.
        /// </summary>
        [Fact]
        public void Process_StartsTheWorkflowOnARetry()
        {
            var mailbox = Seed(nameof(Process_StartsTheWorkflowOnARetry));
            var categoryId = Guid.NewGuid();
            var statusId = Guid.NewGuid();
            var workflowId = Guid.NewGuid();
            var fieldId = Guid.NewGuid();

            using (var db = MailHubFixture.CreateDbContext(nameof(Process_StartsTheWorkflowOnARetry)))
            {
                db.StatusCategories.Add(new StatusCategory { Id = categoryId, Name = "ToDo", Color = "#888888", IsDefault = true });
                db.Statuses.Add(new Status { Id = statusId, Name = "New", ClassId = ClassId, CategoryId = categoryId, State = StatusState.Active });
                db.Workflows.Add(new Workflow { Id = workflowId, Name = "Lifecycle", ClassId = ClassId, State = WorkflowState.Active, WorkflowStatuses = [new WorkflowStatus { StatusId = statusId, IsStart = true }] });
                db.Fields.Add(new Field { Id = fieldId, Name = "Status", ClassId = ClassId, FieldType = FieldType.Workflow, WorkflowId = workflowId, State = FieldState.Active });
                db.SaveChanges();
            }

            void Stop(object sender, Model.Entities.Object added) => throw new InvalidOperationException("stopped");

            CoreHub.ObjectManager.ObjectAdded += Stop;
            var mail = Run(mailbox, Mail("agent@example.com", "Printer"));
            CoreHub.ObjectManager.ObjectAdded -= Stop;

            Assert.Equal(InboundMailState.Pending, mail.State);
            Assert.Null(CoreHub.ValueManager.GetValue(mail.ObjectId.Value, fieldId));

            MailHub.InboundMailManager.ProcessDue(DateTime.UtcNow.AddHours(1));

            Assert.Equal(InboundMailState.Processed, ModelHub.GetInboundMailByMessageId(mail.MessageId).State);
            Assert.Equal("New", CoreHub.ValueManager.GetValue(mail.ObjectId.Value, fieldId)?.Data);
        }

        /// <summary>
        /// A From address the mail server does not confirm is nobody's: refused, and kept to be
        /// offered again.
        /// </summary>
        [Fact]
        public void Process_RefusesAnUnconfirmedSender()
        {
            var mailbox = Seed(nameof(Process_RefusesAnUnconfirmedSender));

            var mail = Run(mailbox, Mail("agent@example.com", "Hello", verified: false));

            Assert.Equal(InboundMailState.Rejected, mail.State);
            Assert.Equal("unknown", mail.Reason);
            Assert.Null(mail.ObjectId);
            Assert.True(MailHub.InboundMailManager.Reprocess(mail.Id));
        }

        /// <summary>
        /// An intake that accepts unknown senders writes as its owner and names the address.
        /// </summary>
        [Fact]
        public void Process_WritesAnUnknownSenderAsTheOwner()
        {
            var mailbox = Seed(nameof(Process_WritesAnUnknownSenderAsTheOwner), true);

            var mail = Run(mailbox, Mail("someone@else.org", "Hello", verified: false));
            var created = CoreHub.ObjectManager.GetObject(mail.ObjectId.Value);

            Assert.Equal(AdminId, created.CreatorId);
            Assert.Contains("someone@else.org", created.Description);
        }

        /// <summary>
        /// A reply naming the key becomes a comment without the quoted mail; an unknown sender
        /// cannot comment an object by naming it, but can answer what their own mail created.
        /// </summary>
        [Fact]
        public void Process_TurnsAReplyIntoAComment()
        {
            var mailbox = Seed(nameof(Process_TurnsAReplyIntoAComment), true);
            var first = Run(mailbox, Mail("someone@else.org", "Printer", verified: false, id: "first"));
            var key = CoreHub.ObjectManager.GetObject(first.ObjectId.Value).Key;

            var reply = Run(mailbox, Mail("agent@example.com", $"Re: Printer [{key}]", "Fixed.\r\n\r\n> It is broken."));

            var comment = Assert.Single(CoreHub.CommentManager.GetComments(first.ObjectId.Value));

            Assert.Equal(reply.CommentId, comment.Id);
            Assert.Equal(AgentId, comment.AuthorId);
            Assert.Equal("Fixed.", comment.Content);

            var stranger = Run(mailbox, Mail("intruder@else.org", $"Re: [{key}]", verified: false));

            Assert.Equal(InboundMailState.Rejected, stranger.State);

            var own = Run(mailbox, Mail("someone@else.org", "Re: Printer", "Thanks.", false, "In-Reply-To: <first@sender>"));

            Assert.Equal(InboundMailState.Processed, own.State);
            Assert.Equal(2, CoreHub.CommentManager.GetComments(first.ObjectId.Value).Count());
        }

        /// <summary>
        /// Automatic mail and mail of the mailbox itself are left alone, and one sender is
        /// limited per hour.
        /// </summary>
        [Fact]
        public void Process_StopsLoops()
        {
            var mailbox = Seed(nameof(Process_StopsLoops));

            Assert.Equal("automatic", Run(mailbox, Mail("agent@example.com", "Away", extra: "Auto-Submitted: auto-replied")).Reason);
            Assert.Equal("own", Run(mailbox, Mail("support@example.com", "Loop")).Reason);

            Run(mailbox, Mail("agent@example.com", "two"));
            Run(mailbox, Mail("agent@example.com", "three"));

            Assert.Equal("limit", Run(mailbox, Mail("agent@example.com", "four")).Reason);
        }

        /// <summary>
        /// An outgoing mail about an object names its key and the reply address, and an answer
        /// to it finds the object by its references.
        /// </summary>
        [Fact]
        public void Outgoing_LeadsTheReplyBack()
        {
            var mailbox = Seed(nameof(Outgoing_LeadsTheReplyBack));
            var transport = (FakeMailTransport)MailHub.Transport;
            var first = Run(mailbox, Mail("agent@example.com", "Printer"));
            var key = CoreHub.ObjectManager.GetObject(first.ObjectId.Value).Key;

            var sent = MailHub.MailManager.Enqueue(new MailRequest { Recipients = ["boss@example.com"], Subject = "News", Body = "x", ObjectId = first.ObjectId });
            MailHub.MailManager.ProcessDue(DateTime.UtcNow);

            Assert.Equal($"News [{key}]", Assert.Single(transport.Sent).Subject);
            Assert.Equal("support@example.com", transport.Sent[0].ReplyTo);

            var reply = Run(mailbox, Mail("boss@example.com", "Re: News", "Seen.", extra: $"In-Reply-To: <{sent.Id:N}@example.com>"));

            Assert.Equal(first.ObjectId, reply.ObjectId);
            Assert.NotNull(reply.CommentId);
        }
    }
}
