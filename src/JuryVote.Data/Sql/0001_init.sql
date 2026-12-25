-- AUTOINCREMENT: ids of deleted rows are never reused (a stale juror cookie must not match a new juror).

CREATE TABLE contest (
    id         INTEGER PRIMARY KEY AUTOINCREMENT,
    name       TEXT    NOT NULL,
    created_at TEXT    NOT NULL,
    ended_at   TEXT    NULL
);

-- All teams of the contest; every team takes part in the first stage.
CREATE TABLE team (
    id         INTEGER PRIMARY KEY AUTOINCREMENT,
    contest_id INTEGER NOT NULL REFERENCES contest (id) ON DELETE CASCADE,
    title      TEXT    NOT NULL,
    subtitle   TEXT    NOT NULL DEFAULT '',
    sort_order INTEGER NOT NULL
);
CREATE INDEX ix_team_contest ON team (contest_id);

-- Stages run one after another (position order); exactly one is open while the contest is open.
-- Not yet opened: opened_at NULL. Open: opened_at set, closed_at NULL. Closed: both set.
CREATE TABLE stage (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    contest_id      INTEGER NOT NULL REFERENCES contest (id) ON DELETE CASCADE,
    position        INTEGER NOT NULL,
    name            TEXT    NOT NULL,
    kind            TEXT    NOT NULL CHECK (kind IN ('jury', 'public')),
    closes_at       TEXT    NULL, -- NULL: closed manually
    advance_rule    TEXT    NOT NULL DEFAULT 'all' CHECK (advance_rule IN ('all', 'top', 'min_points', 'min_percent')),
    advance_value   REAL    NULL,
    opened_at       TEXT    NULL,
    closed_at       TEXT    NULL,
    current_team_id INTEGER NULL REFERENCES team (id) ON DELETE SET NULL
);
CREATE INDEX ix_stage_contest ON stage (contest_id, position);

-- The teams of a stage, written when it opens (stage 1: kept in sync with the contest's teams).
CREATE TABLE stage_team (
    stage_id INTEGER NOT NULL REFERENCES stage (id) ON DELETE CASCADE,
    team_id  INTEGER NOT NULL REFERENCES team (id) ON DELETE CASCADE,
    PRIMARY KEY (stage_id, team_id)
);
CREATE INDEX ix_stage_team_team ON stage_team (team_id);

-- How a stage's ranking combines the results of this and earlier stages of the same contest.
-- No rows: only the stage itself counts (100 %). Weights are percentages and add up to 100.
CREATE TABLE stage_weight (
    stage_id        INTEGER NOT NULL REFERENCES stage (id) ON DELETE CASCADE,
    source_stage_id INTEGER NOT NULL REFERENCES stage (id) ON DELETE CASCADE,
    weight          REAL    NOT NULL CHECK (weight >= 0),
    PRIMARY KEY (stage_id, source_stage_id)
);

CREATE TABLE criterion (
    id          INTEGER PRIMARY KEY AUTOINCREMENT,
    stage_id    INTEGER NOT NULL REFERENCES stage (id) ON DELETE CASCADE,
    name        TEXT    NOT NULL,
    description TEXT    NOT NULL DEFAULT '',
    weight      REAL    NOT NULL CHECK (weight > 0),
    min_score   INTEGER NOT NULL,
    max_score   INTEGER NOT NULL,
    sort_order  INTEGER NOT NULL,
    CHECK (min_score < max_score)
);
CREATE INDEX ix_criterion_stage ON criterion (stage_id);

CREATE TABLE juror (
    id         INTEGER PRIMARY KEY AUTOINCREMENT,
    stage_id   INTEGER NOT NULL REFERENCES stage (id) ON DELETE CASCADE,
    name       TEXT    NOT NULL,
    created_at TEXT    NOT NULL
);
CREATE INDEX ix_juror_stage ON juror (stage_id);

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
