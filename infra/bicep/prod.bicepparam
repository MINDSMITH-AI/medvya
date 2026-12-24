// India production (rg-medvya-prod-in), MDV-P1-039: the first environment that holds real patient data. Applied by
// .github/workflows/infra.yml from the GitHub environment prod-infra; no value here is a secret or a real identifier.
// Owner steps before the first apply, in order: docs/runbooks/environments.md ("Owner-only steps for production").
// From env = 'prod' main.bicep already gives: zone-redundant General Purpose PostgreSQL (Standard_D2ds_v5), 35-day point-in-time
// restore, ledger digests kept 3,650 days, no Log Analytics daily cap, the starter plan (1 doctor, 2 staff) and no
// Features__InternalOrganisations (so features at the Internal stage reach no clinic).
using 'main.bicep'

param env = 'prod'
param dbAdminObjectId = readEnvironmentVariable('DB_ADMIN_OBJECT_ID')
param dbAdminLogin = readEnvironmentVariable('DB_ADMIN_LOGIN')
param alertEmail = readEnvironmentVariable('ALERT_EMAIL')
param oidcClientId = readEnvironmentVariable('OIDC_CLIENT_ID')
// Staff sign in through the production Entra External ID tenant, not the subscription's own (variable STAFF_SIGNIN_AUTHORITY).
param oidcAuthority = readEnvironmentVariable('OIDC_AUTHORITY')
param deployPrincipalId = readEnvironmentVariable('DEPLOY_PRINCIPAL_ID')
param consoleClientId = readEnvironmentVariable('CONSOLE_CLIENT_ID')
param consoleOwnerObjectId = readEnvironmentVariable('CONSOLE_OWNER_OBJECT_ID')
// A group, so production has no single-person database administrator (use by a person is just-in-time, layer 02 of the checklist).
param dbAdminType = 'Group'
param aspnetEnvironment = 'Production'
// OWNER DECISION: Premium v3, the smallest size (1 vCPU, 4 GB; B1 has 1.75 GB). One instance: never scale out (shortcut on the plan).
param appServiceSku = 'P0v3'
// OWNER DECISION, before the first apply (it cannot be changed on an existing server): no backup copy in South India. With the
// customer-managed key the template cannot create one yet (shortcut in postgres.bicep), so true would fail the deployment.
// Recovery is zone-redundant HA plus point-in-time restore, both inside Central India.
param geoRedundantBackup = false
// OWNER DECISION: INR a month, an estimate from list prices (zone-redundant D2ds_v5 is most of it). Alerts only; nothing stops at it.
param budgetAmount = 40000
// Unlocked until the owner locks the policy after the first apply (infra/bicep/README.md, irreversible); then set true here.
param ledgerDigestPolicyLocked = false
