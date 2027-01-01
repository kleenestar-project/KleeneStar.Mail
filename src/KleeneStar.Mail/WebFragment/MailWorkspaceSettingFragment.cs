using KleeneStar.Core.WebFragment.Workspace;
using KleeneStar.Core.WebRestApi;
using WebExpress.WebApp.WebScope;
using WebExpress.WebCore.WebAttribute;
using WebExpress.WebCore.WebFragment;
using WebExpress.WebCore.WebUri;
using WebExpress.WebUI.WebControl;
using WebExpress.WebUI.WebIcon;
using WebExpress.WebUI.WebPage;

namespace KleeneStar.Mail.WebFragment
{
    /// <summary>
    /// The cog entry that leads to the mail intakes of the workspace.
    /// </summary>
    [Section<SectionWorkspaceSettingPrimary>]
    [Scope<IScopeGeneral>]
    [Order(75)]
    public sealed class MailWorkspaceSettingFragment : WorkspaceSettingItemFragment
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        /// <param name="fragmentContext">The context of the fragment.</param>
        public MailWorkspaceSettingFragment(IFragmentContext fragmentContext)
            : base(fragmentContext)
        {
            Text = _ => "kleenestar.mail:inbox.manage.label";
            Icon = _ => new IconEnvelope();
        }

        /// <summary>
        /// Returns the address of the intakes of the workspace, for who may manage them.
        /// </summary>
        /// <param name="renderContext">The render context.</param>
        /// <returns>The address, or <c>null</c> to hide the entry.</returns>
        protected override IUri Destination(IRenderControlContext renderContext)
        {
            return AccountAuthorization.IsAdministrator(renderContext?.Request)
                ? UriOf<global::KleeneStar.Mail.WWW.Intake._workspacekey_.Index>(renderContext)
                : null;
        }
    }
}
