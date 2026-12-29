#!/usr/bin/env bash
# Sets up JuryVote's Keycloak realm and its single client via the Keycloak Admin REST API —
# no kcadm.sh required (it is only a wrapper around these same endpoints). Shaped like the
# Prowo project's client script: one public client, one admin client role, users assigned
# at the end. Idempotent: realm, client, role and mapper that already exist are left
# untouched.
#
# The one client "juryvote" is public (PKCE S256) and serves every caller:
#   - the browser admin UI (authorization code + PKCE, redirect URI = the UI's origin)
#   - MCP agents (PKCE, loopback redirect)
#   - CI/unattended scripts (password grant — works without a secret on a public client)
# The admin role is a client role (juryvote-admin) plus a wiki.js-style protocol mapper
# putting the client roles into a top-level "roles" claim. The API accepts it twice over:
# keycloakRoles() reads resource_access.<Keycloak:ClientId>.roles (which Keycloak emits by
# default) and, via RoleClaimType="roles", the top-level claim the mapper writes. Either
# path alone suffices.
#
# Usage:
#   dev/keycloak/setup-clients-rest.sh                 # dev Keycloak on :8080, admin/admin
#   KC_URL=https://sso.example.com KC_ADMIN_PASSWORD=... dev/keycloak/setup-clients-rest.sh
#
# Environment (all optional):
#   KC_URL                        Keycloak base URL (default http://localhost:8080)
#   REALM                         realm name (default juryvote)
#   KC_ADMIN_USER/PASSWORD         master-realm admin for the login (default admin/admin)
#   REDIRECT_URIS                 space-separated redirect URIs of the client
set -euo pipefail

KC_URL=${KC_URL:-http://localhost:8080}
REALM=${REALM:-juryvote}
KC_ADMIN_USER=${KC_ADMIN_USER:-admin}
KC_ADMIN_PASSWORD=${KC_ADMIN_PASSWORD:-admin}
REDIRECT_URIS=${REDIRECT_URIS:-"http://localhost:5173/* http://192.168.* http://127.0.0.1:19876/callback http://localhost:19876/callback"}

command -v jq >/dev/null 2>&1 || { echo "jq is required (apt install jq / dnf install jq)" >&2; exit 1; }

# Space-separated list -> JSON array of strings.
uris() { printf '%s\n' "$1" | tr ' ' '\n' | sed '/^$/d' | jq -R . | jq -cs .; }

status=0
resp=
# req METHOD PATH [JSON-BODY]: performs the call, sets $status (HTTP code) and $resp (body).
req() {
    local method=$1 path=$2 body=${3-} out
    if [ -n "$body" ]; then
        out=$(curl -sS -X "$method" -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
            -d "$body" "$KC_URL$path" -w $'\n%{http_code}') || { echo "request to $path failed" >&2; exit 1; }
    else
        out=$(curl -sS -X "$method" -H "Authorization: Bearer $TOKEN" "$KC_URL$path" -w $'\n%{http_code}') || { echo "request to $path failed" >&2; exit 1; }
    fi
    status=${out##*$'\n'}
    resp=${out%$'\n'*}
}

die() { echo "$1" >&2; [ -n "$resp" ] && echo "$resp" >&2; exit 1; }

# --- login: password grant against the master realm's admin-cli client (the same one kcadm.sh uses)
TOKEN=$(curl -sS -d grant_type=password -d client_id=admin-cli \
    -d username="$KC_ADMIN_USER" -d password="$KC_ADMIN_PASSWORD" \
    "$KC_URL/realms/master/protocol/openid-connect/token" | jq -er .access_token 2>/dev/null) ||
    die "cannot log in to $KC_URL as '$KC_ADMIN_USER' (check KC_URL, KC_ADMIN_USER, KC_ADMIN_PASSWORD)"

echo "Using $KC_URL, realm '$REALM'"

# --- realm
req GET "/admin/realms/$REALM"
case $status in
    200) echo "realm $REALM exists" ;;
    404)
        req POST /admin/realms "$(jq -cn --arg r "$REALM" \
            '{realm: $r, enabled: true, displayName: "JuryVote", sslRequired: "none",
              internationalizationEnabled: true, supportedLocales: ["de"], defaultLocale: "de"}')"
        [ "$status" = 201 ] || die "creating realm $REALM failed (HTTP $status)"
        echo "realm $REALM created"
        ;;
    *) die "checking realm $REALM failed (HTTP $status)" ;;
esac

client_uuid() {
    req GET "/admin/realms/$REALM/clients?clientId=$1"
    [ "$status" = 200 ] || die "listing clients failed (HTTP $status)"
    jq -r --arg i "$1" '[.[] | select(.clientId == $i)][0].id // empty' <<<"$resp"
}

# --- the single client
CLIENT_UUID=$(client_uuid juryvote)
if [ -z "$CLIENT_UUID" ]; then
    req POST "/admin/realms/$REALM/clients" "$(jq -cn --argjson uris "$(uris "$REDIRECT_URIS")" '{
        clientId: "juryvote", name: "JuryVote (browser UI, MCP agents, CI)", enabled: true,
        protocol: "openid-connect", publicClient: true,
        standardFlowEnabled: true, directAccessGrantsEnabled: true,
        redirectUris: $uris, webOrigins: ["+"],
        attributes: {"pkce.code.challenge.method": "S256", "post.logout.redirect.uris": ($uris | join("##"))}
    }')"
    [ "$status" = 201 ] || die "creating client juryvote failed (HTTP $status)"
    CLIENT_UUID=$(client_uuid juryvote)
    echo "client juryvote created"
else
    echo "client juryvote exists (left untouched)"
fi

# --- the admin role: client role juryvote-admin + wiki.js-style mapper writing a top-level
# "roles" claim (the wiki project's editor role, adapted)
req GET "/admin/realms/$REALM/clients/$CLIENT_UUID/roles"
[ "$status" = 200 ] || die "listing client roles failed (HTTP $status)"
if jq -e '[.[] | select(.name == "juryvote-admin")] | length > 0' >/dev/null <<<"$resp"; then
    echo "client role juryvote-admin exists"
else
    req POST "/admin/realms/$REALM/clients/$CLIENT_UUID/roles" "$(jq -cn \
        '{name: "juryvote-admin", description: "May manage JuryVote contests", composite: false}')"
    [ "$status" = 201 ] || die "creating client role failed (HTTP $status)"
    echo "client role juryvote-admin created"
fi
req GET "/admin/realms/$REALM/clients/$CLIENT_UUID/protocol-mappers/models"
[ "$status" = 200 ] || die "listing protocol mappers failed (HTTP $status)"
if jq -e '[.[] | select(.name == "client roles")] | length > 0' >/dev/null <<<"$resp"; then
    echo "protocol mapper client roles exists"
else
    req POST "/admin/realms/$REALM/clients/$CLIENT_UUID/protocol-mappers/models" "$(jq -cn '{
        name: "client roles", protocol: "openid-connect", protocolMapper: "oidc-usermodel-client-role-mapper",
        config: {"usermodel.clientRoleMapping.clientId": "juryvote", "claim.name": "roles",
                 "jsonType.label": "String", "multivalued": "true", "access.token.claim": "true",
                 "id.token.claim": "true", "userinfo.token.claim": "true", "introspection.token.claim": "true"}
    }')"
    [ "$status" = 201 ] || die "creating protocol mapper failed (HTTP $status)"
    echo "protocol mapper client roles created"
fi

# --- the client role for admin users (the wiki/Prowo scripts assigned theirs to groups;
# JuryVote assigns it to users). Skipped when the input is empty.
read -p "Users that get client role juryvote-admin (comma-separated, empty to skip): " ADMIN_USERS || true
if [ -n "${ADMIN_USERS:-}" ]; then
    IFS=',' read -ra USERS <<<"$ADMIN_USERS"
    for u in "${USERS[@]}"; do
        req GET "/admin/realms/$REALM/users?username=$u"
        [ "$status" = 200 ] || die "looking up user $u failed (HTTP $status)"
        uid=$(jq -r --arg u "$u" '[.[] | select(.username == $u)][0].id // empty' <<<"$resp")
        if [ -z "$uid" ]; then
            echo "warning: user '$u' does not exist, role not assigned" >&2
            continue
        fi
        req GET "/admin/realms/$REALM/clients/$CLIENT_UUID/roles/juryvote-admin"
        [ "$status" = 200 ] || die "reading client role juryvote-admin failed (HTTP $status)"
        req POST "/admin/realms/$REALM/users/$uid/role-mappings/clients/$CLIENT_UUID" "[$resp]"
        [ "$status" = 204 ] || echo "warning: could not give '$u' the role juryvote-admin (HTTP $status)" >&2
    done
fi

echo
echo "Done. The single public client juryvote serves the browser UI (authorization code + PKCE),"
echo "the MCP agents (PKCE, loopback redirect) and CI/unattended scripts (password grant);"
echo "see the README's Keycloak clients section."
