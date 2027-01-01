using KleeneStar.Core;
using System;
using System.Threading;

namespace KleeneStar.Mail.WebMail
{
    /// <summary>
    /// Sends the outbox: every few seconds it hands the due mails to the mail server, and once
    /// an hour it removes the mails kept past their retention.
    /// </summary>
    /// <remarks>
    /// A tick holds the cluster lock of the outbox, so replicas do not compete for the same mails.
    /// The lock runs out during a long tick; that a mail is sent once does not rest on it but on
    /// the claim of each mail (<see cref="WebManager.MailManager.ProcessDue"/>). A tick that finds the previous one still running skips.
    /// </remarks>
    public sealed class MailWorker : IDisposable
    {
        /// <summary>
        /// How often the worker looks for due mails.
        /// </summary>
        public static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

        private readonly Timer _timer;
        private int _busy;
        private DateTime _nextHousekeeping = DateTime.MinValue;

        /// <summary>
        /// Initializes a new instance of the class and starts the timer.
        /// </summary>
        public MailWorker()
        {
            _timer = new Timer(_ => Tick(), null, Interval, Interval);
        }

        /// <summary>
        /// Sends what is due and keeps the outbox small.
        /// </summary>
        public void Tick()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1)
            {
                return;
            }

            try
            {
                using var clusterLock = MailHub.ComponentHub?.ClusterManager?.Lock("kleenestar.mail.outbox", TimeSpan.FromMinutes(10), TimeSpan.Zero);

                if (MailHub.ComponentHub?.ClusterManager is not null && clusterLock is null)
                {
                    return;
                }

                var now = DateTime.UtcNow;
                var manager = MailHub.MailManager;

                // a full batch suggests more are waiting
                while (manager.ProcessDue(DateTime.UtcNow) >= WebManager.MailManager.BatchSize)
                {
                }

                if (now >= _nextHousekeeping)
                {
                    _nextHousekeeping = now + TimeSpan.FromHours(1);
                    manager.Prune(now - MailHub.Settings.Retention);
                }
            }
            catch (Exception ex)
            {
                CoreHub.HttpServerContext?.Log?.Exception(ex);
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        }

        /// <summary>
        /// Stops the timer.
        /// </summary>
        public void Dispose()
        {
            _timer.Dispose();
        }
    }
}
