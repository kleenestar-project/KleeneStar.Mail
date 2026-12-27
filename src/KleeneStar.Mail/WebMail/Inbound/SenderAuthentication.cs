using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace KleeneStar.Mail.WebMail.Inbound
{
    /// <summary>
    /// Decides whether the sender of a mail may be believed. <c>From</c> is whatever the writer
    /// typed; only the own mail server's <c>Authentication-Results</c> (RFC 8601) says more.
    /// </summary>
    /// <remarks>
    /// The topmost header of the configured server counts, and it must report
    /// <c>dmarc=pass</c> for the domain of the sender: DMARC is what ties SPF and DKIM to the
    /// <c>From</c> address. The mail server has to remove foreign headers that carry its name, as
    /// the RFC demands of it.
    /// </remarks>
    public static partial class SenderAuthentication
    {
        /// <summary>
        /// Returns whether the own mail server vouches for the sender.
        /// </summary>
        /// <param name="message">The mail.</param>
        /// <param name="serverId">The name the own mail server signs its results with.</param>
        /// <returns><see langword="true"/> when the sender is authenticated.</returns>
        public static bool IsVerified(MimeMessage message, string serverId)
        {
            var from = message?.From;

            if (from is null || string.IsNullOrWhiteSpace(serverId))
            {
                return false;
            }

            var domain = from[(from.LastIndexOf('@') + 1)..];
            var header = message.Headers("Authentication-Results")
                .FirstOrDefault(x => x.Split(';')[0].Trim().Split(' ')[0].Equals(serverId.Trim(), StringComparison.OrdinalIgnoreCase));

            if (header is null)
            {
                return false;
            }

            return CommentPattern().Replace(header, " ")
                .Split(';')
                .Skip(1)
                .Any(result => DmarcPattern().IsMatch(result)
                    && FromPattern().Match(result) is { Success: true } match
                    && match.Groups[1].Value.Equals(domain, StringComparison.OrdinalIgnoreCase));
        }

        [GeneratedRegex(@"\([^()]*\)")]
        private static partial Regex CommentPattern();

        [GeneratedRegex(@"^\s*dmarc\s*=\s*pass\b", RegexOptions.IgnoreCase)]
        private static partial Regex DmarcPattern();

        [GeneratedRegex(@"\bheader\.from\s*=\s*(?:[^\s;@]*@)?([^\s;]+)", RegexOptions.IgnoreCase)]
        private static partial Regex FromPattern();
    }
}
