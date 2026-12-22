using KleeneStar.Automation;
using KleeneStar.Automation.WebAutomation;
using KleeneStar.Automation.WebManager;
using KleeneStar.Mail.Test.Fixture;
using KleeneStar.Model;
using KleeneStar.Model.Entities;
using ObjectEntity = KleeneStar.Model.Entities.Object;

namespace KleeneStar.Mail.Test.WebAutomation
{
    /// <summary>
    /// Tests the automation action <c>email</c>: recipients by role, account and address,
    /// computed subjects, and a mail written once although the job runs again.
    /// </summary>
    [Collection("NonParallelTests")]
    public class UnitTestEmailAction
    {
        private static readonly Guid WorkspaceId = Guid.Parse("3A11E000-0000-4000-8000-000000000001");
        private static readonly Guid ClassId = Guid.Parse("3A11E000-0000-4000-8000-000000000002");
        private static readonly Guid AgentId = Guid.Parse("3A11E000-0000-4000-8000-000000000003");
        private static readonly Guid LockedId = Guid.Parse("3A11E000-0000-4000-8000-000000000004");

        /// <summary>
        /// Seeds a workspace, a class, an agent with an address and a locked account.
        /// </summary>
        private static FakeMailTransport Seed(string database)
        {
            var transport = MailHubFixture.Initialize(database);

            using var db = MailHubFixture.CreateDbContext(database);

            db.Workspaces.Add(new Workspace { Id = WorkspaceId, Key = "MAIL", Name = "Mail" });
            db.Classes.Add(new Class { Id = ClassId, Name = "Incident", WorkspaceId = WorkspaceId });
            db.Identities.Add(new Identity { Id = AgentId, Name = "Agent", UserName = "agent", Email = "agent@example.com", PasswordHash = "x" });
            db.Identities.Add(new Identity { Id = LockedId, Name = "Gone", UserName = "gone", Email = "gone@example.com", PasswordHash = "x", State = IdentityState.Locked });
            db.SaveChanges();

            return transport;
        }

        /// <summary>
        /// Creates an object assigned to the agent.
        /// </summary>
        private static Guid Object(string database)
        {
            var id = Guid.NewGuid();

            using var db = MailHubFixture.CreateDbContext(database);

            db.Objects.Add(new ObjectEntity(id) { Key = "MAIL-" + Random.Shared.Next(1000, 9999), Summary = "Printer on fire", WorkspaceId = WorkspaceId, ClassId = ClassId, AssigneeId = AgentId, CreatorId = LockedId });
            db.SaveChanges();

            return id;
        }

        /// <summary>
        /// A rule writes a mail to the assignee and an address, with computed values; the
        /// locked reporter is left out, and the worker sends it.
        /// </summary>
        [Fact]
        public void Rule_WritesTheMail()
        {
            var database = nameof(Rule_WritesTheMail);
            var transport = Seed(database);

            AutomationHub.AutomationManager.AddRule(new AutomationRule
            {
                Name = "mail the assignee",
                WorkspaceId = WorkspaceId,
                Trigger = AutomationTriggerManager.ObjectCreated,
                Actions = "email assignee, reporter, oncall@example.com: [{{object.key}}] {{object.summary}} | Please look at {{object.key}}.",
                RunAsId = AgentId,
                State = AutomationRuleState.Active
            });

            var objectId = Object(database);
            var key = CoreHub.ObjectManager.GetObject(objectId).Key;

            AutomationHub.AutomationManager.Raise(new AutomationEvent
            {
                Trigger = AutomationTriggerManager.ObjectCreated,
                ObjectId = objectId,
                Occurrence = "commit:" + Guid.NewGuid().ToString("N")
            });
            AutomationHub.AutomationManager.ProcessDue();

            var message = Assert.Single(MailHub.MailManager.GetMessages(null, 10));

            Assert.Equal("agent@example.com, oncall@example.com", message.Recipients);
            Assert.Equal($"[{key}] Printer on fire", message.Subject);
            Assert.Equal($"Please look at {key}.", message.Body);
            Assert.Equal(objectId, message.ObjectId);
            Assert.Equal(WorkspaceId, message.WorkspaceId);
            Assert.Equal("automation", message.Source);

            MailHub.MailManager.ProcessDue(DateTime.UtcNow);

            Assert.Equal(["agent@example.com", "oncall@example.com"], Assert.Single(transport.Sent).To);
        }

        /// <summary>
        /// An action run again under the same idempotency key writes no second mail.
        /// </summary>
        [Fact]
        public void Execute_WritesOncePerKey()
        {
            var database = nameof(Execute_WritesOncePerKey);
            Seed(database);

            var objectId = Object(database);
            var action = new KleeneStar.Mail.WebAutomation.EmailAction();
            var context = new AutomationActionContext
            {
                Object = CoreHub.ObjectManager.GetObject(objectId),
                Job = new AutomationJob { Id = Guid.NewGuid() },
                Index = 0
            };

            action.Execute(context, "assignee: Outage");
            action.Execute(context, "assignee: Outage");

            var message = Assert.Single(MailHub.MailManager.GetMessages(null, 10));

            Assert.Contains("Printer on fire", message.Body);
        }

        /// <summary>
        /// Nobody to write to is no failure: no mail is written.
        /// </summary>
        [Fact]
        public void Execute_WritesNothingToNobody()
        {
            var database = nameof(Execute_WritesNothingToNobody);
            Seed(database);

            var context = new AutomationActionContext
            {
                Object = CoreHub.ObjectManager.GetObject(Object(database)),
                Job = new AutomationJob { Id = Guid.NewGuid() },
                Index = 0
            };

            new KleeneStar.Mail.WebAutomation.EmailAction().Execute(context, "reporter, watchers: Outage");

            Assert.Empty(MailHub.MailManager.GetMessages(null, 10));
        }

        /// <summary>
        /// Saving refuses a mail without subject or with a recipient that is neither a role,
        /// an account nor an address.
        /// </summary>
        [Fact]
        public void Validate_RefusesWhatCannotBeSent()
        {
            Seed(nameof(Validate_RefusesWhatCannotBeSent));

            var action = new KleeneStar.Mail.WebAutomation.EmailAction();

            Assert.Null(action.Validate("assignee, agent, desk@example.com: Outage | Text", null));
            Assert.Null(action.Validate("watchers: Outage", null));
            Assert.NotNull(action.Validate("assignee", null));
            Assert.NotNull(action.Validate("assignee: ", null));
            Assert.Contains("nobody", action.Validate("nobody: Outage", null));
            Assert.Contains(AutomationHub.AutomationManager.Validate(new AutomationRule
            {
                Name = "x",
                WorkspaceId = WorkspaceId,
                Trigger = AutomationTriggerManager.ObjectCreated,
                Actions = "email nobody: Outage"
            }), x => x.StartsWith("Line 1:", StringComparison.Ordinal));
        }
    }
}
