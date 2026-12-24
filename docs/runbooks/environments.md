# Environments and the release pipeline

How a release reaches Azure, which GitHub environments and Azure identities that takes, and what the owner sets up by hand. Synthetic data only in dev and test (AGENTS.md 1.1); production holds real data and no synthetic data ([production-launch.md](production-launch.md)).

## The flow: build once, promote the same build

| Environment | Resource group | Gets a release | GitHub environment | Infra (Bicep) |
|---|---|---|---|---|
| test | `rg-medvya-test-in` (to create) | first, automatically | `test` | `test-infra` |
| dev | `rg-medvya-dev-in` | after test, once a reviewer approves | `dev` | `dev-infra` |
| prod | `rg-medvya-prod-in` (to create) | after dev, from a tag only, once its reviewers approve and the terms are signed | `prod` | `prod-infra` |

1. Tag a commit on `main` (`git tag v0.0.N <sha> && git push origin v0.0.N`), or run **release** by hand from `main` (`gh workflow run release.yml --ref main`).
2. `release.yml` job **build** (no Azure identity) refuses a commit that is not on `main` or whose `pr` run is not green (it waits up to 25 minutes for a run still going, #1249). It then builds the clinic app, the console and the database migrator once and uploads them as one artifact (`release`, kept 30 days).
3. **deploy-test** runs `deploy-env.yml` with environment `test`. While `test` has no `AZURE_WEBAPP_NAME` variable it skips, green, and dev follows straight away. That is how the pipeline works today, with only dev provisioned.
4. **deploy-dev** waits for test, then for the `dev` reviewer, then deploys the same artifact.
5. Each deploy wakes a stopped database and stopped web apps, uploads the migrator, runs the database job inside the VNet, deploys the clinic app and smoke-tests it, then the console (when `AZURE_CONSOLE_WEBAPP_NAME` is set).

6. **deploy-prod** (MDV-P1-039) runs only for a tag (a manual run from `main` stops at dev), after dev, and waits for the `prod` reviewers. It deploys the same artifact. Like test, it skips, green, while `prod` has no `AZURE_WEBAPP_NAME`: that is how the pipeline runs today, with production not provisioned. Three gates stand before it and none is new: `build` refused a commit that is not on `main` or whose `pr` run is not green; `deploy-env.yml` runs `tools/check-legal-marker.sh prod`, which fails while the terms are a draft (MDV-P1-044), so **no production deploy can succeed before counsel signs**; and the database job refuses to finish if it finds seeded synthetic accounts (`db-migrate no-synthetic`).

**Production is wired but not provisioned, and nothing of it has been run:** no subscription, resource group, identity or GitHub environment exists yet. The owner's steps are below.

**No staging slot.** A slot is a second site with its own managed identity; the template names the database login and every role assignment after the one site, and a slot's Hangfire jobs would send each reminder twice. The same build has already run on test and dev, and a production deploy restarts the app (about 2 minutes of 502): deploy outside clinic hours. Roll back by tagging the last good commit as a new version. Migrations are forward-only, so a release that changed the schema is rolled forward, not back.

**Why the split.** The build runs `pnpm install` (allow-listed install scripts) and `dotnet publish` (NuGet MSBuild targets): third-party code. It used to run in the same job as the Azure token, whose identity was Owner on the dev resource group. Now no job that runs third-party build code can get an Azure token, and the job that can only downloads an artifact and runs `az`.

## GitHub environments (Settings → Environments)

| Environment | Deployment branches and tags | Required reviewer | Variables |
|---|---|---|---|
| `test` | tags `v*` and branch `main` (manual releases, and `test-power.yml` runs from `main`) | none | the deploy set below |
| `dev` | tags `v*` and branch `main` | the owner | the deploy set below |
| `test-infra`, `dev-infra` | branch `main` only | the owner | the infra set below |
| `prod` | tags `v*` only, no branch | the owner, and a second person when there is one (then switch on "Prevent self-review") | the deploy set below |
| `prod-infra` | branch `main` only | the same | the infra set below, plus `STAFF_SIGNIN_AUTHORITY` |

- **Deploy set:** `AZURE_CLIENT_ID` (that environment's deploy identity), `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `AZURE_RESOURCE_GROUP`, `AZURE_WEBAPP_NAME`, `AZURE_STORAGE_ACCOUNT`, `AZURE_DB_JOB`, `AZURE_CONSOLE_WEBAPP_NAME` (the last four are outputs of the Bicep deployment: `appName`, `storageAccount`, `dbJob`, `consoleName`).
- **Infra set:** `AZURE_CLIENT_ID` (that environment's infra identity), `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `AZURE_RESOURCE_GROUP`, `AZURE_DB_ADMIN_OBJECT_ID`, `STAFF_SIGNIN_CLIENT_ID`, `AZURE_DEPLOY_PRINCIPAL_ID` (object id of that environment's **deploy** identity, which the template lets upload the migrator), `CONSOLE_SIGNIN_CLIENT_ID`, `CONSOLE_OWNER_OBJECT_ID`. `prod-infra` also has `STAFF_SIGNIN_AUTHORITY` (the External ID tenant's authority; `infra.yml` passes it as `OIDC_AUTHORITY`). Secrets `ALERT_EMAIL` and `AZURE_DB_ADMIN_LOGIN` (repository secrets, or per environment if test uses another administrator; **`prod-infra` sets its own two environment secrets**, which win over the repository's). The repository is public, so its logs are: these two stay secrets, and the what-if prints resource ids only.
- GitHub creates an environment the first time a workflow names it, with no rules. `release.yml` and `test-power.yml` name `test`, and `release.yml` names `prod` on every tag, so set their rules before giving them any variable. An empty `prod` with no rules deploys nothing (no variable, and no Azure identity trusts it), but create it with its rules first (production step 4).

## Two Azure identities per environment

| Identity | Role | Federated credential subject | Used by |
|---|---|---|---|
| deploy (`Medvya CI deploy (<env>)`) | **Contributor** on `rg-medvya-<env>-in` | `repo:ALFRED-LUCIFER/medvya:environment:<env>` | `deploy-env.yml`, `test-power.yml` |
| infra (`Medvya CI infra (<env>)`) | **Owner** on `rg-medvya-<env>-in` (the template creates role and policy assignments) | `repo:ALFRED-LUCIFER/medvya:environment:<env>-infra` | `infra.yml` |

The deploy identity also gets Storage Blob Data Contributor on the `deploy` container from the template (`deployPrincipalId`), which Contributor alone does not give.

**Dev today** has one identity for both (`AZURE_CLIENT_ID` is the same on `dev` and `dev-infra`, Owner on the group). Everything keeps working with that. To split it: create the deploy app registration below, set its client id as `AZURE_CLIENT_ID` on `dev` and its object id as `AZURE_DEPLOY_PRINCIPAL_ID` on `dev-infra`, run **infra** for dev (it grants the new identity the `deploy` container), and only then remove the old identity's `environment:dev` federated credential.

## Owner-only steps for test (Azure and GitHub, in order)

1. `az group create -n rg-medvya-test-in -l centralindia --tags app=medvya env=test data=synthetic-only`
2. Two app registrations with a service principal each, with federated credentials (issuer `https://token.actions.githubusercontent.com`, audience `api://AzureADTokenExchange`): deploy, subject `…:environment:test`; infra, subject `…:environment:test-infra`. Role assignments: deploy **Contributor**, infra **Owner**, both on `rg-medvya-test-in` only.
3. GitHub environments `test` and `test-infra` with the rules and variables above (leave `AZURE_WEBAPP_NAME` unset on `test` until step 7).
4. Test staff sign-in: a single-tenant Entra app registration for `https://app-medvya-test-<suffix>.azurewebsites.net/signin-oidc` and `/signout-callback-oidc`, the `amr` optional claim, and MFA for test users (`infra/bicep/README.md`, "Manual Entra settings"). Its client id is `STAFF_SIGNIN_CLIENT_ID` on `test-infra`. The console: `infra/entra/console-app.sh` for the test console host (`docs/runbooks/platform-console-azure.md`).
5. Key Vault secrets the template reads before the first apply: `platform-console-client-secret` (step 4 writes it). The vault is created by the first apply, so run **infra** for test once, let it fail at the console secret if needed, write the secret, and run it again. Then `audit-digest-key` and `oidc-client-secret`, never echoed (`infra/bicep/README.md`, "First deployment").
6. Grant the app's identity **Key Vault Secrets User** on the vault (for its two Key Vault references). It is not in the template on purpose; see the traps below. Restart the PostgreSQL server once (`shared_preload_libraries`).
7. Set `AZURE_WEBAPP_NAME`, `AZURE_STORAGE_ACCOUNT`, `AZURE_DB_JOB`, `AZURE_CONSOLE_WEBAPP_NAME` on `test` from the deployment outputs. The next release deploys test first.

## Owner-only steps for production (Azure, Entra and GitHub, in order)

Nothing below has been run. Values that only the owner has (ids, names, addresses) go into GitHub environment variables and secrets, never into the repository. `<suffix>` is known after step 8.

1. **Before any Azure step:** read the four owner decisions in `infra/bicep/prod.bicepparam` (App Service size, no backup copy in South India, the budget, the plan size) and the **Open** rows of [production-launch.md](production-launch.md) section 1 (private endpoints and Front Door, Blob key and key rotation, Defender, the restore drill). Change or accept each in writing on the issue. Outside Azure, the launch also waits for counsel (MDV-P1-044), the pilot agreements (MDV-P1-043) and the external security review (MDV-P1-038).
2. **Subscription, providers and quota:** the production subscription ([azure-env-prod.md](../03-architecture/azure-env-prod.md)). Register `Microsoft.Communication`, `Microsoft.App`, `Microsoft.DBforPostgreSQL`, `Microsoft.Web`, `Microsoft.KeyVault`, `Microsoft.Storage`, `Microsoft.OperationalInsights` and `Microsoft.Insights`. In Central India check quota and availability for: one Premium v3 App Service instance (P0v3), PostgreSQL Flexible Server General Purpose `Standard_D2ds_v5` with **zone-redundant** high availability (two zones), and a Container Apps environment. A new subscription often has none of these: ask for them first, it can take days.
3. `az group create -n rg-medvya-prod-in -l centralindia --tags app=medvya env=prod data=real`
4. **GitHub environments first, with their rules, before any variable:** `prod` (deployment tags `v*` only, required reviewers) and `prod-infra` (branch `main` only, required reviewers), as in the table above.
5. **Two app registrations** with a service principal each and federated credentials (issuer `https://token.actions.githubusercontent.com`, audience `api://AzureADTokenExchange`): deploy, subject `…:environment:prod`, **Contributor**; infra, subject `…:environment:prod-infra`, **Owner**; both on `rg-medvya-prod-in` only. No client secret on either.
6. **Database administrators:** an Entra security group with no standing members. Its object id is `AZURE_DB_ADMIN_OBJECT_ID`, its name the secret `AZURE_DB_ADMIN_LOGIN` (`prod.bicepparam` sets `dbAdminType = 'Group'`).
7. **Production Entra External ID tenant** for staff sign-in (dev and test use the workforce tenant): create it with its data in the region Microsoft offers for India; a sign-up and sign-in user flow by work email; **MFA required for every user**; an app registration "Medvya Clinic (prod, India)" with the `amr` optional claim and the `email` permission (`infra/bicep/README.md`, "Manual Entra settings"). Its client id is `STAFF_SIGNIN_CLIENT_ID`; `STAFF_SIGNIN_AUTHORITY` is `https://<tenant name>.ciamlogin.com/<tenant id>/v2.0`. Create a client secret now, keep it in your password manager until step 9. The console signs in with the company tenant; its registration is made in step 9, so for the first run `CONSOLE_SIGNIN_CLIENT_ID` is the placeholder `00000000-0000-0000-0000-000000000000`. `CONSOLE_OWNER_OBJECT_ID` is the first owner's object id.
8. **Variables and secrets on `prod-infra`:** the infra set above with `STAFF_SIGNIN_AUTHORITY`, and the environment secrets `ALERT_EMAIL` (a monitored production mailbox) and `AZURE_DB_ADMIN_LOGIN`. Then run **infra** for `prod` from `main`: approve the what-if, read it (resource ids only), approve the deployment. The first run stops at the console secret, as on test: the vault now exists and its name gives `<suffix>`.
9. **Key Vault secrets, never echoed:** `infra/entra/console-app.sh <company tenant id> console-medvya-prod-<suffix>.azurewebsites.net kv-medvya-prod-<suffix>` writes `platform-console-client-secret` ([platform-console-azure.md](platform-console-azure.md)); then `audit-digest-key` and `oidc-client-secret` (the secret of step 7) as in `infra/bicep/README.md`, "First deployment". Replace the placeholder `CONSOLE_SIGNIN_CLIENT_ID` on `prod-infra` with the id the script printed, and run **infra** for `prod` again.
10. **After the apply:** grant the clinic app's identity **Key Vault Secrets User** on `kv-medvya-prod-<suffix>` (by hand, as on dev and test; see the traps); restart the PostgreSQL server once (`shared_preload_libraries`); add the redirect URIs `https://app-medvya-prod-<suffix>.azurewebsites.net/signin-oidc` and `/signout-callback-oidc` to the app registration of step 7; run `infra/entra/branding.sh` against the External ID tenant.
11. **Lock the ledger digest policy** (`infra/bicep/README.md`, irreversible: 3,650 days), then a PR that sets `ledgerDigestPolicyLocked = true` in `prod.bicepparam`. Until it merges, an **infra** run for prod fails on the locked policy.
12. **Close or accept the Open checklist rows** that are Azure settings: Defender for Cloud plans (with malware scanning on the storage account, or every uploaded document stays "Scanning"), and the edge.
13. **Deploy variables on `prod`:** the deploy set, with `AZURE_WEBAPP_NAME`, `AZURE_STORAGE_ACCOUNT`, `AZURE_DB_JOB` and `AZURE_CONSOLE_WEBAPP_NAME` from the deployment outputs. From this moment a tag reaches production once dev is done and the reviewers approve, and it fails at "Draft terms" until counsel has signed.
14. **First release:** tag a commit on `main`, approve dev, then prod. Then [production-launch.md](production-launch.md): the checklist with `tools/check-production.sh`, nurse intake Off in the console, one tenant per signed clinic, and the no-synthetic record.
15. **Sign-up address and DNS.** The template points `PublicSite__Deployments__SignUpUrls__IN` and the invitation links at `https://app-medvya-prod-<suffix>.azurewebsites.net` (MDV-P1-002). A custom domain is not in the template (hostname binding, certificate and the settings that carry the host). Decide it **before** the console's first security key is registered and before any clinic gets the sign-up address: the console's WebAuthn id is its host name, so a later change of host makes every registered key useless, and sent invitation links stop working.

## Cost of test (Central India, list prices, about US$24 to 33 a month)

| Item | Monthly |
|---|---|
| App Service plan B1 (one instance, both web apps; bills even when the apps are stopped) | about $13 |
| PostgreSQL Flexible B1ms, stopped 20:00 to 08:00 IST on weekdays and all weekend by `test-power.yml` (about 60 of 168 hours on) | about $4 to 5 (about $12.50 if never stopped) |
| PostgreSQL storage 32 GB, plus 7-day backups | about $4 |
| Log Analytics (0.5 GB a day cap; first 5 GB a month free), Key Vaults, Storage, Container Apps job (per run), Communication Services | about $3 to 10 |
| Budget alert | 2,500 INR (`test.bicepparam`) |

Nights and weekends the database is stopped: a release then wakes it (deploy step "Start PostgreSQL and the web apps if stopped"). To use test outside hours, run **test-power** with `start`. Azure starts a server that has been stopped for 7 days on its own.

## Traps

- **Keep `rg-medvya-test-in` for good.** Key Vaults have purge protection and the names are deterministic (`kv-medvya-test-<suffix>`, from the group id). Delete the group and recreate it, and the next apply fails on a name still held by the soft-deleted vault for 90 days. Stop it instead (`test-power.yml`).
- **Never lock the ledger digest policy in test** (`ledgerDigestPolicyLocked=false`, 1-day retention): a locked policy makes the storage account undeletable.
- **Never grant by hand what the template grants.** A role assignment made by hand has another name than the template's, so the next apply fails with "The role assignment already exists" (9 Nov in dev). The one exception is the app's Key Vault Secrets User on the vault: dev has it by hand, so putting it in the template would fail dev's next apply. Template it only after removing dev's hand-made assignment.
- **Geo-redundant backup can only be chosen when a server is created.** Dev and test have none, and `prod.bicepparam` turns it off: with the customer-managed key it needs a key and an identity in the paired region, which the template does not make yet (`shortcut:` in `postgres.bicep`), so on it would fail the deployment. Turning it on later means restoring to a new server with it set and repointing the app, so decide before the first production apply.
- **One instance only.** SignalR has no backplane and rate limits are in memory (`shortcut:` on the App Service plan). Never scale out the plan.
- **Private endpoints for Key Vault and Storage, Defender plans and the Front Door edge** are not in the template. For dev and test that is a cost choice (synthetic data). For production they are Open rows of the checklist ([production-launch.md](production-launch.md)): built or accepted in writing before the first real record.
- **The first day of the budget** is fixed in the template (`budgetStart`). If Azure refuses a start date in a past month when production's budget is first created, set `budgetStart` in `prod.bicepparam` to the first day of that month.
- Storage refuses account keys (`allowSharedKeyAccess: false`): use `--auth-mode login` with `az storage`, and grant yourself a data role on a container to browse it.
