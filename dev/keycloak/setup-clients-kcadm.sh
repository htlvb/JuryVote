#!/bin/bash

KCADM='docker compose exec app /opt/keycloak/bin/kcadm.sh'

read -p "Keycloak admin user name: " ADMIN_USER_NAME
read -r -s -p "Keycloak admin user password: " ADMIN_USER_PASSWORD
$KCADM config credentials --server http://localhost:8080 --realm master --user $ADMIN_USER_NAME --password "$ADMIN_USER_PASSWORD"

$KCADM create clients --target-realm htlvb \
    --set 'name=HTLVB JuryVote' \
    --set clientId=juryvote \
    --set enabled=true \
    --set rootUrl=https://voting.htlvb.at/ \
    --set baseUrl=https://voting.htlvb.at/ \
    --set 'redirectUris=["http://localhost:5173/*", "https://voting.htlvb.at/*", "http://127.0.0.1:19876/callback", "http://localhost:19876/callback"]' \
    --set 'webOrigins=["+"]' \
    --set publicClient=true \
    --set frontchannelLogout=true \
    --set "attributes.\"frontchannel.logout.url\"=https://voting.htlvb.at/" \
    --set 'attributes."post.logout.redirect.uris"=http://localhost:5173/*##https://voting.htlvb.at/*##http://127.0.0.1:19876/callback##http://localhost:19876/callback' \
    --set 'attributes."pkce.code.challenge.method"=S256'
CLIENT_UUID=`$KCADM get clients --target-realm htlvb --fields id,clientId | jq '.[] | select(.clientId == "juryvote") | .id' --raw-output`

$KCADM create clients/$CLIENT_UUID/roles --target-realm htlvb --set name=contest-organizer
$KCADM add-roles --target-realm htlvb --uusername eggj --cclientid juryvote --rolename contest-organizer
