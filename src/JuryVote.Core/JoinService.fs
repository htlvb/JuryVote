namespace JuryVote.Core

open System
open FsToolkit.ErrorHandling

/// The QR code on a stage's page, and how many devices joined the stage through such codes in the last day.
type JoinLinkView =
    { Token: string
      ExpiresAt: DateTimeOffset
      Devices: int }

/// A device that opened a public stage's link may issue codes for the stage until ExpiresAt (its cookie's lifetime).
type IssuerSession =
    { StageId: int64
      LinkId: int64
      ExpiresAt: DateTimeOffset }

/// What the device that opened a link has become.
type JoinResult =
    /// Public stage: the device issues access codes.
    | IssuerJoined of IssuerSession
    /// The device already issues codes for the link's stage (e.g. the page was reloaded): it keeps its cookie and the
    /// link stays unused.
    | AlreadyIssuer of stageId: int64
    /// Jury stage: a new juror with a default name, which only admins see and can change.
    | JurorJoined of stageId: int64 * jurorId: int64
    /// The device already belongs to a juror of the link's stage: it stays that juror and the link stays unused.
    | AlreadyJuror of stageId: int64

/// What the device already is, from its cookies.
type DeviceRoles =
    { IssuerStageId: int64 option
      JurorId: int64 option }

/// Devices join a stage by scanning a one-time QR code that an admin shows on the stage page. On a public stage the
/// device then issues access codes for a day; on a jury stage it becomes a new juror.
type JoinService(stages: IStageStore, jurors: IJurorStore, links: IJoinLinkStore, generator: ICodeGenerator, clock: TimeProvider) =

    /// An unused link stops working after this.
    static member LinkLifetime = TimeSpan.FromMinutes 15.0

    /// The stage page polls the link; one older than this is replaced, so the QR code shown stays valid for at least
    /// 5 minutes after the last poll.
    static member LinkReuse = TimeSpan.FromMinutes 10.0

    /// Lifetime of the issuer cookie, and the period the "devices joined" count covers.
    static member DeviceLifetime = TimeSpan.FromDays 1.0

    member private _.Now = clock.GetUtcNow()

    /// The stage takes devices: it is current, and a jury stage has teams and criteria to score.
    member private _.GetJoinable(stageId: int64) =
        taskResult {
            let! details = stages.Get stageId
            let! details = details |> Result.requireSome (NotFound "Phase nicht gefunden.")

            do!
                details.Stage.IsCurrent
                |> Result.requireTrue (Conflict "Geräte lassen sich nur verbinden, solange die Phase offen ist.")

            if details.Stage.Kind = Jury then
                do!
                    (not details.Teams.IsEmpty && not details.Criteria.IsEmpty)
                    |> Result.requireTrue (Conflict "Bevor Jurymitglieder verbunden werden, müssen Teams und Kriterien angelegt sein.")

            return details
        }

    /// The link for the stage page's QR code, created if needed.
    member this.Link(stageId: int64) =
        taskResult {
            let! _ = this.GetJoinable stageId
            let now = this.Now

            let! link, devices =
                links.Current(stageId, generator.AccessCode, now, now - JoinService.LinkReuse, now - JoinService.DeviceLifetime)

            return
                { Token = link.Token
                  ExpiresAt = link.CreatedAt + JoinService.LinkLifetime
                  Devices = devices }
        }

    /// The QR code was hidden: its link stops working.
    member _.HideLink(stageId: int64) = links.DeleteUnredeemed stageId

    /// Redeems a link: the device becomes an issuer or a juror of the link's stage, depending on the stage's kind.
    member this.Join(token: string, device: DeviceRoles) =
        taskResult {
            let invalid = NotFound "Dieser QR-Code ist ungültig, abgelaufen oder wurde schon verwendet."
            let token = if isNull token then "" else token.Trim()
            do! (token <> "") |> Result.requireTrue invalid
            let! link = links.Find token
            let! link = link |> Result.requireSome invalid
            let! details = this.GetJoinable link.StageId
            let now = this.Now
            let notBefore = now - JoinService.LinkLifetime
            let usable = not link.Redeemed && link.CreatedAt > notBefore

            match details.Stage.Kind with
            | Public ->
                if device.IssuerStageId = Some link.StageId then
                    return AlreadyIssuer link.StageId
                else
                    do! usable |> Result.requireTrue invalid
                    let! redeemed = links.Redeem(token, now, notBefore)
                    do! redeemed |> Result.requireTrue invalid

                    return
                        IssuerJoined
                            { StageId = link.StageId
                              LinkId = link.Id
                              ExpiresAt = now + JoinService.DeviceLifetime }
            | Jury ->
                let! juror =
                    match device.JurorId with
                    | Some id -> jurors.Get id
                    | None -> Threading.Tasks.Task.FromResult None

                match juror with
                | Some j when j.StageId = link.StageId -> return AlreadyJuror link.StageId
                | _ ->
                    do! usable |> Result.requireTrue invalid
                    let! jurorId = links.RedeemForJuror(token, now, notBefore)
                    let! jurorId = jurorId |> Result.requireSome invalid
                    return JurorJoined(link.StageId, jurorId)
        }
