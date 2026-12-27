using KleeneStar.Core.WebRestApi;
using KleeneStar.Mail.WebMail;
using WebExpress.WebApp.WebRestApi;
using WebExpress.WebCore.Internationalization;
using WebExpress.WebCore.WebAttribute;
using WebExpress.WebCore.WebMessage;
using WebExpress.WebCore.WebRestApi;

namespace KleeneStar.Mail.WWW.Api._1_.Mail
{
    /// <summary>
    /// Tests the connection to the mailbox: <c>POST /api/1/mail/imap</c>, for administrators.
    /// </summary>
    [Title("kleenestar.mail:imap.api.title")]
    [Cache]
    public sealed class Imap : IRestApi
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public Imap()
        {
        }

        /// <summary>
        /// Handles <c>GET</c>: the load of the settings page's form.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>An empty record, or <c>403</c>.</returns>
        [Method(RequestMethod.GET)]
        public IResponse Retrieve(IRequest request)
        {
            return MailAuthorization.MayManage(request) ? JsonApi.EmptyForm() : new ResponseForbidden();
        }

        /// <summary>
        /// Handles <c>POST</c>: signs in to the mailbox.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>The outcome, or <c>403</c>.</returns>
        [Method(RequestMethod.POST)]
        public IResponse Test(IRequest request)
        {
            if (!MailAuthorization.MayManage(request))
            {
                return new ResponseForbidden();
            }

            if (!MailHub.Imap.IsConfigured)
            {
                return JsonApi.Refuse(I18N.Translate(request, "kleenestar.mail:imap.unconfigured"));
            }

            try
            {
                var unread = MailHub.InboundMailManager.TestConnection();

                return new RestApiCrudResultUpdate { Message = string.Format(I18N.Translate(request, "kleenestar.mail:imap.test.ok"), unread) }.ToResponse();
            }
            catch (MailTransportException ex)
            {
                return JsonApi.Refuse(I18N.Translate(request, "kleenestar.mail:imap.test.failed") + " " + ex.Message);
            }
        }
    }
}
