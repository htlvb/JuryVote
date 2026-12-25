-- Jury devices join like issuer devices: by opening the one-time link of the QR code on the stage page. The link
-- table serves both kinds (the stage's kind decides what the device becomes); pairing codes are gone.
ALTER TABLE issuer_link RENAME TO join_link;
DROP INDEX ix_issuer_link_stage;
CREATE INDEX ix_join_link_stage ON join_link (stage_id);

DROP TABLE pairing;
