using KleeneStar.Core;
using KleeneStar.Core.WebAttribute;
using KleeneStar.Core.WebParameter;
using KleeneStar.Core.WebScope;
using KleeneStar.Core.WebUri;
using KleeneStar.Mail.WebMail;
using KleeneStar.Model.Entities;
using System.Linq;
using WebExpress.WebApp.WebControl;
using WebExpress.WebApp.WebData;
using WebExpress.WebApp.WebPage;
using WebExpress.WebApp.WebScope;
using WebExpress.WebCore.WebAttribute;
using WebExpress.WebCore.WebMessage;
using WebExpress.WebCore.WebPage;
using WebExpress.WebUI.WebControl;
using WebExpress.WebUI.WebIcon;

namespace KleeneStar.Mail.WWW.Intake._workspacekey_
{
    /// <summary>
    /// Offers a refused, failed or ignored mail again. The overview opens it in a modal.
    /// </summary>
    [WebIcon<IconPaperPlane>]
    [Title("kleenestar.mail:inbox.retry.button")]
    [Scope<IScopeGeneral>]
    [Scope<IScopeWorkspaceAdministration>]
    public sealed class Retry : IPage<VisualTreeWebApp>, IScopeGeneral, IScopeWorkspaceAdministration
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public Retry()
        {
        }

        /// <summary>
        /// Returns whether a received mail can be processed again. A mail that was too large was
        /// never fetched.
        /// </summary>
        /// <param name="mail">The mail.</param>
        /// <returns><see langword="true"/> when it is offered.</returns>
        internal static bool Offers(InboundMail mail)
        {
            return mail.State is InboundMailState.Rejected or InboundMailState.Failed or InboundMailState.Ignored && mail.Reason != "size";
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

            visualTree.BreadcrumbUri = WorkspaceBreadcrumb.For(renderContext, workspace, CoreHub.GetUri<Index>()?.BindParameters(keyParameter), renderContext.Request.Uri);
            visualTree.Content.MainPanel.Headline.Title = "kleenestar.mail:inbox.retry.button";

            if (workspace is null)
            {
                return;
            }

            var selection = new ControlFormItemInputSelection("mail-inbox-retry")
            {
                Name = _ => "id",
                Label = _ => "kleenestar.mail:inbox.retry.label",
                Required = _ => true
            };

            foreach (var mail in MailHub.InboundMailManager.GetLog(workspace.Id, 50).Where(Offers))
            {
                var label = $"{mail.Sender}: {mail.Subject}";

                selection.Add(new ControlFormItemInputSelectionItem(mail.Id.ToString()) { Text = _ => label, Icon = _ => new IconEnvelope() });
            }

            var form = new ControlDataForm("mail-inbox-retry-form")
            {
                ServiceFactory = _ => DataServiceDescriptor.FormData(CoreHub.GetUri<Api._1_.Inboxes._workspacekey_.Retry>()?.BindParameters(keyParameter)?.ToString()),
                Method = _ => RequestMethod.POST,
                SuccessAction = _ => TypeRestFormSuccess.FollowUri
            };

            form.Add(selection);
            form.AddPrimaryButton(new ControlFormItemButtonSubmit()
            {
                Text = _ => "kleenestar.mail:inbox.retry.button",
                Icon = _ => new IconPaperPlane(),
                Color = _ => new PropertyColorButton(TypeColorButton.Primary)
            });
            visualTree.Content.MainPanel.AddPrimary(form);
        }
    }
}
