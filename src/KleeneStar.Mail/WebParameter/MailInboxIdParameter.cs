using System;
using WebExpress.WebCore.WebParameter;

namespace KleeneStar.Mail.WebParameter
{
    /// <summary>
    /// The id of a mail intake in the address of its page.
    /// </summary>
    public sealed class MailInboxIdParameter : IParameterStatic
    {
        /// <summary>
        /// Gets the key of the parameter.
        /// </summary>
        public static string Key => "mailinboxid";

        /// <summary>
        /// Gets or sets the scope of the parameter.
        /// </summary>
        public ParameterScope Scope { get; set; }

        /// <summary>
        /// Gets or sets the id, as text.
        /// </summary>
        public string Value { get; set; }

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public MailInboxIdParameter()
        {
        }

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        /// <param name="value">The id.</param>
        public MailInboxIdParameter(Guid value)
        {
            Value = value.ToString();
        }

        /// <summary>
        /// Returns the key of the parameter.
        /// </summary>
        /// <returns>The key.</returns>
        public string GetKey()
        {
            return Key;
        }
    }
}
