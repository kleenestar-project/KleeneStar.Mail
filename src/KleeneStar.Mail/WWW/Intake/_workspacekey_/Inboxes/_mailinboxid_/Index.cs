using KleeneStar.Core.WebScope;
using KleeneStar.Mail.WebParameter;
using WebExpress.WebApp.WebPage;
using WebExpress.WebApp.WebScope;
using WebExpress.WebCore.WebAttribute;
using WebExpress.WebCore.WebPage;
using WebExpress.WebUI.WebIcon;

namespace KleeneStar.Mail.WWW.Intake._workspacekey_.Inboxes._mailinboxid_
{
    /// <summary>
    /// Changes a mail intake, named by its id in the address.
    /// </summary>
    [WebIcon<IconEnvelope>]
    [Title("kleenestar.mail:inbox.title")]
    [SegmentGuid<MailInboxIdParameter>]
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
            Add.Render(renderContext, visualTree, renderContext.Request.GetParameter<MailInboxIdParameter>()?.Value ?? string.Empty);
        }
    }
}
