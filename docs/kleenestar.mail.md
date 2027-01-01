# Mail

The mail plugin `kleenestar.mail` sends the mails of the installation and takes incoming ones
(*Incoming mail* below). It is the first writer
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

## Sharing by mail

The *Share* dialog of an object sends through the same sender (`INotificationMailSender`), one
mail per recipient. What it holds and who receives it is described in `kleenestar.object.md`
(*Share*); the subject carries `[KEY]`, so a reply reaches the object like any other.

## Administration

*Settings → System → Mail* (`/settings/mail`) is for administrators (`MailAuthorization`, fail
closed on the administrators group): the server in effect with environment overrides (the
password only as set or not), the outbox counts and its 50 newest mails, and a test mail sent
right away past the outbox. The configuration is edited in the settings file or by environment
variables, not on the page: the password belongs in an environment variable.

`/kleenestar/kleenestar.mail/api/1/mail`: `GET` the newest 200 mails (`?state=`), `POST
{"address"}` a test mail, `PUT {"id"}` a given up mail again; all for administrators only (403).


## Incoming mail

A new mail in the mailbox becomes an object, a reply becomes a comment.

### Mailbox

```json
"Plugins": { "kleenestar.mail": { "Imap": {
  "Host": "imap.example.com", "Port": 993, "UserName": "support@example.com",
  "Address": "support@example.com", "AuthservId": "mx.example.com",
  "MaxMessageMegabytes": 25, "PerSenderPerHour": 20, "IntervalSeconds": 60 } } }
```

The password belongs in `WEBEXPRESS_Plugins__kleenestar.mail__Imap__Password`. IMAP with TLS
from the first byte and a password sign-in, without a library; no OAuth2, no POP3, no own SMTP
server, no encrypted mails. `Address` becomes the `Reply-To` of outgoing mails, and mails from it
(or from `Smtp:From`) are ignored. *Settings -> System -> Mail* tests the connection.

The `InboundWorker` reads under the cluster lock `kleenestar.mail.inbound`. It takes the
**unread** mails of the folders the intakes name (50 per folder and run), records each and only
then marks it read. A mail somebody read in a mail program before is not taken. A mail in such a
folder that no intake takes is marked read too and logged as ignored, so the folder should be the
intake's alone.

### Intakes

*Workspace menu -> Mail intakes*, for **administrators of the installation**: the mailbox is one
for all workspaces, and an intake writes as whoever saved it. An intake names a folder, optionally
a recipient address, a class, and whether unknown senders are accepted. Two intakes cannot name
the same folder and address; one with an address goes before one without. Adding, changing and
removing an intake is recorded in the audit log (`InboundMailManager.Connect`); an intake removed
with its workspace or class is not recorded on its own.

### Mapping

The *Mapping* tab of a saved intake is the block editor of the import (`ImportMapping`,
`kleenestar.import.md`): assign, compose, translate, remember, decide, leave out, refuse. A mail
is its one row with the columns `from`, `domain`, `to`, `subject`, `text` (the first 65,000
characters) and `known`. It fills summary, description, assignee and class fields of **new**
objects; replies stay comments. Summary and description no block fills come from subject and text,
so no mapping behaves as before. Required fields are not enforced. A skipped mail is logged as
ignored; a refusal or a value that is none rejects it before anything is written; both can be
processed again after the mapping was corrected. The class of an intake cannot change to one its
mapping does not fit. Everything but `known` is written by the sender: rules that steer assignee
or priority should ask for it. `GET`/`POST .../inboxes/{workspacekey}/mapping`.

### Who writes

`From` is whatever the writer typed. A sender is an account only when the topmost
`Authentication-Results` header of the server named by `AuthservId` reports `dmarc=pass` for the
sender's domain and exactly one account has the address. **The mail server must remove foreign
headers carrying its name** (RFC 8601). Without `AuthservId` nobody is recognized.

- A known sender writes with their own permissions; a locked account is refused.
- An unknown sender is refused, or - if the intake accepts them - written by the intake's owner,
  who must still be an administrator, with the address in the text. Such a sender comments only an
  object their own mail created or that was mailed to them (by `In-Reply-To`/`References`), in the
  intake's workspace; naming a key is not enough.

### What a mail becomes

The object is found by `In-Reply-To`/`References` (mails this installation sent or took), else by
`[KEY]` in the subject. Found: a public comment with the quoted conversation and signature cut
off; files are attached when the writer may change the object. Not found: a new object of the
intake's class - subject as summary (64 characters), text as description, files as attachments,
the class's default security level, the entry state of its workflows. HTML becomes plain text.

Automatic mails (`Auto-Submitted`, bounces, lists) are ignored, and one sender is limited per
hour. The ids of object and comment are recorded before they are written, so a repeated attempt
writes nothing twice. A failure is tried five times.

Outgoing mails about an object carry `[KEY]` in the subject while a mailbox is configured; the
core's notification mails name the key as well.

### Log and automation

`InboundMail` (transfer: excluded; `MailInbox` travels with its workspace) keeps sender, subject,
state and reason, and the original until the mail is processed; refused, ignored and failed ones
can be processed again from the intake page until the retention removes them. Every processed
mail raises the automation trigger `mail.received` (subjects `created` or `replied`, and the
intake's name).

`/kleenestar/kleenestar.mail/api/1/inboxes/{workspacekey}` (`GET`, `POST`, `.../delete`,
`.../retry`) and `POST /api/1/mail/imap` (connection test), administrators only.
