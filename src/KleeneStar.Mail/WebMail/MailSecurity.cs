namespace KleeneStar.Mail.WebMail
{
    /// <summary>
    /// How the connection to the mail server is secured.
    /// </summary>
    /// <remarks>
    /// The plugin sends through the framework's <c>System.Net.Mail.SmtpClient</c>, which
    /// secures a connection with STARTTLS only; a server that offers TLS from the first byte
    /// alone (port 465) is reached through its submission port 587 instead.
    /// </remarks>
    public enum MailSecurity
    {
        /// <summary>
        /// A plain connection upgraded with STARTTLS, refused when the server cannot.
        /// </summary>
        StartTls,

        /// <summary>
        /// Plain text; for a relay on the same host or in a trusted network only.
        /// </summary>
        None
    }
}
