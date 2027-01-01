using System;
using System.Net;
using System.Text.RegularExpressions;

namespace KleeneStar.Mail.WebMail.Inbound
{
    /// <summary>
    /// Turns the HTML of a mail into plain text. What a mail carries is never kept as markup.
    /// </summary>
    public static partial class HtmlText
    {
        /// <summary>
        /// Returns the text of an HTML document.
        /// </summary>
        /// <param name="html">The document.</param>
        /// <returns>The plain text.</returns>
        public static string ToPlainText(string html)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return string.Empty;
            }

            try
            {
                var text = HiddenPattern().Replace(html, " ");

                // line breaks of the source are white space; those of the markup are lines
                text = SpacePattern().Replace(text, " ");
                text = QuotePattern().Replace(text, "\n> ");
                text = BreakPattern().Replace(text, "\n");
                text = TagPattern().Replace(text, string.Empty);
                text = WebUtility.HtmlDecode(text).Replace('\u00A0', ' ');
                text = EdgePattern().Replace(text, "\n");

                return BlankPattern().Replace(text, "\n\n").Trim();
            }
            catch (RegexMatchTimeoutException)
            {
                return string.Empty;
            }
        }

        [GeneratedRegex(@"<(script|style|head|title)\b[^>]*>.*?</\1\s*>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline, 2000)]
        private static partial Regex HiddenPattern();

        [GeneratedRegex(@"\s+", RegexOptions.None, 2000)]
        private static partial Regex SpacePattern();

        [GeneratedRegex(@"<blockquote\b[^>]*>", RegexOptions.IgnoreCase, 2000)]
        private static partial Regex QuotePattern();

        [GeneratedRegex(@"<(br|hr)\b[^>]*>|</(p|div|li|tr|h[1-6]|table|ul|ol|blockquote)\s*>", RegexOptions.IgnoreCase, 2000)]
        private static partial Regex BreakPattern();

        [GeneratedRegex(@"<[^<>]*>", RegexOptions.None, 2000)]
        private static partial Regex TagPattern();

        [GeneratedRegex(@"[ \t]*\n[ \t]*", RegexOptions.None, 2000)]
        private static partial Regex EdgePattern();

        [GeneratedRegex(@"\n{3,}", RegexOptions.None, 2000)]
        private static partial Regex BlankPattern();
    }
}
