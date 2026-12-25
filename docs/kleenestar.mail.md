# Outgoing mail

The mail plugin `kleenestar.mail` sends the mails of the installation. It is the first writer
of mail in KleeneStar: notifications inside the application stay in the notification center,
and a mail is what leaves it.

## Outbox

A mail is a row of `MailMessage` (model, transfer catalog: excluded) with recipients, subject,
plain text body, the writer (`Source`), workspace and object it concerns, state (`Pending`,
`Sent`, `Failed`), attempts, the time it is due and the last error.

- `IMailManager.Enqueue(MailRequest)` records it. Recipients that are no plain address are left
  out; a request without any is refused (`ArgumentException`), one with more than 100 too.
  The subject is put on one line (no header injection); the body is bounded to a million
  characters.
- `Key` makes the recording idempotent: a mail whose key is recorded is not recorded again, and
  the first one is answered. The automation action uses `{IdempotencyKey}:email`, so a job that
  runs the action again after a crash writes no second mail.
- The `MailWorker` looks every ten seconds under the cluster lock `kleenestar.mail.outbox` and
  drains full batches of 20. The lock only keeps replicas from competing and may run out during
  a slow batch; what makes replicas send a mail once between them is the claim: each mail is
  claimed right before it is sent (`ModelHub.ClaimMailMessage`, `LockedBy`, `LockedUntil`,
  concurrency stamp `Version`) for twice the SMTP timeout plus five minutes. A mail whose worker
  died is offered again when the claim runs out; if it died between the server's answer and the
  write, the mail goes out twice, with the same `Message-ID`. Once an hour it removes
  sent and given up mails older than `Outbox:RetentionDays`.
- Without a configured server (`Host` and a valid `From`) nothing is tried: the mails wait with
  their attempts untouched.

## Retries

A failed attempt is tried again after 1, 5, 15, 60 and 240 minutes, then every 240 minutes, up
to `Outbox:MaxAttempts`. A refusal of the recipient or the mail (550, 551, 552, 553, 554) is
permanent and gives the mail up at once; a server that cannot be reached, a 4xx code or a
refused sign-in is tried again, because an administrator can correct it. A given up mail can be
offered again (`PUT /api/1/mail {"id"}`, attempts start anew).

Every attempt carries the same `Message-ID` (`<{id}@{sender domain}>`), so a mail that reached
the server before a timeout is recognizable as the same mail. Every mail is marked
`Auto-Submitted: auto-generated`, so auto-responders do not answer it.

## Transport

`IMailTransport` hands one mail to the server; `SmtpMailTransport` is the framework's
`System.Net.Mail.SmtpClient`, one connection per mail. The plugin carries no mail library. The
framework secures a connection with STARTTLS only: `Security` is `StartTls` (default, port 587)
or `None` (port 25). Tests replace `MailHub.Transport`.

## Automation action

```
email <assignee, reporter, watchers, accounts or addresses>: <subject> | <text>
```

Roles and accounts resolve through `AutomationRecipients` (as `notify`) to the address of each
active account; locked accounts and accounts without an address are left out; a plain address
is taken as written. Nobody to write to is no failure, as a notification to nobody is none.
Without a text the mail names the object (`KEY summary`). Saving refuses a missing subject and a
recipient that is neither a role, an account nor an address.

## Notification mails

The core sends no notification mail itself. The plugin contributes `NotificationMailSender`
(`INotificationMailSender`, collected by the core's `NotificationMailManager`), which puts each mail into the
outbox with the source `notification`. It is available only while a server is configured. Without the plugin
or the server, *Profile → Notifications* shows no e-mail switches; stored choices are kept and apply again.
Password reset mail is not affected, it uses WebExpress's `WebExpress:Email`.

## Administration

*Settings → System → Mail* (`/settings/mail`) is for administrators (`MailAuthorization`, fail
closed on the administrators group): the server in effect with environment overrides (the
password only as set or not), the outbox counts and its 50 newest mails, and a test mail sent
right away past the outbox. The configuration is edited in the settings file or by environment
variables, not on the page: the password belongs in an environment variable.

`/kleenestar/kleenestar.mail/api/1/mail`: `GET` the newest 200 mails (`?state=`), `POST
{"address"}` a test mail, `PUT {"id"}` a given up mail again; all for administrators only (403).
