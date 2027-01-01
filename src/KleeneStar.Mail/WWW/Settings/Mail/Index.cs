using KleeneStar.Core.WebRestApi;
using KleeneStar.Core;
using KleeneStar.Core.WebSettingPage;
using KleeneStar.Mail.WebMail;
using KleeneStar.Model.Entities;
using System.Collections.Generic;
using System.Globalization;
using WebExpress.WebApp.WebScope;
using WebExpress.WebApp.WebSettingPage;
using WebExpress.WebCore.Internationalization;
using WebExpress.WebCore.WebAttribute;
using WebExpress.WebCore.WebPage;
using WebExpress.WebCore.WebSettingPage;
using WebExpress.WebUI.WebControl;
using WebExpress.WebUI.WebIcon;
using WebExpress.WebApp.WebControl;
using WebExpress.WebApp.WebData;
using WebExpress.WebCore.WebMessage;

namespace KleeneStar.Mail.WWW.Settings.Mail
{
    /// <summary>
    /// The settings page of the outgoing mail, in the system settings: the mail server in
    /// effect (the password only as set or not), the outbox with its newest mails, and a test
    /// mail to check the server.
    /// </summary>
    /// <remarks>
    /// The mail server is configured in the settings file or by environment variables - the
    /// password belongs in one - so the page shows the configuration rather than editing it.
    /// </remarks>
    [Title("kleenestar.mail:mail.title")]
    [WebIcon<IconEnvelope>]
    [SettingGroup<SettingGroupSystemGeneral>()]
    [SettingSection(SettingSection.Secondary)]
    [Policy<global::WebExpress.WebCore.WebPolicies.AuthenticatedAccessPolicy>]
    [Scope<IScopeAdmin>]
    public sealed class Index : ISettingPage<VisualTreeWebAppSetting>, IScopeAdmin
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public Index()
        {
        }

        /// <summary>
        /// Processing of the resource.
        /// </summary>
        /// <param name="renderContext">The context for rendering the page.</param>
        /// <param name="visualTree">The visual tree of the web application.</param>
        public void Process(IRenderContext renderContext, VisualTreeWebAppSetting visualTree)
        {
            MailAuthorization.Demand(renderContext?.Request);

            string Translate(string key) => I18N.Translate(renderContext, key);

            var settings = MailHub.Settings ?? new MailSettings();
            var panel = visualTree.Content.MainPanel;

            panel.AddPrimary(new ControlText()
            {
                Text = _ => Translate("kleenestar.mail:mail.description"),
                Margin = _ => new PropertySpacingMargin(PropertySpacing.Space.Two)
            });

            if (!settings.IsConfigured)
            {
                panel.AddPrimary(new ControlAlert("kleenestar-mail-unconfigured")
                {
                    Text = _ => Translate("kleenestar.mail:mail.unconfigured"),
                    BackgroundColor = _ => new PropertyColorBackgroundAlert(TypeColorBackgroundAlert.Warning),
                    Dismissibility = _ => TypeDismissibilityAlert.None
                });
            }

            // the configuration in effect, environment overrides included; never the password
            var server = string.IsNullOrWhiteSpace(settings.Host) ? "-" : $"{settings.Host}:{settings.EffectivePort}";
            var security = settings.Security.ToString();
            var sender = string.IsNullOrWhiteSpace(settings.From) ? "-" : $"{settings.FromName} <{settings.From}>";
            var account = string.IsNullOrWhiteSpace(settings.UserName) ? Translate("kleenestar.mail:mail.account.none") : settings.UserName;
            var password = Translate(string.IsNullOrEmpty(settings.Password) ? "kleenestar.mail:mail.password.unset" : "kleenestar.mail:mail.password.set");
            var retries = settings.MaxAttempts.ToString(CultureInfo.InvariantCulture);
            var configuration = new ControlTable() { Striped = _ => TypeStripedTable.Row }
                .AddColumn(Translate("kleenestar.mail:mail.setting"))
                .AddColumn(Translate("kleenestar.mail:mail.value"));

            void Row(string key, string value)
            {
                var label = Translate(key);

                configuration.AddRow(new ControlTableCell() { Text = _ => label }, new ControlTableCell() { Text = _ => value });
            }

            Row("kleenestar.mail:mail.server", server);
            Row("kleenestar.mail:mail.security", security);
            Row("kleenestar.mail:mail.sender", sender);
            Row("kleenestar.mail:mail.account", account);
            Row("kleenestar.mail:mail.password", password);
            Row("kleenestar.mail:mail.attempts", retries);

            panel.AddPrimary(configuration);

            // the outbox: how much waits, and the newest mails
            var counts = MailHub.MailManager.Count();
            var summary = string.Format
            (
                Translate("kleenestar.mail:mail.outbox.summary"),
                counts.GetValueOrDefault(MailMessageState.Pending),
                counts.GetValueOrDefault(MailMessageState.Sent),
                counts.GetValueOrDefault(MailMessageState.Failed)
            );

            panel.AddPrimary(new ControlText()
            {
                Text = _ => "kleenestar.mail:mail.outbox.heading",
                Format = _ => TypeFormatText.H5,
                Margin = _ => new PropertySpacingMargin(PropertySpacing.Space.None, PropertySpacing.Space.None, PropertySpacing.Space.Four, PropertySpacing.Space.Two)
            });
            panel.AddPrimary(new ControlText() { Text = _ => summary, TextColor = _ => new PropertyColorText(TypeColorText.Secondary) });

            var messages = MailHub.MailManager.GetMessages(null, 50);

            if (messages.Count > 0)
            {
                var states = new ControlTableTemplateChip
                {
                    Items = _ =>
                    [
                        new("pending", "kleenestar.mail:mail.state.pending", "warning"),
                        new("sent", "kleenestar.mail:mail.state.sent", "success"),
                        new("failed", "kleenestar.mail:mail.state.failed", "danger")
                    ]
                };
                var table = new ControlTable() { Striped = _ => TypeStripedTable.Row }.AddColumns
                (
                    TableTemplates.PageColumn(Translate("kleenestar.mail:mail.outbox.created"), TableTemplates.PageMoments(renderContext.Request)),
                    TableTemplates.PageColumn(Translate("kleenestar.mail:mail.outbox.recipients")),
                    TableTemplates.PageColumn(Translate("kleenestar.mail:mail.outbox.subject")),
                    TableTemplates.PageColumn(Translate("kleenestar.mail:mail.outbox.state"), states),
                    TableTemplates.PageColumn(Translate("kleenestar.mail:mail.outbox.attempts")),
                    TableTemplates.PageColumn(Translate("kleenestar.mail:mail.outbox.error"))
                );

                foreach (var message in messages)
                {
                    var created = TableTemplates.Moment(message.Created);
                    var recipients = message.Recipients ?? string.Empty;
                    var subject = message.Subject ?? string.Empty;
                    var state = message.State.ToString().ToLowerInvariant();
                    var attempts = message.Attempts.ToString(CultureInfo.InvariantCulture);
                    var error = message.LastError ?? string.Empty;

                    table.AddRow
                    (
                        new ControlTableCell() { Text = _ => created },
                        new ControlTableCell() { Text = _ => recipients },
                        new ControlTableCell() { Text = _ => subject },
                        new ControlTableCell() { Text = _ => state },
                        new ControlTableCell() { Text = _ => attempts },
                        new ControlTableCell() { Text = _ => error }
                    );
                }

                panel.AddPrimary(table);
            }

            // a test mail goes out right away, so the answer says whether the server took it
            panel.AddPrimary(new ControlText()
            {
                Text = _ => "kleenestar.mail:mail.test.heading",
                Format = _ => TypeFormatText.H5,
                Margin = _ => new PropertySpacingMargin(PropertySpacing.Space.None, PropertySpacing.Space.None, PropertySpacing.Space.Four, PropertySpacing.Space.Two)
            });

            // the form sits on the page; the answer, sent or refused, is shown in place
            var form = new ControlDataForm("kleenestar-mail-test-form")
            {
                ServiceFactory = _ => DataServiceDescriptor.FormData(CoreHub.GetUri<global::KleeneStar.Mail.WWW.Api._1_.Mail.Index>()?.ToString()),
                Method = _ => RequestMethod.POST
            };

            form.Add(new ControlFormItemInputText("kleenestar-mail-test-address")
            {
                Name = _ => "address",
                Label = _ => "kleenestar.mail:mail.test.recipient",
                Help = _ => "kleenestar.mail:mail.test.help",
                Required = _ => true
            });
            form.AddPrimaryButton(new ControlFormItemButtonSubmit()
            {
                Text = _ => "kleenestar.mail:mail.test.send",
                Icon = _ => new IconPaperPlane(),
                Color = _ => new PropertyColorButton(TypeColorButton.Primary)
            });
            panel.AddPrimary(form);

            AddIncoming(renderContext, panel);
        }

        /// <summary>
        /// Adds the mailbox in effect and the test of its connection.
        /// </summary>
        private static void AddIncoming(IRenderContext renderContext, IControlWebAppMain panel)
        {
            var imap = MailHub.Imap;
            var server = imap.IsConfigured ? $"{imap.Host}:{imap.Port} ({imap.UserName})" : I18N.Translate(renderContext, "kleenestar.mail:imap.unconfigured");

            panel.AddPrimary(new ControlText()
            {
                Text = _ => "kleenestar.mail:imap.heading",
                Format = _ => TypeFormatText.H5,
                Margin = _ => new PropertySpacingMargin(PropertySpacing.Space.None, PropertySpacing.Space.None, PropertySpacing.Space.Four, PropertySpacing.Space.Two)
            });
            panel.AddPrimary(new ControlText() { Text = _ => server, TextColor = _ => new PropertyColorText(TypeColorText.Secondary) });

            var form = new ControlDataForm("kleenestar-mail-imap-form")
            {
                ServiceFactory = _ => DataServiceDescriptor.FormData(CoreHub.GetUri<global::KleeneStar.Mail.WWW.Api._1_.Mail.Imap>()?.ToString()),
                Method = _ => RequestMethod.POST
            };

            form.AddPrimaryButton(new ControlFormItemButtonSubmit()
            {
                Text = _ => "kleenestar.mail:imap.test",
                Icon = _ => new IconPlug()
            });
            panel.AddPrimary(form);
        }
    }
}
