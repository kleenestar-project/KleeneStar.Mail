using KleeneStar.Automation;
using KleeneStar.Mail.WebAutomation;
using KleeneStar.Mail.WebMail;
using KleeneStar.Model;
using KleeneStar.Model.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Collections.Concurrent;
using System.Reflection;
using WebExpress.WebCore;
using WebExpress.WebCore.WebComponent;

namespace KleeneStar.Mail.Test.Fixture
{
    /// <summary>
    /// Wires the core, the automation plugin and this plugin to an isolated in-memory database:
    /// every manager backing field of <see cref="CoreHub"/>, <see cref="AutomationHub"/> and
    /// <see cref="MailHub"/> gets a fresh instance, found by reflection, and the mail server is
    /// a <see cref="FakeMailTransport"/>.
    /// </summary>
    internal static class MailHubFixture
    {
        /// <summary>
        /// Points the model at an in-memory database, builds every manager and configures a
        /// mail server that records what it is given.
        /// </summary>
        /// <param name="database">A unique name of the in-memory database.</param>
        /// <returns>The transport the mails are handed to.</returns>
        public static FakeMailTransport Initialize(string database)
        {
            KleeneStar.Core.WebManager.ObjectPathIndex.Disable();

            ModelHub.DatabaseSettings = new DatabaseSettings
            {
                Assembly = typeof(MailHubFixture).Assembly.GetName().Name,
                ConnectionString = database
            };

            foreach (var hub in new[] { typeof(CoreHub), typeof(AutomationHub), typeof(MailHub) })
            {
                foreach (var field in hub.GetFields(BindingFlags.NonPublic | BindingFlags.Static))
                {
                    var ctor = field.FieldType.IsClass && !field.FieldType.IsAbstract && typeof(IComponentManager).IsAssignableFrom(field.FieldType)
                        ? field.FieldType.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(IComponentHub), typeof(IHttpServerContext)], null)
                        : null;

                    if (ctor is not null)
                    {
                        field.SetValue(null, ctor.Invoke([null, null]));
                    }
                }
            }

            // without a plugin manager the action catalog knows only the automation plugin's
            // own actions; in a running host it finds this one in this plugin's assembly
            AutomationHub.AutomationActionManager.Register(new EmailAction());

            var transport = new FakeMailTransport();

            MailHub.Transport = transport;
            MailHub.Settings = new MailSettings { Host = "smtp.example.com", From = "kleenestar@example.com", MaxAttempts = 3 };

            return transport;
        }

        /// <summary>
        /// Creates a context over the same in-memory database, for the arrange phase.
        /// </summary>
        /// <param name="database">The database name.</param>
        /// <returns>The context.</returns>
        public static KleeneStarDbContext CreateDbContext(string database)
        {
            return InMemoryDbContextFactory.Create(database);
        }
    }

    /// <summary>
    /// A mail server that records what it is given, or refuses as it is told.
    /// </summary>
    internal sealed class FakeMailTransport : IMailTransport
    {
        /// <summary>
        /// Gets the mails handed over.
        /// </summary>
        public List<MailEnvelope> Sent { get; } = [];

        /// <summary>
        /// Gets or sets the refusal of the next attempts, or <c>null</c> to take them.
        /// </summary>
        public MailTransportException Refusal { get; set; }

        /// <summary>
        /// Gets or sets what happens while a mail is handed over, or <c>null</c>.
        /// </summary>
        public Action<MailEnvelope> Sending { get; set; }

        /// <summary>
        /// Takes a mail, or refuses it.
        /// </summary>
        /// <param name="settings">The mail server.</param>
        /// <param name="envelope">The mail.</param>
        public void Send(MailSettings settings, MailEnvelope envelope)
        {
            Sending?.Invoke(envelope);

            if (Refusal is not null)
            {
                throw Refusal;
            }

            Sent.Add(envelope);
        }
    }

    /// <summary>
    /// The provider the model loads by the fixture's assembly name: the first public static
    /// <c>Create(string)</c> of this assembly.
    /// </summary>
    public static class InMemoryDbContextFactory
    {
        private static readonly ConcurrentDictionary<string, DbContextOptions<KleeneStarDbContext>> _options = new();

        /// <summary>
        /// Creates a context over the named in-memory database.
        /// </summary>
        /// <param name="connectionString">The database name.</param>
        /// <returns>The context.</returns>
        public static KleeneStarDbContext Create(string connectionString)
        {
            var key = string.IsNullOrWhiteSpace(connectionString) ? "MailTestDb" : connectionString;
            var options = _options.GetOrAdd(key, name => new DbContextOptionsBuilder<KleeneStarDbContext>()
                .UseInMemoryDatabase(name)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options);

            return new KleeneStarDbContext(options);
        }
    }
}
