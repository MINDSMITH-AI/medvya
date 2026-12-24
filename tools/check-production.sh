#!/usr/bin/env bash
# MDV-P1-039: the part of the 12-layer production checklist that Azure can answer (docs/runbooks/production-launch.md).
# Usage: az login, then tools/check-production.sh rg-medvya-prod-in > evidence.txt
# Read-only (needs Reader on the resource group): it prints one PASS or FAIL line per setting and exits 1 on any FAIL.
# Names and settings only; it reads no secret value and no data. The rows marked "by hand" in the runbook are not covered here.
set -euo pipefail
rg="${1:?resource group, for example rg-medvya-prod-in}"
fail=0

is() { # is <layer> <what> <expected> <actual>
  if [ "$3" = "$4" ]; then echo "PASS  $1  $2 = $4"; else echo "FAIL  $1  $2 = '$4', expected '$3'"; fail=1; fi
}
id() { az resource list -g "$rg" --resource-type "$1" --query "[?starts_with(name, '$2')] | [0].id" -o tsv; } # id <type> <name prefix>
get() { az resource show --ids "$1" --api-version "$2" --query "$3" -o tsv; } # get <resource id> <api version> <query>

pg=$(id Microsoft.DBforPostgreSQL/flexibleServers psql-); pgv=2024-08-01
app=$(id Microsoft.Web/sites app-); console=$(id Microsoft.Web/sites console-); webv=2023-12-01
vault=$(id Microsoft.KeyVault/vaults kv-); payments=$(id Microsoft.KeyVault/vaults kvp-); kvv=2023-07-01
st=$(id Microsoft.Storage/storageAccounts st); stv=2023-05-01
for r in "$pg" "$app" "$console" "$vault" "$payments" "$st"; do [ -n "$r" ] || { echo "FAIL  a resource of infra/bicep/main.bicep is missing in $rg"; exit 1; }; done

is 00 "tag data (not synthetic-only)" real "$(get "$pg" $pgv tags.data)"
is 00 "clinic app ASPNETCORE_ENVIRONMENT" Production "$(az webapp config appsettings list -g "$rg" -n "${app##*/}" --query "[?name=='ASPNETCORE_ENVIRONMENT'].value | [0]" -o tsv)"

is 01 "PostgreSQL public network access" Disabled "$(get "$pg" $pgv properties.network.publicNetworkAccess)"
is 02 "PostgreSQL password sign-in" Disabled "$(get "$pg" $pgv properties.authConfig.passwordAuth)"
is 02 "PostgreSQL Entra sign-in" Enabled "$(get "$pg" $pgv properties.authConfig.activeDirectoryAuth)"
is 02 "Storage account keys allowed" false "$(get "$st" $stv properties.allowSharedKeyAccess)"
is 03 "PostgreSQL storage key" AzureKeyVault "$(get "$pg" $pgv properties.dataEncryption.type)"
is 05 "PostgreSQL require_secure_transport" on "$(get "$pg/configurations/require_secure_transport" $pgv properties.value)"
is 05 "PostgreSQL ssl_min_protocol_version" TLSv1.2 "$(get "$pg/configurations/ssl_min_protocol_version" $pgv properties.value)"
is 05 "Storage minimum TLS" TLS1_2 "$(get "$st" $stv properties.minimumTlsVersion)"
is 05 "Storage public blob access" false "$(get "$st" $stv properties.allowBlobPublicAccess)"
for site in "$app" "$console"; do
  is 05 "${site##*/} HTTPS only" true "$(get "$site" $webv properties.httpsOnly)"
  is 05 "${site##*/} minimum TLS" 1.2 "$(get "$site/config/web" $webv properties.minTlsVersion)"
  is 05 "${site##*/} FTP" Disabled "$(get "$site/config/web" $webv properties.ftpsState)"
done
is 08 "ledger-digests immutability policy" Locked "$(get "$st/blobServices/default/containers/ledger-digests/immutabilityPolicies/default" $stv properties.state)"
is 09 "pgaudit classes" "write, ddl, role" "$(get "$pg/configurations/pgaudit.log" $pgv properties.value)"
for r in "$pg" "$vault" "$payments"; do
  is 09 "${r##*/} diagnostic settings to Log Analytics" 1 "$(az monitor diagnostic-settings list --resource "$r" --query "length(@)" -o tsv)"
done
# The 5xx alert; production has no Log Analytics daily cap, so the cap alert does not exist there.
is 09 "alert rules" 1 "$(az resource list -g "$rg" --resource-type Microsoft.Insights/scheduledQueryRules --query "length(@)" -o tsv)"
is 10 "point-in-time restore days" 35 "$(get "$pg" $pgv properties.backup.backupRetentionDays)"
is 10 "PostgreSQL high availability" ZoneRedundant "$(get "$pg" $pgv properties.highAvailability.mode)"
for v in "$vault" "$payments"; do
  is 12 "${v##*/} purge protection" true "$(get "$v" $kvv properties.enablePurgeProtection)"
  is 12 "${v##*/} RBAC authorisation" true "$(get "$v" $kvv properties.enableRbacAuthorization)"
done
# R1 only (scenario 3): no Medvya test organisation is configured, so a feature at the Internal stage reaches no clinic.
is R1 "Features__InternalOrganisations settings on the clinic app" 0 "$(az webapp config appsettings list -g "$rg" -n "${app##*/}" --query "length([?starts_with(name, 'Features__InternalOrganisations')])" -o tsv)"

[ "$fail" = 0 ] || { echo "At least one row failed."; exit 1; }
echo "All automated rows pass. Fill the by-hand rows of docs/runbooks/production-launch.md."
