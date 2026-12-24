-- Demo data for visual checks (presentation, results, contest pages).
-- Run against the dev database:   sqlite3 data/juryvote.db < dev/seed-demo.sql
-- Re-running replaces the demo contests (matched by name); other contests stay untouched.
-- Single-stage contests use one jury stage; 'City Startup Cup (2 stages)' has a closed pre-selection and an open final.
-- Generated; scores are fixed so the rankings are reproducible.

PRAGMA foreign_keys = ON;
BEGIN;

DELETE FROM contest WHERE name IN ('Pitch Night', 'Austrian Startup Innovation Challenge 2026 – Grand Finale of the Regional Qualifiers Vienna, Graz, Linz and Innsbruck', 'Hackathon', 'Uni Demo Day', 'Spring Pitch Battle (open)', 'City Startup Cup (2 stages)');

CREATE TEMP TABLE seed (contest_id INTEGER, stage_id INTEGER);

-- Pitch Night
INSERT INTO contest (name, created_at, ended_at) VALUES ('Pitch Night', '2026-12-01T18:00:00.0000000+00:00', '2026-12-01T21:30:00.0000000+00:00');
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO stage (contest_id, position, name, kind, opened_at, closed_at) SELECT contest_id, 1, 'Jury vote', 'jury', '2026-12-01T18:00:00.0000000+00:00', '2026-12-01T21:30:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Innovation', 'How new is the idea?', 2, 1, 5, 0),
  ('Problem-solution fit', 'Does it solve a real problem?', 2, 1, 5, 1),
  ('Team', '', 1, 1, 5, 2)) v;
INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('Nova', 'Ann & Bob', 0),
  ('Ink', 'Cy', 1),
  ('Zap', '', 2),
  ('Moss', 'Dee, Eli & Fay', 3)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-01T18:00:00.0000000+00:00' FROM seed, (VALUES ('Judy'), ('Rick'), ('Mia')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-01T18:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Judy', 'Nova', 'Innovation', 4),
  ('Judy', 'Nova', 'Problem-solution fit', 5),
  ('Judy', 'Nova', 'Team', 4),
  ('Rick', 'Nova', 'Innovation', 4),
  ('Rick', 'Nova', 'Problem-solution fit', 4),
  ('Rick', 'Nova', 'Team', 4),
  ('Mia', 'Nova', 'Innovation', 5),
  ('Mia', 'Nova', 'Problem-solution fit', 5),
  ('Mia', 'Nova', 'Team', 5),
  ('Judy', 'Ink', 'Innovation', 4),
  ('Judy', 'Ink', 'Problem-solution fit', 4),
  ('Judy', 'Ink', 'Team', 4),
  ('Rick', 'Ink', 'Innovation', 2),
  ('Rick', 'Ink', 'Problem-solution fit', 4),
  ('Rick', 'Ink', 'Team', 4),
  ('Mia', 'Ink', 'Innovation', 4),
  ('Mia', 'Ink', 'Problem-solution fit', 2),
  ('Mia', 'Ink', 'Team', 2),
  ('Judy', 'Zap', 'Innovation', 2),
  ('Judy', 'Zap', 'Problem-solution fit', 2),
  ('Judy', 'Zap', 'Team', 2),
  ('Rick', 'Zap', 'Innovation', 2),
  ('Rick', 'Zap', 'Problem-solution fit', 3),
  ('Rick', 'Zap', 'Team', 2),
  ('Mia', 'Zap', 'Innovation', 2),
  ('Mia', 'Zap', 'Problem-solution fit', 2),
  ('Mia', 'Zap', 'Team', 2),
  ('Judy', 'Moss', 'Innovation', 5),
  ('Judy', 'Moss', 'Problem-solution fit', 4),
  ('Judy', 'Moss', 'Team', 5),
  ('Rick', 'Moss', 'Innovation', 4),
  ('Rick', 'Moss', 'Problem-solution fit', 4),
  ('Rick', 'Moss', 'Team', 4),
  ('Mia', 'Moss', 'Innovation', 4),
  ('Mia', 'Moss', 'Problem-solution fit', 4),
  ('Mia', 'Moss', 'Team', 4)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;

-- Austrian Startup Innovation Challenge 2026 – Grand Finale of the Regional Qualifiers Vienna, Graz, Linz and Innsbruck
INSERT INTO contest (name, created_at, ended_at) VALUES ('Austrian Startup Innovation Challenge 2026 – Grand Finale of the Regional Qualifiers Vienna, Graz, Linz and Innsbruck', '2026-12-05T17:00:00.0000000+00:00', '2026-12-05T22:00:00.0000000+00:00');
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO stage (contest_id, position, name, kind, opened_at, closed_at) SELECT contest_id, 1, 'Jury vote', 'jury', '2026-12-05T17:00:00.0000000+00:00', '2026-12-05T22:00:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Innovation & creativity', '', 2, 2, 4, 0),
  ('Problem-solution fit', '', 2, 2, 4, 1),
  ('Market potential', 'Size and accessibility of the market', 1.5, 0, 10, 2),
  ('Presentation', '', 1, 1, 5, 3)) v;
INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('GreenGrid Energy', 'Anna Huber, Lukas Gruber & Sophie Wagner', 0),
  ('MedTrack Pro', 'Elias Bauer & Lena Pichler', 1),
  ('Alpine Logistics', 'Felix Moser, Hannah Steiner, Jakob Hofer & Clara Leitner', 2),
  ('FarmSense', 'David Berger', 3),
  ('CodeCraft Academy', 'Marie Fuchs & Paul Eder', 4)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-05T17:00:00.0000000+00:00' FROM seed, (VALUES ('Dr. Andrea Lang'), ('Thomas Brunner'), ('Sabine Koller'), ('Martin Wimmer'), ('Eva Schwarz')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-05T17:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Dr. Andrea Lang', 'GreenGrid Energy', 'Innovation & creativity', 3),
  ('Dr. Andrea Lang', 'GreenGrid Energy', 'Problem-solution fit', 3),
  ('Dr. Andrea Lang', 'GreenGrid Energy', 'Market potential', 7),
  ('Dr. Andrea Lang', 'GreenGrid Energy', 'Presentation', 5),
  ('Thomas Brunner', 'GreenGrid Energy', 'Innovation & creativity', 3),
  ('Thomas Brunner', 'GreenGrid Energy', 'Problem-solution fit', 4),
  ('Thomas Brunner', 'GreenGrid Energy', 'Market potential', 9),
  ('Thomas Brunner', 'GreenGrid Energy', 'Presentation', 3),
  ('Sabine Koller', 'GreenGrid Energy', 'Innovation & creativity', 4),
  ('Sabine Koller', 'GreenGrid Energy', 'Problem-solution fit', 4),
  ('Sabine Koller', 'GreenGrid Energy', 'Market potential', 5),
  ('Sabine Koller', 'GreenGrid Energy', 'Presentation', 4),
  ('Martin Wimmer', 'GreenGrid Energy', 'Innovation & creativity', 4),
  ('Martin Wimmer', 'GreenGrid Energy', 'Problem-solution fit', 3),
  ('Martin Wimmer', 'GreenGrid Energy', 'Market potential', 9),
  ('Martin Wimmer', 'GreenGrid Energy', 'Presentation', 4),
  ('Eva Schwarz', 'GreenGrid Energy', 'Innovation & creativity', 3),
  ('Eva Schwarz', 'GreenGrid Energy', 'Problem-solution fit', 4),
  ('Eva Schwarz', 'GreenGrid Energy', 'Market potential', 9),
  ('Eva Schwarz', 'GreenGrid Energy', 'Presentation', 5),
  ('Dr. Andrea Lang', 'MedTrack Pro', 'Innovation & creativity', 4),
  ('Dr. Andrea Lang', 'MedTrack Pro', 'Problem-solution fit', 3),
  ('Dr. Andrea Lang', 'MedTrack Pro', 'Market potential', 7),
  ('Dr. Andrea Lang', 'MedTrack Pro', 'Presentation', 3),
  ('Thomas Brunner', 'MedTrack Pro', 'Innovation & creativity', 3),
  ('Thomas Brunner', 'MedTrack Pro', 'Problem-solution fit', 3),
  ('Thomas Brunner', 'MedTrack Pro', 'Market potential', 6),
  ('Thomas Brunner', 'MedTrack Pro', 'Presentation', 3),
  ('Sabine Koller', 'MedTrack Pro', 'Innovation & creativity', 3),
  ('Sabine Koller', 'MedTrack Pro', 'Problem-solution fit', 3),
  ('Sabine Koller', 'MedTrack Pro', 'Market potential', 8),
  ('Sabine Koller', 'MedTrack Pro', 'Presentation', 2),
  ('Martin Wimmer', 'MedTrack Pro', 'Innovation & creativity', 3),
  ('Martin Wimmer', 'MedTrack Pro', 'Problem-solution fit', 3),
  ('Martin Wimmer', 'MedTrack Pro', 'Market potential', 9),
  ('Martin Wimmer', 'MedTrack Pro', 'Presentation', 4),
  ('Eva Schwarz', 'MedTrack Pro', 'Innovation & creativity', 3),
  ('Eva Schwarz', 'MedTrack Pro', 'Problem-solution fit', 3),
  ('Eva Schwarz', 'MedTrack Pro', 'Market potential', 7),
  ('Eva Schwarz', 'MedTrack Pro', 'Presentation', 3),
  ('Dr. Andrea Lang', 'Alpine Logistics', 'Innovation & creativity', 3),
  ('Dr. Andrea Lang', 'Alpine Logistics', 'Problem-solution fit', 3),
  ('Dr. Andrea Lang', 'Alpine Logistics', 'Market potential', 7),
  ('Dr. Andrea Lang', 'Alpine Logistics', 'Presentation', 3),
  ('Thomas Brunner', 'Alpine Logistics', 'Innovation & creativity', 3),
  ('Thomas Brunner', 'Alpine Logistics', 'Problem-solution fit', 3),
  ('Thomas Brunner', 'Alpine Logistics', 'Market potential', 7),
  ('Thomas Brunner', 'Alpine Logistics', 'Presentation', 3),
  ('Sabine Koller', 'Alpine Logistics', 'Innovation & creativity', 3),
  ('Sabine Koller', 'Alpine Logistics', 'Problem-solution fit', 3),
  ('Sabine Koller', 'Alpine Logistics', 'Market potential', 3),
  ('Sabine Koller', 'Alpine Logistics', 'Presentation', 4),
  ('Martin Wimmer', 'Alpine Logistics', 'Innovation & creativity', 3),
  ('Martin Wimmer', 'Alpine Logistics', 'Problem-solution fit', 3),
  ('Martin Wimmer', 'Alpine Logistics', 'Market potential', 2),
  ('Martin Wimmer', 'Alpine Logistics', 'Presentation', 3),
  ('Eva Schwarz', 'Alpine Logistics', 'Innovation & creativity', 3),
  ('Eva Schwarz', 'Alpine Logistics', 'Problem-solution fit', 2),
  ('Eva Schwarz', 'Alpine Logistics', 'Market potential', 5),
  ('Eva Schwarz', 'Alpine Logistics', 'Presentation', 4),
  ('Dr. Andrea Lang', 'FarmSense', 'Innovation & creativity', 3),
  ('Dr. Andrea Lang', 'FarmSense', 'Problem-solution fit', 4),
  ('Dr. Andrea Lang', 'FarmSense', 'Market potential', 8),
  ('Dr. Andrea Lang', 'FarmSense', 'Presentation', 4),
  ('Thomas Brunner', 'FarmSense', 'Innovation & creativity', 3),
  ('Thomas Brunner', 'FarmSense', 'Problem-solution fit', 4),
  ('Thomas Brunner', 'FarmSense', 'Market potential', 7),
  ('Thomas Brunner', 'FarmSense', 'Presentation', 4),
  ('Sabine Koller', 'FarmSense', 'Innovation & creativity', 3),
  ('Sabine Koller', 'FarmSense', 'Problem-solution fit', 3),
  ('Sabine Koller', 'FarmSense', 'Market potential', 9),
  ('Sabine Koller', 'FarmSense', 'Presentation', 4),
  ('Martin Wimmer', 'FarmSense', 'Innovation & creativity', 3),
  ('Martin Wimmer', 'FarmSense', 'Problem-solution fit', 4),
  ('Martin Wimmer', 'FarmSense', 'Market potential', 9),
  ('Martin Wimmer', 'FarmSense', 'Presentation', 4),
  ('Eva Schwarz', 'FarmSense', 'Innovation & creativity', 3),
  ('Eva Schwarz', 'FarmSense', 'Problem-solution fit', 3),
  ('Eva Schwarz', 'FarmSense', 'Market potential', 7),
  ('Eva Schwarz', 'FarmSense', 'Presentation', 4),
  ('Dr. Andrea Lang', 'CodeCraft Academy', 'Innovation & creativity', 3),
  ('Dr. Andrea Lang', 'CodeCraft Academy', 'Problem-solution fit', 2),
  ('Dr. Andrea Lang', 'CodeCraft Academy', 'Market potential', 6),
  ('Dr. Andrea Lang', 'CodeCraft Academy', 'Presentation', 2),
  ('Thomas Brunner', 'CodeCraft Academy', 'Innovation & creativity', 3),
  ('Thomas Brunner', 'CodeCraft Academy', 'Problem-solution fit', 3),
  ('Thomas Brunner', 'CodeCraft Academy', 'Market potential', 6),
  ('Thomas Brunner', 'CodeCraft Academy', 'Presentation', 3),
  ('Sabine Koller', 'CodeCraft Academy', 'Innovation & creativity', 3),
  ('Sabine Koller', 'CodeCraft Academy', 'Problem-solution fit', 3),
  ('Sabine Koller', 'CodeCraft Academy', 'Market potential', 4),
  ('Sabine Koller', 'CodeCraft Academy', 'Presentation', 3),
  ('Martin Wimmer', 'CodeCraft Academy', 'Innovation & creativity', 3),
  ('Martin Wimmer', 'CodeCraft Academy', 'Problem-solution fit', 3),
  ('Martin Wimmer', 'CodeCraft Academy', 'Market potential', 5),
  ('Martin Wimmer', 'CodeCraft Academy', 'Presentation', 3),
  ('Eva Schwarz', 'CodeCraft Academy', 'Innovation & creativity', 3),
  ('Eva Schwarz', 'CodeCraft Academy', 'Problem-solution fit', 3),
  ('Eva Schwarz', 'CodeCraft Academy', 'Market potential', 7),
  ('Eva Schwarz', 'CodeCraft Academy', 'Presentation', 3)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;

-- Hackathon
INSERT INTO contest (name, created_at, ended_at) VALUES ('Hackathon', '2026-12-10T09:00:00.0000000+00:00', '2026-12-11T17:00:00.0000000+00:00');
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO stage (contest_id, position, name, kind, opened_at, closed_at) SELECT contest_id, 1, 'Jury vote', 'jury', '2026-12-10T09:00:00.0000000+00:00', '2026-12-11T17:00:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Technical depth', '', 2, 0, 5, 0),
  ('Usefulness', '', 1, 0, 5, 1),
  ('Fun', '', 1, 0, 5, 2)) v;
INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('The Incredibly Overengineered Smart Fridge That Orders Milk Before You Even Know You Need It', 'Maximilian Oberhofer-Steinbichler, Anna-Katharina Weissenböck, Johannes Pfeifenberger, Theresa Mayrhofer-Lindner, Konstantin Wolfsgruber, Magdalena Achleitner', 0),
  ('Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Solo', 1),
  ('X', '', 2),
  ('Quantum Blockchain AI for Sustainable Pet Grooming (now with NFTs)', 'Team of four – we met yesterday at the coffee machine and decided to build the future of grooming together', 3)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-10T09:00:00.0000000+00:00' FROM seed, (VALUES ('Alex'), ('Sam'), ('Kim')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-10T09:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Alex', 'The Incredibly Overengineered Smart Fridge That Orders Milk Before You Even Know You Need It', 'Technical depth', 4),
  ('Alex', 'The Incredibly Overengineered Smart Fridge That Orders Milk Before You Even Know You Need It', 'Usefulness', 4),
  ('Alex', 'The Incredibly Overengineered Smart Fridge That Orders Milk Before You Even Know You Need It', 'Fun', 4),
  ('Sam', 'The Incredibly Overengineered Smart Fridge That Orders Milk Before You Even Know You Need It', 'Technical depth', 5),
  ('Sam', 'The Incredibly Overengineered Smart Fridge That Orders Milk Before You Even Know You Need It', 'Usefulness', 4),
  ('Sam', 'The Incredibly Overengineered Smart Fridge That Orders Milk Before You Even Know You Need It', 'Fun', 5),
  ('Kim', 'The Incredibly Overengineered Smart Fridge That Orders Milk Before You Even Know You Need It', 'Technical depth', 5),
  ('Kim', 'The Incredibly Overengineered Smart Fridge That Orders Milk Before You Even Know You Need It', 'Usefulness', 2),
  ('Kim', 'The Incredibly Overengineered Smart Fridge That Orders Milk Before You Even Know You Need It', 'Fun', 3),
  ('Alex', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Technical depth', 3),
  ('Alex', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Usefulness', 3),
  ('Alex', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Fun', 3),
  ('Sam', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Technical depth', 2),
  ('Sam', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Usefulness', 3),
  ('Sam', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Fun', 3),
  ('Kim', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Technical depth', 2),
  ('Kim', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Usefulness', 5),
  ('Kim', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Fun', 3),
  ('Alex', 'X', 'Technical depth', 1),
  ('Alex', 'X', 'Usefulness', 1),
  ('Alex', 'X', 'Fun', 1),
  ('Sam', 'X', 'Technical depth', 1),
  ('Sam', 'X', 'Usefulness', 0),
  ('Sam', 'X', 'Fun', 1),
  ('Kim', 'X', 'Technical depth', 2),
  ('Kim', 'X', 'Usefulness', 0),
  ('Kim', 'X', 'Fun', 1),
  ('Alex', 'Quantum Blockchain AI for Sustainable Pet Grooming (now with NFTs)', 'Technical depth', 4),
  ('Alex', 'Quantum Blockchain AI for Sustainable Pet Grooming (now with NFTs)', 'Usefulness', 4),
  ('Alex', 'Quantum Blockchain AI for Sustainable Pet Grooming (now with NFTs)', 'Fun', 5),
  ('Sam', 'Quantum Blockchain AI for Sustainable Pet Grooming (now with NFTs)', 'Technical depth', 2),
  ('Sam', 'Quantum Blockchain AI for Sustainable Pet Grooming (now with NFTs)', 'Usefulness', 3),
  ('Sam', 'Quantum Blockchain AI for Sustainable Pet Grooming (now with NFTs)', 'Fun', 3),
  ('Kim', 'Quantum Blockchain AI for Sustainable Pet Grooming (now with NFTs)', 'Technical depth', 4),
  ('Kim', 'Quantum Blockchain AI for Sustainable Pet Grooming (now with NFTs)', 'Usefulness', 4),
  ('Kim', 'Quantum Blockchain AI for Sustainable Pet Grooming (now with NFTs)', 'Fun', 1)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;

-- Uni Demo Day
INSERT INTO contest (name, created_at, ended_at) VALUES ('Uni Demo Day', '2026-12-15T13:00:00.0000000+00:00', '2026-12-15T18:00:00.0000000+00:00');
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO stage (contest_id, position, name, kind, opened_at, closed_at) SELECT contest_id, 1, 'Jury vote', 'jury', '2026-12-15T13:00:00.0000000+00:00', '2026-12-15T18:00:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Idea', '', 1, 0, 10, 0),
  ('Execution', '', 1.5, 0, 10, 1),
  ('Pitch', '', 0.5, 1, 3, 2)) v;
INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('StudyBuddy', 'Informatics, 3rd semester', 0),
  ('MensaMap', 'Lea & Tim', 1),
  ('ParkPal', 'Noah & Emma', 2),
  ('ThesisTracker', 'Ben', 3),
  ('LabLog', 'Chemistry group B', 4),
  ('BikeShare+', 'Mila, Jonas & Ida', 5),
  ('Quiet Corner', 'Lukas', 6),
  ('Ghost Team', 'registered, never pitched', 7)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-15T13:00:00.0000000+00:00' FROM seed, (VALUES ('Prof. Maier'), ('Dr. Novak'), ('Ms. Horvath'), ('Mr. Klein')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-15T13:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Prof. Maier', 'StudyBuddy', 'Idea', 10),
  ('Prof. Maier', 'StudyBuddy', 'Execution', 6),
  ('Prof. Maier', 'StudyBuddy', 'Pitch', 3),
  ('Dr. Novak', 'StudyBuddy', 'Idea', 6),
  ('Dr. Novak', 'StudyBuddy', 'Execution', 8),
  ('Dr. Novak', 'StudyBuddy', 'Pitch', 3),
  ('Ms. Horvath', 'StudyBuddy', 'Idea', 8),
  ('Ms. Horvath', 'StudyBuddy', 'Execution', 8),
  ('Ms. Horvath', 'StudyBuddy', 'Pitch', 3),
  ('Mr. Klein', 'StudyBuddy', 'Idea', 8),
  ('Mr. Klein', 'StudyBuddy', 'Execution', 8),
  ('Mr. Klein', 'StudyBuddy', 'Pitch', 3),
  ('Prof. Maier', 'MensaMap', 'Idea', 8),
  ('Prof. Maier', 'MensaMap', 'Execution', 6),
  ('Prof. Maier', 'MensaMap', 'Pitch', 3),
  ('Dr. Novak', 'MensaMap', 'Idea', 4),
  ('Dr. Novak', 'MensaMap', 'Execution', 7),
  ('Dr. Novak', 'MensaMap', 'Pitch', 2),
  ('Ms. Horvath', 'MensaMap', 'Idea', 6),
  ('Ms. Horvath', 'MensaMap', 'Execution', 7),
  ('Ms. Horvath', 'MensaMap', 'Pitch', 2),
  ('Mr. Klein', 'MensaMap', 'Idea', 7),
  ('Mr. Klein', 'MensaMap', 'Execution', 4),
  ('Mr. Klein', 'MensaMap', 'Pitch', 2),
  ('Prof. Maier', 'ParkPal', 'Idea', 8),
  ('Prof. Maier', 'ParkPal', 'Execution', 6),
  ('Prof. Maier', 'ParkPal', 'Pitch', 3),
  ('Dr. Novak', 'ParkPal', 'Idea', 4),
  ('Dr. Novak', 'ParkPal', 'Execution', 7),
  ('Dr. Novak', 'ParkPal', 'Pitch', 2),
  ('Ms. Horvath', 'ParkPal', 'Idea', 6),
  ('Ms. Horvath', 'ParkPal', 'Execution', 7),
  ('Ms. Horvath', 'ParkPal', 'Pitch', 2),
  ('Mr. Klein', 'ParkPal', 'Idea', 7),
  ('Mr. Klein', 'ParkPal', 'Execution', 4),
  ('Mr. Klein', 'ParkPal', 'Pitch', 2),
  ('Prof. Maier', 'ThesisTracker', 'Idea', 6),
  ('Prof. Maier', 'ThesisTracker', 'Execution', 4),
  ('Prof. Maier', 'ThesisTracker', 'Pitch', 2),
  ('Dr. Novak', 'ThesisTracker', 'Idea', 3),
  ('Dr. Novak', 'ThesisTracker', 'Execution', 7),
  ('Dr. Novak', 'ThesisTracker', 'Pitch', 2),
  ('Ms. Horvath', 'ThesisTracker', 'Idea', 7),
  ('Ms. Horvath', 'ThesisTracker', 'Execution', 4),
  ('Ms. Horvath', 'ThesisTracker', 'Pitch', 2),
  ('Mr. Klein', 'ThesisTracker', 'Idea', 3),
  ('Mr. Klein', 'ThesisTracker', 'Execution', 6),
  ('Mr. Klein', 'ThesisTracker', 'Pitch', 2),
  ('Prof. Maier', 'LabLog', 'Idea', 3),
  ('Prof. Maier', 'LabLog', 'Execution', 7),
  ('Prof. Maier', 'LabLog', 'Pitch', 2),
  ('Dr. Novak', 'LabLog', 'Idea', 4),
  ('Dr. Novak', 'LabLog', 'Execution', 2),
  ('Dr. Novak', 'LabLog', 'Pitch', 2),
  ('Ms. Horvath', 'LabLog', 'Idea', 4),
  ('Ms. Horvath', 'LabLog', 'Execution', 4),
  ('Ms. Horvath', 'LabLog', 'Pitch', 2),
  ('Mr. Klein', 'LabLog', 'Idea', 5),
  ('Mr. Klein', 'LabLog', 'Execution', 7),
  ('Mr. Klein', 'LabLog', 'Pitch', 2),
  ('Prof. Maier', 'BikeShare+', 'Idea', 9),
  ('Prof. Maier', 'BikeShare+', 'Execution', 9),
  ('Prof. Maier', 'BikeShare+', 'Pitch', 3),
  ('Dr. Novak', 'BikeShare+', 'Idea', 7),
  ('Dr. Novak', 'BikeShare+', 'Execution', 6),
  ('Dr. Novak', 'BikeShare+', 'Pitch', 3),
  ('Ms. Horvath', 'BikeShare+', 'Idea', 7),
  ('Ms. Horvath', 'BikeShare+', 'Execution', 7),
  ('Ms. Horvath', 'BikeShare+', 'Pitch', 3),
  ('Mr. Klein', 'BikeShare+', 'Idea', 7),
  ('Mr. Klein', 'BikeShare+', 'Execution', 4),
  ('Mr. Klein', 'BikeShare+', 'Pitch', 2),
  ('Prof. Maier', 'Quiet Corner', 'Idea', 1),
  ('Prof. Maier', 'Quiet Corner', 'Execution', 5),
  ('Prof. Maier', 'Quiet Corner', 'Pitch', 2),
  ('Dr. Novak', 'Quiet Corner', 'Idea', 3),
  ('Dr. Novak', 'Quiet Corner', 'Execution', 3),
  ('Dr. Novak', 'Quiet Corner', 'Pitch', 2),
  ('Ms. Horvath', 'Quiet Corner', 'Idea', 4),
  ('Ms. Horvath', 'Quiet Corner', 'Execution', 5),
  ('Ms. Horvath', 'Quiet Corner', 'Pitch', 2),
  ('Mr. Klein', 'Quiet Corner', 'Idea', 5),
  ('Mr. Klein', 'Quiet Corner', 'Execution', 6),
  ('Mr. Klein', 'Quiet Corner', 'Pitch', 2)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;

-- Spring Pitch Battle (open)
INSERT INTO contest (name, created_at, ended_at) VALUES ('Spring Pitch Battle (open)', '2026-12-22T17:00:00.0000000+00:00', NULL);
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO stage (contest_id, position, name, kind, opened_at, closed_at) SELECT contest_id, 1, 'Jury vote', 'jury', '2026-12-22T17:00:00.0000000+00:00', NULL FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Innovation', '', 2, 1, 5, 0),
  ('Feasibility', '', 1, 1, 5, 1),
  ('Pitch', '', 1, 1, 5, 2)) v;
INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('Brewly', 'Craft coffee subscriptions – Nina & Leo', 0),
  ('A Rather Long Team Name to See How It Wraps on Small Screens', 'Five people from three countries', 1),
  ('Q', '', 2),
  ('SolarSnack', 'Vending machines powered by the sun', 3)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-22T17:00:00.0000000+00:00' FROM seed, (VALUES ('Judy'), ('Rick'), ('Mia')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-22T17:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Judy', 'Brewly', 'Innovation', 3),
  ('Judy', 'Brewly', 'Feasibility', 4),
  ('Judy', 'Brewly', 'Pitch', 4),
  ('Rick', 'Brewly', 'Innovation', 3),
  ('Rick', 'Brewly', 'Feasibility', 4),
  ('Mia', 'Brewly', 'Feasibility', 4),
  ('Judy', 'A Rather Long Team Name to See How It Wraps on Small Screens', 'Innovation', 3),
  ('Judy', 'A Rather Long Team Name to See How It Wraps on Small Screens', 'Pitch', 3),
  ('Rick', 'A Rather Long Team Name to See How It Wraps on Small Screens', 'Innovation', 3),
  ('Rick', 'A Rather Long Team Name to See How It Wraps on Small Screens', 'Feasibility', 3),
  ('Mia', 'A Rather Long Team Name to See How It Wraps on Small Screens', 'Feasibility', 3),
  ('Mia', 'A Rather Long Team Name to See How It Wraps on Small Screens', 'Pitch', 3),
  ('Judy', 'Q', 'Innovation', 2),
  ('Judy', 'Q', 'Feasibility', 3),
  ('Judy', 'Q', 'Pitch', 2),
  ('Rick', 'Q', 'Innovation', 2),
  ('Rick', 'Q', 'Feasibility', 3),
  ('Rick', 'Q', 'Pitch', 2),
  ('Mia', 'Q', 'Innovation', 3),
  ('Mia', 'Q', 'Feasibility', 3),
  ('Mia', 'Q', 'Pitch', 3),
  ('Judy', 'SolarSnack', 'Innovation', 4),
  ('Rick', 'SolarSnack', 'Feasibility', 4),
  ('Mia', 'SolarSnack', 'Innovation', 3),
  ('Mia', 'SolarSnack', 'Feasibility', 5),
  ('Mia', 'SolarSnack', 'Pitch', 5)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;
UPDATE stage SET current_team_id = (SELECT t.id FROM team t, seed WHERE t.contest_id = seed.contest_id AND t.title = 'Brewly') WHERE id = (SELECT stage_id FROM seed);

-- City Startup Cup (2 stages): pre-selection (closed, top 3 advance; 3rd place is tied, so 4 teams advance) and final (open)
INSERT INTO contest (name, created_at, ended_at) VALUES ('City Startup Cup (2 stages)', '2026-12-20T16:00:00.0000000+00:00', NULL);
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('Loop', 'Reusable packaging', 0),
  ('Fernweh', 'Train travel planner', 1),
  ('Grain', 'Bakery waste to beer', 2),
  ('Pebble', 'Smart plant pots', 3),
  ('Quill', 'Handwriting tutor', 4),
  ('Tandem', 'Language exchange for seniors', 5)) v;
INSERT INTO stage (contest_id, position, name, kind, advance_rule, advance_value, opened_at, closed_at)
SELECT contest_id, 1, 'Pre-selection', 'jury', 'top', 3, '2026-12-20T16:00:00.0000000+00:00', '2026-12-20T18:00:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Idea', 'Is it new and useful?', 1, 1, 5, 0),
  ('Pitch', 'Clear and convincing?', 1, 1, 5, 1)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-20T16:05:00.0000000+00:00' FROM seed, (VALUES ('Ada'), ('Ben')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-20T17:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Ada', 'Loop', 'Idea', 5), ('Ada', 'Loop', 'Pitch', 4), ('Ben', 'Loop', 'Idea', 5), ('Ben', 'Loop', 'Pitch', 5),
  ('Ada', 'Fernweh', 'Idea', 3), ('Ada', 'Fernweh', 'Pitch', 3), ('Ben', 'Fernweh', 'Idea', 2), ('Ben', 'Fernweh', 'Pitch', 3),
  ('Ada', 'Grain', 'Idea', 4), ('Ada', 'Grain', 'Pitch', 4), ('Ben', 'Grain', 'Idea', 4), ('Ben', 'Grain', 'Pitch', 3),
  ('Ada', 'Pebble', 'Idea', 4), ('Ada', 'Pebble', 'Pitch', 3), ('Ben', 'Pebble', 'Idea', 3), ('Ben', 'Pebble', 'Pitch', 3),
  ('Ada', 'Quill', 'Idea', 3), ('Ada', 'Quill', 'Pitch', 4), ('Ben', 'Quill', 'Idea', 3), ('Ben', 'Quill', 'Pitch', 3),
  ('Ada', 'Tandem', 'Idea', 2), ('Ada', 'Tandem', 'Pitch', 2), ('Ben', 'Tandem', 'Idea', 3), ('Ben', 'Tandem', 'Pitch', 2)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;
-- Final: opened when the pre-selection closed, with Loop (9.5), Grain (7.5), Pebble (6.5) and Quill (6.5, tied 3rd).
INSERT INTO stage (contest_id, position, name, kind, opened_at)
SELECT contest_id, 2, 'Final', 'jury', '2026-12-20T18:00:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Business model', 'Can it make money?', 2, 1, 10, 0),
  ('Team', 'Can they pull it off?', 1, 1, 10, 1)) v;
INSERT INTO stage_team (stage_id, team_id)
SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id AND t.title IN ('Loop', 'Grain', 'Pebble', 'Quill');
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-20T18:10:00.0000000+00:00' FROM seed, (VALUES ('Ada'), ('Cleo'), ('Dan')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-20T18:30:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Ada', 'Loop', 'Business model', 8), ('Ada', 'Loop', 'Team', 9), ('Cleo', 'Loop', 'Business model', 7),
  ('Ada', 'Grain', 'Business model', 9), ('Cleo', 'Grain', 'Business model', 8), ('Cleo', 'Grain', 'Team', 7),
  ('Dan', 'Pebble', 'Business model', 5)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;
UPDATE stage SET current_team_id = (SELECT t.id FROM team t, seed WHERE t.contest_id = seed.contest_id AND t.title = 'Pebble') WHERE id = (SELECT stage_id FROM seed);

DROP TABLE seed;
COMMIT;
