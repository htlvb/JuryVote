-- Demo data for visual checks (presentation, results, contest pages).
-- Run against the dev database:   sqlite3 data/juryvote.db < dev/seed-demo.sql
-- Re-running replaces the demo contests (matched by name); other contests stay untouched.
-- All texts are German, like the website. Single-stage contests use one jury stage; 'Stadt-Startup-Cup (2 Phasen)' has a closed pre-selection and an open final;
-- 'Startup-Nacht Graz (Publikum + Jury)' has a closed public voting stage and an open jury final (30 % public + 70 % jury);
-- 'Open-Air-Pitch (Publikumsvoting, offen)' has a running public stage for the issuing and voting screens.
-- Generated; scores are fixed so the rankings are reproducible.

PRAGMA foreign_keys = ON;
BEGIN;

-- The English names are from earlier versions of this seed, so re-running replaces those too.
DELETE FROM contest WHERE name IN ('Pitch-Abend', 'Österreichische Startup-Innovations-Challenge 2026 – Großes Finale der Regionalausscheidungen Wien, Graz, Linz und Innsbruck', 'Hackathon', 'Uni-Demotag', 'Frühlings-Pitch-Battle (offen)', 'Stadt-Startup-Cup (2 Phasen)', 'Startup-Nacht Graz (Publikum + Jury)', 'Open-Air-Pitch (Publikumsvoting, offen)', 'Pitch Night', 'Austrian Startup Innovation Challenge 2026 – Grand Finale of the Regional Qualifiers Vienna, Graz, Linz and Innsbruck', 'Uni Demo Day', 'Spring Pitch Battle (open)', 'City Startup Cup (2 stages)', 'Startup Night Graz (public + jury)', 'Open Air Pitch (public voting, open)');

CREATE TEMP TABLE seed (contest_id INTEGER, stage_id INTEGER);

-- Pitch-Abend
INSERT INTO contest (name, created_at, ended_at) VALUES ('Pitch-Abend', '2026-12-01T18:00:00.0000000+00:00', '2026-12-01T21:30:00.0000000+00:00');
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO stage (contest_id, position, name, kind, opened_at, closed_at) SELECT contest_id, 1, 'Jurybewertung', 'jury', '2026-12-01T18:00:00.0000000+00:00', '2026-12-01T21:30:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Innovation', 'Wie neu ist die Idee?', 2, 1, 5, 0),
  ('Problem-Lösungs-Fit', 'Löst es ein echtes Problem?', 2, 1, 5, 1),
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
  ('Judy', 'Nova', 'Problem-Lösungs-Fit', 5),
  ('Judy', 'Nova', 'Team', 4),
  ('Rick', 'Nova', 'Innovation', 4),
  ('Rick', 'Nova', 'Problem-Lösungs-Fit', 4),
  ('Rick', 'Nova', 'Team', 4),
  ('Mia', 'Nova', 'Innovation', 5),
  ('Mia', 'Nova', 'Problem-Lösungs-Fit', 5),
  ('Mia', 'Nova', 'Team', 5),
  ('Judy', 'Ink', 'Innovation', 4),
  ('Judy', 'Ink', 'Problem-Lösungs-Fit', 4),
  ('Judy', 'Ink', 'Team', 4),
  ('Rick', 'Ink', 'Innovation', 2),
  ('Rick', 'Ink', 'Problem-Lösungs-Fit', 4),
  ('Rick', 'Ink', 'Team', 4),
  ('Mia', 'Ink', 'Innovation', 4),
  ('Mia', 'Ink', 'Problem-Lösungs-Fit', 2),
  ('Mia', 'Ink', 'Team', 2),
  ('Judy', 'Zap', 'Innovation', 2),
  ('Judy', 'Zap', 'Problem-Lösungs-Fit', 2),
  ('Judy', 'Zap', 'Team', 2),
  ('Rick', 'Zap', 'Innovation', 2),
  ('Rick', 'Zap', 'Problem-Lösungs-Fit', 3),
  ('Rick', 'Zap', 'Team', 2),
  ('Mia', 'Zap', 'Innovation', 2),
  ('Mia', 'Zap', 'Problem-Lösungs-Fit', 2),
  ('Mia', 'Zap', 'Team', 2),
  ('Judy', 'Moss', 'Innovation', 5),
  ('Judy', 'Moss', 'Problem-Lösungs-Fit', 4),
  ('Judy', 'Moss', 'Team', 5),
  ('Rick', 'Moss', 'Innovation', 4),
  ('Rick', 'Moss', 'Problem-Lösungs-Fit', 4),
  ('Rick', 'Moss', 'Team', 4),
  ('Mia', 'Moss', 'Innovation', 4),
  ('Mia', 'Moss', 'Problem-Lösungs-Fit', 4),
  ('Mia', 'Moss', 'Team', 4)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;

-- Österreichische Startup-Innovations-Challenge 2026 – Großes Finale der Regionalausscheidungen Wien, Graz, Linz und Innsbruck
INSERT INTO contest (name, created_at, ended_at) VALUES ('Österreichische Startup-Innovations-Challenge 2026 – Großes Finale der Regionalausscheidungen Wien, Graz, Linz und Innsbruck', '2026-12-05T17:00:00.0000000+00:00', '2026-12-05T22:00:00.0000000+00:00');
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO stage (contest_id, position, name, kind, opened_at, closed_at) SELECT contest_id, 1, 'Jurybewertung', 'jury', '2026-12-05T17:00:00.0000000+00:00', '2026-12-05T22:00:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Innovation & Kreativität', '', 2, 2, 4, 0),
  ('Problem-Lösungs-Fit', '', 2, 2, 4, 1),
  ('Marktpotenzial', 'Größe und Zugänglichkeit des Markts', 1.5, 0, 10, 2),
  ('Präsentation', '', 1, 1, 5, 3)) v;
INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('GreenGrid Energy', 'Anna Huber, Lukas Gruber & Sophie Wagner', 0),
  ('MedTrack Pro', 'Elias Bauer & Lena Pichler', 1),
  ('Alpen Logistik', 'Felix Moser, Hannah Steiner, Jakob Hofer & Clara Leitner', 2),
  ('FarmSense', 'David Berger', 3),
  ('CodeCraft Akademie', 'Marie Fuchs & Paul Eder', 4)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-05T17:00:00.0000000+00:00' FROM seed, (VALUES ('Dr. Andrea Lang'), ('Thomas Brunner'), ('Sabine Koller'), ('Martin Wimmer'), ('Eva Schwarz')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-05T17:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Dr. Andrea Lang', 'GreenGrid Energy', 'Innovation & Kreativität', 3),
  ('Dr. Andrea Lang', 'GreenGrid Energy', 'Problem-Lösungs-Fit', 3),
  ('Dr. Andrea Lang', 'GreenGrid Energy', 'Marktpotenzial', 7),
  ('Dr. Andrea Lang', 'GreenGrid Energy', 'Präsentation', 5),
  ('Thomas Brunner', 'GreenGrid Energy', 'Innovation & Kreativität', 3),
  ('Thomas Brunner', 'GreenGrid Energy', 'Problem-Lösungs-Fit', 4),
  ('Thomas Brunner', 'GreenGrid Energy', 'Marktpotenzial', 9),
  ('Thomas Brunner', 'GreenGrid Energy', 'Präsentation', 3),
  ('Sabine Koller', 'GreenGrid Energy', 'Innovation & Kreativität', 4),
  ('Sabine Koller', 'GreenGrid Energy', 'Problem-Lösungs-Fit', 4),
  ('Sabine Koller', 'GreenGrid Energy', 'Marktpotenzial', 5),
  ('Sabine Koller', 'GreenGrid Energy', 'Präsentation', 4),
  ('Martin Wimmer', 'GreenGrid Energy', 'Innovation & Kreativität', 4),
  ('Martin Wimmer', 'GreenGrid Energy', 'Problem-Lösungs-Fit', 3),
  ('Martin Wimmer', 'GreenGrid Energy', 'Marktpotenzial', 9),
  ('Martin Wimmer', 'GreenGrid Energy', 'Präsentation', 4),
  ('Eva Schwarz', 'GreenGrid Energy', 'Innovation & Kreativität', 3),
  ('Eva Schwarz', 'GreenGrid Energy', 'Problem-Lösungs-Fit', 4),
  ('Eva Schwarz', 'GreenGrid Energy', 'Marktpotenzial', 9),
  ('Eva Schwarz', 'GreenGrid Energy', 'Präsentation', 5),
  ('Dr. Andrea Lang', 'MedTrack Pro', 'Innovation & Kreativität', 4),
  ('Dr. Andrea Lang', 'MedTrack Pro', 'Problem-Lösungs-Fit', 3),
  ('Dr. Andrea Lang', 'MedTrack Pro', 'Marktpotenzial', 7),
  ('Dr. Andrea Lang', 'MedTrack Pro', 'Präsentation', 3),
  ('Thomas Brunner', 'MedTrack Pro', 'Innovation & Kreativität', 3),
  ('Thomas Brunner', 'MedTrack Pro', 'Problem-Lösungs-Fit', 3),
  ('Thomas Brunner', 'MedTrack Pro', 'Marktpotenzial', 6),
  ('Thomas Brunner', 'MedTrack Pro', 'Präsentation', 3),
  ('Sabine Koller', 'MedTrack Pro', 'Innovation & Kreativität', 3),
  ('Sabine Koller', 'MedTrack Pro', 'Problem-Lösungs-Fit', 3),
  ('Sabine Koller', 'MedTrack Pro', 'Marktpotenzial', 8),
  ('Sabine Koller', 'MedTrack Pro', 'Präsentation', 2),
  ('Martin Wimmer', 'MedTrack Pro', 'Innovation & Kreativität', 3),
  ('Martin Wimmer', 'MedTrack Pro', 'Problem-Lösungs-Fit', 3),
  ('Martin Wimmer', 'MedTrack Pro', 'Marktpotenzial', 9),
  ('Martin Wimmer', 'MedTrack Pro', 'Präsentation', 4),
  ('Eva Schwarz', 'MedTrack Pro', 'Innovation & Kreativität', 3),
  ('Eva Schwarz', 'MedTrack Pro', 'Problem-Lösungs-Fit', 3),
  ('Eva Schwarz', 'MedTrack Pro', 'Marktpotenzial', 7),
  ('Eva Schwarz', 'MedTrack Pro', 'Präsentation', 3),
  ('Dr. Andrea Lang', 'Alpen Logistik', 'Innovation & Kreativität', 3),
  ('Dr. Andrea Lang', 'Alpen Logistik', 'Problem-Lösungs-Fit', 3),
  ('Dr. Andrea Lang', 'Alpen Logistik', 'Marktpotenzial', 7),
  ('Dr. Andrea Lang', 'Alpen Logistik', 'Präsentation', 3),
  ('Thomas Brunner', 'Alpen Logistik', 'Innovation & Kreativität', 3),
  ('Thomas Brunner', 'Alpen Logistik', 'Problem-Lösungs-Fit', 3),
  ('Thomas Brunner', 'Alpen Logistik', 'Marktpotenzial', 7),
  ('Thomas Brunner', 'Alpen Logistik', 'Präsentation', 3),
  ('Sabine Koller', 'Alpen Logistik', 'Innovation & Kreativität', 3),
  ('Sabine Koller', 'Alpen Logistik', 'Problem-Lösungs-Fit', 3),
  ('Sabine Koller', 'Alpen Logistik', 'Marktpotenzial', 3),
  ('Sabine Koller', 'Alpen Logistik', 'Präsentation', 4),
  ('Martin Wimmer', 'Alpen Logistik', 'Innovation & Kreativität', 3),
  ('Martin Wimmer', 'Alpen Logistik', 'Problem-Lösungs-Fit', 3),
  ('Martin Wimmer', 'Alpen Logistik', 'Marktpotenzial', 2),
  ('Martin Wimmer', 'Alpen Logistik', 'Präsentation', 3),
  ('Eva Schwarz', 'Alpen Logistik', 'Innovation & Kreativität', 3),
  ('Eva Schwarz', 'Alpen Logistik', 'Problem-Lösungs-Fit', 2),
  ('Eva Schwarz', 'Alpen Logistik', 'Marktpotenzial', 5),
  ('Eva Schwarz', 'Alpen Logistik', 'Präsentation', 4),
  ('Dr. Andrea Lang', 'FarmSense', 'Innovation & Kreativität', 3),
  ('Dr. Andrea Lang', 'FarmSense', 'Problem-Lösungs-Fit', 4),
  ('Dr. Andrea Lang', 'FarmSense', 'Marktpotenzial', 8),
  ('Dr. Andrea Lang', 'FarmSense', 'Präsentation', 4),
  ('Thomas Brunner', 'FarmSense', 'Innovation & Kreativität', 3),
  ('Thomas Brunner', 'FarmSense', 'Problem-Lösungs-Fit', 4),
  ('Thomas Brunner', 'FarmSense', 'Marktpotenzial', 7),
  ('Thomas Brunner', 'FarmSense', 'Präsentation', 4),
  ('Sabine Koller', 'FarmSense', 'Innovation & Kreativität', 3),
  ('Sabine Koller', 'FarmSense', 'Problem-Lösungs-Fit', 3),
  ('Sabine Koller', 'FarmSense', 'Marktpotenzial', 9),
  ('Sabine Koller', 'FarmSense', 'Präsentation', 4),
  ('Martin Wimmer', 'FarmSense', 'Innovation & Kreativität', 3),
  ('Martin Wimmer', 'FarmSense', 'Problem-Lösungs-Fit', 4),
  ('Martin Wimmer', 'FarmSense', 'Marktpotenzial', 9),
  ('Martin Wimmer', 'FarmSense', 'Präsentation', 4),
  ('Eva Schwarz', 'FarmSense', 'Innovation & Kreativität', 3),
  ('Eva Schwarz', 'FarmSense', 'Problem-Lösungs-Fit', 3),
  ('Eva Schwarz', 'FarmSense', 'Marktpotenzial', 7),
  ('Eva Schwarz', 'FarmSense', 'Präsentation', 4),
  ('Dr. Andrea Lang', 'CodeCraft Akademie', 'Innovation & Kreativität', 3),
  ('Dr. Andrea Lang', 'CodeCraft Akademie', 'Problem-Lösungs-Fit', 2),
  ('Dr. Andrea Lang', 'CodeCraft Akademie', 'Marktpotenzial', 6),
  ('Dr. Andrea Lang', 'CodeCraft Akademie', 'Präsentation', 2),
  ('Thomas Brunner', 'CodeCraft Akademie', 'Innovation & Kreativität', 3),
  ('Thomas Brunner', 'CodeCraft Akademie', 'Problem-Lösungs-Fit', 3),
  ('Thomas Brunner', 'CodeCraft Akademie', 'Marktpotenzial', 6),
  ('Thomas Brunner', 'CodeCraft Akademie', 'Präsentation', 3),
  ('Sabine Koller', 'CodeCraft Akademie', 'Innovation & Kreativität', 3),
  ('Sabine Koller', 'CodeCraft Akademie', 'Problem-Lösungs-Fit', 3),
  ('Sabine Koller', 'CodeCraft Akademie', 'Marktpotenzial', 4),
  ('Sabine Koller', 'CodeCraft Akademie', 'Präsentation', 3),
  ('Martin Wimmer', 'CodeCraft Akademie', 'Innovation & Kreativität', 3),
  ('Martin Wimmer', 'CodeCraft Akademie', 'Problem-Lösungs-Fit', 3),
  ('Martin Wimmer', 'CodeCraft Akademie', 'Marktpotenzial', 5),
  ('Martin Wimmer', 'CodeCraft Akademie', 'Präsentation', 3),
  ('Eva Schwarz', 'CodeCraft Akademie', 'Innovation & Kreativität', 3),
  ('Eva Schwarz', 'CodeCraft Akademie', 'Problem-Lösungs-Fit', 3),
  ('Eva Schwarz', 'CodeCraft Akademie', 'Marktpotenzial', 7),
  ('Eva Schwarz', 'CodeCraft Akademie', 'Präsentation', 3)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;

-- Hackathon
INSERT INTO contest (name, created_at, ended_at) VALUES ('Hackathon', '2026-12-10T09:00:00.0000000+00:00', '2026-12-11T17:00:00.0000000+00:00');
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO stage (contest_id, position, name, kind, opened_at, closed_at) SELECT contest_id, 1, 'Jurybewertung', 'jury', '2026-12-10T09:00:00.0000000+00:00', '2026-12-11T17:00:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Technische Tiefe', '', 2, 0, 5, 0),
  ('Nutzen', '', 1, 0, 5, 1),
  ('Spaß', '', 1, 0, 5, 2)) v;
INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('Der unglaublich überentwickelte smarte Kühlschrank, der Milch bestellt, bevor du weißt, dass du welche brauchst', 'Maximilian Oberhofer-Steinbichler, Anna-Katharina Weissenböck, Johannes Pfeifenberger, Theresa Mayrhofer-Lindner, Konstantin Wolfsgruber, Magdalena Achleitner', 0),
  ('Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Solo', 1),
  ('X', '', 2),
  ('Quanten-Blockchain-KI für nachhaltige Haustierpflege (jetzt mit NFTs)', 'Vierer-Team – wir haben uns gestern beim Kaffeeautomaten kennengelernt und beschlossen, gemeinsam die Zukunft der Fellpflege zu bauen', 3)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-10T09:00:00.0000000+00:00' FROM seed, (VALUES ('Alex'), ('Sam'), ('Kim')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-10T09:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Alex', 'Der unglaublich überentwickelte smarte Kühlschrank, der Milch bestellt, bevor du weißt, dass du welche brauchst', 'Technische Tiefe', 4),
  ('Alex', 'Der unglaublich überentwickelte smarte Kühlschrank, der Milch bestellt, bevor du weißt, dass du welche brauchst', 'Nutzen', 4),
  ('Alex', 'Der unglaublich überentwickelte smarte Kühlschrank, der Milch bestellt, bevor du weißt, dass du welche brauchst', 'Spaß', 4),
  ('Sam', 'Der unglaublich überentwickelte smarte Kühlschrank, der Milch bestellt, bevor du weißt, dass du welche brauchst', 'Technische Tiefe', 5),
  ('Sam', 'Der unglaublich überentwickelte smarte Kühlschrank, der Milch bestellt, bevor du weißt, dass du welche brauchst', 'Nutzen', 4),
  ('Sam', 'Der unglaublich überentwickelte smarte Kühlschrank, der Milch bestellt, bevor du weißt, dass du welche brauchst', 'Spaß', 5),
  ('Kim', 'Der unglaublich überentwickelte smarte Kühlschrank, der Milch bestellt, bevor du weißt, dass du welche brauchst', 'Technische Tiefe', 5),
  ('Kim', 'Der unglaublich überentwickelte smarte Kühlschrank, der Milch bestellt, bevor du weißt, dass du welche brauchst', 'Nutzen', 2),
  ('Kim', 'Der unglaublich überentwickelte smarte Kühlschrank, der Milch bestellt, bevor du weißt, dass du welche brauchst', 'Spaß', 3),
  ('Alex', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Technische Tiefe', 3),
  ('Alex', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Nutzen', 3),
  ('Alex', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Spaß', 3),
  ('Sam', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Technische Tiefe', 2),
  ('Sam', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Nutzen', 3),
  ('Sam', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Spaß', 3),
  ('Kim', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Technische Tiefe', 2),
  ('Kim', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Nutzen', 5),
  ('Kim', 'Donaudampfschifffahrtsgesellschaftskapitänsmützenhersteller', 'Spaß', 3),
  ('Alex', 'X', 'Technische Tiefe', 1),
  ('Alex', 'X', 'Nutzen', 1),
  ('Alex', 'X', 'Spaß', 1),
  ('Sam', 'X', 'Technische Tiefe', 1),
  ('Sam', 'X', 'Nutzen', 0),
  ('Sam', 'X', 'Spaß', 1),
  ('Kim', 'X', 'Technische Tiefe', 2),
  ('Kim', 'X', 'Nutzen', 0),
  ('Kim', 'X', 'Spaß', 1),
  ('Alex', 'Quanten-Blockchain-KI für nachhaltige Haustierpflege (jetzt mit NFTs)', 'Technische Tiefe', 4),
  ('Alex', 'Quanten-Blockchain-KI für nachhaltige Haustierpflege (jetzt mit NFTs)', 'Nutzen', 4),
  ('Alex', 'Quanten-Blockchain-KI für nachhaltige Haustierpflege (jetzt mit NFTs)', 'Spaß', 5),
  ('Sam', 'Quanten-Blockchain-KI für nachhaltige Haustierpflege (jetzt mit NFTs)', 'Technische Tiefe', 2),
  ('Sam', 'Quanten-Blockchain-KI für nachhaltige Haustierpflege (jetzt mit NFTs)', 'Nutzen', 3),
  ('Sam', 'Quanten-Blockchain-KI für nachhaltige Haustierpflege (jetzt mit NFTs)', 'Spaß', 3),
  ('Kim', 'Quanten-Blockchain-KI für nachhaltige Haustierpflege (jetzt mit NFTs)', 'Technische Tiefe', 4),
  ('Kim', 'Quanten-Blockchain-KI für nachhaltige Haustierpflege (jetzt mit NFTs)', 'Nutzen', 4),
  ('Kim', 'Quanten-Blockchain-KI für nachhaltige Haustierpflege (jetzt mit NFTs)', 'Spaß', 1)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;

-- Uni-Demotag
INSERT INTO contest (name, created_at, ended_at) VALUES ('Uni-Demotag', '2026-12-15T13:00:00.0000000+00:00', '2026-12-15T18:00:00.0000000+00:00');
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO stage (contest_id, position, name, kind, opened_at, closed_at) SELECT contest_id, 1, 'Jurybewertung', 'jury', '2026-12-15T13:00:00.0000000+00:00', '2026-12-15T18:00:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Idee', '', 1, 0, 10, 0),
  ('Umsetzung', '', 1.5, 0, 10, 1),
  ('Pitch', '', 0.5, 1, 3, 2)) v;
INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('StudyBuddy', 'Informatik, 3. Semester', 0),
  ('MensaMap', 'Lea & Tim', 1),
  ('ParkPal', 'Noah & Emma', 2),
  ('ThesisTracker', 'Ben', 3),
  ('LabLog', 'Chemie, Gruppe B', 4),
  ('BikeShare+', 'Mila, Jonas & Ida', 5),
  ('Stilles Eck', 'Lukas', 6),
  ('Geisterteam', 'angemeldet, nie gepitcht', 7)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-15T13:00:00.0000000+00:00' FROM seed, (VALUES ('Prof. Maier'), ('Dr. Novak'), ('Frau Horvath'), ('Herr Klein')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-15T13:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Prof. Maier', 'StudyBuddy', 'Idee', 10),
  ('Prof. Maier', 'StudyBuddy', 'Umsetzung', 6),
  ('Prof. Maier', 'StudyBuddy', 'Pitch', 3),
  ('Dr. Novak', 'StudyBuddy', 'Idee', 6),
  ('Dr. Novak', 'StudyBuddy', 'Umsetzung', 8),
  ('Dr. Novak', 'StudyBuddy', 'Pitch', 3),
  ('Frau Horvath', 'StudyBuddy', 'Idee', 8),
  ('Frau Horvath', 'StudyBuddy', 'Umsetzung', 8),
  ('Frau Horvath', 'StudyBuddy', 'Pitch', 3),
  ('Herr Klein', 'StudyBuddy', 'Idee', 8),
  ('Herr Klein', 'StudyBuddy', 'Umsetzung', 8),
  ('Herr Klein', 'StudyBuddy', 'Pitch', 3),
  ('Prof. Maier', 'MensaMap', 'Idee', 8),
  ('Prof. Maier', 'MensaMap', 'Umsetzung', 6),
  ('Prof. Maier', 'MensaMap', 'Pitch', 3),
  ('Dr. Novak', 'MensaMap', 'Idee', 4),
  ('Dr. Novak', 'MensaMap', 'Umsetzung', 7),
  ('Dr. Novak', 'MensaMap', 'Pitch', 2),
  ('Frau Horvath', 'MensaMap', 'Idee', 6),
  ('Frau Horvath', 'MensaMap', 'Umsetzung', 7),
  ('Frau Horvath', 'MensaMap', 'Pitch', 2),
  ('Herr Klein', 'MensaMap', 'Idee', 7),
  ('Herr Klein', 'MensaMap', 'Umsetzung', 4),
  ('Herr Klein', 'MensaMap', 'Pitch', 2),
  ('Prof. Maier', 'ParkPal', 'Idee', 8),
  ('Prof. Maier', 'ParkPal', 'Umsetzung', 6),
  ('Prof. Maier', 'ParkPal', 'Pitch', 3),
  ('Dr. Novak', 'ParkPal', 'Idee', 4),
  ('Dr. Novak', 'ParkPal', 'Umsetzung', 7),
  ('Dr. Novak', 'ParkPal', 'Pitch', 2),
  ('Frau Horvath', 'ParkPal', 'Idee', 6),
  ('Frau Horvath', 'ParkPal', 'Umsetzung', 7),
  ('Frau Horvath', 'ParkPal', 'Pitch', 2),
  ('Herr Klein', 'ParkPal', 'Idee', 7),
  ('Herr Klein', 'ParkPal', 'Umsetzung', 4),
  ('Herr Klein', 'ParkPal', 'Pitch', 2),
  ('Prof. Maier', 'ThesisTracker', 'Idee', 6),
  ('Prof. Maier', 'ThesisTracker', 'Umsetzung', 4),
  ('Prof. Maier', 'ThesisTracker', 'Pitch', 2),
  ('Dr. Novak', 'ThesisTracker', 'Idee', 3),
  ('Dr. Novak', 'ThesisTracker', 'Umsetzung', 7),
  ('Dr. Novak', 'ThesisTracker', 'Pitch', 2),
  ('Frau Horvath', 'ThesisTracker', 'Idee', 7),
  ('Frau Horvath', 'ThesisTracker', 'Umsetzung', 4),
  ('Frau Horvath', 'ThesisTracker', 'Pitch', 2),
  ('Herr Klein', 'ThesisTracker', 'Idee', 3),
  ('Herr Klein', 'ThesisTracker', 'Umsetzung', 6),
  ('Herr Klein', 'ThesisTracker', 'Pitch', 2),
  ('Prof. Maier', 'LabLog', 'Idee', 3),
  ('Prof. Maier', 'LabLog', 'Umsetzung', 7),
  ('Prof. Maier', 'LabLog', 'Pitch', 2),
  ('Dr. Novak', 'LabLog', 'Idee', 4),
  ('Dr. Novak', 'LabLog', 'Umsetzung', 2),
  ('Dr. Novak', 'LabLog', 'Pitch', 2),
  ('Frau Horvath', 'LabLog', 'Idee', 4),
  ('Frau Horvath', 'LabLog', 'Umsetzung', 4),
  ('Frau Horvath', 'LabLog', 'Pitch', 2),
  ('Herr Klein', 'LabLog', 'Idee', 5),
  ('Herr Klein', 'LabLog', 'Umsetzung', 7),
  ('Herr Klein', 'LabLog', 'Pitch', 2),
  ('Prof. Maier', 'BikeShare+', 'Idee', 9),
  ('Prof. Maier', 'BikeShare+', 'Umsetzung', 9),
  ('Prof. Maier', 'BikeShare+', 'Pitch', 3),
  ('Dr. Novak', 'BikeShare+', 'Idee', 7),
  ('Dr. Novak', 'BikeShare+', 'Umsetzung', 6),
  ('Dr. Novak', 'BikeShare+', 'Pitch', 3),
  ('Frau Horvath', 'BikeShare+', 'Idee', 7),
  ('Frau Horvath', 'BikeShare+', 'Umsetzung', 7),
  ('Frau Horvath', 'BikeShare+', 'Pitch', 3),
  ('Herr Klein', 'BikeShare+', 'Idee', 7),
  ('Herr Klein', 'BikeShare+', 'Umsetzung', 4),
  ('Herr Klein', 'BikeShare+', 'Pitch', 2),
  ('Prof. Maier', 'Stilles Eck', 'Idee', 1),
  ('Prof. Maier', 'Stilles Eck', 'Umsetzung', 5),
  ('Prof. Maier', 'Stilles Eck', 'Pitch', 2),
  ('Dr. Novak', 'Stilles Eck', 'Idee', 3),
  ('Dr. Novak', 'Stilles Eck', 'Umsetzung', 3),
  ('Dr. Novak', 'Stilles Eck', 'Pitch', 2),
  ('Frau Horvath', 'Stilles Eck', 'Idee', 4),
  ('Frau Horvath', 'Stilles Eck', 'Umsetzung', 5),
  ('Frau Horvath', 'Stilles Eck', 'Pitch', 2),
  ('Herr Klein', 'Stilles Eck', 'Idee', 5),
  ('Herr Klein', 'Stilles Eck', 'Umsetzung', 6),
  ('Herr Klein', 'Stilles Eck', 'Pitch', 2)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;

-- Frühlings-Pitch-Battle (offen)
INSERT INTO contest (name, created_at, ended_at) VALUES ('Frühlings-Pitch-Battle (offen)', '2026-12-22T17:00:00.0000000+00:00', NULL);
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO stage (contest_id, position, name, kind, opened_at, closed_at) SELECT contest_id, 1, 'Jurybewertung', 'jury', '2026-12-22T17:00:00.0000000+00:00', NULL FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Innovation', '', 2, 1, 5, 0),
  ('Machbarkeit', '', 1, 1, 5, 1),
  ('Pitch', '', 1, 1, 5, 2)) v;
INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('Brewly', 'Kaffee-Abo von kleinen Röstereien – Nina & Leo', 0),
  ('Ein ziemlich langer Teamname, um zu sehen, wie er auf kleinen Bildschirmen umbricht', 'Fünf Leute aus drei Ländern', 1),
  ('Q', '', 2),
  ('SolarSnack', 'Snackautomaten mit Sonnenstrom', 3)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-22T17:00:00.0000000+00:00' FROM seed, (VALUES ('Judy'), ('Rick'), ('Mia')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-22T17:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Judy', 'Brewly', 'Innovation', 3),
  ('Judy', 'Brewly', 'Machbarkeit', 4),
  ('Judy', 'Brewly', 'Pitch', 4),
  ('Rick', 'Brewly', 'Innovation', 3),
  ('Rick', 'Brewly', 'Machbarkeit', 4),
  ('Mia', 'Brewly', 'Machbarkeit', 4),
  ('Judy', 'Ein ziemlich langer Teamname, um zu sehen, wie er auf kleinen Bildschirmen umbricht', 'Innovation', 3),
  ('Judy', 'Ein ziemlich langer Teamname, um zu sehen, wie er auf kleinen Bildschirmen umbricht', 'Pitch', 3),
  ('Rick', 'Ein ziemlich langer Teamname, um zu sehen, wie er auf kleinen Bildschirmen umbricht', 'Innovation', 3),
  ('Rick', 'Ein ziemlich langer Teamname, um zu sehen, wie er auf kleinen Bildschirmen umbricht', 'Machbarkeit', 3),
  ('Mia', 'Ein ziemlich langer Teamname, um zu sehen, wie er auf kleinen Bildschirmen umbricht', 'Machbarkeit', 3),
  ('Mia', 'Ein ziemlich langer Teamname, um zu sehen, wie er auf kleinen Bildschirmen umbricht', 'Pitch', 3),
  ('Judy', 'Q', 'Innovation', 2),
  ('Judy', 'Q', 'Machbarkeit', 3),
  ('Judy', 'Q', 'Pitch', 2),
  ('Rick', 'Q', 'Innovation', 2),
  ('Rick', 'Q', 'Machbarkeit', 3),
  ('Rick', 'Q', 'Pitch', 2),
  ('Mia', 'Q', 'Innovation', 3),
  ('Mia', 'Q', 'Machbarkeit', 3),
  ('Mia', 'Q', 'Pitch', 3),
  ('Judy', 'SolarSnack', 'Innovation', 4),
  ('Rick', 'SolarSnack', 'Machbarkeit', 4),
  ('Mia', 'SolarSnack', 'Innovation', 3),
  ('Mia', 'SolarSnack', 'Machbarkeit', 5),
  ('Mia', 'SolarSnack', 'Pitch', 5)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;
UPDATE stage SET current_team_id = (SELECT t.id FROM team t, seed WHERE t.contest_id = seed.contest_id AND t.title = 'Brewly') WHERE id = (SELECT stage_id FROM seed);

-- Stadt-Startup-Cup (2 Phasen): pre-selection (closed, top 3 advance; 3rd place is tied, so 4 teams advance) and final (open)
INSERT INTO contest (name, created_at, ended_at) VALUES ('Stadt-Startup-Cup (2 Phasen)', '2026-12-20T16:00:00.0000000+00:00', NULL);
DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());
INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('Loop', 'Mehrwegverpackungen', 0),
  ('Fernweh', 'Zugreiseplaner', 1),
  ('Grain', 'Bier aus Brotresten', 2),
  ('Pebble', 'Smarte Blumentöpfe', 3),
  ('Quill', 'Handschrift-Trainer', 4),
  ('Tandem', 'Sprachtausch für Ältere', 5)) v;
INSERT INTO stage (contest_id, position, name, kind, advance_rule, advance_value, opened_at, closed_at)
SELECT contest_id, 1, 'Vorauswahl', 'jury', 'top', 3, '2026-12-20T16:00:00.0000000+00:00', '2026-12-20T18:00:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Idee', 'Ist es neu und nützlich?', 1, 1, 5, 0),
  ('Pitch', 'Klar und überzeugend?', 1, 1, 5, 1)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-20T16:05:00.0000000+00:00' FROM seed, (VALUES ('Ada'), ('Ben')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-20T17:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Ada', 'Loop', 'Idee', 5), ('Ada', 'Loop', 'Pitch', 4), ('Ben', 'Loop', 'Idee', 5), ('Ben', 'Loop', 'Pitch', 5),
  ('Ada', 'Fernweh', 'Idee', 3), ('Ada', 'Fernweh', 'Pitch', 3), ('Ben', 'Fernweh', 'Idee', 2), ('Ben', 'Fernweh', 'Pitch', 3),
  ('Ada', 'Grain', 'Idee', 4), ('Ada', 'Grain', 'Pitch', 4), ('Ben', 'Grain', 'Idee', 4), ('Ben', 'Grain', 'Pitch', 3),
  ('Ada', 'Pebble', 'Idee', 4), ('Ada', 'Pebble', 'Pitch', 3), ('Ben', 'Pebble', 'Idee', 3), ('Ben', 'Pebble', 'Pitch', 3),
  ('Ada', 'Quill', 'Idee', 3), ('Ada', 'Quill', 'Pitch', 4), ('Ben', 'Quill', 'Idee', 3), ('Ben', 'Quill', 'Pitch', 3),
  ('Ada', 'Tandem', 'Idee', 2), ('Ada', 'Tandem', 'Pitch', 2), ('Ben', 'Tandem', 'Idee', 3), ('Ben', 'Tandem', 'Pitch', 2)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;
-- Final: opened when the pre-selection closed, with Loop (9.5), Grain (7.5), Pebble (6.5) and Quill (6.5, tied 3rd).
INSERT INTO stage (contest_id, position, name, kind, opened_at)
SELECT contest_id, 2, 'Finale', 'jury', '2026-12-20T18:00:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Geschäftsmodell', 'Lässt sich damit Geld verdienen?', 2, 1, 10, 0),
  ('Team', 'Schaffen sie das?', 1, 1, 10, 1)) v;
INSERT INTO stage_team (stage_id, team_id)
SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id AND t.title IN ('Loop', 'Grain', 'Pebble', 'Quill');
INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-20T18:10:00.0000000+00:00' FROM seed, (VALUES ('Ada'), ('Cleo'), ('Dan')) v;
INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-20T18:30:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Ada', 'Loop', 'Geschäftsmodell', 8), ('Ada', 'Loop', 'Team', 9), ('Cleo', 'Loop', 'Geschäftsmodell', 7),
  ('Ada', 'Grain', 'Geschäftsmodell', 9), ('Cleo', 'Grain', 'Geschäftsmodell', 8), ('Cleo', 'Grain', 'Team', 7),
  ('Dan', 'Pebble', 'Geschäftsmodell', 5)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;
UPDATE stage SET current_team_id = (SELECT t.id FROM team t, seed WHERE t.contest_id = seed.contest_id AND t.title = 'Pebble') WHERE id = (SELECT stage_id FROM seed);


-- Startup-Nacht Graz (Publikum + Jury): public voting (closed, 48 voters, top 5 advance: Pebble 29, Nimbus 28, Loop 27, Grain 27, Fernweh 19)
-- and an open jury final ranked 30 % public + 70 % jury.

INSERT INTO contest (name, created_at, ended_at) VALUES ('Startup-Nacht Graz (Publikum + Jury)', '2026-12-23T18:00:00.0000000+00:00', NULL);

DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());

INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('Loop', 'Mehrwegverpackungen', 0),
  ('Grain', 'Bier aus Brotresten', 1),
  ('Pebble', 'Smarte Blumentöpfe', 2),
  ('Quill', 'Handschrift-Trainer', 3),
  ('Nimbus', 'Wetter für die Landwirtschaft', 4),
  ('Tandem', 'Lastenräder zum Teilen', 5),
  ('Fernweh', 'Zugreiseplaner', 6),
  ('Mosaik', 'Fliesen aus Altglas', 7),
  ('Kiosk', 'Selbstbedienungsläden fürs Dorf', 8),
  ('Echo', 'Hörtests für zuhause', 9)) v;

INSERT INTO stage (contest_id, position, name, kind, advance_rule, advance_value, opened_at, closed_at, public_results)
SELECT contest_id, 1, 'Publikumsvoting', 'public', 'top', 5, '2026-12-23T18:00:00.0000000+00:00', '2026-12-23T19:30:00.0000000+00:00', 1 FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO vote_option (stage_id, name, points, max_count, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Favorit', 1, 3, 0),
  ('Topfavorit', 2, 1, 1)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
-- 48 voters (ids in creation order)
WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 48)
INSERT INTO voter (stage_id, created_at) SELECT stage_id, '2026-12-23T18:00:00.0000000+00:00' FROM seed, n;
INSERT INTO public_vote (voter_id, team_id, option_id, updated_at)
SELECT v.id, t.id, o.id, '2026-12-23T18:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  (1, 'Loop', 'Topfavorit'), (1, 'Quill', 'Favorit'), (1, 'Kiosk', 'Favorit'), (1, 'Grain', 'Favorit'),
  (2, 'Nimbus', 'Topfavorit'), (2, 'Pebble', 'Favorit'), (2, 'Mosaik', 'Favorit'), (2, 'Fernweh', 'Favorit'),
  (3, 'Tandem', 'Topfavorit'), (4, 'Pebble', 'Topfavorit'), (4, 'Fernweh', 'Favorit'), (4, 'Nimbus', 'Favorit'),
  (5, 'Pebble', 'Topfavorit'), (5, 'Echo', 'Favorit'), (5, 'Tandem', 'Favorit'), (5, 'Nimbus', 'Favorit'),
  (6, 'Grain', 'Topfavorit'), (6, 'Nimbus', 'Favorit'), (6, 'Pebble', 'Favorit'), (6, 'Kiosk', 'Favorit'),
  (7, 'Tandem', 'Topfavorit'), (7, 'Grain', 'Favorit'), (7, 'Mosaik', 'Favorit'), (7, 'Pebble', 'Favorit'),
  (8, 'Pebble', 'Topfavorit'), (8, 'Nimbus', 'Favorit'), (8, 'Quill', 'Favorit'), (8, 'Loop', 'Favorit'),
  (9, 'Fernweh', 'Topfavorit'), (9, 'Kiosk', 'Favorit'), (9, 'Pebble', 'Favorit'), (9, 'Quill', 'Favorit'),
  (10, 'Nimbus', 'Topfavorit'), (10, 'Echo', 'Favorit'), (10, 'Quill', 'Favorit'), (10, 'Fernweh', 'Favorit'),
  (11, 'Grain', 'Topfavorit'), (12, 'Tandem', 'Topfavorit'), (13, 'Nimbus', 'Topfavorit'), (13, 'Pebble', 'Favorit'),
  (13, 'Quill', 'Favorit'), (13, 'Echo', 'Favorit'), (14, 'Grain', 'Topfavorit'), (14, 'Pebble', 'Favorit'),
  (14, 'Echo', 'Favorit'), (14, 'Nimbus', 'Favorit'), (15, 'Quill', 'Topfavorit'), (15, 'Kiosk', 'Favorit'),
  (15, 'Pebble', 'Favorit'), (16, 'Loop', 'Topfavorit'), (16, 'Kiosk', 'Favorit'), (16, 'Echo', 'Favorit'),
  (16, 'Fernweh', 'Favorit'), (17, 'Pebble', 'Topfavorit'), (17, 'Grain', 'Favorit'), (17, 'Tandem', 'Favorit'),
  (17, 'Quill', 'Favorit'), (18, 'Fernweh', 'Topfavorit'), (18, 'Nimbus', 'Favorit'), (18, 'Echo', 'Favorit'),
  (19, 'Pebble', 'Topfavorit'), (19, 'Fernweh', 'Favorit'), (19, 'Tandem', 'Favorit'), (20, 'Pebble', 'Topfavorit'),
  (21, 'Nimbus', 'Topfavorit'), (21, 'Echo', 'Favorit'), (21, 'Pebble', 'Favorit'), (21, 'Grain', 'Favorit'),
  (22, 'Loop', 'Topfavorit'), (23, 'Nimbus', 'Topfavorit'), (23, 'Grain', 'Favorit'), (23, 'Loop', 'Favorit'),
  (24, 'Loop', 'Topfavorit'), (24, 'Grain', 'Favorit'), (24, 'Nimbus', 'Favorit'), (24, 'Fernweh', 'Favorit'),
  (25, 'Tandem', 'Topfavorit'), (25, 'Echo', 'Favorit'), (26, 'Echo', 'Topfavorit'), (26, 'Kiosk', 'Favorit'),
  (26, 'Quill', 'Favorit'), (26, 'Loop', 'Favorit'), (27, 'Loop', 'Topfavorit'), (27, 'Fernweh', 'Favorit'),
  (27, 'Nimbus', 'Favorit'), (27, 'Quill', 'Favorit'), (28, 'Fernweh', 'Topfavorit'), (29, 'Pebble', 'Topfavorit'),
  (30, 'Loop', 'Topfavorit'), (31, 'Quill', 'Topfavorit'), (31, 'Nimbus', 'Favorit'), (32, 'Nimbus', 'Topfavorit'),
  (32, 'Loop', 'Favorit'), (33, 'Loop', 'Topfavorit'), (33, 'Quill', 'Favorit'), (33, 'Mosaik', 'Favorit'),
  (33, 'Pebble', 'Favorit'), (34, 'Grain', 'Topfavorit'), (34, 'Tandem', 'Favorit'), (34, 'Kiosk', 'Favorit'),
  (34, 'Loop', 'Favorit'), (35, 'Grain', 'Topfavorit'), (35, 'Kiosk', 'Favorit'), (35, 'Echo', 'Favorit'),
  (35, 'Loop', 'Favorit'), (36, 'Mosaik', 'Topfavorit'), (36, 'Pebble', 'Favorit'), (36, 'Loop', 'Favorit'),
  (37, 'Grain', 'Topfavorit'), (37, 'Pebble', 'Favorit'), (37, 'Echo', 'Favorit'), (38, 'Quill', 'Topfavorit'),
  (38, 'Grain', 'Favorit'), (38, 'Loop', 'Favorit'), (39, 'Fernweh', 'Topfavorit'), (39, 'Mosaik', 'Favorit'),
  (39, 'Grain', 'Favorit'), (39, 'Echo', 'Favorit'), (40, 'Nimbus', 'Topfavorit'), (40, 'Pebble', 'Favorit'),
  (40, 'Fernweh', 'Favorit'), (40, 'Mosaik', 'Favorit'), (41, 'Grain', 'Topfavorit'), (41, 'Loop', 'Favorit'),
  (41, 'Mosaik', 'Favorit'), (41, 'Pebble', 'Favorit'), (42, 'Nimbus', 'Topfavorit'), (42, 'Quill', 'Favorit'),
  (42, 'Loop', 'Favorit'), (42, 'Tandem', 'Favorit'), (43, 'Tandem', 'Topfavorit'), (44, 'Echo', 'Topfavorit'),
  (44, 'Grain', 'Favorit'), (44, 'Nimbus', 'Favorit'), (44, 'Fernweh', 'Favorit'), (45, 'Fernweh', 'Topfavorit'),
  (45, 'Nimbus', 'Favorit'), (45, 'Loop', 'Favorit'), (45, 'Grain', 'Favorit'), (46, 'Mosaik', 'Topfavorit'),
  (46, 'Grain', 'Favorit'), (46, 'Loop', 'Favorit'), (47, 'Pebble', 'Topfavorit'), (47, 'Loop', 'Favorit'),
  (47, 'Nimbus', 'Favorit'), (48, 'Grain', 'Topfavorit')) x
JOIN (SELECT id, stage_id, ROW_NUMBER() OVER (PARTITION BY stage_id ORDER BY id) AS n FROM voter) v ON v.stage_id = seed.stage_id AND v.n = x.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = x.column2
JOIN vote_option o ON o.stage_id = seed.stage_id AND o.name = x.column3;

CREATE TEMP TABLE seed_public (stage_id INTEGER); INSERT INTO seed_public SELECT stage_id FROM seed;

INSERT INTO stage (contest_id, position, name, kind, opened_at)
SELECT contest_id, 2, 'Jury-Finale', 'jury', '2026-12-23T19:30:00.0000000+00:00' FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO stage_weight (stage_id, source_stage_id, weight)
SELECT seed.stage_id, seed_public.stage_id, 30 FROM seed, seed_public UNION ALL SELECT stage_id, stage_id, 70 FROM seed;
DROP TABLE seed_public;
INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Markt', 'Gibt es einen Markt?', 2, 1, 5, 0),
  ('Team', 'Schaffen sie das?', 1, 1, 5, 1)) v;

INSERT INTO stage_team (stage_id, team_id)
SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id AND t.title IN ('Pebble', 'Nimbus', 'Loop', 'Grain', 'Fernweh');

INSERT INTO juror (stage_id, name, created_at)
SELECT stage_id, v.column1, '2026-12-23T19:35:00.0000000+00:00' FROM seed, (VALUES ('Ada'), ('Ben'), ('Cleo')) v;

INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
SELECT j.id, t.id, c.id, v.column4, '2026-12-23T19:50:00.0000000+00:00'
FROM seed
JOIN (VALUES
  ('Ada', 'Pebble', 'Team', 3), ('Ben', 'Pebble', 'Markt', 5), ('Cleo', 'Pebble', 'Team', 4), ('Ada', 'Nimbus', 'Markt', 4),
  ('Ada', 'Nimbus', 'Team', 5), ('Ben', 'Nimbus', 'Team', 4), ('Cleo', 'Nimbus', 'Markt', 2), ('Cleo', 'Nimbus', 'Team', 5),
  ('Ada', 'Loop', 'Markt', 2), ('Ada', 'Loop', 'Team', 4), ('Ben', 'Loop', 'Markt', 2), ('Ben', 'Loop', 'Team', 2),
  ('Cleo', 'Loop', 'Markt', 2), ('Cleo', 'Loop', 'Team', 3), ('Ada', 'Grain', 'Markt', 4), ('Ada', 'Grain', 'Team', 3),
  ('Ben', 'Grain', 'Markt', 5), ('Ben', 'Grain', 'Team', 5), ('Cleo', 'Grain', 'Markt', 3), ('Cleo', 'Grain', 'Team', 2),
  ('Ada', 'Fernweh', 'Markt', 5), ('Ben', 'Fernweh', 'Markt', 3), ('Ben', 'Fernweh', 'Team', 4), ('Cleo', 'Fernweh', 'Markt', 5),
  ('Cleo', 'Fernweh', 'Team', 4)) v
JOIN juror j ON j.stage_id = seed.stage_id AND j.name = v.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = v.column2
JOIN criterion c ON c.stage_id = seed.stage_id AND c.name = v.column3;

UPDATE stage SET current_team_id = (SELECT t.id FROM team t, seed WHERE t.contest_id = seed.contest_id AND t.title = 'Loop') WHERE id = (SELECT stage_id FROM seed);

-- Open-Air-Pitch (Publikumsvoting, offen): running public stage (12 voters so far), closed manually; voters see no result.

INSERT INTO contest (name, created_at, ended_at) VALUES ('Open-Air-Pitch (Publikumsvoting, offen)', '2026-12-24T16:00:00.0000000+00:00', NULL);

DELETE FROM seed; INSERT INTO seed (contest_id) VALUES (last_insert_rowid());

INSERT INTO team (contest_id, title, subtitle, sort_order)
SELECT contest_id, v.* FROM seed, (VALUES
  ('Sprout', 'Saatgut-Tausch für Stadtgärten', 0),
  ('Lumen', 'Solarlampen für Festivals', 1),
  ('Ferment', 'Kombucha vom Fass', 2),
  ('Kraxl', 'Kletterhallen-Finder', 3),
  ('Zwirn', 'Repair-Café-App', 4)) v;

INSERT INTO stage (contest_id, position, name, kind, advance_rule, advance_value, opened_at, closed_at, public_results)
SELECT contest_id, 1, 'Publikum', 'public', 'all', NULL, '2026-12-24T16:00:00.0000000+00:00', NULL, 0 FROM seed;
UPDATE seed SET stage_id = last_insert_rowid();
INSERT INTO vote_option (stage_id, name, points, max_count, sort_order)
SELECT stage_id, v.* FROM seed, (VALUES
  ('Favorit', 1, 3, 0),
  ('Topfavorit', 2, 1, 1)) v;
INSERT INTO stage_team (stage_id, team_id) SELECT seed.stage_id, t.id FROM seed JOIN team t ON t.contest_id = seed.contest_id;
-- 12 voters (ids in creation order)
WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 12)
INSERT INTO voter (stage_id, created_at) SELECT stage_id, '2026-12-24T16:00:00.0000000+00:00' FROM seed, n;
INSERT INTO public_vote (voter_id, team_id, option_id, updated_at)
SELECT v.id, t.id, o.id, '2026-12-24T16:00:00.0000000+00:00'
FROM seed
JOIN (VALUES
  (1, 'Sprout', 'Topfavorit'), (1, 'Ferment', 'Favorit'), (1, 'Kraxl', 'Favorit'), (1, 'Lumen', 'Favorit'),
  (2, 'Kraxl', 'Topfavorit'), (2, 'Lumen', 'Favorit'), (3, 'Lumen', 'Topfavorit'), (3, 'Zwirn', 'Favorit'),
  (3, 'Ferment', 'Favorit'), (3, 'Kraxl', 'Favorit'), (4, 'Zwirn', 'Topfavorit'), (4, 'Lumen', 'Favorit'),
  (4, 'Kraxl', 'Favorit'), (5, 'Lumen', 'Topfavorit'), (5, 'Kraxl', 'Favorit'), (5, 'Zwirn', 'Favorit'),
  (6, 'Sprout', 'Topfavorit'), (6, 'Ferment', 'Favorit'), (6, 'Zwirn', 'Favorit'), (6, 'Kraxl', 'Favorit'),
  (7, 'Kraxl', 'Topfavorit'), (7, 'Ferment', 'Favorit'), (7, 'Sprout', 'Favorit'), (7, 'Lumen', 'Favorit'),
  (8, 'Lumen', 'Topfavorit'), (8, 'Kraxl', 'Favorit'), (8, 'Sprout', 'Favorit'), (8, 'Zwirn', 'Favorit'),
  (9, 'Sprout', 'Topfavorit'), (9, 'Kraxl', 'Favorit'), (9, 'Ferment', 'Favorit'), (9, 'Zwirn', 'Favorit'),
  (10, 'Ferment', 'Topfavorit'), (10, 'Zwirn', 'Favorit'), (11, 'Kraxl', 'Topfavorit'), (11, 'Lumen', 'Favorit'),
  (12, 'Sprout', 'Topfavorit'), (12, 'Lumen', 'Favorit')) x
JOIN (SELECT id, stage_id, ROW_NUMBER() OVER (PARTITION BY stage_id ORDER BY id) AS n FROM voter) v ON v.stage_id = seed.stage_id AND v.n = x.column1
JOIN team t ON t.contest_id = seed.contest_id AND t.title = x.column2
JOIN vote_option o ON o.stage_id = seed.stage_id AND o.name = x.column3;
UPDATE stage SET current_team_id = (SELECT t.id FROM team t, seed WHERE t.contest_id = seed.contest_id AND t.title = 'Kraxl') WHERE id = (SELECT stage_id FROM seed);


DROP TABLE seed;
COMMIT;
