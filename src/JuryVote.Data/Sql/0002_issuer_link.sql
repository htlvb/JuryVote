-- One-time links behind the QR code on a public stage's page: the device that opens one may issue access codes
-- for the stage for a day (cookie). Replaces the Keycloak issuer role.
CREATE TABLE issuer_link (
    id          INTEGER PRIMARY KEY,
    token       TEXT    NOT NULL UNIQUE,
    stage_id    INTEGER NOT NULL REFERENCES stage (id) ON DELETE CASCADE,
    created_at  TEXT    NOT NULL,
    redeemed_at TEXT    NULL
);

CREATE INDEX ix_issuer_link_stage ON issuer_link (stage_id);
