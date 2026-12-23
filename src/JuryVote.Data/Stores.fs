namespace JuryVote.Data

open System
open System.Data
open Dapper
open JuryVote.Core

/// Row types as Dapper reads them (SQLite types: INTEGER → int64, REAL → float, TEXT → string).
module Rows =
    [<CLIMutable>]
    type ContestRow =
        { Id: int64
          Name: string
          CreatedAt: string
          EndedAt: string
          CurrentTeamId: Nullable<int64> }

    [<CLIMutable>]
    type ContestSummaryRow =
        { Id: int64
          Name: string
          CreatedAt: string
          EndedAt: string
          TeamCount: int64
          JurorCount: int64 }

    [<CLIMutable>]
    type TeamRow =
        { Id: int64
          Title: string
          Subtitle: string }

    [<CLIMutable>]
    type CriterionRow =
        { Id: int64
          Name: string
          Description: string
          Weight: float
          MinScore: int64
          MaxScore: int64 }

    [<CLIMutable>]
    type JurorRow =
        { Id: int64
          ContestId: int64
          Name: string
          CreatedAt: string }

    [<CLIMutable>]
    type VoteRow =
        { JurorId: int64
          TeamId: int64
          CriterionId: int64
          Score: int64 }

    [<CLIMutable>]
    type PairingRow =
        { Code: string
          JurorId: Nullable<int64> }

    let contest (r: ContestRow) : Contest =
        { Id = r.Id
          Name = r.Name
          CreatedAt = Time.fromDb r.CreatedAt
          EndedAt = Time.optionFromDb r.EndedAt
          CurrentTeamId = Option.ofNullable r.CurrentTeamId }

    let team (r: TeamRow) : Team =
        { Id = r.Id
          Title = r.Title
          Subtitle = r.Subtitle }

    let criterion (r: CriterionRow) : Criterion =
        { Id = r.Id
          Name = r.Name
          Description = r.Description
          Weight = r.Weight
          MinScore = int r.MinScore
          MaxScore = int r.MaxScore }

    let juror (r: JurorRow) : Juror =
        { Id = r.Id
          ContestId = r.ContestId
          Name = r.Name
          CreatedAt = Time.fromDb r.CreatedAt }

    let vote (r: VoteRow) : Vote =
        { JurorId = r.JurorId
          TeamId = r.TeamId
          CriterionId = r.CriterionId
          Score = int r.Score }

module private Sync =
    /// Deletes rows of the contest missing from `ids`.
    let deleteMissing (conn: IDbConnection) (tx: IDbTransaction) (table: string) (contestId: int64) (keep: int64 list) =
        task {
            let! existing =
                conn.QueryAsync<int64>($"SELECT id FROM {table} WHERE contest_id = @contestId;", {| contestId = contestId |}, tx)

            for id in existing |> Seq.filter (fun id -> not (List.contains id keep)) do
                let! _ = conn.ExecuteAsync($"DELETE FROM {table} WHERE id = @id;", {| id = id |}, tx)
                ()
        }

    let saveTeams (conn: IDbConnection) (tx: IDbTransaction) (contestId: int64) (teams: TeamInput list) =
        task {
            do! deleteMissing conn tx "team" contestId (teams |> List.choose _.Id)

            for i, t in List.indexed teams do
                let args =
                    {| id = Option.toNullable t.Id
                       contestId = contestId
                       title = t.Title
                       subtitle = t.Subtitle
                       sortOrder = i |}

                let sql =
                    match t.Id with
                    | Some _ ->
                        "UPDATE team SET title = @title, subtitle = @subtitle, sort_order = @sortOrder WHERE id = @id AND contest_id = @contestId;"
                    | None ->
                        "INSERT INTO team (contest_id, title, subtitle, sort_order) VALUES (@contestId, @title, @subtitle, @sortOrder);"

                let! _ = conn.ExecuteAsync(sql, args, tx)
                ()
        }

    let saveCriteria (conn: IDbConnection) (tx: IDbTransaction) (contestId: int64) (criteria: CriterionInput list) =
        task {
            do! deleteMissing conn tx "criterion" contestId (criteria |> List.choose _.Id)

            for i, c in List.indexed criteria do
                let args =
                    {| id = Option.toNullable c.Id
                       contestId = contestId
                       name = c.Name
                       description = c.Description
                       weight = c.Weight
                       minScore = c.MinScore
                       maxScore = c.MaxScore
                       sortOrder = i |}

                let sql =
                    match c.Id with
                    | Some _ ->
                        """UPDATE criterion
                           SET name = @name, description = @description, weight = @weight,
                               min_score = @minScore, max_score = @maxScore, sort_order = @sortOrder
                           WHERE id = @id AND contest_id = @contestId;"""
                    | None ->
                        """INSERT INTO criterion (contest_id, name, description, weight, min_score, max_score, sort_order)
                           VALUES (@contestId, @name, @description, @weight, @minScore, @maxScore, @sortOrder);"""

                let! _ = conn.ExecuteAsync(sql, args, tx)
                ()
        }

type ContestStore(db: SqliteConnectionFactory) =
    interface IContestStore with
        member _.List() =
            task {
                use! conn = db.OpenAsync()

                let! rows =
                    conn.QueryAsync<Rows.ContestSummaryRow>
                        """SELECT c.id, c.name, c.created_at, c.ended_at,
                                  (SELECT COUNT(*) FROM team t WHERE t.contest_id = c.id) AS team_count,
                                  (SELECT COUNT(*) FROM juror j WHERE j.contest_id = c.id) AS juror_count
                           FROM contest c
                           ORDER BY c.ended_at IS NOT NULL, c.created_at DESC, c.id DESC;"""

                return
                    rows
                    |> Seq.map (fun r ->
                        { Id = r.Id
                          Name = r.Name
                          CreatedAt = Time.fromDb r.CreatedAt
                          EndedAt = Time.optionFromDb r.EndedAt
                          TeamCount = int r.TeamCount
                          JurorCount = int r.JurorCount })
                    |> List.ofSeq
            }

        member _.Get contestId =
            task {
                use! conn = db.OpenAsync()
                let args = {| id = contestId |}

                let! contest =
                    conn.QuerySingleOrDefaultAsync<Rows.ContestRow>(
                        "SELECT id, name, created_at, ended_at, current_team_id FROM contest WHERE id = @id;",
                        args
                    )

                if isNull (box contest) then
                    return None
                else
                    let! teams =
                        conn.QueryAsync<Rows.TeamRow>(
                            "SELECT id, title, subtitle FROM team WHERE contest_id = @id ORDER BY sort_order, id;",
                            args
                        )

                    let! criteria =
                        conn.QueryAsync<Rows.CriterionRow>(
                            "SELECT id, name, description, weight, min_score, max_score FROM criterion WHERE contest_id = @id ORDER BY sort_order, id;",
                            args
                        )

                    let! jurors =
                        conn.QueryAsync<Rows.JurorRow>(
                            "SELECT id, contest_id, name, created_at FROM juror WHERE contest_id = @id ORDER BY id;",
                            args
                        )

                    return
                        Some
                            { Contest = Rows.contest contest
                              Teams = teams |> Seq.map Rows.team |> List.ofSeq
                              Criteria = criteria |> Seq.map Rows.criterion |> List.ofSeq
                              Jurors = jurors |> Seq.map Rows.juror |> List.ofSeq }
            }

        member _.Create(name, criteria, teams, createdAt) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()

                let! id =
                    conn.ExecuteScalarAsync<int64>(
                        "INSERT INTO contest (name, created_at) VALUES (@name, @createdAt) RETURNING id;",
                        {| name = name
                           createdAt = Time.toDb createdAt |},
                        tx
                    )

                do! Sync.saveCriteria conn tx id criteria
                do! Sync.saveTeams conn tx id teams
                tx.Commit()
                return id
            }

        member _.Rename(contestId, name) =
            task {
                use! conn = db.OpenAsync()

                let! _ =
                    conn.ExecuteAsync("UPDATE contest SET name = @name WHERE id = @id;", {| id = contestId; name = name |})

                ()
            }

        member _.SaveTeams(contestId, teams) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()
                do! Sync.saveTeams conn tx contestId teams
                tx.Commit()
            }

        member _.SaveCriteria(contestId, criteria) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()
                do! Sync.saveCriteria conn tx contestId criteria
                tx.Commit()
            }

        member _.SetCurrentTeam(contestId, teamId) =
            task {
                use! conn = db.OpenAsync()

                let! _ =
                    conn.ExecuteAsync(
                        "UPDATE contest SET current_team_id = @teamId WHERE id = @id;",
                        {| id = contestId
                           teamId = Option.toNullable teamId |}
                    )

                ()
            }

        member _.End(contestId, endedAt) =
            task {
                use! conn = db.OpenAsync()

                let! _ =
                    conn.ExecuteAsync(
                        "UPDATE contest SET ended_at = @endedAt, current_team_id = NULL WHERE id = @id AND ended_at IS NULL;",
                        {| id = contestId
                           endedAt = Time.toDb endedAt |}
                    )

                ()
            }

        member _.Delete contestId =
            task {
                use! conn = db.OpenAsync()
                // Teams, criteria, jurors, votes and pairings go with it (ON DELETE CASCADE).
                let! _ = conn.ExecuteAsync("DELETE FROM contest WHERE id = @id;", {| id = contestId |})
                ()
            }

type JurorStore(db: SqliteConnectionFactory) =
    interface IJurorStore with
        member _.Get jurorId =
            task {
                use! conn = db.OpenAsync()

                let! row =
                    conn.QuerySingleOrDefaultAsync<Rows.JurorRow>(
                        "SELECT id, contest_id, name, created_at FROM juror WHERE id = @id;",
                        {| id = jurorId |}
                    )

                return if isNull (box row) then None else Some(Rows.juror row)
            }

        member _.Rename(jurorId, name) =
            task {
                use! conn = db.OpenAsync()
                let! _ = conn.ExecuteAsync("UPDATE juror SET name = @name WHERE id = @id;", {| id = jurorId; name = name |})
                ()
            }

        member _.Delete jurorId =
            task {
                use! conn = db.OpenAsync()
                let! _ = conn.ExecuteAsync("DELETE FROM juror WHERE id = @id;", {| id = jurorId |})
                ()
            }

    interface IJurorSessionCheck with
        member _.IsActive jurorId =
            task {
                use! conn = db.OpenAsync()

                let! active =
                    conn.ExecuteScalarAsync<int64>(
                        """SELECT EXISTS (SELECT 1 FROM juror j JOIN contest c ON c.id = j.contest_id
                                          WHERE j.id = @id AND c.ended_at IS NULL);""",
                        {| id = jurorId |}
                    )

                return active = 1L
            }

type VoteStore(db: SqliteConnectionFactory) =
    interface IVoteStore with
        member _.ForContest contestId =
            task {
                use! conn = db.OpenAsync()

                let! rows =
                    conn.QueryAsync<Rows.VoteRow>(
                        """SELECT v.juror_id, v.team_id, v.criterion_id, v.score
                           FROM vote v JOIN juror j ON j.id = v.juror_id
                           WHERE j.contest_id = @id;""",
                        {| id = contestId |}
                    )

                return rows |> Seq.map Rows.vote |> List.ofSeq
            }

        member _.ForJuror jurorId =
            task {
                use! conn = db.OpenAsync()

                let! rows =
                    conn.QueryAsync<Rows.VoteRow>(
                        "SELECT juror_id, team_id, criterion_id, score FROM vote WHERE juror_id = @id;",
                        {| id = jurorId |}
                    )

                return rows |> Seq.map Rows.vote |> List.ofSeq
            }

        member _.Save(vote, at) =
            task {
                use! conn = db.OpenAsync()

                let! _ =
                    conn.ExecuteAsync(
                        """INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
                           VALUES (@jurorId, @teamId, @criterionId, @score, @updatedAt)
                           ON CONFLICT (juror_id, team_id, criterion_id)
                           DO UPDATE SET score = excluded.score, updated_at = excluded.updated_at;""",
                        {| jurorId = vote.JurorId
                           teamId = vote.TeamId
                           criterionId = vote.CriterionId
                           score = vote.Score
                           updatedAt = Time.toDb at |}
                    )

                ()
            }

type PairingStore(db: SqliteConnectionFactory) =
    interface IPairingStore with
        member _.TryStart(deviceId, code, at, notBefore) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()

                // Housekeeping: codes are only ever created here, so expired ones are removed here, too.
                let! _ =
                    conn.ExecuteAsync(
                        "DELETE FROM pairing WHERE device_id = @deviceId OR created_at <= @notBefore;",
                        {| deviceId = deviceId
                           notBefore = Time.toDb notBefore |},
                        tx
                    )

                let! inserted =
                    conn.ExecuteAsync(
                        "INSERT OR IGNORE INTO pairing (code, device_id, created_at) VALUES (@code, @deviceId, @createdAt);",
                        {| code = code
                           deviceId = deviceId
                           createdAt = Time.toDb at |},
                        tx
                    )

                tx.Commit()
                return inserted = 1
            }

        member _.IsPending(code, notBefore) =
            task {
                use! conn = db.OpenAsync()

                let! pending =
                    conn.ExecuteScalarAsync<int64>(
                        "SELECT EXISTS (SELECT 1 FROM pairing WHERE code = @code AND juror_id IS NULL AND created_at > @notBefore);",
                        {| code = code
                           notBefore = Time.toDb notBefore |}
                    )

                return pending = 1L
            }

        member _.Redeem(code, contestId, jurorName, at, notBefore) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()

                let! jurorId =
                    conn.ExecuteScalarAsync<int64>(
                        "INSERT INTO juror (contest_id, name, created_at) VALUES (@contestId, @name, @createdAt) RETURNING id;",
                        {| contestId = contestId
                           name = jurorName
                           createdAt = Time.toDb at |},
                        tx
                    )

                let! linked =
                    conn.ExecuteAsync(
                        "UPDATE pairing SET juror_id = @jurorId WHERE code = @code AND juror_id IS NULL AND created_at > @notBefore;",
                        {| jurorId = jurorId
                           code = code
                           notBefore = Time.toDb notBefore |},
                        tx
                    )

                if linked = 1 then
                    tx.Commit()
                    return Some jurorId
                else
                    tx.Rollback()
                    return None
            }

        member _.State(deviceId, notBefore) =
            task {
                use! conn = db.OpenAsync()

                let! row =
                    conn.QuerySingleOrDefaultAsync<Rows.PairingRow>(
                        "SELECT code, juror_id FROM pairing WHERE device_id = @deviceId AND created_at > @notBefore;",
                        {| deviceId = deviceId
                           notBefore = Time.toDb notBefore |}
                    )

                if isNull (box row) then return NoPairing
                elif row.JurorId.HasValue then return Paired row.JurorId.Value
                else return Pending row.Code
            }

        member _.Complete deviceId =
            task {
                use! conn = db.OpenAsync()

                let! _ =
                    conn.ExecuteAsync(
                        "DELETE FROM pairing WHERE device_id = @deviceId AND juror_id IS NOT NULL;",
                        {| deviceId = deviceId |}
                    )

                ()
            }
