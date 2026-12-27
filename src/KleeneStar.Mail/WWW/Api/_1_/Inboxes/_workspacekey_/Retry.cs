using KleeneStar.Core;
using KleeneStar.Core.WebAttribute;
using KleeneStar.Core.WebParameter;
using KleeneStar.Core.WebRestApi;
using KleeneStar.Mail.WebMail;
using KleeneStar.Model.Entities;
using System;
using System.Linq;
using WebExpress.WebCore.Internationalization;
using WebExpress.WebCore.WebAttribute;
using WebExpress.WebCore.WebMessage;
using WebExpress.WebCore.WebRestApi;

namespace KleeneStar.Mail.WWW.Api._1_.Inboxes._workspacekey_
{
    /// <summary>
    /// Offers a refused or failed mail again: <c>/api/1/inboxes/{workspacekey}/retry</c>.
    /// </summary>
    [Title("kleenestar.mail:inbox.api.title")]
    [Cache]
    public sealed class Retry : IRestApi
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public Retry()
        {
        }

        /// <summary>
        /// Handles <c>GET</c>: the load of the page's form, which opens on no record.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>An empty record, or the refusal.</returns>
        [Method(RequestMethod.GET)]
        public IResponse Retrieve(IRequest request)
        {
            return Index.Authorize(request, out _) ?? JsonApi.EmptyForm();
        }

        /// <summary>
        /// Handles <c>POST {"id"}</c>.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>The outcome.</returns>
        [Method(RequestMethod.POST)]
        public IResponse Apply(IRequest request)
        {
            var refusal = Index.Authorize(request, out var workspace);

            if (refusal is not null)
            {
                return refusal;
            }

            var id = JsonApi.ParseId(JsonApi.Read<JsonApi.IdPayload>(request)?.Id);

            // only a mail one of this workspace's intakes took
            if (id is not Guid mailId || !MailHub.InboundMailManager.GetLog(workspace.Id, 500).Any(x => x.Id == mailId))
            {
                return new ResponseNotFound();
            }

            if (!MailHub.InboundMailManager.Reprocess(mailId))
            {
                return JsonApi.Refuse(I18N.Translate(request, "kleenestar.mail:inbox.retry.refused"));
            }

            return JsonApi.Json(new { id, uri = Index.Overview(request) });
        }
    }
}
