namespace JuryVote.Api

open System
open System.Threading
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.Logging
open JuryVote.Core

/// Closes stages whose closing time has come (and so opens the next stage), even if no admin is online.
/// Votes check the closing time themselves, so the interval only delays the next stage opening.
type StageCloser(stages: StageService, logger: ILogger<StageCloser>) =
    inherit BackgroundService()

    static member Interval = TimeSpan.FromSeconds 5.0

    override _.ExecuteAsync(stoppingToken: CancellationToken) =
        task {
            use timer = new PeriodicTimer(StageCloser.Interval)

            let mutable running = true

            while running do
                try
                    let! closed = stages.CloseDue()

                    if closed > 0 then
                        logger.LogInformation("Closed {Count} stage(s) at their closing time.", closed)
                with ex ->
                    logger.LogError(ex, "Closing due stages failed.")

                try
                    let! tick = timer.WaitForNextTickAsync stoppingToken
                    running <- tick
                with :? OperationCanceledException ->
                    running <- false
        }
