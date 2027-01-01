using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;

namespace KleeneStar.Mail.WebMail.Inbound
{
    /// <summary>
    /// The few commands of IMAP4rev1 (RFC 3501) the intake needs, over TLS from the first byte
    /// (port 993), without a library.
    /// </summary>
    public sealed class ImapClient : IMailboxClient
    {
        /// <summary>
        /// Connects and signs in.
        /// </summary>
        /// <param name="settings">The mail server.</param>
        /// <returns>The open mailbox.</returns>
        /// <exception cref="MailTransportException">The server refused or could not be
        /// reached.</exception>
        public IMailbox Open(ImapSettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);

            var client = new TcpClient();

            try
            {
                var timeout = (int)settings.Timeout.TotalMilliseconds;

                if (!client.ConnectAsync(settings.Host, settings.Port).Wait(settings.Timeout))
                {
                    throw new TimeoutException("The connection timed out.");
                }

                client.ReceiveTimeout = timeout;
                client.SendTimeout = timeout;

                var stream = new SslStream(client.GetStream());
                stream.AuthenticateAsClient(settings.Host);

                var session = new ImapSession(stream, client, settings.MaxBytes);

                session.Greet();
                session.Login(settings.UserName, settings.Password);

                return session;
            }
            catch (Exception ex) when (ex is SocketException or IOException or AuthenticationException or TimeoutException or AggregateException)
            {
                client.Dispose();

                throw new MailTransportException($"The mail server could not be reached: {ex.GetBaseException().Message}", false, ex);
            }
            catch
            {
                client.Dispose();

                throw;
            }
        }
    }

    /// <summary>
    /// A signed-in IMAP session over a stream.
    /// </summary>
    internal sealed partial class ImapSession : IMailbox
    {
        private const int MaxLine = 64 * 1024;

        private readonly Stream _stream;
        private readonly IDisposable _connection;
        private readonly long _maxLiteral;
        private readonly byte[] _buffer = new byte[8192];
        private int _position;
        private int _length;
        private int _tag;

        public ImapSession(Stream stream, IDisposable connection, long maxLiteral)
        {
            _stream = stream;
            _connection = connection;
            _maxLiteral = Math.Max(maxLiteral, MaxLine);
        }

        public void Greet()
        {
            var greeting = ReadLine();

            if (!greeting.StartsWith("* OK", StringComparison.OrdinalIgnoreCase))
            {
                throw new MailTransportException($"The mail server refused the connection: {greeting}", false);
            }
        }

        public void Login(string userName, string password)
        {
            Command($"LOGIN {Quote(userName)} {Quote(password)}", "LOGIN");
        }

        public void Select(string folder)
        {
            Command($"SELECT {Quote(EncodeFolder(folder))}", "SELECT");
        }

        public IReadOnlyList<long> Unread()
        {
            return [.. Command("UID SEARCH UNSEEN UNDELETED", "SEARCH")
                .Where(x => x.Text.StartsWith("* SEARCH", StringComparison.OrdinalIgnoreCase))
                .SelectMany(x => x.Text[8..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Select(x => long.TryParse(x, out var id) ? id : 0)
                .Where(x => x > 0)
                .Order()];
        }

        public long Size(long id)
        {
            foreach (var response in Command($"UID FETCH {id} (RFC822.SIZE)", "FETCH"))
            {
                if (SizePattern().Match(response.Text) is { Success: true } match)
                {
                    return long.Parse(match.Groups[1].Value);
                }
            }

            throw new MailTransportException($"The mail server did not tell the size of message {id}.", false);
        }

        public byte[] Fetch(long id, bool headersOnly)
        {
            var section = headersOnly ? "HEADER" : string.Empty;

            return Command($"UID FETCH {id} (BODY.PEEK[{section}])", "FETCH")
                .Select(x => x.Literal)
                .FirstOrDefault(x => x is not null)
                ?? throw new MailTransportException($"The mail server did not deliver message {id}.", false);
        }

        public void MarkRead(long id)
        {
            Command($"UID STORE {id} +FLAGS.SILENT (\\Seen)", "STORE");
        }

        /// <summary>
        /// Says goodbye and closes the connection.
        /// </summary>
        public void Dispose()
        {
            try
            {
                Command("LOGOUT", "LOGOUT");
            }
            catch (Exception ex) when (ex is IOException or MailTransportException or SocketException)
            {
                // the connection is closed either way
            }

            _stream.Dispose();
            _connection?.Dispose();
        }

        /// <summary>
        /// Writes a folder name in the modified UTF-7 of RFC 3501.
        /// </summary>
        /// <param name="folder">The name.</param>
        /// <returns>The encoded name.</returns>
        internal static string EncodeFolder(string folder)
        {
            var result = new StringBuilder();
            var run = new StringBuilder();

            void Flush()
            {
                if (run.Length > 0)
                {
                    var encoded = Convert.ToBase64String(Encoding.BigEndianUnicode.GetBytes(run.ToString())).TrimEnd('=').Replace('/', ',');
                    result.Append('&').Append(encoded).Append('-');
                    run.Clear();
                }
            }

            foreach (var c in folder ?? string.Empty)
            {
                if (c is >= ' ' and <= '~')
                {
                    Flush();
                    result.Append(c == '&' ? "&-" : c.ToString());
                }
                else
                {
                    run.Append(c);
                }
            }

            Flush();

            return result.ToString();
        }

        private static string Quote(string value)
        {
            // a line break would end the command and start another one
            if (value is null || value.Any(c => c is '\r' or '\n' or '\0'))
            {
                throw new MailTransportException("A user name, password or folder name holds characters IMAP does not take.", true);
            }

            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        private List<(string Text, byte[] Literal)> Command(string command, string name)
        {
            var tag = $"a{++_tag}";
            var bytes = Encoding.UTF8.GetBytes($"{tag} {command}\r\n");

            _stream.Write(bytes);
            _stream.Flush();

            var responses = new List<(string Text, byte[] Literal)>();

            for (var i = 0; i < 100_000; i++)
            {
                var line = ReadLine();
                var literal = default(byte[]);

                // a literal: {n} at the end of the line, followed by n bytes and the rest
                while (LiteralPattern().Match(line) is { Success: true } match)
                {
                    var size = long.Parse(match.Groups[1].Value);

                    if (size > _maxLiteral)
                    {
                        throw new MailTransportException($"The mail server sends {size} bytes, more than allowed.", false);
                    }

                    literal = ReadBytes((int)size);
                    line = line[..match.Index] + ReadLine();
                }

                if (line.StartsWith(tag + " ", StringComparison.Ordinal))
                {
                    var status = line[(tag.Length + 1)..];

                    if (!status.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
                    {
                        // only the command's name: its arguments may hold the password
                        throw new MailTransportException($"The mail server refused {name}: {status}", false);
                    }

                    return responses;
                }

                responses.Add((line, literal));
            }

            throw new MailTransportException($"The mail server did not finish {name}.", false);
        }

        private byte NextByte()
        {
            if (_position == _length)
            {
                _length = _stream.Read(_buffer, 0, _buffer.Length);
                _position = 0;

                if (_length == 0)
                {
                    throw new IOException("The mail server closed the connection.");
                }
            }

            return _buffer[_position++];
        }

        private string ReadLine()
        {
            var line = new List<byte>(128);

            while (true)
            {
                var b = NextByte();

                if (b == '\n')
                {
                    break;
                }

                line.Add(b);

                if (line.Count > MaxLine * 16)
                {
                    throw new IOException("The mail server sends a line without end.");
                }
            }

            return Encoding.UTF8.GetString([.. line]).TrimEnd('\r');
        }

        private byte[] ReadBytes(int count)
        {
            var result = new byte[count];

            for (var i = 0; i < count; i++)
            {
                result[i] = NextByte();
            }

            return result;
        }

        [GeneratedRegex(@"\{(\d{1,10})\}$")]
        private static partial Regex LiteralPattern();

        [GeneratedRegex(@"RFC822\.SIZE (\d{1,18})", RegexOptions.IgnoreCase)]
        private static partial Regex SizePattern();
    }
}
