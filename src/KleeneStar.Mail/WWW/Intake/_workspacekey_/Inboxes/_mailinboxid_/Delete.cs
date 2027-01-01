using KleeneStar.Core;
using KleeneStar.Core.WebAttribute;
using KleeneStar.Core.WebControl;
using KleeneStar.Core.WebManager;
using KleeneStar.Core.WebParameter;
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

namespace KleeneStar.Mail.WWW.Intake._workspacekey_.Inboxes._mailinboxid_
{
    /// <summary>
    /// Confirms the removal of a mail intake.
    /// </summary>
    [WebIcon<IconTrash>]
    [Title("kleenestar.mail:inbox.delete.title")]
    [Scope<IScopeGeneral>]
    [Scope<IScopeWorkspaceAdministration>]
    public sealed class Delete : IPage<VisualTreeWebApp>, IScopeGeneral, IScopeWorkspaceAdministration
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public Delete()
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

            var keyParameter = renderContext.Request.GetParameter<WorkspaceKeyParameter>();
            var workspace = InboxAuthorization.WorkspaceOf(renderContext.Request);
            var inbox = Guid.TryParse(renderContext.Request.GetParameter<MailInboxIdParameter>()?.Value, out var id)
                ? MailHub.InboundMailManager.GetInbox(id)
                : null;

            visualTree.BreadcrumbUri = WorkspaceBreadcrumb.For(renderContext, workspace, CoreHub.GetUri<global::KleeneStar.Mail.WWW.Intake._workspacekey_.Index>()?.BindParameters(keyParameter), renderContext.Request.Uri);
            visualTree.Content.MainPanel.Headline.Title = "kleenestar.mail:inbox.delete.title";

            if (workspace is null || inbox?.WorkspaceId != workspace.Id)
            {
                return;
            }

            var name = inbox.Name;

            var form = new ControlDataForm("mail-inbox-delete-form")
            {
                ServiceFactory = _ => DataServiceDescriptor.FormData(CoreHub.GetUri<Api._1_.Inboxes._workspacekey_.Delete>()?.BindParameters(keyParameter)?.ToString()),
                Method = _ => RequestMethod.POST,
                SuccessAction = _ => TypeRestFormSuccess.FollowUri
            };

            form.Add(new PresetHiddenInput("mail-inbox-delete-id") { Name = _ => "id", Value = _ => inbox.Id.ToString() });
            // inside the form: the dialog shows the form of this page and nothing else
            form.Add(new ControlFormItemStaticText() { Text = _ => name, Classes = ["fw-bold"] });
            form.Add(new ControlFormItemStaticText() { Text = _ => "kleenestar.mail:inbox.delete.description", Classes = ["text-secondary"] });
            form.AddPrimaryButton(new ControlFormItemButtonSubmit()
            {
                Text = _ => "webexpress.webapp:delete.label",
                Icon = _ => new IconTrash(),
                Color = _ => new PropertyColorButton(TypeColorButton.Danger)
            });
            visualTree.Content.MainPanel.AddPrimary(form);
        }
    }
}
