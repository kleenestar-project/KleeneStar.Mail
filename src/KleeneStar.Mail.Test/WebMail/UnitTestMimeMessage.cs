using KleeneStar.Mail.WebMail.Inbound;
using System.Text;

namespace KleeneStar.Mail.Test.WebMail
{
    /// <summary>
    /// Tests reading mails: encoded headers, parts, files, HTML, quoted replies and the
    /// authentication of a sender.
    /// </summary>
    public class UnitTestMimeMessage
    {
        private static MimeMessage Parse(params string[] lines)
        {
            return MimeMessage.Parse(Encoding.UTF8.GetBytes(string.Join("\r\n", lines)));
        }

        /// <summary>
        /// Encoded words, a quoted printable text in another character set and a file with an
        /// extended name are read.
        /// </summary>
        [Fact]
        public void Parse_ReadsAMultipartMail()
        {
            var mail = Parse
            (
                "From: =?utf-8?Q?J=C3=BCrgen_=40_x?= <Juergen@Example.com>",
                "To: \"Support, Team\" <support@example.com>, other@example.com",
                "Subject: =?utf-8?B?RHJ1Y2tlciA=?=",
                " =?iso-8859-1?Q?kaputt_=FC?=",
                "Message-ID: <abc@example.com>",
                "Content-Type: multipart/mixed; boundary=\"b\"",
                "",
                "preamble",
                "--b",
                "Content-Type: text/plain; charset=windows-1252",
                "Content-Transfer-Encoding: quoted-printable",
                "",
                "Er brennt =80 und raucht=",
                " sehr.",
                "--b",
                "Content-Type: application/pdf",
                "Content-Disposition: attachment; filename*=utf-8''..%2FPr%C3%BCfung.pdf",
                "Content-Transfer-Encoding: base64",
                "",
                "SGFsbG8=",
                "--b--"
            );

            Assert.Equal("juergen@example.com", mail.From);
            Assert.Equal(["support@example.com", "other@example.com"], mail.Recipients);
            Assert.Equal("Drucker kaputt ü", mail.Subject);
            Assert.Equal("abc@example.com", mail.MessageId);
            Assert.Equal("Er brennt € und raucht sehr.", mail.Text);

            var file = Assert.Single(mail.Attachments);

            Assert.Equal("Prüfung.pdf", file.FileName);
            Assert.Equal("Hallo", Encoding.UTF8.GetString(file.Content));
        }

        /// <summary>
        /// A mail in HTML alone becomes plain text; scripts and styles are dropped.
        /// </summary>
        [Fact]
        public void Parse_TurnsHtmlIntoText()
        {
            var mail = Parse
            (
                "Content-Type: text/html; charset=utf-8",
                "",
                "<html><head><style>p{}</style></head><body><p>Hello <b>you</b> &amp; me</p><script>x()</script><p>Bye</p></body></html>"
            );

            Assert.Equal("Hello you & me\nBye", mail.Text);
        }

        /// <summary>
        /// Two senders are no sender, and automatic mail is recognized.
        /// </summary>
        [Fact]
        public void Parse_RecognizesMailNotToBeTaken()
        {
            Assert.Null(Parse("From: a@example.com, b@example.com", "", "x").From);
            Assert.True(Parse("Auto-Submitted: auto-replied", "", "x").IsAutomatic);
            Assert.True(Parse("Return-Path: <>", "", "x").IsAutomatic);
            Assert.False(Parse("From: a@example.com", "Auto-Submitted: no", "", "x").IsAutomatic);
        }

        /// <summary>
        /// The quoted conversation and the signature are cut off.
        /// </summary>
        [Theory]
        [InlineData("Works now.\n\nOn Mon, 1 Jan 2026 at 10:00 Support wrote:\n> old")]
        [InlineData("Works now.\n-- \nJane")]
        [InlineData("Works now.\n\nAm 01.01.2026 um 10:00 schrieb Support:\n> alt")]
        [InlineData("Works now.\n\nVon: Support\nGesendet: Montag\nalt")]
        public void Strip_KeepsTheAnswer(string text)
        {
            Assert.Equal("Works now.", ReplyText.Strip(text));
        }

        /// <summary>
        /// Only the topmost result of the own server with a DMARC pass for the sender's domain
        /// counts.
        /// </summary>
        [Theory]
        [InlineData("mx.local; dmarc=pass (p=none) header.from=example.com", true)]
        [InlineData("mx.local; dmarc=fail header.from=example.com", false)]
        [InlineData("mx.local; spf=pass smtp.mailfrom=example.com", false)]
        [InlineData("mx.local; dmarc=pass header.from=evil.com", false)]
        [InlineData("mx.evil; dmarc=pass header.from=example.com", false)]
        public void IsVerified_AsksTheOwnServer(string result, bool expected)
        {
            var mail = Parse("Authentication-Results: " + result, "From: a@example.com", "", "x");

            Assert.Equal(expected, SenderAuthentication.IsVerified(mail, "mx.local"));
            Assert.False(SenderAuthentication.IsVerified(mail, ""));
        }
    }
}
