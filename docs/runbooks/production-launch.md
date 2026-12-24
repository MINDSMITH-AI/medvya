# Runbook: production launch for India and a tenant per pilot clinic (MDV-P1-039)

The four acceptance scenarios of MDV-P1-039, each as a check to run and a record to fill. Production is set up by the owner first: [environments.md](environments.md), "Owner-only steps for production". **Nothing here has been run: there is no production subscription yet.** Fill each record with a date, a name and a link or file; never paste a secret, a patient's details or a staff member's personal details.

Real data starts here. From the first approved clinic on, AGENTS.md 1.2 applies to everything you copy out of production: counts, ids and settings only.

## 1 · The 12 data-protection layers, with evidence

The layers are the PRD's ([technology-and-db-security.md](../01-prd/technology-and-db-security.md)), read for PostgreSQL (ADR-012). **Check** says how the row is proved:

- **script**: `tools/check-production.sh rg-medvya-prod-in > evidence.txt` (read-only, needs Reader on the group). It prints PASS or FAIL per setting and exits 1 on a FAIL. Attach the file.
- **CI**: the named tests in the green `pr` run of the released commit (`release.yml` refuses a commit without one). Link the run.
- **by hand**: do what the row says and record it.

Production passes only when every row is Pass. A row that is **Open** today is not built or not done; the launch waits for it or the owner accepts the risk in writing on the issue, row by row.

| # | Layer | How production meets it | Check | Today | Evidence (date, who, link) |
|---|---|---|---|---|---|
| 01 | Network | PostgreSQL in a delegated subnet, public access off; the apps reach it through VNet integration; the database job runs inside the VNet | script | Built | |
| 01 | Network | Key Vault and Storage behind private endpoints; Front Door with WAF as the only entry ([azure-env-prod.md](../03-architecture/azure-env-prod.md)) | by hand | **Open: not in the template.** Both accept Entra identities only, over a public endpoint | |
| 02 | Who can connect | Entra sign-in only, no password login; the app, console, migrator and each console login are separate managed identities in least-privilege roles (`infra/postgres/roles.sql`) | script, CI (`DatabaseRoleTests`) | Built | |
| 02 | Who can connect | No standing human access: the database administrator is a group (`dbAdminType = 'Group'`), empty day to day, joined just in time | by hand: list the group's members (expect none) and say how a person is added and removed | Owner sets it up | |
| 03 | Encryption at rest | PostgreSQL storage under the customer-managed key `medvya-postgres-storage`; backups carry the same key | script | Built | |
| 03 | Encryption at rest | Key rotation policy on the three vault keys; Blob Storage under a customer-managed key | by hand | **Open: not in the template** (Blob uses Microsoft-managed keys; no rotation policy) | |
| 04 | Encryption in use | National and insurance ids are encrypted by the application with per-tenant keys wrapped by `medvya-national-id`; only the app's identity may unwrap (ADR-012, replaces Always Encrypted) | CI (`PostgresHardeningTests`); by hand: the key's role assignments name the clinic app only | Built | |
| 05 | In transit | TLS 1.2 or later on PostgreSQL, Storage and both web apps, HTTPS only, FTP off, `SslMode=VerifyFull`, HSTS | script; by hand: `curl -sI https://<app host>/` shows `strict-transport-security` | Built | |
| 06 | Row access | Forced row-level security on every tenant table plus EF query filters | CI (`RowLevelSecurityTests`, cross-tenant tests) | Built | |
| 07 | Masking | The reporting role reads masked views only and no base table of patients, audit, identity or scheduling | CI (`DatabaseRoleTests`) | Built; no reporting login is mapped in production | |
| 08 | Tamper evidence | Ledger chains with daily signed digests in the `ledger-digests` container, kept 3,650 days, policy locked | script (expects `Locked`); by hand: lock it after the first apply (`infra/bicep/README.md`, irreversible), then set `ledgerDigestPolicyLocked = true` in `prod.bicepparam` | Owner locks it | |
| 09 | Monitoring | pgaudit (write, ddl, role), connection logs and both vaults' audit events to Log Analytics; the 5xx alert mails the owner | script; by hand: a test alert reaches the alert mailbox | Built | |
| 09 | Monitoring | Defender for Cloud plans (databases, Storage with malware scanning, Key Vault); alert on bulk reads and exports | by hand | **Open:** Defender is not switched on by the template; the read-volume alert is #280 | |
| 10 | Backup and recovery | 35-day point-in-time restore and zone-redundant high availability, all in Central India | script | Built | |
| 10 | Backup and recovery | A restore drill on production, recorded in [restore.md](restore.md); a copy outside Central India (South India) or long-term retention | by hand ([postgres-restore-drill.md](postgres-restore-drill.md)) | **Open:** no drill has been run on any environment; `geoRedundantBackup` is off (owner decision in `prod.bicepparam`) | |
| 11 | Application | Parameterised queries only, input validation, rate limits | CI (the `dotnet` job); by hand: more than 20 sign-in starts a minute from one address get 429 | Built. Rate limits are per instance: one instance only | |
| 12 | Secrets | Key Vault with RBAC, soft delete and purge protection; GitHub signs in with OIDC (no stored credential); no secret in the repository | script; CI (the `secrets` job); by hand: the `prod` and `prod-infra` environments hold no client secret | Built | |

Record of the run:

| Date (UTC) | Release tag | Run by | `check-production.sh` result | Open rows accepted by the owner (issue comment link) |
|---|---|---|---|---|
| _pending_ | | | | |

## 2 · One tenant per pilot clinic

A tenant is made through the product, the way every clinic gets one ([dev-synthetic-tenant.md](dev-synthetic-tenant.md) does the same on dev with the synthetic cast). There is no back-door command, and none is to be added: the database is private and tenant rows are written only inside row-level security.

Before the first clinic: counsel has signed the terms and DPA (`tools/check-legal-marker.sh prod` passes; a deploy to prod is refused until then), each clinic's pilot agreement is signed (MDV-P1-043), and a Medvya operator can approve: a console member with the operations or reviewer role ([platform-console-azure.md](platform-console-azure.md)), or a user id in `Operations__OrganisationApprovers__0` on the clinic app ([organisation-approval.md](organisation-approval.md)).

For each pilot clinic, in order:

| # | Who | Does |
|---|---|---|
| 1 | Medvya | Sends the owner the sign-up address `https://<app host>/app/signup` over a channel already used with that clinic. |
| 2 | Clinic owner | Signs up with their own work email. The External ID tenant asks them to enrol a second factor; the app refuses any sign-in that did not use one. |
| 3 | Clinic owner | Completes onboarding (country India), accepts the Terms and the DPA on screen, uploads the organisation documents and submits. |
| 4 | Medvya operator | Opens every document, checks it against the signed pilot agreement and approves with a reason: platform console → Approvals, or the interim API ([organisation-approval.md](organisation-approval.md)). |
| 5 | Clinic owner | Invites doctors and staff, each at the address they sign in with. The starter plan allows 1 doctor and 2 other staff per clinic (`planDoctors`, `planStaff`); a bigger pilot clinic needs the owner to raise both in `prod.bicepparam` first. |
| 6 | Medvya operator | Fills the record below from the organisation's detail page (`GET /v1/operations/organisations/<id>`) and the clinic's own audit log (Settings, read by the owner on a call). |

Proof of each line of the scenario: the tenant exists and is `Approved` (the queue); the owner signed in with MFA (the owner has a session at all: a sign-in without `amr=mfa` is refused); Terms and DPA accepted (audit event `tenant.terms.accept`, and `onboarding.complete.IN`).

| Clinic (as in its pilot agreement) | Organisation id | Approved (UTC), by | Owner's first MFA sign-in (UTC) | `tenant.terms.accept` (UTC, terms version) |
|---|---|---|---|---|
| _pending: one row per signed clinic_ | | | | |

## 3 · R1 features only

What a clinic can reach is decided by Medvya's release stage per feature (`Features.cs`, ADR-014) and then the clinic's own switch.

| Feature | Starts at | For R1 in production | How |
|---|---|---|---|
| `billing.invoices` | Internal | Unreachable | Nothing to do: Internal reaches only organisations in `Features:InternalOrganisations`, which production does not set. Proved by `ProductionReadinessTests` and the `R1` line of `check-production.sh`. Gated endpoints answer 404 (`FeatureFlagTests`, `BillingInvoiceTests`). |
| `clinical.dental` | Internal | Unreachable | The same. |
| `clinical.nurse-intake` | Everyone, clinic switch off | Unreachable | **By hand, before the first clinic is approved:** platform console → Features → India → Nurse intake → Off, with a reason. Until then an owner could switch it on in Settings. |

Record: a console screenshot of the India release list showing the three rows (no clinic data is on it), with the date and operator.

**Not met by flags, and not claimed here.** The doctor's consultation, notes and prescribing (R2) are built and have no release flag: `patients.record`, `clinical.allergies` and `prescribing.signing` are locked on, and those endpoints are guarded by role and capability only. In production today a member with the doctor role reaches them. "Clinical modules are not reachable" therefore needs a decision by the owner before launch: accept R2 screens in the pilot (then the R2 legal and clinical sign-offs in `session-handoff.md` come first), or add a release flag over the Encounters and Prescribing endpoints (a code ticket; `RequireFeature` exists).

## 4 · No synthetic data in production

| Guard | What it does | Proof |
|---|---|---|
| The database job, every deploy beyond dev and test | After migrating it runs `db-migrate no-synthetic`: any staff account of the development sign-in provider (every seeder that makes staff writes them) fails the job, and the app does not ship | `ProductionReadinessTests` (mutation-checked); the job's log line `db-migrate no-synthetic: none found` in Log Analytics (`ContainerAppConsoleLogs_CL`) |
| The seeder | `tools/synthetic-data-generator` refuses any environment but Development, Staging and Test, and cannot reach a private database | existing tests |
| The development sign-in provider | Mapped in Development only; production runs `ASPNETCORE_ENVIRONMENT=Production` | `check-production.sh` row 00 |
| Resource tags | `data: real` on production, `synthetic-only` on dev and test | `check-production.sh` row 00 |
| The operator, after each approval | Reads the organisation list (`GET /v1/operations/organisations?filter=All`): every organisation is a signed pilot clinic and none is named "(synthetic)" | by hand; the automated check cannot see tenant rows through row-level security (`shortcut:` in `DatabaseMigrator.SyntheticAccountsAsync`) |

Never rehearse on production with the synthetic cast: rehearse on test. A Medvya smoke organisation in production, if one is ever needed, is an owner decision recorded on the issue, and it is not "synthetic data": it is named as Medvya's own and rejected or suspended after use.

Record:

| Date (UTC) | Release tag | Database job execution | `no-synthetic` line | Organisation list read by |
|---|---|---|---|---|
| _pending_ | | | | |
