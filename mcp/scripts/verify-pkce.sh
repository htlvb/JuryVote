#!/usr/bin/env bash
# Verifies the OAuth 2.1 authorization-code + PKCE flow against the dev realm's juryvote-mcp
# client — the same flow OpenCode performs when signing in to the native /mcp endpoint.
set -euo pipefail

KC=${JURYVOTE_KEYCLOAK:-http://localhost:8080}
REALM=juryvote
CLIENT=juryvote-mcp
REDIRECT="http://127.0.0.1:19876/callback"
AUTH="$KC/realms/$REALM/protocol/openid-connect/auth"
TOKEN="$KC/realms/$REALM/protocol/openid-connect/token"
JAR=$(mktemp)
trap 'rm -f "$JAR"' EXIT

# Wait for Keycloak
up=0
for _ in $(seq 1 90); do
  if curl -sf -o /dev/null "$KC/realms/$REALM"; then up=1; break; fi
  sleep 1
done
[ "$up" = 1 ] || { echo "Keycloak not up"; exit 1; }

# PKCE (S256)
VERIFIER=$(openssl rand -urlenc 64 2>/dev/null || openssl rand -hex 32)
CHALLENGE=$(printf '%s' "$VERIFIER" | openssl dgst -sha256 -binary | openssl base64 | tr '+/' '-_' | tr -d '=')

# 1. Authorization request: Keycloak 26 serves the login form inline (200) or as a redirect
LOGIN_HTML=$(curl -s -c "$JAR" -o /dev/null -w '%{redirect_url}' \
  "$AUTH?client_id=$CLIENT&redirect_uri=$REDIRECT&response_type=code&scope=openid%20profile%20email&state=xyz&code_challenge=$CHALLENGE&code_challenge_method=S256")
AUTH_URL="$AUTH?client_id=$CLIENT&redirect_uri=$REDIRECT&response_type=code&scope=openid%20profile%20email&state=xyz&code_challenge=$CHALLENGE&code_challenge_method=S256"
if [ -z "$LOGIN_HTML" ]; then LOGIN_HTML="$AUTH_URL"; fi
FORM=$(curl -s -b "$JAR" -c "$JAR" "$LOGIN_HTML")
ACTION=$(printf '%s' "$FORM" | grep -o '<form[^>]*action="[^"]*"' | head -1 | sed 's/.*action="//;s/"$//;s/&amp;/\&/g')
EXECUTION=$(printf '%s' "$ACTION" | grep -o 'execution=[^&]*' | head -1 | cut -d= -f2)
echo "login form action: ${ACTION:0:80}... execution: ${EXECUTION:0:16}..."

# 2. Submit credentials
LOCATION=$(curl -s -b "$JAR" -c "$JAR" -o /dev/null -w '%{http_code} %{redirect_url}' \
  -d "username=organizer&password=organizer&credentialId=&execution=$EXECUTION" "$ACTION")
echo "login response: $LOCATION"
CODE=$(printf '%s' "$LOCATION" | grep -o 'code=[^&]*' | head -1 | cut -d= -f2)
[ -n "$CODE" ] || { echo "no code in redirect"; exit 1; }

# 3. Code → tokens (PKCE verifier)
RESP=$(curl -s -d grant_type=authorization_code -d "client_id=$CLIENT" -d "redirect_uri=$REDIRECT" \
  -d "code_verifier=$VERIFIER" -d "code=$CODE" "$TOKEN")
AT=$(printf '%s' "$RESP" | python3 -c 'import sys,json;print(json.load(sys.stdin)["access_token"])')
echo "access token: ${#AT} chars"

# 4. The token works on the native /mcp endpoint
curl -s http://localhost:5080/mcp -H "Authorization: Bearer $AT" -H 'Content-Type: application/json' \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}' | python3 -c 'import sys,json;d=json.load(sys.stdin);print("tools:",len(d["result"]["tools"]))'
echo "PKCE FLOW OK"