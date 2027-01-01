using KleeneStar.Mail.WebMail;
using KleeneStar.Mail.WebMail.Inbound;
using System.Text;

namespace KleeneStar.Mail.Test.WebMail
{
    /// <summary>
    /// Tests the IMAP commands against a scripted server.
    /// </summary>
    public class UnitTestImapClient
    {
        /// <summary>
        /// A stream that answers what the server is scripted to say and keeps what is written.
        /// </summary>
        private sealed class ScriptedStream(string answers) : Stream
        {
            private readonly MemoryStream _answers = new(Encoding.UTF8.GetBytes(answers));

            public MemoryStream Written { get; } = new();

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => _answers.Read(buffer, offset, count);
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => Written.Write(buffer, offset, count);
        }

        /// <summary>
        /// Unread mails are listed, a literal is read by its length and a mail marked.
        /// </summary>
        [Fact]
        public void Session_ReadsAMail()
        {
            var stream = new ScriptedStream
            (
                "* OK ready\r\n" +
                "a1 OK\r\n" +
                "* 2 EXISTS\r\na2 OK\r\n" +
                "* SEARCH 7 5\r\na3 OK\r\n" +
                "* 1 FETCH (UID 5 BODY[] {8}\r\nab\r\n) OK\r\n)\r\na4 OK\r\n" +
                "a5 NO denied\r\n"
            );
            var session = new ImapSession(stream, null, 1000);

            session.Greet();
            session.Login("user", "pa\"ss");
            session.Select("Eingang/Ü");

            Assert.Equal([5L, 7L], session.Unread());
            Assert.Equal("ab\r\n) OK", Encoding.UTF8.GetString(session.Fetch(5, false)));
            Assert.Throws<MailTransportException>(() => session.MarkRead(5));

            var written = Encoding.UTF8.GetString(stream.Written.ToArray());

            Assert.Contains("a1 LOGIN \"user\" \"pa\\\"ss\"\r\n", written);
            Assert.Contains("a2 SELECT \"Eingang/&ANw-\"\r\n", written);
        }

        /// <summary>
        /// A value with a line break never reaches the server, where it would be a command.
        /// </summary>
        [Fact]
        public void Login_RefusesALineBreak()
        {
            var stream = new ScriptedStream(string.Empty);

            Assert.Throws<MailTransportException>(() => new ImapSession(stream, null, 1000).Login("user\r\na9 DELETE x", "p"));
            Assert.Equal(0, stream.Written.Length);
        }
    }
}
