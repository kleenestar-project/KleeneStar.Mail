![KleeneStar](https://raw.githubusercontent.com/kleenestar-project/.github/main/docs/assets/img/banner.png)

# KleeneStar.Mail - Outgoing Mail

**KleeneStar.Mail** sends the mails of **KleeneStar**: an outbox in the database, a worker that hands it to an SMTP server and tries again while the server cannot be reached, and the automation action `email`.

Built on the **WebExpress-Framework**, **KleeneStar.Core** and **KleeneStar.Automation**, it is a plugin of its own and uses nothing but the .NET framework (`System.Net.Mail`): no mail library is shipped with it.

## What It Powers

- **Outbox** - a mail is recorded in the table `MailMessage` and sent by the worker; a server that is down delays the mail instead of failing whoever wrote it. A writer's key (for an automation action its idempotency key) records a mail once.
- **Retries** - after 1, 5, 15, 60 and 240 minutes, up to `Outbox:MaxAttempts` attempts (6); a recipient the server refuses with a 5xx code gives the mail up at once.
- **Automation action** - `email <assignee, reporter, watchers, accounts or addresses>: <subject> | <text>`, with computed values such as `{{object.key}}` in subject and text.
- **Settings page** - *Settings → System → Mail* for administrators: the server in effect (the password only as set or not), the outbox with its newest mails, a test mail sent right away.

## Configuration

```json
"Plugins": {
  "kleenestar.mail": {
    "Smtp": { "Host": "smtp.example.com", "Port": 587, "Security": "StartTls",
              "UserName": "kleenestar", "From": "kleenestar@example.com", "FromName": "KleeneStar" },
    "Outbox": { "MaxAttempts": 6, "RetentionDays": 30 }
  }
}
```

The password belongs in an environment variable: `WEBEXPRESS_Plugins__kleenestar.mail__Smtp__Password`. `Security` is `StartTls` (default, port 587) or `None` (port 25, for a relay in a trusted network); the framework's client knows no implicit TLS, so a server is reached through its submission port. Without a host the mails wait in the outbox.

## For Developers

The repository contains the plugin and its tests:

| Path                                         | Content
|----------------------------------------------|--------------------------------------------------------------
| `src/KleeneStar.Mail/KleeneStarPlugin.cs`    | Plugin entry; reads the settings, follows their changes, starts the worker
| `src/KleeneStar.Mail/MailHub.cs`             | The plugin's manager, the settings in effect and the transport
| `src/KleeneStar.Mail/WebManager`             | `MailManager`: the outbox (record once per key, send, retry, give up, prune)
| `src/KleeneStar.Mail/WebMail`                | Settings, address checks, `SmtpMailTransport` (`System.Net.Mail`), the `MailWorker`, the authorization
| `src/KleeneStar.Mail/WebAutomation`          | The automation action `email`
| `src/KleeneStar.Mail/WWW`                    | The settings page `/settings/mail` and the endpoint `/api/1/mail`
| `src/KleeneStar.Mail.Test`                   | Tests against an in-memory database and a stub transport, and the transport against an SMTP server on the loopback interface
| `docs/kleenestar.mail.md`                    | Concept and behaviour in detail

The plugin references **KleeneStar.Core** and **KleeneStar.Automation** by relative path, so the repositories are cloned side by side; the host references this plugin. The outbox table `MailMessage` lives in **KleeneStar.Model**, like the tables of the other plugins. A plugin's routes sit under its id: the endpoint is `/kleenestar/kleenestar.mail/api/1/mail`. The plugin uses the .NET framework only; a mail library is not added.

**Building**

```
dotnet build KleeneStar.Mail/src/KleeneStar.Mail/KleeneStar.Mail.csproj
```

**Testing**

```
dotnet build KleeneStar.Mail/src/KleeneStar.Mail.Test
KleeneStar.Mail/src/KleeneStar.Mail.Test/bin/Debug/net11.0/KleeneStar.Mail.Test.exe
```

## Legal & Licensing

**KleeneStar.Mail** is released under the `MIT License`, a permissive open-source license that allows reuse, modification, and distribution with minimal restrictions. You're free to use **KleeneStar** in personal, academic, or commercial projects, just include the original copyright notice.

The system is designed to be GDPR-compliant:
- No tracking
- No monetization
- No hidden dependencies
- Full transparency and infrastructure control

The mails go only to the mail server the installation configures; the plugin calls no service of its own, and the outbox keeps sent mails for the configured retention only (30 days by default).

**KleeneStar** respects your data and your autonomy. It's built for clarity, not surveillance.

## Contributing

We welcome contributions in many areas:
- Mail templates and HTML mails (C#)
- Tests against real mail servers and their refusals
- Documentation and onboarding flows

Feel free to fork the repository, open issues, or submit pull requests. For larger contributions, please reach out via kleenestar.project@gmail.com.

# AI transparency notice

Parts of this software, its documentation, and its assets were created with the assistance of AI-based tools, including large language models. AI-assisted contributions are reviewed by the project maintainer before they are included.

---

Help shape how KleeneStar connects with people through email. Share your ideas, mail server expertise, and real-world use cases to build an open platform that puts you in control.
