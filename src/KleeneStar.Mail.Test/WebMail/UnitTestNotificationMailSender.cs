using KleeneStar.Mail.WebMail;

namespace KleeneStar.Mail.Test.WebMail
{
    /// <summary>
    /// Provides unit tests for the sender the core delivers notifications with.
    /// </summary>
    [Collection("NonParallelTests")]
    public class UnitTestNotificationMailSender
    {
        /// <summary>
        /// Verifies that the sender is only available with a configured mail server.
        /// </summary>
        [Fact]
        public void AvailabilityFollowsTheSettings()
        {
            var previous = MailHub.Settings;
            var sender = new NotificationMailSender();

            try
            {
                // act
                MailHub.Settings = new MailSettings();
                var unconfigured = sender.IsAvailable;
                MailHub.Settings = new MailSettings { Host = "smtp.example.com", From = "kleenestar@example.com" };
                var configured = sender.IsAvailable;

                // validation
                Assert.False(unconfigured);
                Assert.True(configured);
            }
            finally
            {
                MailHub.Settings = previous;
            }
        }
    }
}
