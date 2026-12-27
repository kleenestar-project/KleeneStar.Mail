using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace KleeneStar.Mail.WebMail.Inbound
{
    /// <summary>
    /// Cuts the quoted conversation and the signature from a reply.
    /// </summary>
    public static partial class ReplyText
    {
        /// <summary>
        /// Returns what the sender wrote.
        /// </summary>
        /// <param name="text">The text of the reply.</param>
        /// <returns>The new text; the whole text when nothing would be left.</returns>
        public static string Strip(string text)
        {
            var lines = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n');
            var end = lines.Length;

            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();

                // "-- " opens a signature; the others open the quoted mail
                if (lines[i] is "-- " or "--"
                    || AttributionPattern().IsMatch(line)
                    || SeparatorPattern().IsMatch(line)
                    || (HeaderPattern().IsMatch(line) && i + 1 < lines.Length && QuotedHeaderPattern().IsMatch(lines[i + 1].Trim()))
                    || (line.StartsWith('>') && lines.Skip(i).All(x => x.Trim().Length == 0 || x.TrimStart().StartsWith('>'))))
                {
                    end = i;

                    break;
                }
            }

            var result = string.Join('\n', lines.Take(end)).Trim();

            return result.Length > 0 ? result : (text ?? string.Empty).Trim();
        }

        [GeneratedRegex(@"^(On|Am)\s.{5,200}\s(wrote|schrieb\b.{0,200}):$", RegexOptions.IgnoreCase)]
        private static partial Regex AttributionPattern();

        [GeneratedRegex(@"^(-{3,}\s*(Original Message|Ursprüngliche Nachricht)\s*-{3,}|_{20,})$", RegexOptions.IgnoreCase)]
        private static partial Regex SeparatorPattern();

        [GeneratedRegex(@"^(From|Von):\s.+", RegexOptions.IgnoreCase)]
        private static partial Regex HeaderPattern();

        [GeneratedRegex(@"^(Sent|Gesendet|Date|Datum|To|An):\s.+", RegexOptions.IgnoreCase)]
        private static partial Regex QuotedHeaderPattern();
    }
}
