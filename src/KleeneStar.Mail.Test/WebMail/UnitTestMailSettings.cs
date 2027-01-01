using KleeneStar.Mail.WebMail;
using Microsoft.Extensions.Configuration;

namespace KleeneStar.Mail.Test.WebMail
{
    /// <summary>
    /// Tests reading the settings and the addresses.
    /// </summary>
    public class UnitTestMailSettings
    {
        /// <summary>
        /// The settings are read from the plugin's section; unreadable values keep their
        /// defaults, and the port follows the security.
        /// </summary>
        [Fact]
        public void Read_TakesTheSectionAndKeepsDefaults()
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
            {
                ["Smtp:Host"] = " smtp.example.com ",
                ["Smtp:Security"] = "none",
                ["Smtp:From"] = "desk@example.com",
                ["Smtp:Password"] = "secret",
                ["Outbox:MaxAttempts"] = "many"
            }).Build();

            var settings = MailSettings.Read(configuration);

            Assert.Equal("smtp.example.com", settings.Host);
            Assert.Equal(MailSecurity.None, settings.Security);
            Assert.Equal(25, settings.EffectivePort);
            Assert.Equal(6, settings.MaxAttempts);
            Assert.Equal("KleeneStar", settings.FromName);
            Assert.True(settings.IsConfigured);

            Assert.False(MailSettings.Read(null).IsConfigured);
            Assert.Equal(587, MailSettings.Read(null).EffectivePort);
            Assert.Equal(MailSecurity.StartTls, MailSettings.Read(null).Security);
            Assert.False(new MailSettings { Host = "smtp.example.com", From = "nobody" }.IsConfigured);
        }

        /// <summary>
        /// An address is one plain address; nothing that could carry a second header or a
        /// second recipient passes.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="expected">Whether it is an address.</param>
        [Theory]
        [InlineData("agent@example.com", true)]
        [InlineData(" agent@example.com ", true)]
        [InlineData("first.last+desk@mail.example.org", true)]
        [InlineData("agent", false)]
        [InlineData("agent@localhost", false)]
        [InlineData("agent@example.com, boss@example.com", false)]
        [InlineData("Agent <agent@example.com>", false)]
        [InlineData("agent@example.com\r\nBcc: x@example.com", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsAddress_AcceptsOnePlainAddress(string text, bool expected)
        {
            Assert.Equal(expected, MailAddresses.IsAddress(text));
        }

        /// <summary>
        /// A header text loses its line breaks.
        /// </summary>
        [Fact]
        public void OneLine_RemovesLineBreaks()
        {
            Assert.Equal("Outage Bcc: x@example.com", MailAddresses.OneLine("Outage\r\nBcc: x@example.com"));
            Assert.Equal("abc", MailAddresses.OneLine("abcdef", 3));
        }
    }
}
