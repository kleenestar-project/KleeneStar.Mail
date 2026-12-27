using KleeneStar.Core.WebDataImport;
using KleeneStar.Core.WebManager;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace KleeneStar.Mail.WebMail.Inbound
{
    /// <summary>
    /// The mapping of a mail intake: the block tree of the import
    /// (<see cref="ImportMapping"/>), run over a mail as its one row.
    /// </summary>
    public static class MailMapping
    {
        /// <summary>
        /// The longest text of a mail the mapping reads, below what an expression takes.
        /// </summary>
        public const int MaxText = 65_000;

        /// <summary>
        /// Gets the columns a mail has, as expressions name them.
        /// </summary>
        public static IReadOnlyList<string> Columns { get; } = ["from", "domain", "to", "subject", "text", "known"];

        /// <summary>
        /// Returns the attributes a mapping can fill for a class.
        /// </summary>
        /// <param name="classId">The class of the intake.</param>
        /// <returns>The targets.</returns>
        public static IReadOnlyList<(string Target, string Label, bool Required, string[] Names)> Targets(Guid classId)
        {
            // nothing is required of a mapping: subject and text fill what no block fills
            return [.. ImportBlocks.Targets(ClassFields.Active(classId).Where(ImportValueConverter.Supports))
                .Select(x => (x.Target, x.Label, false, x.Names))];
        }

        /// <summary>
        /// Returns what the editor of an intake without mapping starts with: what happens anyway.
        /// </summary>
        /// <returns>The tree as JSON.</returns>
        public static string Default()
        {
            return new JsonArray
            (
                ImportMapping.Assignment(ImportManager.SummaryTarget, "subject"),
                ImportMapping.Assignment(ImportManager.DescriptionTarget, "text")
            ).ToJsonString();
        }

        /// <summary>
        /// Returns what keeps a mapping from being used for a class.
        /// </summary>
        /// <param name="mapping">The stored tree, or <c>null</c>.</param>
        /// <param name="classId">The class of the intake.</param>
        /// <returns>The problems; empty when it may be saved.</returns>
        public static IReadOnlyList<ImportMessage> Problems(string mapping, Guid classId)
        {
            if (string.IsNullOrWhiteSpace(mapping))
            {
                return [];
            }

            var parsed = ImportMapping.Parse(mapping);
            var targets = Targets(classId).Select(x => x.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);

            return
            [
                .. parsed.Problems,
                .. parsed.Targets.Where(x => !targets.Contains(x)).Select(x => new ImportMessage("kleenestar.mail:inbox.mapping.problem.target", x)),
                .. parsed.Columns.Where(x => !Columns.Contains(x, StringComparer.OrdinalIgnoreCase)).Select(x => new ImportMessage("kleenestar.mail:inbox.mapping.problem.column", x))
            ];
        }

        /// <summary>
        /// Returns a mail as the row the mapping reads.
        /// </summary>
        /// <param name="message">The mail.</param>
        /// <param name="known">Whether the sender is a confirmed account.</param>
        /// <returns>The cells by column.</returns>
        public static IReadOnlyDictionary<string, string> Row(MimeMessage message, bool known)
        {
            ArgumentNullException.ThrowIfNull(message);

            var from = message.From ?? string.Empty;
            var text = message.Text;

            return new Dictionary<string, string>
            {
                ["from"] = from,
                ["domain"] = from[(from.LastIndexOf('@') + 1)..],
                ["to"] = string.Join(", ", message.Recipients),
                ["subject"] = message.Subject,
                ["text"] = text.Length > MaxText ? text[..MaxText] : text,
                ["known"] = known ? "true" : "false"
            };
        }
    }
}
