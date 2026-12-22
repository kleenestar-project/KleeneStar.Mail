using KleeneStar.Automation.WebAutomation;
using KleeneStar.Core;
using KleeneStar.Mail.WebMail;
using KleeneStar.Mail.WebManager;
using KleeneStar.Model.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using WebExpress.WebUI.WebIcon;

namespace KleeneStar.Mail.WebAutomation
{
    /// <summary>
    /// <c>email &lt;recipients&gt;: &lt;subject&gt; | &lt;text&gt;</c> - writes a mail to the
    /// assignee, the reporter, the watchers, accounts or addresses, separated by commas.
    /// </summary>
    /// <remarks>
    /// The mail goes into the outbox under the idempotency key of the action, so a job that
    /// runs the action again after a crash writes it once; the worker sends it, and tries
    /// again while the mail server is not reachable. An account is written to at the address
    /// of its record; an account without one, or locked, is left out. Without a text the mail
    /// names the object.
    /// </remarks>
    public sealed class EmailAction : IAutomationAction
    {
        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public EmailAction()
        {
        }

        /// <summary>
        /// Gets the key the flow names the action by.
        /// </summary>
        public string Key => "email";

        /// <summary>
        /// Gets the internationalization key of the syntax, shown beside the rule.
        /// </summary>
        public string Syntax => "kleenestar.mail:automation.action.email";

        /// <summary>
        /// Gets how the action presents itself in the graphical rule editor.
        /// </summary>
        public AutomationActionForm Form => _form.Value;

        /// <summary>
        /// The form, built once: it holds no state of a request.
        /// </summary>
        private static readonly Lazy<AutomationActionForm> _form = new(() =>
        {
            var (compose, decompose) = AutomationActionForm.Pattern("{recipients}: {subject} | {text}");
            return new AutomationActionForm
            {
                Label = "kleenestar.mail:automation.action.email.label",
                Description = "kleenestar.mail:automation.action.email.description",
                Summary = "kleenestar.mail:automation.action.email.summary",
                Category = AutomationActionCategories.Notify,
                Icon = new IconEnvelope(),
                Parameters =
                [
                    new AutomationActionParameter { Name = "recipients", Label = "kleenestar.mail:automation.action.email.recipients", Required = true, Help = "kleenestar.mail:automation.action.email.recipients.help", Placeholder = "kleenestar.mail:automation.action.email.recipients.placeholder" },
                    new AutomationActionParameter { Name = "subject", Label = "kleenestar.mail:automation.action.email.subject", Required = true, Computed = true },
                    new AutomationActionParameter { Name = "text", Label = "kleenestar.mail:automation.action.email.text", Kind = AutomationParameterKind.Multiline, Required = true, Computed = true }
                ],
                Compose = compose,
                Decompose = decompose
            };
        });

        /// <summary>
        /// Validates the argument when the rule is saved.
        /// </summary>
        /// <param name="argument">The argument as written.</param>
        /// <param name="class">The class the rule is narrowed to, or <c>null</c>.</param>
        /// <returns><see langword="null"/> when the argument is valid, else the problem.</returns>
        public string Validate(string argument, Class @class)
        {
            var (recipients, subject, _) = Split(argument);

            if (string.IsNullOrWhiteSpace(subject))
            {
                return "write the recipients and the subject as recipients: subject | text.";
            }

            return AutomationRecipients.Validate(recipients, MailAddresses.IsAddress);
        }

        /// <summary>
        /// Writes the mail into the outbox.
        /// </summary>
        /// <param name="context">The context of the action.</param>
        /// <param name="argument">The argument, computed values inserted.</param>
        public void Execute(AutomationActionContext context, string argument)
        {
            var (recipients, subject, text) = Split(argument);
            var addresses = Resolve(context.Object, recipients);

            // nobody to write to - no assignee yet, no watcher with an address - is no failure,
            // as a notification to nobody is none
            if (addresses.Count == 0)
            {
                return;
            }

            var body = string.IsNullOrWhiteSpace(text)
                ? $"{context.Object?.Key} {context.Object?.Summary}".Trim()
                : text;

            MailHub.MailManager.Enqueue(new MailRequest
            {
                Recipients = addresses,
                Subject = subject,
                Body = body,
                Key = context.IdempotencyKey + ":email",
                Source = "automation",
                WorkspaceId = context.Object?.WorkspaceId,
                ObjectId = context.Object?.Id
            });
        }

        /// <summary>
        /// Splits <c>recipients: subject | text</c>.
        /// </summary>
        /// <param name="argument">The argument.</param>
        /// <returns>The recipients, the subject and the text.</returns>
        internal static (string Recipients, string Subject, string Text) Split(string argument)
        {
            var value = argument ?? string.Empty;
            var colon = value.IndexOf(':');

            if (colon < 0)
            {
                return (value.Trim(), string.Empty, string.Empty);
            }

            var rest = value[(colon + 1)..];
            var bar = rest.IndexOf('|');

            return bar < 0
                ? (value[..colon].Trim(), rest.Trim(), string.Empty)
                : (value[..colon].Trim(), rest[..bar].Trim(), rest[(bar + 1)..].Trim());
        }

        /// <summary>
        /// Resolves the recipients to addresses: an address as written, a role or an account
        /// to the address of each account it names that is active.
        /// </summary>
        /// <param name="object">The object the action is about.</param>
        /// <param name="recipients">The recipients as written.</param>
        /// <returns>The addresses, each once.</returns>
        internal static IReadOnlyList<string> Resolve(Model.Entities.Object @object, string recipients)
        {
            var addresses = new List<string>();

            foreach (var item in AutomationRecipients.Split(recipients))
            {
                var accounts = AutomationRecipients.ResolveItem(@object, item);

                if (accounts.Count == 0 && MailAddresses.IsAddress(item))
                {
                    addresses.Add(item);

                    continue;
                }

                foreach (var id in accounts)
                {
                    var identity = CoreHub.IdentityManager.GetIdentity(id);

                    if (identity?.State == IdentityState.Active && MailAddresses.IsAddress(identity.Email))
                    {
                        addresses.Add(identity.Email.Trim());
                    }
                }
            }

            return MailAddresses.Normalize(addresses);
        }
    }
}
