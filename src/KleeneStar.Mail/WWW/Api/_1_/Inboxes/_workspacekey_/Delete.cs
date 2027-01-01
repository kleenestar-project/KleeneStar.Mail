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
    /// Removes a mail intake: <c>/api/1/inboxes/{workspacekey}/delete</c>.
    /// </summary>
    [Title("kleenestar.mail:inbox.api.title")]
    [Cache]
    public sealed class Delete : IRestApi
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public Delete()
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

            if (id is not Guid inboxId || MailHub.InboundMailManager.GetInbox(inboxId)?.WorkspaceId != workspace.Id)
            {
                return new ResponseNotFound();
            }

            MailHub.InboundMailManager.RemoveInbox(inboxId);

            return JsonApi.Json(new { id, uri = Index.Overview(request) });
        }
    }
}
