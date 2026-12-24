# infra/bicep: India dev, test and production environments (MDV-P0-006, MDV-P1-039)

`main.bicep` is the cheapest viable environment in Central India; `dev.bicepparam` and `test.bicepparam` hold each environment's values (ids come from GitHub environment variables through `readEnvironmentVariable`). Those two are for synthetic data only. `prod.bicepparam` (MDV-P1-039, not applied yet) is production: zone-redundant General Purpose PostgreSQL, 35-day restore, Premium v3, `ASPNETCORE_ENVIRONMENT=Production`, staff sign-in through an Entra External ID tenant (`oidcAuthority`), and four owner decisions marked in the file. The `shortcut:` comment at the top of `main.bicep` lists what is still missing for production; the owner's steps are in `docs/runbooks/environments.md`. Environments, identities and the release flow: `docs/runbooks/environments.md`. CI compiles and lints every file here on each change (`pr.yml`, job `infra`).

**Apply from CI:** run the `infra` workflow (Actions → infra → Run workflow, from `main`, environment `dev` or `test`). Both jobs run on the `<env>-infra` GitHub environment: approve the what-if (it changes nothing and prints resource ids only), read it, then approve the deployment. One-time setup (the repository is public, so the two personal values are secrets, masked in logs):

1. The infra identity (`AZURE_CLIENT_ID` of `dev-infra`) gets **Owner** on `rg-medvya-dev-in`: the template creates role and policy assignments. The app deploy identity (environment `dev`) needs only Contributor (`docs/runbooks/environments.md`).
2. Federated credential for the new environment: `az ad app federated-credential create --id <AZURE_CLIENT_ID> --parameters '{"name":"github-dev-infra","issuer":"https://token.actions.githubusercontent.com","subject":"repo:ALFRED-LUCIFER/medvya:environment:dev-infra","audiences":["api://AzureADTokenExchange"]}'`
3. GitHub environment `dev-infra` with yourself as required reviewer, the same `AZURE_*` variables as `dev`, and on both environments the variables `AZURE_DB_ADMIN_OBJECT_ID`, `STAFF_SIGNIN_CLIENT_ID`, `AZURE_DEPLOY_PRINCIPAL_ID`, `CONSOLE_SIGNIN_CLIENT_ID`, `CONSOLE_OWNER_OBJECT_ID`. Repository secrets `ALERT_EMAIL` and `AZURE_DB_ADMIN_LOGIN`.

**Never grant by hand what the template grants.** An assignment made by hand has another name than the template's, so the next apply fails with "The role assignment already exists" (this happened on 9 Nov; deployments `medvya-dev-10` and `-11` failed until the hand-made ones were removed). Add it to the template and apply instead.

By hand, with the same parameters, the commands are:

```
az group create -n rg-medvya-dev-in -l centralindia
export DB_ADMIN_OBJECT_ID=<entra object id> DB_ADMIN_LOGIN=<upn> ALERT_EMAIL=<email> OIDC_CLIENT_ID=<app registration client id> DEPLOY_PRINCIPAL_ID=<object id of the deploy service principal> CONSOLE_CLIENT_ID=<console app registration client id> CONSOLE_OWNER_OBJECT_ID=<first console owner's object id>
az deployment group what-if -g rg-medvya-dev-in -p infra/bicep/dev.bicepparam
az deployment group create  -g rg-medvya-dev-in -p infra/bicep/dev.bicepparam
```

- Sign-in is a single-tenant Entra app registration. Its client secret lives only in Key Vault (`oidc-client-secret`); the web app reads it through a Key Vault reference.
- Cost guard: a monthly budget (default 3,500 INR: the B1 plan and the B1ms PostgreSQL server need it; test 2,500) mails alerts at 50/80/100 %. Log Analytics keeps 90 days and is capped per day (dev 1 GB, test 0.5 GB, prod no cap); an alert mails the owner when the cap is reached, because telemetry and the 5xx alert are blind until it resets.
- No secret value belongs in this folder.

## Database (MDV-P0-038)

`postgres.bicep` is one Azure Database for PostgreSQL Flexible Server per country deployment. It replaces the Azure SQL server, database and firewall-rule module (the `restore-me` and `admin-me` SQL firewall rules were manual and already deleted; no firewall rule exists in the template any more).

- **Private only:** the server sits in a delegated subnet of `vnet-...` with a private DNS zone; public network access is off. The web app reaches it through VNet integration, so the App Service plan must be B1 or higher (the default is now B1).
- **Entra-only:** password authentication is off. `dbAdminObjectId` / `dbAdminLogin` is the only administrator; the app's managed identity is mapped to a least-privilege role by that administrator, never made an administrator.
- **Customer-managed key:** key `medvya-postgres-storage` in the vault; a user-assigned identity holds Crypto Service Encryption User on that key only.
- **In country:** the module takes `country` (`IN` or `AE`) and fails the deployment if the region, or the geo-backup pair when `geoRedundantBackup` is on, is outside it. The Azure Policy assignment `allowed-locations-in` already evaluates PostgreSQL servers (it checks the location of every resource).
- **Production defaults** (`env=prod`): zone-redundant HA, General Purpose SKU, 35-day point-in-time restore, geo-redundant backup (needs the paired-region key first: `shortcut:` in `postgres.bicep`). Dev and test: Burstable, no HA, 7 days, no geo backup.
- **Server parameters:** TLS 1.2+, `log_connections`, `log_disconnections`, `log_error_verbosity = terse` (no DETAIL lines, which quote row values), pgaudit (`write, ddl, role`), extensions allow-list `pgcrypto`, `pg_stat_statements`, `pgaudit`, `pg_trgm`. After the first deployment restart the server once so `shared_preload_libraries` takes effect.
- Restore drill: `docs/runbooks/postgres-restore-drill.md`.

## App settings and the deploy job (MDV-P0-042)

The app reads exactly what the template sets: `ConnectionStrings__Medvya` (host, database, the app's name as the user, `SslMode=VerifyFull`, **no password**: the app signs in with an Entra token for its managed identity), `NationalIdProtection__KeyVaultKeyId` (the **versionless** id of key `medvya-national-id`, so a new key version needs no deployment), `Audit__DigestKey` (Key Vault reference to secret `audit-digest-key`), `Storage__BlobEndpoint` (ledger digests with the managed identity) and `Jobs__Enabled`.

The database is private, so a laptop or a GitHub runner cannot reach it. `job-db-<env>-<suffix>` (Container Apps job in `snet-jobs`) does every database step of a deploy. The workflow uploads a self-contained `db-migrate` to container `deploy` and starts the job. The job then runs `roles.sql` and maps the app and migrator logins as `id-dbadmin-*` (a second Entra administrator, used only by this job), and migrates as `id-migrate-*` (a login `IN ROLE medvya_migrator`). The workflow ships the app only after the job succeeds. Its console log is in Log Analytics (`ContainerAppConsoleLogs_CL`). See `docs/03-architecture/database-security.md`.

**Ledger digests:** container `ledger-digests` has version-level immutability with a time-based retention policy (`ledgerDigestRetentionDays`: 7 in dev, 1 in test, 3650 in prod). Nobody can overwrite or delete a digest inside that window. The app holds the custom role "Medvya ledger digest writer" on that container: read and add, no delete. Bicep creates the policy **unlocked**, because locking is an action, not a property. Lock it once per environment, after the first deployment. **Never lock test:** a locked policy keeps its storage account, and so the resource group, undeletable. Locking is **irreversible**: the period can then only grow, and the storage account cannot be deleted while it holds digests under retention.

```
etag=$(az storage container immutability-policy show --account-name <storage> -c ledger-digests --query etag -o tsv)
az storage container immutability-policy lock --account-name <storage> -c ledger-digests --if-match "$etag"
```

**Plan cap (MDV-P1-069):** `Plan__Doctors` and `Plan__Staff` come from the parameters `planDoctors` and `planStaff`: 3 and 5 in dev and test (the pilot audit sets up a clinic with 3 doctors and 5 other staff), 1 and 2 (the starter plan, also the app's default when the settings are absent) in any other environment. The app refuses to start when a value is not a whole number, doctors is under 1 or staff is under 0.

After the lock, every deployment of that environment passes `ledgerDigestPolicyLocked=true`. Azure refuses any write to a locked policy, even an unchanged one, so without it the deployment fails. Dev was locked on 13 Nov 2026, and `dev.bicepparam` passes it.

**First deployment of an environment, once** (values never echoed or committed):

1. `openssl rand -base64 32 | tr -d '\n' > /tmp/k && az keyvault secret set --vault-name <kv> --name audit-digest-key --file /tmp/k -o none && rm /tmp/k`
2. The app's identity needs **Key Vault Secrets User** on the vault for the two Key Vault references (`oidc-client-secret`, `audit-digest-key`). In dev it was granted by hand; it is not in the template because a second assignment with the same role and scope would fail the deployment.
3. Deploy the template, then restart the PostgreSQL server once (`shared_preload_libraries`).
4. Set the `dev` environment variables `AZURE_STORAGE_ACCOUNT` and `AZURE_DB_JOB` (outputs `storageAccount`, `dbJob`) and delete `AZURE_SQL_SERVER`. Then run the `release` workflow.

## Web app (MDV-P0-007)

The API serves the built clinic app from `wwwroot/app` under `/app/` (the public site keeps `/`), so the strict session cookie needs no CORS. The deploy workflow builds `web/clinic` (Vite base `/app/`) and copies `dist` into the publish folder. Settings that point server-made links there: `Web__AppPath=/app/`, `Invitations__LinkBaseUrl`, `PublicSite__Deployments__SignUpUrls__IN`.

## Platform console (MDV-P5-040, ADR-014)

A second web app, `console-medvya-<env>-<suffix>`, runs `Host.Platform` with `web/platform-admin` on the same plan and VNet. Its system identity is the database login `IN ROLE medvya_platform`; the user-assigned identities `id-review-*`, `id-features-*` and `id-formulary-*` are the logins `IN ROLE medvya_review`, `medvya_features` and `medvya_formulary`; the database job maps all four. The template reads Key Vault secret `platform-console-client-secret` (an `existing` resource, so the secret must be in the vault before an apply) and needs the parameters `consoleClientId` and `consoleOwnerObjectId`. All of it is written by `infra/entra/console-app.sh` and the steps in `docs/runbooks/platform-console-azure.md`; do them before the next `infra` run.

## Manual Entra settings (not in Bicep)

Staff sign-in needs the first two, or the app refuses every sign-in with "the provider did not report multi-factor authentication" (MDV-P0-011):

1. **MFA enforced for the user.** Free tier: Security defaults off, then Per-user MFA = Enforced (Conditional Access needs a paid licence). Production moves staff sign-in to an Entra External ID tenant.
2. **`amr` optional claim on the app registration** (Token configuration → Add optional claim → ID → `amr`). v2.0 ID tokens omit it otherwise. CLI: `az ad app update --id <client id> --optional-claims '{"idToken":[{"name":"amr","essential":false,"additionalProperties":[]}]}'`.

3. **Sign-out redirect URI on the app registration** (#912). Authentication → Web → Redirect URIs: add `https://<web app host>/signout-callback-oidc` next to `https://<web app host>/signin-oidc`. Sign-out sends it as `post_logout_redirect_uri`; without it Entra still signs the browser out but stays on its own "You signed out" page instead of returning to Medvya. CLI (the list is replaced, so pass every URI): `az ad app update --id <client id> --web-redirect-uris https://<host>/signin-oidc https://<host>/signout-callback-oidc`.

4. **Invite each person at the address they sign in with.** An invitation (clinic staff, platform console team) is accepted only by the account whose sign-in name or email is the invited address. Entra always sends the sign-in name (`preferred_username`), and both sign-ins (staff and console) request the `email` scope, so Entra also sends the account's mailbox address (`email`) when the directory has one. Set the user's **Email** (mail) in Entra when they are invited at a mailbox address that differs from their sign-in name; nothing to add in Token configuration. If user consent is turned off in the directory, grant admin consent for Microsoft Graph `email` (API permissions) on both app registrations.

Branding of the hosted sign-in pages (email code, MFA set-up, recovery) is set by `infra/entra/branding.sh` (MDV-P1-060): logos, background, colour and text from `infra/entra/branding/`, per country (one country per tenant: the default branding is tenant-wide). A tenant administrator (Organizational Branding Administrator) runs it; it is idempotent and holds no secret. It needs `az` and `jq`.

```
infra/entra/branding.sh <tenant-id> <IN|AE> https://<app host> --print     # show the requests, change nothing
az login --tenant <tenant-id> --allow-no-subscriptions
infra/entra/branding.sh <tenant-id> <IN|AE> https://<app host>
```

Then open a sign-in page in English and in Hindi or Arabic and check the logo, background and both footer links.

## Email (MDV-P1-032)

Invitations (add doctor, add staff, onboarding) need a working sender; the app refuses to send without one. Two providers, chosen by the `emailProvider` parameter (see `docs/03-architecture/email-providers.md`):

- **`Acs` (default): Azure Communication Services Email.** Created by this template (Azure-managed sender domain, data location `emailDataLocation`, default India). The app sends with its managed identity: no key or password. Register the provider once: `az provider register -n Microsoft.Communication`.
- **`Smtp`: SendGrid's relay.** Verify a sender in SendGrid (a domain you own is best), create an API key with only "Mail Send", store it without echoing: `az keyvault secret set --vault-name <kv> --name sendgrid-api-key --value "<key>"`, then deploy with `emailProvider=Smtp emailFrom=<verified sender>`.

## Patient documents (MDV-P2-006)

The template creates the private `clinical-documents` and `documents-quarantine` containers and gives the app identity Blob Data Contributor on them and Storage Blob Delegator on the account (viewer links are five-minute user-delegation SAS). **Malware scanning is not in the template:** turn on Microsoft Defender for Storage with on-upload malware scanning for the storage account (`az security atp storage update` or the portal; an owner decision, it costs money). The app reads Defender's result from the blob index tag "Malware Scanning scan result". Until the plan is on, every upload stays "Scanning" and nothing can be opened: that is the safe failure. The first run in this environment must also confirm that the user-delegation link works (it cannot be exercised against local Azurite).
