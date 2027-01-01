using KleeneStar.Mail.WebAutomation;
using KleeneStar.Mail.WebMail;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace KleeneStar.Mail.Test.WebMail
{
    /// <summary>
    /// Tests the transport against a small SMTP server on the loopback interface: what goes
    /// over the wire, and how a refused recipient and a server that is not there end.
    /// </summary>
    public class UnitTestSmtpMailTransport
    {
        /// <summary>
        /// A minimal SMTP server: answers one session, refuses the recipients it is told to,
        /// and records the commands and the message.
        /// </summary>
        private sealed class LoopbackSmtpServer : IDisposable
        {
            private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
            private readonly Task _session;

            public LoopbackSmtpServer(string refused = null)
            {
                _listener.Start();
                _session = Task.Run(() => Serve(refused));
            }

            public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

            public List<string> Commands { get; } = [];

            public StringBuilder Data { get; } = new();

            public void Wait() => _session.Wait(TimeSpan.FromSeconds(10));

            private void Serve(string refused)
            {
                using var client = _listener.AcceptTcpClient();
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };

                writer.WriteLine("220 loopback ESMTP");

                string line;

                while ((line = reader.ReadLine()) is not null)
                {
                    Commands.Add(line);

                    var verb = line.Split(' ')[0].ToUpperInvariant();

                    switch (verb)
                    {
                        case "EHLO":
                            writer.WriteLine("250-loopback");
                            writer.WriteLine("250 8BITMIME");
                            break;
                        case "RCPT":
                            writer.WriteLine(refused is not null && line.Contains(refused, StringComparison.OrdinalIgnoreCase) ? "550 5.1.1 no such user" : "250 ok");
                            break;
                        case "DATA":
                            writer.WriteLine("354 go ahead");

                            while ((line = reader.ReadLine()) is not null && line != ".")
                            {
                                Data.AppendLine(line);
                            }

                            writer.WriteLine("250 queued");
                            break;
                        case "QUIT":
                            writer.WriteLine("221 bye");
                            return;
                        default:
                            writer.WriteLine("250 ok");
                            break;
                    }
                }
            }

            public void Dispose() => _listener.Stop();
        }

        /// <summary>
        /// Settings pointing at the loopback server, without TLS.
        /// </summary>
        private static MailSettings Settings(int port) => new()
        {
            Host = "127.0.0.1",
            Port = port,
            Security = MailSecurity.None,
            From = "desk@example.com",
            FromName = "Service desk",
            Timeout = TimeSpan.FromSeconds(10)
        };

        /// <summary>
        /// The mail goes over the wire with its sender, recipient, message id and subject.
        /// </summary>
        [Fact]
        public void Send_DeliversTheMail()
        {
            using var server = new LoopbackSmtpServer();
            var id = Guid.NewGuid();

            new SmtpMailTransport().Send(Settings(server.Port), new MailEnvelope
            {
                Id = id,
                To = ["agent@example.com"],
                Subject = "Outage",
                Body = "The printer is on fire."
            });
            server.Wait();

            var data = server.Data.ToString();

            Assert.Contains(server.Commands, x => x.StartsWith("MAIL FROM:<desk@example.com>", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(server.Commands, x => x.StartsWith("RCPT TO:<agent@example.com>", StringComparison.OrdinalIgnoreCase));
            Assert.Contains($"Message-ID: <{id:N}@example.com>", data);
            Assert.Contains("Auto-Submitted: auto-generated", data);
            Assert.Contains("Subject: Outage", data);
        }

        /// <summary>
        /// A recipient the server does not know is a permanent refusal.
        /// </summary>
        [Fact]
        public void Send_RefusedRecipientIsPermanent()
        {
            using var server = new LoopbackSmtpServer(refused: "nobody@example.com");

            var ex = Assert.Throws<MailTransportException>(() => new SmtpMailTransport().Send(Settings(server.Port), new MailEnvelope
            {
                Id = Guid.NewGuid(),
                To = ["nobody@example.com"],
                Subject = "Outage",
                Body = "Down."
            }));

            Assert.True(ex.Permanent);
        }

        /// <summary>
        /// A server that is not there is tried again.
        /// </summary>
        [Fact]
        public void Send_UnreachableServerIsTransient()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);

            listener.Start();

            var port = ((IPEndPoint)listener.LocalEndpoint).Port;

            listener.Stop();

            var ex = Assert.Throws<MailTransportException>(() => new SmtpMailTransport().Send(Settings(port), new MailEnvelope
            {
                Id = Guid.NewGuid(),
                To = ["agent@example.com"],
                Subject = "Outage",
                Body = "Down."
            }));

            Assert.False(ex.Permanent);
        }

        /// <summary>
        /// The action is an item the automation catalog finds: public, sealed, with a public
        /// parameterless constructor.
        /// </summary>
        [Fact]
        public void EmailAction_IsACatalogItem()
        {
            var type = typeof(EmailAction);

            Assert.True(type.IsPublic && type.IsSealed);
            Assert.NotNull(type.GetConstructor(Type.EmptyTypes));
            Assert.Equal("email", new EmailAction().Key);
        }
    }
}
