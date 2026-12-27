using Microsoft.Extensions.Configuration;
using System;
using System.Globalization;

namespace KleeneStar.Mail.WebMail.Inbound
{
    /// <summary>
    /// The settings of the incoming mail, <c>Plugins:kleenestar.mail:Imap</c>.
    /// </summary>
    /// <remarks>
    /// <code>
    /// "Imap": { "Host": "imap.example.com", "Port": 993, "UserName": "support@example.com",
    ///           "Address": "support@example.com", "AuthservId": "mx.example.com",
    ///           "MaxMessageMegabytes": 25, "PerSenderPerHour": 20, "IntervalSeconds": 60 }
    /// </code>
    /// The password belongs in an environment variable.
    /// </remarks>
    public sealed class ImapSettings
    {
        /// <summary>
        /// Gets the host name; empty means no mail is fetched.
        /// </summary>
        public string Host { get; init; }

        /// <summary>
        /// Gets the port, TLS from the first byte.
        /// </summary>
        public int Port { get; init; } = 993;

        /// <summary>
        /// Gets the account of the mailbox.
        /// </summary>
        public string UserName { get; init; }

        /// <summary>
        /// Gets the password. Never shown, never logged.
        /// </summary>
        public string Password { get; init; }

        /// <summary>
        /// Gets the address of the mailbox: outgoing mails name it for replies, and mails from it
        /// are left alone.
        /// </summary>
        public string Address { get; init; }

        /// <summary>
        /// Gets the name the own mail server signs <c>Authentication-Results</c> with; empty
        /// recognizes no sender as an account.
        /// </summary>
        public string AuthservId { get; init; }

        /// <summary>
        /// Gets the largest mail taken, in bytes.
        /// </summary>
        public long MaxBytes { get; init; } = 25L * 1024 * 1024;

        /// <summary>
        /// Gets how many mails of one sender are taken within an hour.
        /// </summary>
        public int PerSenderPerHour { get; init; } = 20;

        /// <summary>
        /// Gets how often the mailbox is read.
        /// </summary>
        public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(60);

        /// <summary>
        /// Gets how long the server may take to answer.
        /// </summary>
        public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Gets whether a mailbox is configured.
        /// </summary>
        public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(UserName);

        /// <summary>
        /// Reads the settings from the plugin's section of the configuration.
        /// </summary>
        /// <param name="configuration">The section, or <c>null</c>.</param>
        /// <returns>The settings.</returns>
        public static ImapSettings Read(IConfiguration configuration)
        {
            if (configuration is null)
            {
                return new ImapSettings();
            }

            var imap = configuration.GetSection("Imap");

            return new ImapSettings
            {
                Host = imap["Host"]?.Trim(),
                Port = Number(imap["Port"], 993, 1, 65535),
                UserName = imap["UserName"]?.Trim(),
                Password = imap["Password"],
                Address = imap["Address"]?.Trim().ToLowerInvariant(),
                AuthservId = imap["AuthservId"]?.Trim(),
                MaxBytes = Number(imap["MaxMessageMegabytes"], 25, 1, 100) * 1024L * 1024,
                PerSenderPerHour = Number(imap["PerSenderPerHour"], 20, 1, 1000),
                Interval = TimeSpan.FromSeconds(Number(imap["IntervalSeconds"], 60, 10, 3600)),
                Timeout = TimeSpan.FromSeconds(Number(imap["TimeoutSeconds"], 30, 5, 600))
            };
        }

        private static int Number(string text, int fallback, int min, int max)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max
                ? value
                : fallback;
        }
    }
}
