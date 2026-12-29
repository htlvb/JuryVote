#!/bin/bash
# Sets up JuryVote's Keycloak realm and its single client via kcadm.sh — shaped like the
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
# Usage: dev/keycloak/setup-clients-kcadm.sh          (dev Keycloak via docker compose)
#        KCADM='docker exec keycloak /opt/keycloak/bin/kcadm.sh' ... dev/keycloak/setup-clients-kcadm.sh
# Environment (all optional):
#   KEYCLOAK_URL                    default http://localhost:8080
#   REALM                           default juryvote
#   KCADM                            kcadm.sh command prefix (default: docker compose exec into dev Keycloak)
#   REDIRECT_URIS                     JSON array of redirect URIs, default the dev union
set -euo pipefail

KCADM=${KCADM:-docker compose -f dev/docker-compose.yml exec -T keycloak /opt/keycloak/bin/kcadm.sh}
# docker compose exec attaches the script's stdin and forwards it into the container, which eats
# lines meant for the script's own read prompts. Close stdin for every kcadm call so the
# script's stdin survives.
kc() { $KCADM "$@" </dev/null; }
KEYCLOAK_URL=${KEYCLOAK_URL:-http://localhost:8080}
REALM=${REALM:-juryvote}
REDIRECT_URIS=${REDIRECT_URIS:-'["http://localhost:5173/*","http://192.168.*","http://127.0.0.1:19876/callback","http://localhost:19876/callback"]'}

read -p "Keycloak admin user name: " ADMIN_USER_NAME
read -r -s -p "Keycloak admin user password: " ADMIN_USER_PASSWORD; echo
kc config credentials --server "$KEYCLOAK_URL" --realm master --user "$ADMIN_USER_NAME" --password "$ADMIN_USER_PASSWORD"

# --- realm
if kc get realms/"$REALM" --fields realm >/dev/null 2>&1; then
    echo "realm $REALM exists"
else
    # supportedLocales/defaultLocale (the German sign-in page) cannot be set via kcadm -s — it fails
    # to parse that multi-valued field; set it in the admin console (Realm settings) or via the
    # realm import JSON (juryvote-realm.json) when you need it.
    kc create realms -s realm="$REALM" -s enabled=true -s displayName=JuryVote -s sslRequired=NONE
    echo "realm $REALM created"
fi

# --- the single client
client_uuid() {
    kc get clients --target-realm "$REALM" --fields id,clientId |
        jq -r --arg i "$1" '.[] | select(.clientId == $i) | .id // empty'
}

CLIENT_UUID=$(client_uuid juryvote)
if [ -z "$CLIENT_UUID" ]; then
    kc create clients --target-realm "$REALM" \
        -s name="JuryVote (browser UI, MCP agents, CI)" \
        -s clientId=juryvote -s enabled=true \
        -s publicClient=true \
        -s standardFlowEnabled=true -s directAccessGrantsEnabled=true \
        -s "redirectUris=$REDIRECT_URIS" \
        -s 'webOrigins=["+"]' \
        -s 'attributes."pkce.code.challenge.method"=S256' \
        -s "attributes.\"post.logout.redirect.uris\"=$(jq -r 'join("##")' <<<"$REDIRECT_URIS")"
    CLIENT_UUID=$(client_uuid juryvote)
    echo "client juryvote created"
else
    echo "client juryvote exists (left untouched)"
fi

# --- the admin role: client role juryvote-admin + wiki.js-style mapper writing a top-level
# "roles" claim (the wiki project's editor role, adapted)
if kc get clients/"$CLIENT_UUID"/roles --target-realm "$REALM" --fields name 2>/dev/null |
    jq -e '[.[] | select(.name == "juryvote-admin")] | length > 0' >/dev/null; then
    echo "client role juryvote-admin exists"
else
    kc create clients/"$CLIENT_UUID"/roles --target-realm "$REALM" \
        -s name=juryvote-admin -s description="May manage JuryVote contests" -s composite=false
    echo "client role juryvote-admin created"
fi
if kc get clients/"$CLIENT_UUID"/protocol-mappers/models --target-realm "$REALM" --fields name 2>/dev/null |
    jq -e '[.[] | select(.name == "client roles")] | length > 0' >/dev/null; then
    echo "protocol mapper client roles exists"
else
    kc create clients/"$CLIENT_UUID"/protocol-mappers/models --target-realm "$REALM" \
        -s name="client roles" -s protocol=openid-connect -s protocolMapper=oidc-usermodel-client-role-mapper \
        -s 'config."usermodel.clientRoleMapping.clientId"=juryvote' \
        -s 'config."claim.name"=roles' \
        -s 'config."jsonType.label"=String' \
        -s 'config."multivalued"=true' \
        -s 'config."access.token.claim"=true' \
        -s 'config."id.token.claim"=true' \
        -s 'config."userinfo.token.claim"=true' \
        -s 'config."introspection.token.claim"=true'
    echo "protocol mapper client roles created"
fi

# --- the client role for admin users (the wiki/Prowo scripts assigned theirs to groups;
# JuryVote assigns it to users). Skipped when the input is empty.
read -p "Users that get client role juryvote-admin (comma-separated, empty to skip): " ADMIN_USERS || true
if [ -n "${ADMIN_USERS:-}" ]; then
    IFS=',' read -ra USERS <<<"$ADMIN_USERS"
    for u in "${USERS[@]}"; do
        kc add-roles --target-realm "$REALM" --uusername "$u" --cclientid juryvote --rolename juryvote-admin ||
            echo "warning: could not give '$u' the role juryvote-admin (user unknown?)" >&2
    done
fi

echo
echo "Done. The single public client juryvote serves the browser UI (authorization code + PKCE),"
echo "the MCP agents (PKCE, loopback redirect) and CI/unattended scripts (password grant);"
echo "see the README's Keycloak clients section."
