using Microsoft.Extensions.Configuration;
using System;
using System.Globalization;

namespace KleeneStar.Mail.WebMail
{
    /// <summary>
    /// The settings of the mail plugin, read from <c>Plugins:kleenestar.mail</c>: the mail
    /// server (<c>Smtp</c>) and how long the outbox keeps trying (<c>Outbox</c>).
    /// </summary>
    /// <remarks>
    /// <code>
    /// "Plugins": { "kleenestar.mail": {
    ///   "Smtp": { "Host": "smtp.example.com", "Port": 587, "Security": "StartTls",
    ///             "UserName": "kleenestar", "From": "kleenestar@example.com", "FromName": "KleeneStar" },
    ///   "Outbox": { "MaxAttempts": 6, "RetentionDays": 30 } } }
    /// </code>
    /// Missing values keep their defaults; an unreadable one is the default as well.
    /// </remarks>
    public sealed class MailSettings
    {
        /// <summary>
        /// Gets the host name of the mail server; empty means no mail is sent.
        /// </summary>
        public string Host { get; init; }

        /// <summary>
        /// Gets the port; 0 chooses by <see cref="Security"/> (587 with STARTTLS, else 25).
        /// </summary>
        public int Port { get; init; }

        /// <summary>
        /// Gets how the connection is secured.
        /// </summary>
        public MailSecurity Security { get; init; } = MailSecurity.StartTls;

        /// <summary>
        /// Gets the account the plugin signs in to the mail server with; empty sends without
        /// signing in.
        /// </summary>
        public string UserName { get; init; }

        /// <summary>
        /// Gets the password of the account. Never shown, never logged.
        /// </summary>
        public string Password { get; init; }

        /// <summary>
        /// Gets the sender address.
        /// </summary>
        public string From { get; init; }

        /// <summary>
        /// Gets the sender's display name.
        /// </summary>
        public string FromName { get; init; } = "KleeneStar";

        /// <summary>
        /// Gets how long a connection may take.
        /// </summary>
        public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Gets how often a mail is tried before it is given up.
        /// </summary>
        public int MaxAttempts { get; init; } = 6;

        /// <summary>
        /// Gets how long sent and given up mails stay in the outbox.
        /// </summary>
        public TimeSpan Retention { get; init; } = TimeSpan.FromDays(30);

        /// <summary>
        /// Gets the port in effect.
        /// </summary>
        public int EffectivePort => Port > 0 ? Port : Security == MailSecurity.None ? 25 : 587;

        /// <summary>
        /// Gets whether a mail server and a sender are configured.
        /// </summary>
        public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && MailAddresses.IsAddress(From);

        /// <summary>
        /// Reads the settings from the plugin's section of the configuration.
        /// </summary>
        /// <param name="configuration">The section, or <c>null</c>.</param>
        /// <returns>The settings; the defaults without a configuration.</returns>
        public static MailSettings Read(IConfiguration configuration)
        {
            if (configuration is null)
            {
                return new MailSettings();
            }

            var smtp = configuration.GetSection("Smtp");
            var outbox = configuration.GetSection("Outbox");

            return new MailSettings
            {
                Host = smtp["Host"]?.Trim(),
                Port = Number(smtp["Port"], 0, 0, 65535),
                Security = Enum.TryParse<MailSecurity>(smtp["Security"], true, out var security) && Enum.IsDefined(security) ? security : MailSecurity.StartTls,
                UserName = smtp["UserName"]?.Trim(),
                Password = smtp["Password"],
                From = smtp["From"]?.Trim(),
                FromName = string.IsNullOrWhiteSpace(smtp["FromName"]) ? "KleeneStar" : smtp["FromName"].Trim(),
                Timeout = TimeSpan.FromSeconds(Number(smtp["TimeoutSeconds"], 30, 5, 600)),
                MaxAttempts = Number(outbox["MaxAttempts"], 6, 1, 50),
                Retention = TimeSpan.FromDays(Number(outbox["RetentionDays"], 30, 1, 3650))
            };
        }

        /// <summary>
        /// Reads a number within bounds.
        /// </summary>
        private static int Number(string text, int fallback, int min, int max)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max
                ? value
                : fallback;
        }
    }
}
