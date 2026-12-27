using KleeneStar.Core;
using System;
using System.Threading;

namespace KleeneStar.Mail.WebMail.Inbound
{
    /// <summary>
    /// Reads the mailbox and processes what came in, under the cluster lock
    /// <c>kleenestar.mail.inbound</c>.
    /// </summary>
    public sealed class InboundWorker : IDisposable
    {
        private readonly Timer _timer;
        private int _busy;
        private DateTime _nextFetch = DateTime.MinValue;
        private DateTime _nextHousekeeping = DateTime.MinValue;

        /// <summary>
        /// Initializes a new instance of the class and starts the timer.
        /// </summary>
        public InboundWorker()
        {
            _timer = new Timer(_ => Tick(), null, MailWorker.Interval, MailWorker.Interval);
        }

        /// <summary>
        /// Fetches when the interval passed and processes what is due.
        /// </summary>
        public void Tick()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1)
            {
                return;
            }

            try
            {
                using var clusterLock = MailHub.ComponentHub?.ClusterManager?.Lock("kleenestar.mail.inbound", TimeSpan.FromMinutes(10), TimeSpan.Zero);

                if (MailHub.ComponentHub?.ClusterManager is not null && clusterLock is null)
                {
                    return;
                }

                var manager = MailHub.InboundMailManager;
                var now = DateTime.UtcNow;

                if (now >= _nextFetch)
                {
                    _nextFetch = now + MailHub.Imap.Interval;

                    try
                    {
                        manager.Fetch();
                    }
                    catch (MailTransportException ex)
                    {
                        // what was fetched before is still processed
                        CoreHub.HttpServerContext?.Log?.Warning(ex.Message);
                    }
                }

                manager.ProcessDue(DateTime.UtcNow);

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
