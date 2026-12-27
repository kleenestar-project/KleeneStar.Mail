using KleeneStar.Core;
using KleeneStar.Mail.WebMail;
using KleeneStar.Mail.WebMail.Inbound;
using Microsoft.Extensions.Primitives;
using System;
using WebExpress.WebCore;
using WebExpress.WebCore.WebAttribute;
using WebExpress.WebCore.WebComponent;
using WebExpress.WebCore.WebPlugin;

namespace KleeneStar.Mail
{
    /// <summary>
    /// Plugin entry point of the outgoing mail: an outbox in the database, a worker that sends
    /// it over SMTP and tries again while the mail server is not reachable, and the automation
    /// action <c>email</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The mail server is configured in the plugin's settings, <c>Plugins:kleenestar.mail:Smtp</c>
    /// (<c>Host</c>, <c>Port</c>, <c>Security</c> <c>StartTls</c> or <c>None</c>, <c>UserName</c>,
    /// <c>Password</c>, <c>From</c>, <c>FromName</c>), sent through the framework's
    /// <c>System.Net.Mail</c> without any library of its own; the password belongs in an environment variable
    /// (<c>WEBEXPRESS_Plugins__kleenestar.mail__Smtp__Password</c>), not in a file. Without a
    /// host the mails wait in the outbox.
    /// </para>
    /// <para>
    /// The outbox table stays in the model (<c>MailMessage</c>), because the installation has one
    /// database and one migration history; without the plugin it is simply not read.
    /// </para>
    /// </remarks>
    [Name("kleenestar.mail:plugin.name")]
    [Description("kleenestar.mail:plugin.description")]
    [Icon("/assets/img/kleenestar.mail.svg")]
    [Application<KleeneStarApplication>()]
    [Dependency("webexpress.webapp")]
    [Dependency("kleenestar.core")]
    [Dependency("kleenestar.automation")]
    public sealed class KleeneStarPlugin : IPlugin
    {
        private readonly IPluginContext _pluginContext;
        private readonly IHttpServerContext _httpServerContext;
        private IDisposable _settingsWatch;
        private MailWorker _worker;
        private InboundWorker _inboundWorker;

        /// <summary>
        /// Initializes a new instance of the class. Invoked by WebExpress via reflection.
        /// </summary>
        /// <param name="pluginContext">The context of this plugin, carrying its settings.</param>
        /// <param name="httpServerContext">The server context, for the log.</param>
        /// <param name="componentHub">The component hub the plugin's manager is registered with.</param>
        public KleeneStarPlugin(IPluginContext pluginContext, IHttpServerContext httpServerContext, IComponentHub componentHub)
        {
            _pluginContext = pluginContext;
            _httpServerContext = httpServerContext;
            MailHub.ComponentHub = componentHub;
            MailHub.Settings = MailSettings.Read(pluginContext?.Settings);
            MailHub.Imap = ImapSettings.Read(pluginContext?.Settings);
        }

        /// <summary>
        /// Follows changes of the settings and starts the worker that sends the outbox.
        /// </summary>
        public void Run()
        {
            try
            {
                var settings = _pluginContext?.Settings;

                if (settings is not null)
                {
                    // an operator editing the file changes the mail server without a restart
                    _settingsWatch = ChangeToken.OnChange(settings.GetReloadToken, () =>
                    {
                        MailHub.Settings = MailSettings.Read(settings);
                        MailHub.Imap = ImapSettings.Read(settings);
                    });
                }

                if (!MailHub.Settings.IsConfigured)
                {
                    _httpServerContext?.Log?.Info("No mail server is configured (Plugins:kleenestar.mail:Smtp:Host); mails wait in the outbox.");
                }

                // only a running host sends; a test that runs the plugin has no host
                if (MailHub.ComponentHub is not null)
                {
                    MailHub.InboundMailManager.Connect();
                    _worker = new MailWorker();
                    _inboundWorker = new InboundWorker();
                }
            }
            catch (Exception ex)
            {
                _httpServerContext?.Log?.Exception(ex);
            }
        }

        /// <summary>
        /// Stops the worker. A mail it was sending is sent; the others stay in the outbox.
        /// </summary>
        public void Dispose()
        {
            _settingsWatch?.Dispose();
            _worker?.Dispose();
            _worker = null;
            _inboundWorker?.Dispose();
            _inboundWorker = null;
        }
    }
}
