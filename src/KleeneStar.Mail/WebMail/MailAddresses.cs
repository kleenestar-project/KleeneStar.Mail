using System;
using System.Collections.Generic;
using System.Linq;

namespace KleeneStar.Mail.WebMail
{
    /// <summary>
    /// Reads e-mail addresses as people write them: one plain address per item, no display
    /// names, no groups, nothing that could carry a second header.
    /// </summary>
    public static class MailAddresses
    {
        /// <summary>
        /// The most recipients of one mail.
        /// </summary>
        public const int MaxRecipients = 100;

        /// <summary>
        /// Determines whether a text is one plain e-mail address.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns><see langword="true"/> for an address like <c>name@example.com</c>.</returns>
        public static bool IsAddress(string text)
        {
            var value = text?.Trim();

            if (string.IsNullOrEmpty(value) || value.Length > 320 || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is ',' or ';' or '<' or '>' or '"'))
            {
                return false;
            }

            var at = value.LastIndexOf('@');

            return at > 0
                && at < value.Length - 1
                && value.IndexOf('.', at) > at + 1
                && !value.EndsWith('.')
                && System.Net.Mail.MailAddress.TryCreate(value, out var parsed)
                && string.Equals(parsed.Address, value, StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrEmpty(parsed.DisplayName);
        }

        /// <summary>
        /// Returns the addresses among items, each once, in the order written.
        /// </summary>
        /// <param name="items">The items.</param>
        /// <returns>The addresses.</returns>
        public static IReadOnlyList<string> Normalize(IEnumerable<string> items)
        {
            return [.. (items ?? [])
                .Select(x => x?.Trim())
                .Where(IsAddress)
                .Distinct(StringComparer.OrdinalIgnoreCase)];
        }

        /// <summary>
        /// Makes a text fit for a header: line breaks become spaces, the length is bounded.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="max">The most characters.</param>
        /// <returns>The text on one line.</returns>
        public static string OneLine(string text, int max = 255)
        {
            var value = string.Join(' ', (text ?? string.Empty).Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

            return value.Length > max ? value[..max] : value;
        }
    }
}
