using KleeneStar.Core;
using KleeneStar.Core.WebParameter;
using KleeneStar.Core.WebPermission;
using KleeneStar.Core.WebRestApi;
using KleeneStar.Model.Entities;
using WebExpress.WebCore.WebMessage;

namespace KleeneStar.Mail.WebMail
{
    /// <summary>
    /// Who may manage the mail intakes of a workspace: an administrator of the installation.
    /// </summary>
    /// <remarks>
    /// The mailbox is one for the whole installation, so an intake decides which workspace sees
    /// which mail, and it writes as whoever saved it. Administering one workspace is not enough
    /// for either.
    /// </remarks>
    public static class InboxAuthorization
    {
        /// <summary>
        /// Returns the workspace of the route.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>The workspace, or <c>null</c>.</returns>
        public static Workspace WorkspaceOf(IRequest request)
        {
            var key = request?.GetParameter<WorkspaceKeyParameter>()?.Value;

            return string.IsNullOrWhiteSpace(key) ? null : CoreHub.WorkspaceManager.GetWorkspaceByKey(key);
        }

        /// <summary>
        /// Refuses a page to a caller who may not manage mail intakes.
        /// </summary>
        /// <param name="request">The request.</param>
        public static void Demand(IRequest request)
        {
            if (!AccountAuthorization.IsAdministrator(request))
            {
                throw PageAuthorization.Refuse();
            }
        }
    }
}
