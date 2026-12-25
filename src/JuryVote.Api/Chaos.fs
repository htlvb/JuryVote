/// Chaos engineering for development: randomly delays /api requests, fails them, drops the connection,
/// or drops the response after the request was processed. Only registered in the Development environment.
/// Settings are read on every request, so editing appsettings.Development.json takes effect immediately.
module JuryVote.Api.Chaos

open System
open System.IO
open System.Threading.Tasks
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.Configuration
open Microsoft.Extensions.Logging

type Settings =
    { Enabled: bool
      /// Probability (0–1) that a request is delayed.
      DelayRate: float
      MinDelayMs: int
      MaxDelayMs: int
      /// Probability that the server answers 500/503 instead of processing the request.
      ErrorRate: float
      /// Probability that the connection is dropped before the request is processed.
      AbortRate: float
      /// Probability that the request is processed but the connection is dropped instead of answering.
      LostResponseRate: float
      /// Path prefixes below /api that are never touched.
      ExcludedPaths: string list }

    static member Read(config: IConfiguration) =
        let section = config.GetSection "Chaos"
        let rate (key: string) = Math.Clamp(section.GetValue(key, 0.0), 0.0, 1.0)
        let minDelay = max 0 (section.GetValue("MinDelayMs", 0))

        { Enabled = section.GetValue("Enabled", false)
          DelayRate = rate "DelayRate"
          MinDelayMs = minDelay
          MaxDelayMs = max minDelay (section.GetValue("MaxDelayMs", minDelay))
          ErrorRate = rate "ErrorRate"
          AbortRate = rate "AbortRate"
          LostResponseRate = rate "LostResponseRate"
          ExcludedPaths =
            section.GetSection("ExcludedPaths").GetChildren()
            |> Seq.choose (fun c -> Option.ofObj c.Value)
            |> List.ofSeq }

type Outcome =
    | Pass
    | Fail of statusCode: int
    | Abort
    | LoseResponse

type Plan = { DelayMs: int option; Outcome: Outcome }

/// Decides what happens to one request. `roll` returns uniformly distributed numbers in [0, 1).
let decide (s: Settings) (roll: unit -> float) : Plan =
    let delay =
        if roll () < s.DelayRate then
            Some(s.MinDelayMs + int (roll () * float (s.MaxDelayMs - s.MinDelayMs)))
        else
            None

    let r = roll ()

    let outcome =
        if r < s.ErrorRate then Fail(if roll () < 0.5 then 500 else 503)
        elif r < s.ErrorRate + s.AbortRate then Abort
        elif r < s.ErrorRate + s.AbortRate + s.LostResponseRate then LoseResponse
        else Pass

    { DelayMs = delay; Outcome = outcome }

let applies (s: Settings) (path: PathString) =
    s.Enabled
    && path.StartsWithSegments(PathString "/api")
    && not (s.ExcludedPaths |> List.exists (fun p -> path.StartsWithSegments(PathString p)))

let middleware (config: IConfiguration) (logger: ILogger) (random: Random) =
    fun (ctx: HttpContext) (next: RequestDelegate) ->
        task {
            let s = Settings.Read config

            if not (applies s ctx.Request.Path) then
                do! next.Invoke ctx
            else
                let plan = decide s random.NextDouble
                let request = $"{ctx.Request.Method} {ctx.Request.Path}"

                match plan.DelayMs with
                | Some ms ->
                    logger.LogInformation("Chaos: delaying {Request} by {DelayMs} ms", request, ms)
                    ctx.Response.Headers["X-Chaos-Delay"] <- string ms

                    try
                        do! Task.Delay(ms, ctx.RequestAborted)
                    with :? OperationCanceledException ->
                        ()
                | None -> ()

                if not ctx.RequestAborted.IsCancellationRequested then
                    match plan.Outcome with
                    | Pass -> do! next.Invoke ctx
                    | Fail status ->
                        logger.LogWarning("Chaos: answering {Request} with {Status}", request, status)
                        ctx.Response.StatusCode <- status
                        ctx.Response.Headers["X-Chaos"] <- "error"
                        do! ctx.Response.WriteAsJsonAsync {| error = $"Chaos: simulierter Serverfehler ({status})." |}
                    | Abort ->
                        logger.LogWarning("Chaos: dropping the connection of {Request} before processing", request)
                        ctx.Abort()
                    | LoseResponse ->
                        // Process the request into a buffer, then drop the connection: the change is saved,
                        // but the client never learns about it.
                        let original = ctx.Response.Body
                        use buffer = new MemoryStream()
                        ctx.Response.Body <- buffer

                        try
                            do! next.Invoke ctx
                        finally
                            ctx.Response.Body <- original

                        logger.LogWarning(
                            "Chaos: {Request} was processed ({Status}), dropping the response",
                            request,
                            ctx.Response.StatusCode
                        )

                        ctx.Abort()
        }
        :> Task
