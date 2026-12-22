using KleeneStar.Core.WebPermission;
using KleeneStar.Core.WebRestApi;
using WebExpress.WebCore.WebMessage;

namespace KleeneStar.Mail.WebMail
{
    /// <summary>
    /// Who may see the outbox and send a test mail: the administrators, as for every setting
    /// of the installation (fail closed on the administrators group).
    /// </summary>
    public static class MailAuthorization
    {
        /// <summary>
        /// Determines whether the caller may manage the mail settings.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns><see langword="true"/> for an administrator.</returns>
        public static bool MayManage(IRequest request)
        {
            return AccountAuthorization.IsAdministrator(request);
        }

        /// <summary>
        /// Refuses a page to a caller who may not manage the mail settings; WebExpress answers
        /// the refusal in place.
        /// </summary>
        /// <param name="request">The request.</param>
        public static void Demand(IRequest request)
        {
            if (!MayManage(request))
            {
                throw PageAuthorization.Refuse();
            }
        }
    }
}
