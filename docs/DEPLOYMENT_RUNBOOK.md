# Deployment & Operations Runbook

> Written without the ability to run the stack end to end. Treat the first staging deployment as the rehearsal for every step below.

## 1. Environments
| | Development | Staging | Production |
|---|---|---|---|
| Database | LocalDB / Docker | copy of production data (anonymised if possible) | SQL Server with backups |
| `DemoData:Enabled` | true | false | **false** |
| `Database:AutoInitialize` | true | true | false once the pipeline applies migrations |
| Email | log only | real SMTP to a test mailbox | real SMTP |
| HTTPS | optional | required | required |

## 2. Configuration (environment variables use `__` for nesting)
| Setting | Notes |
|---|---|
| `ConnectionStrings__DefaultConnection` | SQL Server. Use a dedicated login with only the needed rights. |
| `SuperAdmin__Email`, `SuperAdmin__Password` | The app refuses to start in a new database without a password. Use a long random value from a secret store. |
| `AllowedHosts` | Your public host name(s), e.g. `careers.example.com`. Never `*` in production. |
| `ReverseProxy__Enabled=true` | When behind nginx/Caddy/a load balancer so rate limiting and logs see the real client IP. Only enable if the app is reachable **only** through the proxy. |
| `Email__Host/Port/Username/Password/FromAddress/PublicBaseUrl` | `PublicBaseUrl` (https://careers.example.com) is used for links in emails. |
| `Email__Enabled=true` | Starts the background dispatcher that emails candidates about status changes. Password-reset mail works whenever `Email__Host` is set. |
| `Account__RequireConfirmedEmail=true` | New candidates must confirm their address. **Before enabling on an existing system** run `UPDATE AspNetUsers SET EmailConfirmed = 1` for current users, otherwise they cannot sign in. |
| `FileStorage__RootPath` | Persistent, backed-up folder outside the web root. |
| AI scoring | Easiest: sign in as Super Admin/TA → **AI scoring** in the menu → paste the Anthropic API key, choose the model, switch on, press *Run test*. The key is stored encrypted. Alternative: `Ai__Provider=Anthropic`, `Ai__ApiKey`, `Ai__Model`. Saved settings override these. |
| `DataProtection__KeysPath` | Persistent folder for the encryption key ring (the container uses `/data/keys`). **If it is lost, the saved AI key cannot be decrypted** and must be entered again. Back it up with the database. |

## 3. First deployment
1. Provision SQL Server, a persistent volume for uploads, a TLS-terminating proxy, an SMTP account.
2. **Back up** the target database (skip for a brand-new one).
3. Apply migrations: `dotnet ef database update --project src/TalentAcquisition.Infrastructure --startup-project src/TalentAcquisition.Web` (or let `Database:AutoInitialize=true` do it once). Review SQL first with `dotnet ef migrations script --idempotent`.
4. Start the app; check the log for `Startup` warnings (host, demo data, email).
5. Sign in as Super Admin, change the password, create staff accounts and roles.
6. Smoke test: create + publish a quiz, create a job with the quiz, publish it, register a candidate, apply, take the quiz, open the dashboard; request a password reset; check `/health` returns `Healthy`.

## 4. Release procedure
1. CI green (build, unit tests, SQL Server integration test, snapshot check, vulnerability scan).
2. Deploy to staging, run the smoke test above.
3. Back up production database.
4. Deploy (migrations first, then the app). Watch logs and `/health` for 15 minutes.
5. Rollback: redeploy the previous image; if a migration must be reverted run `dotnet ef database update <PreviousMigration>` (`Down()` is implemented) or restore the backup.

## 5. Backups and restore
* Database: nightly full + frequent log backups; test a restore monthly.
* Uploads volume: back up with the database (CVs/videos are referenced by path).
* Restore drill: restore both to staging and open a candidate application with its CV.

## 6. Monitoring
* `GET /health` (includes database check) → uptime monitor + load balancer.
* Alert on: HTTP 5xx rate, `Notification email dispatch failed`, `Concurrency conflict` spikes, `AI resume evaluation failed`.
* Logs: ship container/stdout logs to a central store (Seq, ELK, Azure Monitor, CloudWatch). Keep 30–90 days.

## 7. Security checklist
- [ ] HTTPS only, HSTS on, certificates auto-renewed
- [ ] `AllowedHosts` set, `DemoData` off, strong Super Admin password
- [ ] Database login is least-privilege; SQL port not public
- [ ] Upload volume not web-accessible; virus scanning in place (recommended)
- [ ] Dependabot + CI vulnerability scan enabled; patch window defined
- [ ] Penetration test completed before public launch
- [ ] Privacy notice text reviewed by legal; retention/deletion procedure agreed

## 8. Common problems
| Symptom | Check |
|---|---|
| Nobody receives email | `Email__Host` empty? look for the start-up warning; check SMTP credentials and `Email__Enabled` |
| Reset links point to the wrong host | Set `Email__PublicBaseUrl` |
| Everyone is rate limited (429) | Behind a proxy without `ReverseProxy__Enabled=true` (all users share the proxy's IP) |
| "Someone else changed this record" | Normal concurrency protection: reload and repeat the change |
| Start-up fails with "no Super Admin password" | Set `SuperAdmin__Password` |
