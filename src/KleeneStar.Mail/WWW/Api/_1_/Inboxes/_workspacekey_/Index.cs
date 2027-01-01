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
    /// The mail intakes of a workspace: <c>GET</c> lists them, <c>POST</c> adds one or, with an
    /// <c>id</c>, changes one. For administrators of the installation.
    /// </summary>
    [Title("kleenestar.mail:inbox.api.title")]
    [WorkspaceKeySegment]
    [Cache]
    public sealed class Index : IRestApi
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public Index()
        {
        }

        /// <summary>
        /// The body of an intake.
        /// </summary>
        public sealed class InboxPayload
        {
            /// <summary>Gets or sets the intake to change, or empty.</summary>
            public string Id { get; set; }

            /// <summary>Gets or sets the name.</summary>
            public string Name { get; set; }

            /// <summary>Gets or sets the folder.</summary>
            public string Folder { get; set; }

            /// <summary>Gets or sets the recipient address.</summary>
            public string Address { get; set; }

            /// <summary>Gets or sets the class of new objects.</summary>
            public string ClassId { get; set; }

            /// <summary>Gets or sets <c>reject</c> or <c>accept</c> for unknown senders.</summary>
            public string Unknown { get; set; }

            /// <summary>Gets or sets <c>active</c> or <c>disabled</c>.</summary>
            public string State { get; set; }
        }

        /// <summary>
        /// Handles <c>GET</c>: the intakes, or the record the form loads.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>The answer.</returns>
        [Method(RequestMethod.GET)]
        public IResponse Retrieve(IRequest request)
        {
            var refusal = Authorize(request, out var workspace);

            if (refusal is not null)
            {
                return refusal;
            }

            if (!JsonApi.IsFormLoad(request))
            {
                return JsonApi.Json(MailHub.InboundMailManager.GetInboxes(workspace.Id).Select(ToDto));
            }

            var edited = JsonApi.ParseId(request.GetParameter("id")?.Value) is Guid id ? MailHub.InboundMailManager.GetInbox(id) : null;

            if (edited is not null && edited.WorkspaceId != workspace.Id)
            {
                return new ResponseNotFound();
            }

            return JsonApi.Json(new
            {
                data = new
                {
                    id = edited?.Id.ToString() ?? string.Empty,
                    name = edited?.Name ?? string.Empty,
                    folder = edited?.Folder ?? "INBOX",
                    address = edited?.Address ?? string.Empty,
                    classId = edited?.ClassId.ToString() ?? string.Empty,
                    unknown = edited?.AcceptUnknown == true ? "accept" : "reject",
                    state = edited is null || edited.Enabled ? "active" : "disabled"
                }
            });
        }

        /// <summary>
        /// Handles <c>POST</c>: saves an intake. The caller becomes its owner.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>The stored intake, or why it was not stored.</returns>
        [Method(RequestMethod.POST)]
        public IResponse Save(IRequest request)
        {
            var refusal = Authorize(request, out var workspace);

            if (refusal is not null)
            {
                return refusal;
            }

            var payload = JsonApi.Read<InboxPayload>(request);

            if (payload is null)
            {
                return new ResponseBadRequest();
            }

            var id = JsonApi.ParseId(payload.Id);
            var existing = id is Guid known ? MailHub.InboundMailManager.GetInbox(known) : null;

            if (id is not null && existing?.WorkspaceId != workspace.Id)
            {
                return new ResponseNotFound();
            }

            var inbox = existing ?? new MailInbox { Id = Guid.NewGuid(), WorkspaceId = workspace.Id };

            inbox.Name = payload.Name?.Trim();
            inbox.Folder = payload.Folder?.Trim();
            inbox.Address = string.IsNullOrWhiteSpace(payload.Address) ? null : payload.Address.Trim().ToLowerInvariant();
            inbox.ClassId = JsonApi.ParseId(payload.ClassId) ?? Guid.Empty;
            inbox.AcceptUnknown = payload.Unknown == "accept";
            inbox.Enabled = payload.State != "disabled";
            inbox.OwnerId = CoreHub.SessionManager.GetCurrentIdentityId(request);

            var problems = MailHub.InboundMailManager.Validate(inbox);

            if (problems.Count > 0)
            {
                return JsonApi.Refuse(string.Join(" ", problems.Select(x => I18N.Translate(request, x))));
            }

            MailHub.InboundMailManager.SaveInbox(inbox);

            return JsonApi.Json(new { id = inbox.Id, uri = Overview(request) });
        }

        /// <summary>
        /// Refuses a caller who may not manage intakes, or a workspace that is unknown.
        /// </summary>
        internal static IResponse Authorize(IRequest request, out Workspace workspace)
        {
            workspace = InboxAuthorization.WorkspaceOf(request);

            if (!AccountAuthorization.IsAdministrator(request))
            {
                return new ResponseForbidden();
            }

            return workspace is null ? new ResponseNotFound() : null;
        }

        /// <summary>
        /// Returns the address of the intakes page of the route's workspace.
        /// </summary>
        internal static string Overview(IRequest request)
        {
            return CoreHub.GetUri<global::KleeneStar.Mail.WWW.Intake._workspacekey_.Index>()?.BindParameters(request.GetParameter<WorkspaceKeyParameter>())?.ToString();
        }

        private static object ToDto(MailInbox inbox)
        {
            return new
            {
                id = inbox.Id,
                name = inbox.Name,
                folder = inbox.Folder,
                address = inbox.Address,
                classId = inbox.ClassId,
                unknown = inbox.AcceptUnknown ? "accept" : "reject",
                state = inbox.Enabled ? "active" : "disabled"
            };
        }
    }
}
