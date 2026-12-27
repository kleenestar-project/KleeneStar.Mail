using KleeneStar.Core;
using KleeneStar.Core.WebRestApi;
using KleeneStar.Mail.WebMail.Inbound;
using KleeneStar.Model.Entities;
using System.Linq;
using WebExpress.WebCore.Internationalization;
using WebExpress.WebCore.WebAttribute;
using WebExpress.WebCore.WebMessage;
using WebExpress.WebCore.WebRestApi;

namespace KleeneStar.Mail.WWW.Api._1_.Inboxes._workspacekey_
{
    /// <summary>
    /// The mapping of a mail intake: <c>/api/1/inboxes/{workspacekey}/mapping</c>. For
    /// administrators of the installation.
    /// </summary>
    [Title("kleenestar.mail:inbox.api.title")]
    [Cache]
    public sealed class Mapping : IRestApi
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public Mapping()
        {
        }

        /// <summary>
        /// The body of a mapping.
        /// </summary>
        public sealed class MappingPayload
        {
            /// <summary>Gets or sets the intake.</summary>
            public string Id { get; set; }

            /// <summary>Gets or sets the block tree as JSON.</summary>
            public string Mapping { get; set; }
        }

        /// <summary>
        /// Handles <c>GET ?id</c>: the mapping the editor opens with.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>The answer.</returns>
        [Method(RequestMethod.GET)]
        public IResponse Retrieve(IRequest request)
        {
            var refusal = Find(request, request.GetParameter("id")?.Value, out var inbox);

            return refusal ?? JsonApi.Json(new { data = new { id = inbox.Id.ToString(), mapping = inbox.Mapping ?? MailMapping.Default() } });
        }

        /// <summary>
        /// Handles <c>POST</c>: saves the mapping. The caller becomes the intake's owner.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>The outcome, or why it was not stored.</returns>
        [Method(RequestMethod.POST)]
        public IResponse Save(IRequest request)
        {
            var payload = JsonApi.Read<MappingPayload>(request);
            var refusal = Find(request, payload?.Id, out var inbox);

            if (refusal is not null)
            {
                return refusal;
            }

            var tree = payload.Mapping?.Trim();

            inbox.Mapping = string.IsNullOrEmpty(tree) || tree == "[]" ? null : tree;
            inbox.OwnerId = CoreHub.SessionManager.GetCurrentIdentityId(request);

            var problems = MailMapping.Problems(inbox.Mapping, inbox.ClassId);

            if (problems.Count > 0)
            {
                return JsonApi.Refuse(string.Join(" ", problems.Select(x => x.Text(key => I18N.Translate(request, key)))));
            }

            MailHub.InboundMailManager.SaveInbox(inbox);

            return JsonApi.Json(new { id = inbox.Id, uri = Index.Overview(request) });
        }

        private static IResponse Find(IRequest request, string id, out MailInbox inbox)
        {
            inbox = null;

            var refusal = Index.Authorize(request, out var workspace);

            if (refusal is not null)
            {
                return refusal;
            }

            inbox = JsonApi.ParseId(id) is { } inboxId ? MailHub.InboundMailManager.GetInbox(inboxId) : null;

            return inbox?.WorkspaceId != workspace.Id ? new ResponseNotFound() : null;
        }
    }
}
