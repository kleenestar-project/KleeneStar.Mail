using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace KleeneStar.Mail.WebMail.Inbound
{
    /// <summary>
    /// A file a mail carries.
    /// </summary>
    /// <param name="FileName">The file name, without any path.</param>
    /// <param name="ContentType">The media type.</param>
    /// <param name="Content">The bytes.</param>
    public sealed record MimeAttachment(string FileName, string ContentType, byte[] Content);

    /// <summary>
    /// Reads an Internet message (RFC 5322 and MIME): headers with encoded words, multipart
    /// bodies, transfer encodings, character sets and attachments. A part that cannot be read is
    /// left out; a mail never makes the parser throw.
    /// </summary>
    public sealed partial class MimeMessage
    {
        private const int MaxDepth = 10;
        private const int MaxParts = 200;

        /// <summary>
        /// The most files taken from one mail.
        /// </summary>
        public const int MaxAttachments = 20;

        private readonly List<(string Name, string Value)> _headers;
        private readonly List<MimeAttachment> _attachments = [];
        private readonly StringBuilder _plain = new();
        private readonly StringBuilder _html = new();
        private int _parts;

        static MimeMessage()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }

        private MimeMessage(List<(string Name, string Value)> headers)
        {
            _headers = headers;
        }

        /// <summary>
        /// Gets the message id without angle brackets, or <c>null</c>.
        /// </summary>
        public string MessageId => Ids(Header("Message-ID")).FirstOrDefault();

        /// <summary>
        /// Gets the subject, decoded.
        /// </summary>
        public string Subject => DecodeWords(Header("Subject"))?.Trim() ?? string.Empty;

        /// <summary>
        /// Gets the sender address, or <c>null</c> when the mail names none or several.
        /// </summary>
        public string From
        {
            get
            {
                var headers = Headers("From").ToList();
                var addresses = headers.Count == 1 ? Addresses(headers[0]) : [];

                return addresses.Count == 1 ? addresses[0] : null;
            }
        }

        /// <summary>
        /// Gets the addresses the mail was delivered or addressed to.
        /// </summary>
        public IReadOnlyList<string> Recipients => [.. new[] { "To", "Cc", "Delivered-To", "X-Original-To" }
            .SelectMany(Headers)
            .SelectMany(Addresses)
            .Distinct(StringComparer.OrdinalIgnoreCase)];

        /// <summary>
        /// Gets the message ids this mail answers: <c>In-Reply-To</c> first, then
        /// <c>References</c> from the newest.
        /// </summary>
        public IReadOnlyList<string> References => [.. Ids(Header("In-Reply-To"))
            .Concat(Ids(Header("References")).Reverse())
            .Distinct(StringComparer.Ordinal)
            .Take(50)];

        /// <summary>
        /// Gets whether the mail was written by a machine: an auto responder, a bounce or a list.
        /// </summary>
        public bool IsAutomatic
        {
            get
            {
                var submitted = Header("Auto-Submitted")?.Trim();
                var precedence = Header("Precedence")?.Trim();
                var type = Header("Content-Type") ?? string.Empty;
                var sender = From;

                return (submitted is not null && !submitted.StartsWith("no", StringComparison.OrdinalIgnoreCase))
                    || precedence?.ToLowerInvariant() is "bulk" or "list" or "junk" or "auto_reply"
                    || Header("List-Id") is not null
                    || Header("X-Autoreply") is not null
                    || Header("Return-Path")?.Trim() == "<>"
                    || type.Contains("multipart/report", StringComparison.OrdinalIgnoreCase)
                    || sender is not null && sender.StartsWith("mailer-daemon@", StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// Gets the text of the mail: its plain part, else its HTML part as plain text.
        /// </summary>
        public string Text => _plain.Length > 0
            ? _plain.ToString().Trim()
            : HtmlText.ToPlainText(_html.ToString());

        /// <summary>
        /// Gets the files of the mail.
        /// </summary>
        public IReadOnlyList<MimeAttachment> Attachments => _attachments;

        /// <summary>
        /// Returns the first header of a name, unfolded, or <c>null</c>.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <returns>The value.</returns>
        public string Header(string name)
        {
            return Headers(name).FirstOrDefault();
        }

        /// <summary>
        /// Returns every header of a name, the topmost first.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <returns>The values.</returns>
        public IEnumerable<string> Headers(string name)
        {
            return _headers.Where(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(x => x.Value);
        }

        /// <summary>
        /// Reads a message.
        /// </summary>
        /// <param name="raw">The bytes.</param>
        /// <returns>The message.</returns>
        public static MimeMessage Parse(byte[] raw)
        {
            // Latin-1 maps every byte to one character and back, so bytes survive the split
            var (headers, body) = Split(Encoding.Latin1.GetString(raw ?? []));
            var message = new MimeMessage(headers);

            message.Walk(headers, body, 0);

            return message;
        }

        /// <summary>
        /// Splits a part into its headers and its body.
        /// </summary>
        private static (List<(string Name, string Value)> Headers, string Body) Split(string text)
        {
            var headers = new List<(string Name, string Value)>();
            var position = 0;

            while (position < text.Length)
            {
                var end = text.IndexOf('\n', position);
                var line = text[position..(end < 0 ? text.Length : end)].TrimEnd('\r');
                position = end < 0 ? text.Length : end + 1;

                if (line.Length == 0)
                {
                    break;
                }

                if (line[0] is ' ' or '\t' && headers.Count > 0)
                {
                    headers[^1] = (headers[^1].Name, headers[^1].Value + " " + Raw8(line.TrimStart()));

                    continue;
                }

                var colon = line.IndexOf(':');

                if (colon > 0)
                {
                    headers.Add((line[..colon].Trim(), Raw8(line[(colon + 1)..].Trim())));
                }
            }

            return (headers, text[position..]);
        }

        /// <summary>
        /// Reads header bytes beyond ASCII as UTF-8 where they are.
        /// </summary>
        private static string Raw8(string value)
        {
            if (value.All(c => c < 128))
            {
                return value;
            }

            try
            {
                return new UTF8Encoding(false, true).GetString(Encoding.Latin1.GetBytes(value));
            }
            catch (DecoderFallbackException)
            {
                return value;
            }
        }

        /// <summary>
        /// Walks a part and keeps what it holds.
        /// </summary>
        private void Walk(List<(string Name, string Value)> headers, string body, int depth)
        {
            if (depth > MaxDepth || ++_parts > MaxParts)
            {
                return;
            }

            string First(string name) => headers.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

            var contentType = First("Content-Type") ?? "text/plain";
            var type = contentType.Split(';')[0].Trim().ToLowerInvariant();
            var disposition = First("Content-Disposition") ?? string.Empty;

            if (type.StartsWith("multipart/", StringComparison.Ordinal))
            {
                var boundary = Parameter(contentType, "boundary");

                if (!string.IsNullOrEmpty(boundary))
                {
                    foreach (var part in Parts(body, boundary))
                    {
                        var (partHeaders, partBody) = Split(part);
                        Walk(partHeaders, partBody, depth + 1);
                    }
                }

                return;
            }

            var bytes = Decode(body, First("Content-Transfer-Encoding"));
            var fileName = Parameter(disposition, "filename") ?? Parameter(contentType, "name");
            var attached = disposition.TrimStart().StartsWith("attachment", StringComparison.OrdinalIgnoreCase);

            if (!attached && fileName is null && type is "text/plain" or "text/html")
            {
                var target = type == "text/plain" ? _plain : _html;
                target.Append(CharsetOf(Parameter(contentType, "charset")).GetString(bytes)).Append('\n');

                return;
            }

            if (bytes.Length > 0 && _attachments.Count < MaxAttachments)
            {
                _attachments.Add(new MimeAttachment(SafeName(DecodeWords(fileName), type, _attachments), type, bytes));
            }
        }

        /// <summary>
        /// Cuts a multipart body at its boundary lines.
        /// </summary>
        private static IEnumerable<string> Parts(string body, string boundary)
        {
            var delimiter = "--" + boundary;
            var part = default(StringBuilder);

            foreach (var line in body.Split('\n'))
            {
                var trimmed = line.TrimEnd('\r', ' ', '\t');

                if (trimmed == delimiter || trimmed == delimiter + "--")
                {
                    if (part is not null)
                    {
                        yield return part.ToString().TrimEnd('\r', '\n');
                    }

                    part = trimmed == delimiter ? new StringBuilder() : null;

                    if (part is null)
                    {
                        yield break;
                    }

                    continue;
                }

                part?.Append(line).Append('\n');
            }

            // a truncated mail keeps what arrived
            if (part is not null)
            {
                yield return part.ToString();
            }
        }

        /// <summary>
        /// Undoes a transfer encoding.
        /// </summary>
        private static byte[] Decode(string body, string encoding)
        {
            switch (encoding?.Trim().ToLowerInvariant())
            {
                case "base64":
                    var clean = new string([.. body.Where(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '/')]);
                    clean = clean.Length % 4 == 1 ? clean[..^1] : clean;

                    return Convert.FromBase64String(clean.PadRight((clean.Length + 3) / 4 * 4, '='));

                case "quoted-printable":
                    return QuotedPrintable(body, false);

                default:
                    return Encoding.Latin1.GetBytes(body);
            }
        }

        private static byte[] QuotedPrintable(string text, bool word)
        {
            using var result = new MemoryStream(text.Length);

            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];

                if (c == '=' && i + 2 < text.Length && Uri.IsHexDigit(text[i + 1]) && Uri.IsHexDigit(text[i + 2]))
                {
                    result.WriteByte(Convert.ToByte(text.Substring(i + 1, 2), 16));
                    i += 2;
                }
                else if (c == '=' && !word && i + 1 < text.Length && text[i + 1] is '\r' or '\n')
                {
                    // a soft line break
                    i += text[i + 1] == '\r' && i + 2 < text.Length && text[i + 2] == '\n' ? 2 : 1;
                }
                else
                {
                    result.WriteByte(word && c == '_' ? (byte)' ' : (byte)c);
                }
            }

            return result.ToArray();
        }

        private static Encoding CharsetOf(string charset)
        {
            try
            {
                return string.IsNullOrWhiteSpace(charset) || charset.Equals("us-ascii", StringComparison.OrdinalIgnoreCase)
                    ? Encoding.UTF8
                    : Encoding.GetEncoding(charset.Trim());
            }
            catch (ArgumentException)
            {
                return Encoding.UTF8;
            }
        }

        /// <summary>
        /// Decodes the encoded words (RFC 2047) of a header.
        /// </summary>
        /// <param name="value">The header value.</param>
        /// <returns>The text.</returns>
        public static string DecodeWords(string value)
        {
            if (value is null)
            {
                return null;
            }

            // white space between two encoded words belongs to neither
            value = GapPattern().Replace(value, "?==?");

            return WordPattern().Replace(value, match =>
            {
                try
                {
                    var text = match.Groups[3].Value;
                    var bytes = match.Groups[2].Value.Equals("B", StringComparison.OrdinalIgnoreCase)
                        ? Convert.FromBase64String(text)
                        : QuotedPrintable(text, true);

                    return CharsetOf(match.Groups[1].Value.Split('*')[0]).GetString(bytes);
                }
                catch (FormatException)
                {
                    return match.Value;
                }
            });
        }

        /// <summary>
        /// Reads a parameter of a header, including the extended form of RFC 2231.
        /// </summary>
        private static string Parameter(string header, string name)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (Match match in ParameterPattern().Matches(header ?? string.Empty))
            {
                var value = match.Groups[2].Success ? match.Groups[2].Value.Replace("\\\"", "\"") : match.Groups[3].Value.Trim();
                values.TryAdd(match.Groups[1].Value, value);
            }

            if (values.TryGetValue(name, out var plain))
            {
                return plain;
            }

            var joined = new StringBuilder();
            var charset = default(string);

            if (values.TryGetValue(name + "*", out var single))
            {
                joined.Append(Extended(single, ref charset, true));
            }
            else
            {
                for (var i = 0; i < 20; i++)
                {
                    if (values.TryGetValue($"{name}*{i}*", out var encoded))
                    {
                        joined.Append(Extended(encoded, ref charset, i == 0));
                    }
                    else if (values.TryGetValue($"{name}*{i}", out var literal))
                    {
                        joined.Append(literal);
                    }
                    else
                    {
                        break;
                    }
                }
            }

            return joined.Length > 0 ? joined.ToString() : null;
        }

        private static string Extended(string value, ref string charset, bool first)
        {
            if (first && value.Split('\'') is { Length: >= 3 } pieces)
            {
                charset = pieces[0];
                value = string.Join('\'', pieces.Skip(2));
            }

            var bytes = new List<byte>(value.Length);

            for (var i = 0; i < value.Length; i++)
            {
                if (value[i] == '%' && i + 2 < value.Length && byte.TryParse(value.AsSpan(i + 1, 2), NumberStyles.HexNumber, null, out var b))
                {
                    bytes.Add(b);
                    i += 2;
                }
                else
                {
                    bytes.Add((byte)value[i]);
                }
            }

            return CharsetOf(charset).GetString([.. bytes]);
        }

        /// <summary>
        /// Makes a file name of what a mail calls a file.
        /// </summary>
        private static string SafeName(string name, string type, IReadOnlyList<MimeAttachment> taken)
        {
            name = (name ?? string.Empty).Split('/', '\\')[^1];
            name = new string([.. name.Where(c => !char.IsControl(c) && c is not (':' or '*' or '?' or '"' or '<' or '>' or '|'))]).Trim().Trim('.').Trim();

            if (name.Length == 0)
            {
                name = type == "message/rfc822" ? "message.eml" : "attachment";
            }

            if (name.Length > 200)
            {
                name = name[^200..];
            }

            var candidate = name;

            // two files of one name in one mail are two files, not two versions
            for (var i = 2; taken.Any(x => x.FileName.Equals(candidate, StringComparison.OrdinalIgnoreCase)); i++)
            {
                candidate = $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}";
            }

            return candidate;
        }

        /// <summary>
        /// Reads the addresses of an address header.
        /// </summary>
        private static IReadOnlyList<string> Addresses(string header)
        {
            // display names are quoted or encoded and may hold anything, an '@' included
            var bare = CommentPattern().Replace(QuotedPattern().Replace(header ?? string.Empty, " "), " ");
            var result = new List<string>();

            foreach (var item in bare.Split(',', ';'))
            {
                var open = item.LastIndexOf('<');
                var close = item.LastIndexOf('>');
                var address = (open >= 0 && close > open ? item[(open + 1)..close] : item).Trim();

                if (address.Contains(':'))
                {
                    address = address[(address.LastIndexOf(':') + 1)..].Trim();
                }

                if (MailAddresses.IsAddress(address))
                {
                    result.Add(address.ToLowerInvariant());
                }
            }

            return result;
        }

        private static IEnumerable<string> Ids(string header)
        {
            return IdPattern().Matches(header ?? string.Empty).Select(x => x.Groups[1].Value);
        }

        [GeneratedRegex(@"\?=\s+=\?")]
        private static partial Regex GapPattern();

        [GeneratedRegex(@"=\?([^?\s]+)\?([bBqQ])\?([^?]*)\?=")]
        private static partial Regex WordPattern();

        [GeneratedRegex(@";\s*([^=;\s]+)\s*=\s*(?:""((?:\\.|[^""\\])*)""|([^;]*))")]
        private static partial Regex ParameterPattern();

        [GeneratedRegex(@"""(?:\\.|[^""\\])*""")]
        private static partial Regex QuotedPattern();

        [GeneratedRegex(@"\([^()]*\)")]
        private static partial Regex CommentPattern();

        [GeneratedRegex(@"<([^<>\s]{1,500})>")]
        private static partial Regex IdPattern();
    }
}
