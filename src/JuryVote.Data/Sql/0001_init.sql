-- AUTOINCREMENT: ids of deleted rows are never reused (a stale juror cookie must not match a new juror).

CREATE TABLE contest (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    name            TEXT    NOT NULL,
    created_at      TEXT    NOT NULL,
    ended_at        TEXT    NULL,
    current_team_id INTEGER NULL REFERENCES team (id) ON DELETE SET NULL
);

CREATE TABLE team (
    id         INTEGER PRIMARY KEY AUTOINCREMENT,
    contest_id INTEGER NOT NULL REFERENCES contest (id) ON DELETE CASCADE,
    title      TEXT    NOT NULL,
    subtitle   TEXT    NOT NULL DEFAULT '',
    sort_order INTEGER NOT NULL
);
CREATE INDEX ix_team_contest ON team (contest_id);

CREATE TABLE criterion (
    id          INTEGER PRIMARY KEY AUTOINCREMENT,
    contest_id  INTEGER NOT NULL REFERENCES contest (id) ON DELETE CASCADE,
    name        TEXT    NOT NULL,
    description TEXT    NOT NULL DEFAULT '',
    weight      REAL    NOT NULL CHECK (weight > 0),
    min_score   INTEGER NOT NULL,
    max_score   INTEGER NOT NULL,
    sort_order  INTEGER NOT NULL,
    CHECK (min_score < max_score)
);
CREATE INDEX ix_criterion_contest ON criterion (contest_id);

CREATE TABLE juror (
    id         INTEGER PRIMARY KEY AUTOINCREMENT,
    contest_id INTEGER NOT NULL REFERENCES contest (id) ON DELETE CASCADE,
    name       TEXT    NOT NULL,
    created_at TEXT    NOT NULL
);
CREATE INDEX ix_juror_contest ON juror (contest_id);

CREATE TABLE vote (
    juror_id     INTEGER NOT NULL REFERENCES juror (id) ON DELETE CASCADE,
    team_id      INTEGER NOT NULL REFERENCES team (id) ON DELETE CASCADE,
    criterion_id INTEGER NOT NULL REFERENCES criterion (id) ON DELETE CASCADE,
    score        INTEGER NOT NULL,
    updated_at   TEXT    NOT NULL,
    PRIMARY KEY (juror_id, team_id, criterion_id)
);

-- A pending pairing has juror_id NULL; once redeemed it points to the new juror
-- until the device has picked up its juror cookie.
CREATE TABLE pairing (
    code       TEXT    PRIMARY KEY,
    device_id  TEXT    NOT NULL,
    created_at TEXT    NOT NULL,
    juror_id   INTEGER NULL REFERENCES juror (id) ON DELETE CASCADE
);
CREATE INDEX ix_pairing_device ON pairing (device_id);
