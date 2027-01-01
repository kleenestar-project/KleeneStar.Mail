using KleeneStar.Core.WebRestApi;
using KleeneStar.Mail.WebMail;
using KleeneStar.Model.Entities;
using System;
using System.Linq;
using WebExpress.WebApp.WebRestApi;
using WebExpress.WebCore.Internationalization;
using WebExpress.WebCore.WebAttribute;
using WebExpress.WebCore.WebMessage;
using WebExpress.WebCore.WebRestApi;

namespace KleeneStar.Mail.WWW.Api._1_.Mail
{
    /// <summary>
    /// The outbox over REST, for administrators: <c>GET</c> lists the newest mails
    /// (<c>?state=pending|sent|failed</c>), <c>POST {"address"}</c> sends a test mail right
    /// away, <c>PUT {"id"}</c> offers a given up mail again.
    /// </summary>
    [Title("kleenestar.mail:mail.api.title")]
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
        /// The body of a test mail.
        /// </summary>
        public sealed class TestPayload
        {
            /// <summary>
            /// Gets or sets the recipient.
            /// </summary>
            public string Address { get; set; }
        }

        /// <summary>
        /// Handles <c>GET</c>: the newest mails of the outbox.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>The mails as JSON, or <c>403</c>.</returns>
        [Method(RequestMethod.GET)]
        public IResponse Retrieve(IRequest request)
        {
            if (!MailAuthorization.MayManage(request))
            {
                return new ResponseForbidden();
            }

            // the test form of the settings page loads before it is used; it opens on no record
            if (JsonApi.IsFormLoad(request))
            {
                return JsonApi.EmptyForm();
            }

            MailMessageState? state = Enum.TryParse<MailMessageState>(request.GetParameter("state")?.Value, true, out var parsed) ? parsed : null;

            return JsonApi.Json(MailHub.MailManager.GetMessages(state, 200).Select(x => new
            {
                id = x.Id,
                recipients = x.Recipients,
                subject = x.Subject,
                source = x.Source,
                workspaceId = x.WorkspaceId,
                objectId = x.ObjectId,
                state = x.State.ToString().ToLowerInvariant(),
                attempts = x.Attempts,
                nextAttempt = x.NextAttempt,
                lastError = x.LastError,
                created = x.Created,
                sent = x.Sent
            }));
        }

        /// <summary>
        /// Handles <c>POST</c>: sends a test mail right away.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns>The outcome the dialog shows, or <c>403</c>.</returns>
        [Method(RequestMethod.POST)]
        public IResponse Test(IRequest request)
        {
            if (!MailAuthorization.MayManage(request))
            {
                return new ResponseForbidden();
            }

            var address = JsonApi.Read<TestPayload>(request)?.Address?.Trim();

            if (!MailHub.Settings.IsConfigured)
            {
                return Fail(I18N.Translate(request, "kleenestar.mail:mail.test.unconfigured"));
            }

            if (!MailAddresses.IsAddress(address))
            {
                return Fail(I18N.Translate(request, "kleenestar.mail:mail.test.address"));
            }

            try
            {
                MailHub.MailManager.SendTest(address);

                return new RestApiCrudResultUpdate { Message = string.Format(I18N.Translate(request, "kleenestar.mail:mail.test.sent"), address) }.ToResponse();
            }
            catch (MailTransportException ex)
            {
                return Fail(I18N.Translate(request, "kleenestar.mail:mail.test.failed") + " " + ex.Message);
            }
        }

        /// <summary>
        /// Handles <c>PUT</c>: offers a given up mail again.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <returns><c>204</c>, <c>404</c> for an unknown mail, a refusal for one that was not
        /// given up, or <c>403</c>.</returns>
        [Method(RequestMethod.PUT)]
        public IResponse Retry(IRequest request)
        {
            if (!MailAuthorization.MayManage(request))
            {
                return new ResponseForbidden();
            }

            var id = JsonApi.ParseId(JsonApi.Read<JsonApi.IdPayload>(request)?.Id);

            if (id is not Guid mailId || KleeneStar.Model.ModelHub.GetMailMessage(mailId) is null)
            {
                return new ResponseNotFound();
            }

            return MailHub.MailManager.Retry(mailId) is null
                ? JsonApi.Refuse(I18N.Translate(request, "kleenestar.mail:mail.problem.resend"))
                : new ResponseNoContent();
        }

        /// <summary>
        /// Answers a failure the dialog shows as its error.
        /// </summary>
        /// <param name="message">The message.</param>
        /// <returns>The response.</returns>
        private static IResponse Fail(string message)
        {
            return new ResponseBadRequest
            {
                Content = new RestApiValidationResult().Add(message).ToJson()
            }
            .AddHeaderContentType("application/json");
        }
    }
}
