#!/usr/bin/env bash
# MDV-P1-060: Entra External ID company branding for the hosted email-code, MFA set-up and recovery pages (the parts of the 6 Nov
# sign-in design Medvya does not render). Logos, background, colour, split layout, sign-in text and privacy/terms links per
# country, from files in this repo (Microsoft Graph v1.0 organizationalBranding); no secret anywhere. One country per tenant: the
# default branding is tenant-wide, so the other country's run would replace it. Idempotent: every run sets the same values (PATCH/PUT), and creates a localization only if missing.
#
#   az login --tenant <tenant-id> --allow-no-subscriptions     # an Organizational Branding Administrator of that tenant
#   infra/entra/branding.sh <tenant-id> <IN|AE> <site-url> [--print]
#
# --print shows the request bodies and changes nothing. Run by a person, never by CI; record each run in
# docs/05-delivery/session-handoff.md. Entra's layout choice is limited to its templates: the two-panel one is the closest to the design.
set -euo pipefail

usage() { echo "usage: $0 <tenant-id> <IN|AE> <https site url> [--print]" >&2; exit 2; }
[ $# -ge 3 ] && [ $# -le 4 ] || usage
tenant=$1 country=$2 site=${3%/} print=${4:-}
[[ $tenant =~ ^[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}$ ]] || usage
[[ $country == IN || $country == AE ]] || usage
[[ $site =~ ^https://[A-Za-z0-9.-]+(:[0-9]+)?(/[A-Za-z0-9._/-]*)?$ ]] || usage
[[ -z $print || $print == --print ]] || usage

dir=$(cd "$(dirname "$0")/branding" && pwd)
repo=$(cd "$dir/../../.." && pwd)
graph="https://graph.microsoft.com/v1.0/organization/$tenant/branding"

colour=$(jq -er '.color["brand-950"]' "$repo/packages/tokens/src/tokens.json")
# shortcut: privacy and terms both open the trust centre until the legal pages exist (P1-044); then point each at its own page.
[ $((${#site} + 6)) -le 128 ] || { echo "$site/trust is over Graph's 128 characters for a footer link" >&2; exit 2; }
# The links live in the page footer, so turn it on and unhide them; verticalSplit is the design's brand panel beside the form.
links=$(jq -n --arg u "$site/trust" '{customPrivacyAndCookiesUrl: $u, customTermsOfUseUrl: $u,
  loginPageLayoutConfiguration: {layoutTemplateType: "verticalSplit", isHeaderShown: false, isFooterShown: true},
  loginPageTextVisibilitySettings: {hidePrivacyAndCookies: false, hideTermsOfUse: false}}')
default=$(jq -e --arg c "$colour" --argjson l "$links" '.default + {backgroundColor: $c} + $l' "$dir/$country.json")
locales=$(jq -er '.localizations | keys[]' "$dir/$country.json")
# Only String properties are documented as inherited from the default, so every localization gets its own copy of the images.
images="bannerLogo:banner-logo.png squareLogo:square-logo.png backgroundImage:background.png"
localized() { jq -e --argjson links "$links" --arg c "$colour" --arg id "$1" '.localizations[$id] + {backgroundColor: $c} + $links' "$dir/$country.json"; }

if [[ $print == --print ]]; then
  echo "PATCH $graph (default)"; echo "$default"
  for l in $locales; do echo "PATCH or POST $graph/localizations/$l"; localized "$l"; done
  for l in 0 $locales; do
    for image in $images; do echo "PUT $graph/localizations/$l/${image%%:*} < ${image#*:}"; done
  done
  exit 0
fi

# Never brand a tenant other than the one named: the az sign-in must be in it.
[ "$(az account show --query tenantId -o tsv)" = "$tenant" ] || { echo "az is signed in to another tenant: az login --tenant $tenant --allow-no-subscriptions" >&2; exit 1; }

# Localizations first: creating one also creates the default branding when the tenant has none yet (Graph behaviour).
for l in $locales; do
  body=$(localized "$l")
  if az rest --method get --url "$graph/localizations/$l" -o none 2>/dev/null; then
    az rest --method patch --url "$graph/localizations/$l" --headers "Content-Type=application/json" --body "$body" -o none
  else
    az rest --method post --url "$graph/localizations" --headers "Content-Type=application/json" --body "$(jq --arg id "$l" '. + {id: $id}' <<<"$body")" -o none
  fi
  echo "branding $l: set"
done

az rest --method patch --url "$graph" --headers "Content-Type=application/json" "Accept-Language=0" --body "$default" -o none
echo "branding default: set"

# Images are binary, which az rest does not send intact; curl gets a short-lived token on stdin, never on the command line.
token=$(az account get-access-token --resource-type ms-graph --query accessToken -o tsv)
for l in 0 $locales; do
  for image in $images; do
    printf 'Authorization: Bearer %s\n' "$token" | curl -fsS -X PUT -H @- -H "Content-Type: image/png" \
      --data-binary "@$dir/${image#*:}" "$graph/localizations/$l/${image%%:*}" -o /dev/null
    echo "branding $l ${image%%:*}: set"
  done
done
