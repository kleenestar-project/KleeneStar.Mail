using KleeneStar.Automation.WebAutomation.Triggers;
using WebExpress.WebUI.WebIcon;

namespace KleeneStar.Mail.WebAutomation
{
    /// <summary>
    /// A mail created or commented an object; the parameter narrows to <c>created</c>,
    /// <c>replied</c> or the name of the intake.
    /// </summary>
    public sealed class MailReceivedTrigger : AutomationTrigger
    {
        /// <summary>
        /// The key of the trigger.
        /// </summary>
        public const string TriggerKey = "mail.received";

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public MailReceivedTrigger()
            : base(TriggerKey, "kleenestar.mail:automation.trigger.mail.received", "kleenestar.mail:automation.trigger.mail.received.parameter", icon: new IconEnvelope())
        {
        }
    }
}
