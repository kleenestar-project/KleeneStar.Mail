using KleeneStar.Core;
using KleeneStar.Core.WebAttribute;
using KleeneStar.Core.WebControl;
using KleeneStar.Core.WebManager;
using KleeneStar.Core.WebParameter;
using KleeneStar.Core.WebRestApi;
using KleeneStar.Core.WebScope;
using KleeneStar.Core.WebUri;
using KleeneStar.Mail.WebMail;
using KleeneStar.Mail.WebParameter;
using KleeneStar.Model.Entities;
using System;
using System.Linq;
using WebExpress.WebApp.WebControl;
using WebExpress.WebApp.WebData;
using WebExpress.WebApp.WebPage;
using WebExpress.WebApp.WebScope;
using WebExpress.WebCore.Internationalization;
using WebExpress.WebCore.WebAttribute;
using WebExpress.WebCore.WebMessage;
using WebExpress.WebCore.WebPage;
using WebExpress.WebUI.WebControl;
using WebExpress.WebUI.WebIcon;
using WebExpress.WebIndex.Queries;

namespace KleeneStar.Mail.WWW.Intake._workspacekey_
{
    /// <summary>
    /// The mail intakes of a workspace, and what became of the mails they took.
    /// </summary>
    [WebIcon<IconEnvelope>]
    [Title("kleenestar.mail:inbox.manage.title")]
    [WorkspaceKeySegment]
    [Scope<IScopeGeneral>]
    [Scope<IScopeWorkspaceAdministration>]
    public sealed class Index : IPage<VisualTreeWebApp>, IScopeGeneral, IScopeWorkspaceAdministration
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
        public void Process(IRenderContext renderContext, VisualTreeWebApp visualTree)
        {
            InboxAuthorization.Demand(renderContext?.Request);

            string Translate(string key) => I18N.Translate(renderContext, key);

            var keyParameter = renderContext.Request.GetParameter<WorkspaceKeyParameter>();
            var workspace = InboxAuthorization.WorkspaceOf(renderContext.Request);
            var panel = visualTree.Content.MainPanel;

            visualTree.BreadcrumbUri = WorkspaceBreadcrumb.For(renderContext, workspace, CoreHub.GetUri<Index>()?.BindParameters(keyParameter));
            panel.Headline.Title = "kleenestar.mail:inbox.manage.title";

            if (workspace is null)
            {
                return;
            }

            panel.AddPrimary(new ControlText()
            {
                Text = _ => "kleenestar.mail:inbox.manage.description",
                TextColor = _ => new PropertyColorText(TypeColorText.Secondary),
                Margin = _ => new PropertySpacingMargin(PropertySpacing.Space.None, PropertySpacing.Space.None, PropertySpacing.Space.Three, PropertySpacing.Space.None)
            });

            if (MailHub.Imap?.IsConfigured != true)
            {
                panel.AddPrimary(new ControlAlert("kleenestar-mail-inbox-unconfigured")
                {
                    Text = _ => Translate("kleenestar.mail:imap.unconfigured"),
                    BackgroundColor = _ => new PropertyColorBackgroundAlert(TypeColorBackgroundAlert.Warning),
                    Dismissibility = _ => TypeDismissibilityAlert.None
                });
            }

            var newUri = CoreHub.GetUri<Add>()?.BindParameters(keyParameter);

            panel.Headline.AddPrimary(new ControlButtonLink()
            {
                Text = _ => "kleenestar.mail:inbox.add",
                Icon = _ => new IconPlus(),
                PrimaryAction = _ => new ActionModal("modal-form", newUri, TypeModalSize.ExtraLarge),
                BackgroundColor = _ => new PropertyColorButton(TypeColorButton.Primary)
            });

            var inboxes = MailHub.InboundMailManager.GetInboxes(workspace.Id);

            if (inboxes.Count == 0)
            {
                panel.AddPrimary(new ControlText()
                {
                    Text = _ => "kleenestar.mail:inbox.empty",
                    TextColor = _ => new PropertyColorText(TypeColorText.Secondary)
                });

                return;
            }

            var states = new ValueChipPageTemplate
            (
                ("active", "kleenestar.mail:inbox.state.active", "success", ChoiceIcon.State("active")),
                ("disabled", "kleenestar.mail:inbox.state.disabled", "danger", ChoiceIcon.State("disabled"))
            );
            var table = new ControlTable() { Striped = _ => TypeStripedTable.Row }.AddColumns
            (
                TableTemplates.PageColumn(Translate("kleenestar.mail:inbox.name")),
                TableTemplates.PageColumn(Translate("kleenestar.mail:inbox.folder")),
                TableTemplates.PageColumn(Translate("kleenestar.mail:inbox.address")),
                TableTemplates.PageColumn(Translate("kleenestar.mail:inbox.class")),
                TableTemplates.PageColumn(Translate("kleenestar.mail:inbox.state"), states)
            );

            foreach (var inbox in inboxes)
            {
                var id = new MailInboxIdParameter(inbox.Id);
                var editUri = CoreHub.GetUri<Inboxes._mailinboxid_.Index>()?.BindParameters(keyParameter)?.BindParameters(id);
                var deleteUri = CoreHub.GetUri<Inboxes._mailinboxid_.Delete>()?.BindParameters(keyParameter)?.BindParameters(id);
                var name = inbox.Name;
                var folder = inbox.Folder;
                var address = inbox.Address ?? "-";
                var @class = CoreHub.ClassManager.GetClass(inbox.ClassId)?.Name ?? "-";
                var state = inbox.Enabled ? "active" : "disabled";
                var deleteLabel = Translate("webexpress.webapp:delete.label");

                var row = new ControlTableRow
                (
                    null,
                    new ControlTableCellPanel().Add(new ControlLink() { Text = _ => name, Uri = _ => editUri }),
                    new ControlTableCell() { Text = _ => folder },
                    new ControlTableCell() { Text = _ => address },
                    new ControlTableCell() { Text = _ => @class },
                    new ControlTableCell() { Text = _ => state }
                );

                row.Add(new ControlDropdownItemLink()
                {
                    Text = _ => deleteLabel,
                    Icon = _ => new IconTrash(),
                    Color = _ => TypeColorText.Danger,
                    PrimaryAction = _ => new ActionModal("modal-form", deleteUri, TypeModalSize.Small)
                });
                table.AddRows(row);
            }

            panel.AddPrimary(table);
            AddLog(renderContext, panel, workspace, keyParameter);
        }

        /// <summary>
        /// Adds the log of the intakes and the form that offers a refused mail again.
        /// </summary>
        private static void AddLog(IRenderContext renderContext, IControlWebAppMain panel, Workspace workspace, WorkspaceKeyParameter keyParameter)
        {
            string Translate(string key) => I18N.Translate(renderContext, key);

            var log = MailHub.InboundMailManager.GetLog(workspace.Id, 50);

            // the retry action stands at the end of the heading's row, above the log it acts on
            var header = new ControlFlex
            (
                "mail-inbox-log-header",
                new ControlText()
                {
                    Text = _ => "kleenestar.mail:inbox.log.heading",
                    Format = _ => TypeFormatText.H5
                }
            )
            {
                Layout = _ => TypeLayoutFlex.Default,
                Justify = _ => TypeJustifiedFlex.Between,
                Margin = _ => new PropertySpacingMargin(PropertySpacing.Space.None, PropertySpacing.Space.None, PropertySpacing.Space.Four, PropertySpacing.Space.Two)
            };

            if (log.Any(Retry.Offers))
            {
                var retryUri = CoreHub.GetUri<Retry>()?.BindParameters(keyParameter);

                header.Add(new ControlButton("mail-inbox-retry-open")
                {
                    Text = _ => "kleenestar.mail:inbox.retry.button",
                    Icon = _ => new IconPaperPlane(),
                    BackgroundColor = _ => new PropertyColorButton(TypeColorButton.Primary),
                    PrimaryAction = _ => new ActionModal("modal-form", retryUri, TypeModalSize.Large)
                });
            }

            panel.AddPrimary(header);

            if (log.Count == 0)
            {
                panel.AddPrimary(new ControlText()
                {
                    Text = _ => "kleenestar.mail:inbox.log.empty",
                    TextColor = _ => new PropertyColorText(TypeColorText.Secondary)
                });

                return;
            }

            var states = new ControlTableTemplateChip
            {
                Items = _ =>
                [
                    new("pending", "kleenestar.mail:inbound.state.pending", "warning"),
                    new("processed", "kleenestar.mail:inbound.state.processed", "success"),
                    new("rejected", "kleenestar.mail:inbound.state.rejected", "danger"),
                    new("ignored", "kleenestar.mail:inbound.state.ignored", "secondary"),
                    new("failed", "kleenestar.mail:inbound.state.failed", "danger")
                ]
            };
            var table = new ControlTable() { Striped = _ => TypeStripedTable.Row }.AddColumns
            (
                TableTemplates.PageColumn(Translate("kleenestar.mail:inbox.log.received"), TableTemplates.PageMoments(renderContext.Request)),
                TableTemplates.PageColumn(Translate("kleenestar.mail:inbox.log.sender")),
                TableTemplates.PageColumn(Translate("kleenestar.mail:inbox.log.subject")),
                TableTemplates.PageColumn(Translate("kleenestar.mail:inbox.state"), states),
                TableTemplates.PageColumn(Translate("kleenestar.mail:inbox.log.reason")),
                TableTemplates.PageColumn(Translate("kleenestar.mail:inbox.log.object"))
            );

            foreach (var mail in log)
            {
                var received = TableTemplates.Moment(mail.Received);
                var sender = mail.Sender ?? "-";
                var subject = mail.Subject ?? string.Empty;
                var state = mail.State.ToString().ToLowerInvariant();
                var reason = Reason(renderContext, mail.Reason);
                var key = mail.State == InboundMailState.Processed && mail.ObjectId is Guid objectId
                    ? CoreHub.ObjectManager.GetObject(objectId)?.Key ?? string.Empty
                    : string.Empty;

                table.AddRow
                (
                    new ControlTableCell() { Text = _ => received },
                    new ControlTableCell() { Text = _ => sender },
                    new ControlTableCell() { Text = _ => subject },
                    new ControlTableCell() { Text = _ => state },
                    new ControlTableCell() { Text = _ => reason },
                    new ControlTableCell() { Text = _ => key }
                );
            }

            panel.AddPrimary(table);
        }

        /// <summary>
        /// Tells a reason in the reader's language; a failure carries its message behind the code.
        /// </summary>
        private static string Reason(IRenderContext renderContext, string reason)
        {
            if (string.IsNullOrEmpty(reason) || reason == "again")
            {
                return string.Empty;
            }

            var colon = reason.IndexOf(':');
            var text = I18N.Translate(renderContext, "kleenestar.mail:inbound.reason." + (colon < 0 ? reason : reason[..colon]));

            return colon < 0 ? text : $"{text}{reason[colon..]}";
        }
    }
}
