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
          EndedAt: string }

    [<CLIMutable>]
    type ContestSummaryRow =
        { Id: int64
          Name: string
          CreatedAt: string
          EndedAt: string
          TeamCount: int64
          StageCount: int64
          CurrentStageId: Nullable<int64>
          CurrentStageName: string
          CurrentStageKind: string
          JurorCount: int64 }

    /// Stage columns, plus counts for the queries that select them.
    [<CLIMutable>]
    type StageRow =
        { Id: int64
          ContestId: int64
          Position: int64
          Name: string
          Kind: string
          ClosesAt: string
          AdvanceRule: string
          AdvanceValue: Nullable<float>
          OpenedAt: string
          ClosedAt: string
          CurrentTeamId: Nullable<int64>
          PublicResults: int64
          HasParticipants: int64
          TeamCount: int64
          JurorCount: int64
          StageCount: int64 }

    [<CLIMutable>]
    type WeightRow = { SourceStageId: int64; Weight: float }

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
    type VoteOptionRow =
        { Id: int64
          Name: string
          Points: int64
          MaxCount: int64 }

    [<CLIMutable>]
    type IssuedSlotRow = { Slot: int64; Code: string }

    [<CLIMutable>]
    type JoinLinkRow =
        { Id: int64
          Token: string
          StageId: int64
          CreatedAt: string
          RedeemedAt: string }

    [<CLIMutable>]
    type VoterRow =
        { Id: int64
          StageId: int64
          CreatedAt: string }

    [<CLIMutable>]
    type PublicVoteRow =
        { VoterId: int64
          TeamId: int64
          OptionId: int64 }

    [<CLIMutable>]
    type JurorRow =
        { Id: int64
          StageId: int64
          Name: string
          CreatedAt: string }

    [<CLIMutable>]
    type VoteRow =
        { JurorId: int64
          TeamId: int64
          CriterionId: int64
          Score: int64 }

    let contest (r: ContestRow) : Contest =
        { Id = r.Id
          Name = r.Name
          CreatedAt = Time.fromDb r.CreatedAt
          EndedAt = Time.optionFromDb r.EndedAt }

    let kindToDb =
        function
        | Jury -> "jury"
        | Public -> "public"

    let kindFromDb =
        function
        | "public" -> Public
        | _ -> Jury

    let advancementToDb =
        function
        | AllTeams -> "all", Nullable()
        | TopN n -> "top", Nullable(float n)
        | MinPoints p -> "min_points", Nullable p
        | MinPercent p -> "min_percent", Nullable p

    let advancementFromDb (rule: string) (value: Nullable<float>) =
        match rule, Option.ofNullable value with
        | "top", Some v -> TopN(int v)
        | "min_points", Some v -> MinPoints v
        | "min_percent", Some v -> MinPercent v
        | _ -> AllTeams

    let stage (r: StageRow) : Stage =
        { Id = r.Id
          ContestId = r.ContestId
          Position = int r.Position
          Name = r.Name
          Kind = kindFromDb r.Kind
          ClosesAt = Time.optionFromDb r.ClosesAt
          Advancement = advancementFromDb r.AdvanceRule r.AdvanceValue
          OpenedAt = Time.optionFromDb r.OpenedAt
          ClosedAt = Time.optionFromDb r.ClosedAt
          CurrentTeamId = Option.ofNullable r.CurrentTeamId
          PublicResults = r.PublicResults <> 0L
          HasParticipants = r.HasParticipants <> 0L }

    let voteOption (r: VoteOptionRow) : VoteOption =
        { Id = r.Id
          Name = r.Name
          Points = int r.Points
          Count = int r.MaxCount }

    let publicVote (r: PublicVoteRow) : PublicVote =
        { VoterId = r.VoterId
          TeamId = r.TeamId
          OptionId = r.OptionId }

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
          StageId = r.StageId
          Name = r.Name
          CreatedAt = Time.fromDb r.CreatedAt }

    let vote (r: VoteRow) : Vote =
        { JurorId = r.JurorId
          TeamId = r.TeamId
          CriterionId = r.CriterionId
          Score = int r.Score }

module private Sql =
    let stageColumns =
        "s.id, s.contest_id, s.position, s.name, s.kind, s.closes_at, s.advance_rule, s.advance_value, s.opened_at, s.closed_at, s.current_team_id, s.public_results, "
        + "(EXISTS (SELECT 1 FROM juror pj WHERE pj.stage_id = s.id) OR EXISTS (SELECT 1 FROM voter pv WHERE pv.stage_id = s.id)) AS has_participants"

module private Sync =
    /// Deletes rows of the owner (contest or stage) missing from `keep`.
    let deleteMissing (conn: IDbConnection) (tx: IDbTransaction) (table: string) (ownerColumn: string) (ownerId: int64) (keep: int64 list) =
        task {
            let! existing =
                conn.QueryAsync<int64>($"SELECT id FROM {table} WHERE {ownerColumn} = @ownerId;", {| ownerId = ownerId |}, tx)

            for id in existing |> Seq.filter (fun id -> not (List.contains id keep)) do
                let! _ = conn.ExecuteAsync($"DELETE FROM {table} WHERE id = @id;", {| id = id |}, tx)
                ()
        }

    /// Saves the contest's teams and adds new ones to its first stage once that is open.
    let saveTeams (conn: IDbConnection) (tx: IDbTransaction) (contestId: int64) (teams: TeamInput list) =
        task {
            do! deleteMissing conn tx "team" "contest_id" contestId (teams |> List.choose _.Id)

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

            let! _ =
                conn.ExecuteAsync(
                    """INSERT OR IGNORE INTO stage_team (stage_id, team_id)
                       SELECT s.id, t.id
                       FROM team t
                       JOIN stage s ON s.contest_id = t.contest_id
                       WHERE t.contest_id = @contestId AND s.opened_at IS NOT NULL
                         AND s.position = (SELECT MIN(position) FROM stage WHERE contest_id = @contestId);""",
                    {| contestId = contestId |},
                    tx
                )

            ()
        }

    let saveCriteria (conn: IDbConnection) (tx: IDbTransaction) (stageId: int64) (criteria: CriterionInput list) =
        task {
            do! deleteMissing conn tx "criterion" "stage_id" stageId (criteria |> List.choose _.Id)

            for i, c in List.indexed criteria do
                let args =
                    {| id = Option.toNullable c.Id
                       stageId = stageId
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
                           WHERE id = @id AND stage_id = @stageId;"""
                    | None ->
                        """INSERT INTO criterion (stage_id, name, description, weight, min_score, max_score, sort_order)
                           VALUES (@stageId, @name, @description, @weight, @minScore, @maxScore, @sortOrder);"""

                let! _ = conn.ExecuteAsync(sql, args, tx)
                ()
        }

    let saveOptions (conn: IDbConnection) (tx: IDbTransaction) (stageId: int64) (options: VoteOptionInput list) =
        task {
            do! deleteMissing conn tx "vote_option" "stage_id" stageId (options |> List.choose _.Id)

            for i, o in List.indexed options do
                let args =
                    {| id = Option.toNullable o.Id
                       stageId = stageId
                       name = o.Name
                       points = o.Points
                       maxCount = o.Count
                       sortOrder = i |}

                let sql =
                    match o.Id with
                    | Some _ ->
                        """UPDATE vote_option SET name = @name, points = @points, max_count = @maxCount, sort_order = @sortOrder
                           WHERE id = @id AND stage_id = @stageId;"""
                    | None ->
                        """INSERT INTO vote_option (stage_id, name, points, max_count, sort_order)
                           VALUES (@stageId, @name, @points, @maxCount, @sortOrder);"""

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
                                  (SELECT COUNT(*) FROM stage s WHERE s.contest_id = c.id) AS stage_count,
                                  cs.id AS current_stage_id, cs.name AS current_stage_name, cs.kind AS current_stage_kind,
                                  (SELECT COUNT(*) FROM juror j WHERE j.stage_id = cs.id)
                                  + (SELECT COUNT(*) FROM voter v WHERE v.stage_id = cs.id) AS juror_count
                           FROM contest c
                           LEFT JOIN stage cs ON cs.id = (SELECT s.id FROM stage s
                                                          WHERE s.contest_id = c.id AND s.opened_at IS NOT NULL
                                                          ORDER BY s.position DESC LIMIT 1)
                           ORDER BY c.ended_at IS NOT NULL, c.created_at DESC, c.id DESC;"""

                return
                    rows
                    |> Seq.map (fun r ->
                        { Id = r.Id
                          Name = r.Name
                          CreatedAt = Time.fromDb r.CreatedAt
                          EndedAt = Time.optionFromDb r.EndedAt
                          TeamCount = int r.TeamCount
                          StageCount = int r.StageCount
                          CurrentStageId = Option.ofNullable r.CurrentStageId
                          CurrentStageName = Option.ofObj r.CurrentStageName
                          CurrentStageKind = Option.ofObj r.CurrentStageKind |> Option.map Rows.kindFromDb
                          JurorCount = int r.JurorCount })
                    |> List.ofSeq
            }

        member _.Get contestId =
            task {
                use! conn = db.OpenAsync()
                let args = {| id = contestId |}

                let! contest =
                    conn.QuerySingleOrDefaultAsync<Rows.ContestRow>(
                        "SELECT id, name, created_at, ended_at FROM contest WHERE id = @id;",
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

                    let! stages =
                        conn.QueryAsync<Rows.StageRow>(
                            $"""SELECT {Sql.stageColumns},
                                       (SELECT COUNT(*) FROM stage_team st WHERE st.stage_id = s.id) AS team_count,
                                       (SELECT COUNT(*) FROM juror j WHERE j.stage_id = s.id)
                                       + (SELECT COUNT(*) FROM voter v WHERE v.stage_id = s.id) AS juror_count
                                FROM stage s WHERE s.contest_id = @id ORDER BY s.position, s.id;""",
                            args
                        )

                    return
                        Some
                            { Contest = Rows.contest contest
                              Teams = teams |> Seq.map Rows.team |> List.ofSeq
                              Stages =
                                stages
                                |> Seq.map (fun r ->
                                    { Stage = Rows.stage r
                                      TeamCount = int r.TeamCount
                                      JurorCount = int r.JurorCount })
                                |> List.ofSeq }
            }

        member _.Create(name, teams, stages, createdAt) =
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

                let ids = ResizeArray<int64>()

                for i, s in List.indexed stages do
                    let rule, value = Rows.advancementToDb s.Advancement

                    let! stageId =
                        conn.ExecuteScalarAsync<int64>(
                            """INSERT INTO stage (contest_id, position, name, kind, closes_at, advance_rule, advance_value, opened_at, public_results)
                               VALUES (@contestId, @position, @name, @kind, @closesAt, @rule, @value, @openedAt, @publicResults) RETURNING id;""",
                            {| contestId = id
                               position = i + 1
                               name = s.Name
                               kind = Rows.kindToDb s.Kind
                               closesAt = s.ClosesAt |> Option.map Time.toDb |> Option.toObj
                               rule = rule
                               value = value
                               openedAt = if i = 0 then Time.toDb createdAt else null
                               publicResults = s.PublicResults |},
                            tx
                        )

                    ids.Add stageId
                    do! Sync.saveCriteria conn tx stageId s.Criteria
                    do! Sync.saveOptions conn tx stageId s.Options

                    for position, weight in s.Weights do
                        let! _ =
                            conn.ExecuteAsync(
                                "INSERT INTO stage_weight (stage_id, source_stage_id, weight) VALUES (@stageId, @sourceId, @weight);",
                                {| stageId = stageId
                                   sourceId = ids[position - 1]
                                   weight = weight |},
                                tx
                            )

                        ()

                // After the stages: the first stage, now open, gets all teams.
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

        member _.Delete contestId =
            task {
                use! conn = db.OpenAsync()
                // Teams, stages, criteria, jurors, votes, codes and links go with it (ON DELETE CASCADE).
                let! _ = conn.ExecuteAsync("DELETE FROM contest WHERE id = @id;", {| id = contestId |})
                ()
            }

type StageStore(db: SqliteConnectionFactory) =
    interface IStageStore with
        member _.Get stageId =
            task {
                use! conn = db.OpenAsync()
                let args = {| id = stageId |}

                let! row =
                    conn.QuerySingleOrDefaultAsync<Rows.StageRow>(
                        $"""SELECT {Sql.stageColumns},
                                   (SELECT COUNT(*) FROM stage o WHERE o.contest_id = s.contest_id) AS stage_count
                            FROM stage s WHERE s.id = @id;""",
                        args
                    )

                if isNull (box row) then
                    return None
                else
                    let! contest =
                        conn.QuerySingleAsync<Rows.ContestRow>(
                            "SELECT id, name, created_at, ended_at FROM contest WHERE id = @id;",
                            {| id = row.ContestId |}
                        )

                    let! teams =
                        conn.QueryAsync<Rows.TeamRow>(
                            """SELECT t.id, t.title, t.subtitle
                               FROM team t JOIN stage_team st ON st.team_id = t.id
                               WHERE st.stage_id = @id ORDER BY t.sort_order, t.id;""",
                            args
                        )

                    let! criteria =
                        conn.QueryAsync<Rows.CriterionRow>(
                            "SELECT id, name, description, weight, min_score, max_score FROM criterion WHERE stage_id = @id ORDER BY sort_order, id;",
                            args
                        )

                    let! jurors =
                        conn.QueryAsync<Rows.JurorRow>(
                            "SELECT id, stage_id, name, created_at FROM juror WHERE stage_id = @id ORDER BY id;",
                            args
                        )

                    let! options =
                        conn.QueryAsync<Rows.VoteOptionRow>(
                            "SELECT id, name, points, max_count FROM vote_option WHERE stage_id = @id ORDER BY sort_order, id;",
                            args
                        )

                    let! voterCount = conn.ExecuteScalarAsync<int64>("SELECT COUNT(*) FROM voter WHERE stage_id = @id;", args)

                    let! weights =
                        conn.QueryAsync<Rows.WeightRow>(
                            """SELECT w.source_stage_id, w.weight FROM stage_weight w JOIN stage s ON s.id = w.source_stage_id
                               WHERE w.stage_id = @id ORDER BY s.position;""",
                            args
                        )

                    let siblings = {| contestId = row.ContestId; position = row.Position |}

                    let! earlier =
                        conn.QueryAsync<Rows.StageRow>(
                            $"SELECT {Sql.stageColumns} FROM stage s WHERE s.contest_id = @contestId AND s.position < @position ORDER BY s.position;",
                            siblings
                        )

                    let! previousTeams =
                        conn.QueryAsync<Rows.TeamRow>(
                            """SELECT t.id, t.title, t.subtitle
                               FROM team t
                               JOIN stage_team st ON st.team_id = t.id
                               JOIN stage p ON p.id = st.stage_id
                               WHERE p.contest_id = @contestId AND p.position = @position - 1
                               ORDER BY t.sort_order, t.id;""",
                            siblings
                        )

                    let! nextTeamIds =
                        conn.QueryAsync<int64>(
                            """SELECT st.team_id FROM stage_team st JOIN stage n ON n.id = st.stage_id
                               WHERE n.contest_id = @contestId AND n.position = @position + 1 AND n.opened_at IS NOT NULL;""",
                            siblings
                        )

                    let! next =
                        conn.QueryAsync<Rows.StageRow>(
                            $"SELECT {Sql.stageColumns} FROM stage s WHERE s.contest_id = @contestId AND s.position = @position + 1;",
                            siblings
                        )

                    return
                        Some
                            { Contest = Rows.contest contest
                              Stage = Rows.stage row
                              StageCount = int row.StageCount
                              Teams = teams |> Seq.map Rows.team |> List.ofSeq
                              Criteria = criteria |> Seq.map Rows.criterion |> List.ofSeq
                              Jurors = jurors |> Seq.map Rows.juror |> List.ofSeq
                              Options = options |> Seq.map Rows.voteOption |> List.ofSeq
                              VoterCount = int voterCount
                              Weights =
                                weights
                                |> Seq.map (fun w -> { SourceStageId = w.SourceStageId; Weight = w.Weight })
                                |> List.ofSeq
                              EarlierStages = earlier |> Seq.map Rows.stage |> List.ofSeq
                              PreviousTeams = previousTeams |> Seq.map Rows.team |> List.ofSeq
                              NextTeamIds = List.ofSeq nextTeamIds
                              NextStage = next |> Seq.tryHead |> Option.map Rows.stage }
            }

        member _.SaveCriteria(stageId, criteria) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()
                do! Sync.saveCriteria conn tx stageId criteria
                tx.Commit()
            }

        member _.SaveOptions(stageId, options) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()
                do! Sync.saveOptions conn tx stageId options
                tx.Commit()
            }

        member _.SetCurrentTeam(stageId, teamId) =
            task {
                use! conn = db.OpenAsync()

                let! _ =
                    conn.ExecuteAsync(
                        "UPDATE stage SET current_team_id = @teamId WHERE id = @id;",
                        {| id = stageId
                           teamId = Option.toNullable teamId |}
                    )

                ()
            }

        member _.Close(stageId, advancing, at) =
            task {
                use! conn = db.OpenAsync()
                // BEGIN IMMEDIATE: holds the write lock from here, so votes wait and then see the stage closed.
                use tx = conn.BeginTransaction()
                // Before this transaction writes anything: the callback reads through other connections.
                let! advancing = advancing ()
                let at = Time.toDb at

                let! closed =
                    conn.ExecuteAsync(
                        """UPDATE stage SET closed_at = @at, current_team_id = NULL
                           WHERE id = @id AND opened_at IS NOT NULL AND closed_at IS NULL;""",
                        {| id = stageId; at = at |},
                        tx
                    )

                if closed = 1 then
                    let! _ =
                        conn.ExecuteAsync(
                            "DELETE FROM access_code WHERE stage_id = @id AND redeemed_at IS NULL;",
                            {| id = stageId |},
                            tx
                        )

                    let! next =
                        conn.QueryFirstOrDefaultAsync<Nullable<int64>>(
                            """SELECT n.id FROM stage s JOIN stage n ON n.contest_id = s.contest_id AND n.position > s.position
                               WHERE s.id = @id ORDER BY n.position LIMIT 1;""",
                            {| id = stageId |},
                            tx
                        )

                    if next.HasValue then
                        let! _ =
                            conn.ExecuteAsync("UPDATE stage SET opened_at = @at WHERE id = @id;", {| id = next.Value; at = at |}, tx)

                        for teamId in advancing do
                            let! _ =
                                conn.ExecuteAsync(
                                    "INSERT OR IGNORE INTO stage_team (stage_id, team_id) VALUES (@stageId, @teamId);",
                                    {| stageId = next.Value; teamId = teamId |},
                                    tx
                                )

                            ()
                    else
                        let! _ =
                            conn.ExecuteAsync(
                                "UPDATE contest SET ended_at = @at WHERE id = (SELECT contest_id FROM stage WHERE id = @id) AND ended_at IS NULL;",
                                {| id = stageId; at = at |},
                                tx
                            )

                        ()

                tx.Commit()
            }

        member _.Add(contestId, stage, at) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()
                let rule, value = Rows.advancementToDb stage.Advancement

                let! stageId =
                    conn.ExecuteScalarAsync<int64>(
                        """INSERT INTO stage (contest_id, position, name, kind, closes_at, advance_rule, advance_value, public_results, opened_at)
                           VALUES (@contestId, (SELECT COALESCE(MAX(position), 0) + 1 FROM stage WHERE contest_id = @contestId),
                                   @name, @kind, @closesAt, @rule, @value, @publicResults,
                                   CASE WHEN EXISTS (SELECT 1 FROM stage WHERE contest_id = @contestId) THEN NULL ELSE @at END)
                           RETURNING id;""",
                        {| contestId = contestId
                           at = Time.toDb at
                           name = stage.Name
                           kind = Rows.kindToDb stage.Kind
                           closesAt = stage.ClosesAt |> Option.map Time.toDb |> Option.toObj
                           rule = rule
                           value = value
                           publicResults = stage.PublicResults |},
                        tx
                    )

                do! Sync.saveCriteria conn tx stageId stage.Criteria
                do! Sync.saveOptions conn tx stageId stage.Options

                // The contest's first stage opened just now: it gets all teams.
                let! _ =
                    conn.ExecuteAsync(
                        """INSERT OR IGNORE INTO stage_team (stage_id, team_id)
                           SELECT s.id, t.id FROM stage s JOIN team t ON t.contest_id = s.contest_id
                           WHERE s.id = @stageId AND s.opened_at IS NOT NULL AND s.position = 1;""",
                        {| stageId = stageId |},
                        tx
                    )

                tx.Commit()
                return stageId
            }

        member _.SaveSettings(stageId, settings) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()
                let rule, value = Rows.advancementToDb settings.Advancement

                let! _ =
                    conn.ExecuteAsync(
                        """UPDATE stage SET name = @name, public_results = @publicResults, closes_at = @closesAt,
                                            advance_rule = @rule, advance_value = @value
                           WHERE id = @id;""",
                        {| id = stageId
                           name = settings.Name
                           publicResults = settings.PublicResults
                           closesAt = settings.ClosesAt |> Option.map Time.toDb |> Option.toObj
                           rule = rule
                           value = value |},
                        tx
                    )

                let! _ = conn.ExecuteAsync("DELETE FROM stage_weight WHERE stage_id = @id;", {| id = stageId |}, tx)

                for w in settings.Weights do
                    let! _ =
                        conn.ExecuteAsync(
                            "INSERT INTO stage_weight (stage_id, source_stage_id, weight) VALUES (@stageId, @sourceId, @weight);",
                            {| stageId = stageId
                               sourceId = w.SourceStageId
                               weight = w.Weight |},
                            tx
                        )

                    ()

                tx.Commit()
            }

        member _.Delete stageId =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()

                let! row =
                    conn.QuerySingleAsync<Rows.StageRow>(
                        $"SELECT {Sql.stageColumns} FROM stage s WHERE s.id = @id;",
                        {| id = stageId |},
                        tx
                    )

                let! _ = conn.ExecuteAsync("DELETE FROM stage WHERE id = @id;", {| id = stageId |}, tx)

                let! _ =
                    conn.ExecuteAsync(
                        "UPDATE stage SET position = position - 1 WHERE contest_id = @contestId AND position > @position;",
                        {| contestId = row.ContestId
                           position = row.Position |},
                        tx
                    )

                tx.Commit()
            }

        member _.Move(stageId, position) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()

                let! row =
                    conn.QuerySingleAsync<Rows.StageRow>(
                        $"SELECT {Sql.stageColumns} FROM stage s WHERE s.id = @id;",
                        {| id = stageId |},
                        tx
                    )

                let! _ =
                    conn.ExecuteAsync(
                        "UPDATE stage SET position = @from WHERE contest_id = @contestId AND position = @to;",
                        {| contestId = row.ContestId
                           from = row.Position
                           ``to`` = position |},
                        tx
                    )

                let! _ = conn.ExecuteAsync("UPDATE stage SET position = @to WHERE id = @id;", {| id = stageId; ``to`` = position |}, tx)

                // A stage can only count earlier stages: drop weights that now point forward.
                let! _ =
                    conn.ExecuteAsync(
                        """DELETE FROM stage_weight
                           WHERE stage_id IN (SELECT id FROM stage WHERE contest_id = @contestId)
                             AND (SELECT position FROM stage WHERE id = source_stage_id)
                                 > (SELECT position FROM stage WHERE id = stage_weight.stage_id);""",
                        {| contestId = row.ContestId |},
                        tx
                    )

                tx.Commit()
            }

        member _.SaveTeams(stageId, teamIds) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()
                let! _ = conn.ExecuteAsync("DELETE FROM stage_team WHERE stage_id = @id;", {| id = stageId |}, tx)

                for teamId in teamIds do
                    let! _ =
                        conn.ExecuteAsync(
                            "INSERT INTO stage_team (stage_id, team_id) VALUES (@stageId, @teamId);",
                            {| stageId = stageId; teamId = teamId |},
                            tx
                        )

                    ()

                // "Now pitching" must stay one of the stage's teams.
                let! _ =
                    conn.ExecuteAsync(
                        """UPDATE stage SET current_team_id = NULL
                           WHERE id = @id AND current_team_id NOT IN (SELECT team_id FROM stage_team WHERE stage_id = @id);""",
                        {| id = stageId |},
                        tx
                    )

                tx.Commit()
            }

        member _.DueToClose now =
            task {
                use! conn = db.OpenAsync()

                // closes_at is stored in UTC ISO format ("O", +00:00), so text comparison orders by time.
                let! ids =
                    conn.QueryAsync<int64>(
                        """SELECT id FROM stage
                           WHERE opened_at IS NOT NULL AND closed_at IS NULL AND closes_at IS NOT NULL AND closes_at <= @now;""",
                        {| now = Time.toDb now |}
                    )

                return List.ofSeq ids
            }

type JurorStore(db: SqliteConnectionFactory) =
    interface IJurorStore with
        member _.Get jurorId =
            task {
                use! conn = db.OpenAsync()

                let! row =
                    conn.QuerySingleOrDefaultAsync<Rows.JurorRow>(
                        "SELECT id, stage_id, name, created_at FROM juror WHERE id = @id;",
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
                        """SELECT EXISTS (SELECT 1 FROM juror j JOIN stage s ON s.id = j.stage_id
                                          WHERE j.id = @id AND s.opened_at IS NOT NULL AND s.closed_at IS NULL);""",
                        {| id = jurorId |}
                    )

                return active = 1L
            }

/// SQL condition: the stage of @voterId / @jurorId takes votes at @at (open, not closed, before its closing time).
/// Part of the writing statement, so a vote can't slip in after the stage closed (see StageStore.Close).
module private TakesVotes =
    let private stageOpen =
        "s.opened_at IS NOT NULL AND s.closed_at IS NULL AND (s.closes_at IS NULL OR s.closes_at > @at)"

    let voter =
        $"EXISTS (SELECT 1 FROM voter v JOIN stage s ON s.id = v.stage_id WHERE v.id = @voterId AND {stageOpen})"

    let juror =
        $"EXISTS (SELECT 1 FROM juror j JOIN stage s ON s.id = j.stage_id WHERE j.id = @jurorId AND {stageOpen})"

type VoteStore(db: SqliteConnectionFactory) =
    interface IVoteStore with
        member _.ForStage stageId =
            task {
                use! conn = db.OpenAsync()

                let! rows =
                    conn.QueryAsync<Rows.VoteRow>(
                        """SELECT v.juror_id, v.team_id, v.criterion_id, v.score
                           FROM vote v JOIN juror j ON j.id = v.juror_id
                           WHERE j.stage_id = @id;""",
                        {| id = stageId |}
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

                let! changed =
                    conn.ExecuteAsync(
                        $"""INSERT INTO vote (juror_id, team_id, criterion_id, score, updated_at)
                            SELECT @jurorId, @teamId, @criterionId, @score, @at
                            WHERE {TakesVotes.juror}
                            ON CONFLICT (juror_id, team_id, criterion_id)
                            DO UPDATE SET score = excluded.score, updated_at = excluded.updated_at;""",
                        {| jurorId = vote.JurorId
                           teamId = vote.TeamId
                           criterionId = vote.CriterionId
                           score = vote.Score
                           at = Time.toDb at |}
                    )

                return changed = 1
            }

type PublicVoteStore(db: SqliteConnectionFactory) =
    interface IPublicVoteStore with
        member _.GetVoter voterId =
            task {
                use! conn = db.OpenAsync()

                let! row =
                    conn.QuerySingleOrDefaultAsync<Rows.VoterRow>(
                        "SELECT id, stage_id, created_at FROM voter WHERE id = @id;",
                        {| id = voterId |}
                    )

                return
                    row
                    |> Option.ofObj
                    |> Option.map (fun r ->
                        { Id = r.Id
                          StageId = r.StageId
                          CreatedAt = Time.fromDb r.CreatedAt })
            }

        member _.ForStage stageId =
            task {
                use! conn = db.OpenAsync()

                let! rows =
                    conn.QueryAsync<Rows.PublicVoteRow>(
                        """SELECT pv.voter_id, pv.team_id, pv.option_id
                           FROM public_vote pv JOIN voter v ON v.id = pv.voter_id
                           WHERE v.stage_id = @id;""",
                        {| id = stageId |}
                    )

                return rows |> Seq.map Rows.publicVote |> List.ofSeq
            }

        member _.ForVoter voterId =
            task {
                use! conn = db.OpenAsync()

                let! rows =
                    conn.QueryAsync<Rows.PublicVoteRow>(
                        "SELECT voter_id, team_id, option_id FROM public_vote WHERE voter_id = @id;",
                        {| id = voterId |}
                    )

                return rows |> Seq.map Rows.publicVote |> List.ofSeq
            }

        member _.Set(voterId, teamId, optionId, maxCount, at) =
            task {
                use! conn = db.OpenAsync()
                let at = Time.toDb at

                // SQLite takes the write lock when a writing statement starts, so each statement below checks and
                // writes without a parallel request in between.
                let! changed =
                    match optionId with
                    | None ->
                        conn.ExecuteAsync(
                            $"DELETE FROM public_vote WHERE voter_id = @voterId AND team_id = @teamId AND {TakesVotes.voter};",
                            {| voterId = voterId; teamId = teamId; at = at |}
                        )
                    | Some optionId ->
                        conn.ExecuteAsync(
                            $"""INSERT INTO public_vote (voter_id, team_id, option_id, updated_at)
                                SELECT @voterId, @teamId, @optionId, @at
                                WHERE {TakesVotes.voter}
                                  AND (SELECT COUNT(*) FROM public_vote
                                       WHERE voter_id = @voterId AND option_id = @optionId AND team_id <> @teamId) < @maxCount
                                ON CONFLICT (voter_id, team_id)
                                DO UPDATE SET option_id = excluded.option_id, updated_at = excluded.updated_at;""",
                            {| voterId = voterId
                               teamId = teamId
                               optionId = optionId
                               maxCount = maxCount
                               at = at |}
                        )

                if changed = 1 then
                    return Saved
                else
                    // Nothing written: find out why (only for the answer; the decision was atomic).
                    let! takesVotes =
                        conn.ExecuteScalarAsync<bool>($"SELECT {TakesVotes.voter};", {| voterId = voterId; at = at |})

                    return
                        if not takesVotes then NotTakingVotes
                        elif optionId.IsNone then Saved // there was no vote to remove
                        else LimitReached
            }

type AccessCodeStore(db: SqliteConnectionFactory) =
    interface IAccessCodeStore with
        member _.Sync(stageId, screenId, slots, newCode, issuedBy, at) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()
                let screen = {| stageId = stageId; screenId = screenId; slots = slots |}

                // Tiles the screen no longer shows: their codes expire.
                let! _ =
                    conn.ExecuteAsync(
                        """DELETE FROM access_code
                           WHERE stage_id = @stageId AND screen_id = @screenId AND redeemed_at IS NULL AND slot >= @slots;""",
                        screen,
                        tx
                    )

                let! current =
                    conn.QueryAsync<Rows.IssuedSlotRow>(
                        """SELECT slot, code FROM access_code
                           WHERE stage_id = @stageId AND screen_id = @screenId AND redeemed_at IS NULL;""",
                        screen,
                        tx
                    )

                let current = current |> Seq.map (fun r -> int r.Slot, r.Code) |> Map.ofSeq
                let result = ResizeArray<IssuedSlot>()

                for slot in 0 .. slots - 1 do
                    match current.TryFind slot with
                    | Some code -> result.Add { Slot = slot; Code = code }
                    | None ->
                        let code = newCode ()

                        let! _ =
                            conn.ExecuteAsync(
                                """INSERT INTO access_code (code, stage_id, screen_id, slot, issued_at, issued_by)
                                   VALUES (@code, @stageId, @screenId, @slot, @at, @issuedBy);""",
                                {| code = code
                                   stageId = stageId
                                   screenId = screenId
                                   slot = slot
                                   at = Time.toDb at
                                   issuedBy = issuedBy |},
                                tx
                            )

                        result.Add { Slot = slot; Code = code }

                let! redeemed =
                    conn.ExecuteScalarAsync<int64>(
                        """SELECT COUNT(*) FROM access_code
                           WHERE stage_id = @stageId AND screen_id = @screenId AND redeemed_at IS NOT NULL;""",
                        screen,
                        tx
                    )

                tx.Commit()
                return List.ofSeq result, int redeemed
            }

        member _.StageOf code =
            task {
                use! conn = db.OpenAsync()

                let! stageId =
                    conn.QueryFirstOrDefaultAsync<Nullable<int64>>(
                        "SELECT stage_id FROM access_code WHERE code = @code AND redeemed_at IS NULL;",
                        {| code = code |}
                    )

                return Option.ofNullable stageId
            }

        member _.Redeem(code, at) =
            task {
                use! conn = db.OpenAsync()
                use tx = conn.BeginTransaction()
                let at = Time.toDb at

                let! stageId =
                    conn.QueryFirstOrDefaultAsync<Nullable<int64>>(
                        "SELECT stage_id FROM access_code WHERE code = @code AND redeemed_at IS NULL;",
                        {| code = code |},
                        tx
                    )

                if not stageId.HasValue then
                    return None
                else
                    let! voterId =
                        conn.ExecuteScalarAsync<int64>(
                            "INSERT INTO voter (stage_id, created_at) VALUES (@stageId, @at) RETURNING id;",
                            {| stageId = stageId.Value; at = at |},
                            tx
                        )

                    let! marked =
                        conn.ExecuteAsync(
                            """UPDATE access_code SET redeemed_at = @at, voter_id = @voterId
                               WHERE code = @code AND redeemed_at IS NULL;""",
                            {| code = code; at = at; voterId = voterId |},
                            tx
                        )

                    if marked = 1 then
                        tx.Commit()
                        return Some voterId
                    else
                        tx.Rollback()
                        return None
            }

module private JoinLinks =
    let ofRow (r: Rows.JoinLinkRow) : JoinLink =
        { Id = r.Id
          Token = r.Token
          StageId = r.StageId
          CreatedAt = Time.fromDb r.CreatedAt
          Redeemed = not (isNull r.RedeemedAt) }

    [<Literal>]
    let Columns = "id, token, stage_id, created_at, redeemed_at"

type JoinLinkStore(db: SqliteConnectionFactory) =
    interface IJoinLinkStore with
        member _.Current(stageId, newToken, at, reuseAfter, redeemedSince) =
            task {
                use! conn = db.OpenAsync()
                // One transaction (BEGIN IMMEDIATE), so two admin tabs polling at once share one link.
                use tx = conn.BeginTransaction()

                let! existing =
                    conn.QueryFirstOrDefaultAsync<Rows.JoinLinkRow>(
                        $"""SELECT {JoinLinks.Columns} FROM join_link
                            WHERE stage_id = @stageId AND redeemed_at IS NULL AND created_at > @reuseAfter
                            ORDER BY id DESC LIMIT 1;""",
                        {| stageId = stageId
                           reuseAfter = Time.toDb reuseAfter |},
                        tx
                    )

                let! link =
                    match box existing with
                    | null ->
                        task {
                            let! _ =
                                conn.ExecuteAsync(
                                    "DELETE FROM join_link WHERE stage_id = @stageId AND redeemed_at IS NULL;",
                                    {| stageId = stageId |},
                                    tx
                                )

                            let! row =
                                conn.QuerySingleAsync<Rows.JoinLinkRow>(
                                    $"""INSERT INTO join_link (token, stage_id, created_at) VALUES (@token, @stageId, @at)
                                        RETURNING {JoinLinks.Columns};""",
                                    {| token = newToken ()
                                       stageId = stageId
                                       at = Time.toDb at |},
                                    tx
                                )

                            return JoinLinks.ofRow row
                        }
                    | _ -> Threading.Tasks.Task.FromResult(JoinLinks.ofRow existing)

                let! devices =
                    conn.ExecuteScalarAsync<int64>(
                        "SELECT COUNT(*) FROM join_link WHERE stage_id = @stageId AND redeemed_at > @since;",
                        {| stageId = stageId
                           since = Time.toDb redeemedSince |},
                        tx
                    )

                tx.Commit()
                return link, int devices
            }

        member _.Find token =
            task {
                use! conn = db.OpenAsync()

                let! row =
                    conn.QueryFirstOrDefaultAsync<Rows.JoinLinkRow>(
                        $"SELECT {JoinLinks.Columns} FROM join_link WHERE token = @token;",
                        {| token = token |}
                    )

                return
                    match box row with
                    | null -> None
                    | _ -> Some(JoinLinks.ofRow row)
            }

        member _.Redeem(token, at, notBefore) =
            task {
                use! conn = db.OpenAsync()

                // A single statement: of two devices opening the same link at once, only one gets it.
                let! marked =
                    conn.ExecuteAsync(
                        """UPDATE join_link SET redeemed_at = @at
                           WHERE token = @token AND redeemed_at IS NULL AND created_at > @notBefore;""",
                        {| token = token
                           at = Time.toDb at
                           notBefore = Time.toDb notBefore |}
                    )

                return marked = 1
            }

        member _.RedeemForJuror(token, at, notBefore) =
            task {
                use! conn = db.OpenAsync()
                // BEGIN IMMEDIATE: of two devices opening the same link at once, only one gets it, and two jurors
                // joining at once get different default names.
                use tx = conn.BeginTransaction()

                let! stageId =
                    conn.ExecuteScalarAsync<Nullable<int64>>(
                        """UPDATE join_link SET redeemed_at = @at
                           WHERE token = @token AND redeemed_at IS NULL AND created_at > @notBefore
                           RETURNING stage_id;""",
                        {| token = token
                           at = Time.toDb at
                           notBefore = Time.toDb notBefore |},
                        tx
                    )

                if not stageId.HasValue then
                    tx.Rollback()
                    return None
                else
                    let! taken =
                        conn.QueryAsync<string>("SELECT name FROM juror WHERE stage_id = @stageId;", {| stageId = stageId.Value |}, tx)

                    let! jurorId =
                        conn.ExecuteScalarAsync<int64>(
                            "INSERT INTO juror (stage_id, name, created_at) VALUES (@stageId, @name, @createdAt) RETURNING id;",
                            {| stageId = stageId.Value
                               name = Jurors.defaultName taken
                               createdAt = Time.toDb at |},
                            tx
                        )

                    tx.Commit()
                    return Some jurorId
            }

        member _.DeleteUnredeemed stageId =
            task {
                use! conn = db.OpenAsync()

                let! _ =
                    conn.ExecuteAsync(
                        "DELETE FROM join_link WHERE stage_id = @stageId AND redeemed_at IS NULL;",
                        {| stageId = stageId |}
                    )

                return ()
            }
