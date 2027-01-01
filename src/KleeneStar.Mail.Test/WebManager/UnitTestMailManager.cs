using KleeneStar.Mail.Test.Fixture;
using KleeneStar.Mail.WebMail;
using KleeneStar.Mail.WebManager;
using KleeneStar.Model;
using KleeneStar.Model.Entities;

namespace KleeneStar.Mail.Test.WebManager
{
    /// <summary>
    /// Tests the outbox: recording once per key, sending, trying again with a growing pause,
    /// giving up, and waiting while no mail server is configured.
    /// </summary>
    [Collection("NonParallelTests")]
    public class UnitTestMailManager
    {
        /// <summary>
        /// Records a mail to an address.
        /// </summary>
        private static MailMessage Enqueue(string key = null, params string[] recipients)
        {
            return MailHub.MailManager.Enqueue(new MailRequest
            {
                Recipients = recipients.Length == 0 ? ["agent@example.com"] : recipients,
                Subject = "Outage\nBcc: x@example.com",
                Body = "The mail server is down.",
                Key = key,
                Source = "test"
            });
        }

        /// <summary>
        /// A due mail is handed to the mail server once and marked sent, with its subject on
        /// one line and its recipients each once.
        /// </summary>
        [Fact]
        public void ProcessDue_SendsTheMail()
        {
            var transport = MailHubFixture.Initialize(nameof(ProcessDue_SendsTheMail));
            var message = Enqueue(null, "agent@example.com", "AGENT@example.com", "boss@example.com", "nobody");

            Assert.Equal(1, MailHub.MailManager.ProcessDue(DateTime.UtcNow));
            Assert.Equal(0, MailHub.MailManager.ProcessDue(DateTime.UtcNow));

            var sent = Assert.Single(transport.Sent);

            Assert.Equal(message.Id, sent.Id);
            Assert.Equal(["agent@example.com", "boss@example.com"], sent.To);
            Assert.Equal("Outage Bcc: x@example.com", sent.Subject);

            var stored = ModelHub.GetMailMessage(message.Id);

            Assert.Equal(MailMessageState.Sent, stored.State);
            Assert.Equal(1, stored.Attempts);
            Assert.NotNull(stored.Sent);
        }

        /// <summary>
        /// A second replica that works the outbox while the first is still sending - its cluster
        /// lock ran out - takes the waiting mails, not the one being sent, and the first leaves
        /// those alone: every mail goes out once.
        /// </summary>
        [Fact]
        public void ProcessDue_SendsAMailOnceBetweenTwoReplicas()
        {
            var transport = MailHubFixture.Initialize(nameof(ProcessDue_SendsAMailOnceBetweenTwoReplicas));
            var messages = Enumerable.Range(0, 3).Select(_ => Enqueue()).ToList();
            var second = -1;

            transport.Sending = _ =>
            {
                transport.Sending = null;
                second = MailHub.MailManager.ProcessDue(DateTime.UtcNow);
            };

            Assert.Equal(1, MailHub.MailManager.ProcessDue(DateTime.UtcNow));
            Assert.Equal(2, second);
            Assert.Equal(messages.Select(x => x.Id).Order(), transport.Sent.Select(x => x.Id).Order());
            Assert.All(messages, x => Assert.Equal(MailMessageState.Sent, ModelHub.GetMailMessage(x.Id).State));
        }

        /// <summary>
        /// A claimed mail belongs to its worker until the claim runs out; the worker that lost it
        /// can no longer write its outcome.
        /// </summary>
        [Fact]
        public void Claim_BelongsToItsHolder()
        {
            MailHubFixture.Initialize(nameof(Claim_BelongsToItsHolder));

            var id = Enqueue().Id;
            var now = DateTime.UtcNow;
            var lease = TimeSpan.FromMinutes(5);
            var first = ModelHub.ClaimMailMessage(id, "a", now, lease);

            Assert.NotNull(first);
            Assert.Null(ModelHub.ClaimMailMessage(id, "b", now.AddMinutes(4), lease));
            Assert.Empty(ModelHub.GetDueMailMessages(now.AddMinutes(4), 10));
            Assert.Single(ModelHub.GetDueMailMessages(now.AddMinutes(6), 10));

            var second = ModelHub.ClaimMailMessage(id, "b", now.AddMinutes(6), lease);

            second.State = MailMessageState.Sent;
            Assert.True(ModelHub.UpdateMailMessage(second));

            first.State = MailMessageState.Failed;
            Assert.False(ModelHub.UpdateMailMessage(first));

            var stored = ModelHub.GetMailMessage(id);

            Assert.Equal(MailMessageState.Sent, stored.State);
            Assert.Null(stored.LockedBy);
            Assert.Null(stored.LockedUntil);
        }

        /// <summary>
        /// A mail with a key is recorded once: the second request answers the first mail.
        /// </summary>
        [Fact]
        public void Enqueue_RecordsAKeyOnce()
        {
            MailHubFixture.Initialize(nameof(Enqueue_RecordsAKeyOnce));

            var first = Enqueue("automation:job:1");
            var second = Enqueue("automation:job:1");
            var other = Enqueue(null);

            Assert.Equal(first.Id, second.Id);
            Assert.NotEqual(first.Id, other.Id);
            Assert.Equal(2, MailHub.MailManager.GetMessages(null, 10).Count);
        }

        /// <summary>
        /// A request without any address is refused.
        /// </summary>
        [Fact]
        public void Enqueue_RefusesAMailToNobody()
        {
            MailHubFixture.Initialize(nameof(Enqueue_RefusesAMailToNobody));

            Assert.Throws<ArgumentException>(() => Enqueue(null, "nobody", "agent@example.com; boss@example.com"));
        }

        /// <summary>
        /// A mail server that cannot be reached delays the mail by a growing pause; after the
        /// last attempt the mail is given up, and offered again it goes out.
        /// </summary>
        [Fact]
        public void ProcessDue_TriesAgainAndGivesUp()
        {
            var transport = MailHubFixture.Initialize(nameof(ProcessDue_TriesAgainAndGivesUp));
            var message = Enqueue();
            var now = DateTime.UtcNow;

            transport.Refusal = new MailTransportException("The mail server could not be reached.", false);

            MailHub.MailManager.ProcessDue(now);

            var first = ModelHub.GetMailMessage(message.Id);

            Assert.Equal(MailMessageState.Pending, first.State);
            Assert.Equal(1, first.Attempts);
            Assert.Equal(now.AddMinutes(1), first.NextAttempt);
            Assert.Equal(0, MailHub.MailManager.ProcessDue(now.AddSeconds(30)));

            MailHub.MailManager.ProcessDue(now.AddMinutes(1));
            Assert.Equal(now.AddMinutes(6), ModelHub.GetMailMessage(message.Id).NextAttempt);

            MailHub.MailManager.ProcessDue(now.AddMinutes(6));

            var given = ModelHub.GetMailMessage(message.Id);

            Assert.Equal(MailMessageState.Failed, given.State);
            Assert.Equal(3, given.Attempts);
            Assert.Contains("could not be reached", given.LastError);

            transport.Refusal = null;

            Assert.NotNull(MailHub.MailManager.Retry(message.Id));
            Assert.Null(MailHub.MailManager.Retry(Guid.NewGuid()));
            Assert.Equal(1, MailHub.MailManager.ProcessDue(DateTime.UtcNow.AddSeconds(1)));
            Assert.Equal(MailMessageState.Sent, ModelHub.GetMailMessage(message.Id).State);
        }

        /// <summary>
        /// A permanent refusal - an unknown recipient - gives the mail up at once.
        /// </summary>
        [Fact]
        public void ProcessDue_GivesUpAPermanentRefusal()
        {
            var transport = MailHubFixture.Initialize(nameof(ProcessDue_GivesUpAPermanentRefusal));
            var message = Enqueue();

            transport.Refusal = new MailTransportException("550 unknown recipient", true);
            MailHub.MailManager.ProcessDue(DateTime.UtcNow);

            var stored = ModelHub.GetMailMessage(message.Id);

            Assert.Equal(MailMessageState.Failed, stored.State);
            Assert.Equal(1, stored.Attempts);
        }

        /// <summary>
        /// Without a mail server nothing is tried: the mail waits, its attempts untouched, and
        /// goes out once a server is configured.
        /// </summary>
        [Fact]
        public void ProcessDue_WaitsWithoutAMailServer()
        {
            var transport = MailHubFixture.Initialize(nameof(ProcessDue_WaitsWithoutAMailServer));
            var configured = MailHub.Settings;
            var message = Enqueue();

            MailHub.Settings = new MailSettings();

            Assert.Equal(0, MailHub.MailManager.ProcessDue(DateTime.UtcNow));
            Assert.Equal(0, ModelHub.GetMailMessage(message.Id).Attempts);

            MailHub.Settings = configured;

            Assert.Equal(1, MailHub.MailManager.ProcessDue(DateTime.UtcNow));
            Assert.Single(transport.Sent);
        }

        /// <summary>
        /// The mails sent or given up are removed past their retention; waiting ones stay.
        /// </summary>
        [Fact]
        public void Prune_KeepsWaitingMails()
        {
            MailHubFixture.Initialize(nameof(Prune_KeepsWaitingMails));

            Enqueue();
            MailHub.MailManager.ProcessDue(DateTime.UtcNow);
            Enqueue();

            Assert.Equal(1, MailHub.MailManager.Prune(DateTime.UtcNow.AddMinutes(1)));
            Assert.Equal(MailMessageState.Pending, Assert.Single(MailHub.MailManager.GetMessages(null, 10)).State);
        }

        /// <summary>
        /// A refusal of the recipient is permanent; a server that is busy or refuses the
        /// sign-in is tried again.
        /// </summary>
        [Fact]
        public void IsPermanent_GivesUpOnlyRefusedRecipients()
        {
            Assert.True(SmtpMailTransport.IsPermanent(System.Net.Mail.SmtpStatusCode.MailboxUnavailable));
            Assert.True(SmtpMailTransport.IsPermanent(System.Net.Mail.SmtpStatusCode.TransactionFailed));
            Assert.False(SmtpMailTransport.IsPermanent(System.Net.Mail.SmtpStatusCode.MailboxBusy));
            Assert.False(SmtpMailTransport.IsPermanent(System.Net.Mail.SmtpStatusCode.GeneralFailure));
            Assert.False(SmtpMailTransport.IsPermanent(System.Net.Mail.SmtpStatusCode.MustIssueStartTlsFirst));
        }

        /// <summary>
        /// The message built for the server carries the sender, a message id that stays the
        /// same across attempts, marks itself as automatic and keeps its subject on one line.
        /// </summary>
        [Fact]
        public void Build_MarksTheMessage()
        {
            var id = Guid.NewGuid();
            using var message = SmtpMailTransport.Build
            (
                new MailSettings { Host = "smtp.example.com", From = "desk@example.com", FromName = "Service desk" },
                new MailEnvelope { Id = id, To = ["agent@example.com"], Subject = "Outage\r\nBcc: x@example.com", Body = "Down." }
            );

            Assert.Equal($"<{id:N}@example.com>", message.Headers["Message-ID"]);
            Assert.Equal("auto-generated", message.Headers["Auto-Submitted"]);
            Assert.Equal("desk@example.com", message.From.Address);
            Assert.Equal("Service desk", message.From.DisplayName);
            Assert.Equal("agent@example.com", Assert.Single(message.To).Address);
            Assert.Equal("Outage Bcc: x@example.com", message.Subject);
            Assert.Equal("Down.", message.Body);
            Assert.Empty(message.Bcc);
        }
    }
}
