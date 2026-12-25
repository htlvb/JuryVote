module JuryVote.Api.Program

open System
open System.Security.Claims
open System.Threading
open System.Threading.RateLimiting
open System.Threading.Tasks
open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Authentication.Cookies
open Microsoft.AspNetCore.Authentication.OpenIdConnect
open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.DataProtection
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.HttpOverrides
open Microsoft.AspNetCore.RateLimiting
open Microsoft.AspNetCore.Routing
open Microsoft.Extensions.Configuration
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.Logging
open JuryVote.Core
open JuryVote.Data
open JuryVote.Api.Auth

type KeycloakSettings =
    { Authority: string
      ClientId: string
      ClientSecret: string
      AdminRole: string
      RequireHttpsMetadata: bool }

    static member Read(config: IConfiguration) =
        let section = config.GetSection "Keycloak"

        let required key =
            match section[key] with
            | null
            | "" -> failwith $"Configuration value Keycloak:{key} is missing."
            | value -> value

        { Authority = required "Authority"
          ClientId = required "ClientId"
          ClientSecret = required "ClientSecret"
          AdminRole = required "AdminRole"
          RequireHttpsMetadata = section.GetValue("RequireHttpsMetadata", true) }

/// Unsafe API requests must carry this header. Browsers don't send custom headers cross-site
/// without a CORS preflight, which this app never allows.
[<Literal>]
let CsrfHeader = "X-JuryVote"

/// API calls get status codes instead of redirects.
let apiStatusInsteadOfRedirect (options: CookieAuthenticationOptions) =
    options.Events.OnRedirectToLogin <-
        fun ctx ->
            ctx.Response.StatusCode <- StatusCodes.Status401Unauthorized
            Task.CompletedTask

    options.Events.OnRedirectToAccessDenied <-
        fun ctx ->
            ctx.Response.StatusCode <- StatusCodes.Status403Forbidden
            Task.CompletedTask

let addAuth (services: IServiceCollection) (keycloak: KeycloakSettings) =
    services
        .AddAuthentication(Schemes.Juror)
        .AddCookie(
            Schemes.Admin,
            fun o ->
                o.Cookie.Name <- "juryvote.admin"
                o.Cookie.HttpOnly <- true
                o.Cookie.SameSite <- SameSiteMode.Lax
                o.Cookie.SecurePolicy <- CookieSecurePolicy.SameAsRequest
                o.ExpireTimeSpan <- TimeSpan.FromHours 12.0
                o.SlidingExpiration <- true
                apiStatusInsteadOfRedirect o
        )
        .AddCookie(
            Schemes.Juror,
            fun o ->
                o.Cookie.Name <- "juryvote.juror"
                o.Cookie.HttpOnly <- true
                o.Cookie.SameSite <- SameSiteMode.Strict
                o.Cookie.SecurePolicy <- CookieSecurePolicy.SameAsRequest
                o.Cookie.IsEssential <- true
                o.ExpireTimeSpan <- TimeSpan.FromDays 1.0
                o.SlidingExpiration <- false
                apiStatusInsteadOfRedirect o
        )
        .AddCookie(
            Schemes.Voter,
            fun o ->
                o.Cookie.Name <- "juryvote.voter"
                o.Cookie.HttpOnly <- true
                o.Cookie.SameSite <- SameSiteMode.Strict
                o.Cookie.SecurePolicy <- CookieSecurePolicy.SameAsRequest
                o.Cookie.IsEssential <- true
                // The expiry is set per sign-in (closing time + 1 h, or 1 day).
                o.SlidingExpiration <- false
                apiStatusInsteadOfRedirect o
        )
        .AddCookie(
            Schemes.Issuer,
            fun o ->
                o.Cookie.Name <- "juryvote.issuer"
                o.Cookie.HttpOnly <- true
                o.Cookie.SameSite <- SameSiteMode.Strict
                o.Cookie.SecurePolicy <- CookieSecurePolicy.SameAsRequest
                o.Cookie.IsEssential <- true
                o.ExpireTimeSpan <- JoinService.DeviceLifetime
                o.SlidingExpiration <- false
                apiStatusInsteadOfRedirect o
        )
        .AddOpenIdConnect(
            Schemes.Oidc,
            fun o ->
                o.SignInScheme <- Schemes.Admin
                o.SignOutScheme <- Schemes.Admin
                o.Authority <- keycloak.Authority
                o.ClientId <- keycloak.ClientId
                o.ClientSecret <- keycloak.ClientSecret
                o.RequireHttpsMetadata <- keycloak.RequireHttpsMetadata
                o.ResponseType <- "code"
                // Default would be form_post: a cross-site POST that doesn't carry the Lax correlation cookie.
                o.ResponseMode <- "query"
                o.UsePkce <- true
                o.MapInboundClaims <- false
                o.GetClaimsFromUserInfoEndpoint <- true
                o.Scope.Clear()

                for scope in [ "openid"; "profile"; "email" ] do
                    o.Scope.Add scope

                o.TokenValidationParameters.NameClaimType <- ClaimNames.Name
                o.TokenValidationParameters.RoleClaimType <- ClaimNames.Role
                // The callback is a top-level GET (response_mode=query), so Lax cookies suffice and work over http in development.
                o.CorrelationCookie.SameSite <- SameSiteMode.Lax
                o.CorrelationCookie.SecurePolicy <- CookieSecurePolicy.SameAsRequest
                o.NonceCookie.SameSite <- SameSiteMode.Lax
                o.NonceCookie.SecurePolicy <- CookieSecurePolicy.SameAsRequest
                // Only the ID token is kept (needed for the Keycloak logout); access and refresh tokens aren't.
                o.SaveTokens <- true

                o.Events.OnTokenValidated <-
                    fun ctx ->
                        match ctx.Principal.Identity with
                        | :? ClaimsIdentity as identity ->
                            let existing =
                                identity.FindAll ClaimNames.Role |> Seq.map _.Value |> Set.ofSeq

                            for role in keycloakRoles keycloak.ClientId ctx.TokenEndpointResponse.AccessToken do
                                if not (existing.Contains role) then
                                    identity.AddClaim(Claim(ClaimNames.Role, role))
                        | _ -> ()

                        Task.CompletedTask

                o.Events.OnTicketReceived <-
                    fun ctx ->
                        let idTokens = ctx.Properties.GetTokens() |> Seq.filter (fun t -> t.Name = "id_token")
                        ctx.Properties.StoreTokens idTokens
                        Task.CompletedTask
        )
    |> ignore

    services
        .AddAuthorizationBuilder()
        .AddPolicy(
            Policies.Admin,
            fun p ->
                p.AddAuthenticationSchemes(Schemes.Admin).RequireAuthenticatedUser().RequireClaim(ClaimNames.Role, keycloak.AdminRole)
                |> ignore
        )
        .AddPolicy(
            Policies.Issuer,
            fun p ->
                p
                    .AddAuthenticationSchemes(Schemes.Admin, Schemes.Issuer)
                    .RequireAssertion(fun ctx ->
                        ctx.User.HasClaim(ClaimNames.Role, keycloak.AdminRole)
                        || (tryIssuerStageId ctx.User).IsSome)
                |> ignore
        )
        .AddPolicy(
            Policies.Voter,
            fun p ->
                p.AddAuthenticationSchemes(Schemes.Voter).RequireAuthenticatedUser().RequireClaim(ClaimNames.VoterId)
                |> ignore
        )
        .AddPolicy(
            Policies.Juror,
            fun p ->
                p.AddAuthenticationSchemes(Schemes.Juror).RequireAuthenticatedUser().AddRequirements(ActiveJurorRequirement())
                |> ignore
        )
    |> ignore

    services.AddSingleton<IAuthorizationHandler, ActiveJurorHandler>() |> ignore

let addApp (services: IServiceCollection) (connectionString: string) =
    let db = SqliteConnectionFactory connectionString
    let jurorStore = JurorStore db
    services.AddSingleton(db) |> ignore
    services.AddSingleton<IContestStore>(ContestStore db) |> ignore
    services.AddSingleton<IStageStore>(StageStore db) |> ignore
    services.AddSingleton<IJurorStore>(jurorStore) |> ignore
    services.AddSingleton<IJurorSessionCheck>(jurorStore) |> ignore
    services.AddSingleton<IVoteStore>(VoteStore db) |> ignore
    services.AddSingleton<IPublicVoteStore>(PublicVoteStore db) |> ignore
    services.AddSingleton<IAccessCodeStore>(AccessCodeStore db) |> ignore
    services.AddSingleton<IJoinLinkStore>(JoinLinkStore db) |> ignore
    services.AddSingleton<ICodeGenerator>(Codes.RandomCodeGenerator()) |> ignore
    services.AddSingleton<TimeProvider>(TimeProvider.System) |> ignore
    services.AddSingleton<ContestService>() |> ignore
    services.AddSingleton<StageService>() |> ignore
    services.AddHostedService<StageCloser>() |> ignore
    services.AddSingleton<VotingService>() |> ignore
    services.AddSingleton<PublicVotingService>() |> ignore
    services.AddSingleton<JoinService>() |> ignore

/// Resolves a relative SQLite file path against the content root (not the current directory)
/// and creates the database folder if needed.
let resolveSqlitePath (contentRoot: string) (connectionString: string) =
    let builder = Microsoft.Data.Sqlite.SqliteConnectionStringBuilder connectionString
    let source = builder.DataSource

    let inMemory =
        builder.Mode = Microsoft.Data.Sqlite.SqliteOpenMode.Memory
        || String.IsNullOrEmpty source
        || source = ":memory:"

    if not inMemory then
        let path = IO.Path.GetFullPath(source, contentRoot)
        IO.Directory.CreateDirectory(IO.Path.GetDirectoryName path) |> ignore
        builder.DataSource <- path

    builder.ToString()

/// Limits anonymous requests that create rows (redeeming codes and join links) per client IP. Behind a reverse proxy
/// this needs ForwardedHeaders:Enabled, otherwise all clients share the proxy's address.
let addRateLimits (services: IServiceCollection) (redeemRequestsPerMinute: int) =
    services.AddRateLimiter(fun o ->
        o.RejectionStatusCode <- StatusCodes.Status429TooManyRequests

        o.OnRejected <-
            Func<OnRejectedContext, CancellationToken, ValueTask>(fun ctx ct ->
                ValueTask(
                    ctx.HttpContext.Response.WriteAsJsonAsync({| error = "Zu viele Anfragen. Bitte warte eine Minute und versuche es dann erneut." |}, ct)
                ))

        let perIp (permitsPerMinute: int) =
            Func<HttpContext, RateLimitPartition<string>>(fun ctx ->
                let ip =
                    match ctx.Connection.RemoteIpAddress with
                    | null -> "unknown"
                    | address -> address.ToString()

                RateLimitPartition.GetFixedWindowLimiter(
                    ip,
                    fun _ ->
                        FixedWindowRateLimiterOptions(
                            PermitLimit = permitsPerMinute,
                            Window = TimeSpan.FromMinutes 1.0,
                            QueueLimit = 0
                        )
                ))

        // Many visitors may share the venue Wi-Fi's public IP, so this limit is generous.
        o.AddPolicy(RateLimits.Redeem, perIp redeemRequestsPerMinute) |> ignore)
    |> ignore

let requireCsrfHeader (ctx: HttpContext) (next: RequestDelegate) =
    let m = ctx.Request.Method
    let safe = HttpMethods.IsGet m || HttpMethods.IsHead m || HttpMethods.IsOptions m

    if ctx.Request.Path.StartsWithSegments(PathString "/api") && not safe && not (ctx.Request.Headers.ContainsKey CsrfHeader) then
        ctx.Response.StatusCode <- StatusCodes.Status400BadRequest
        ctx.Response.WriteAsJsonAsync {| error = $"Der Header {CsrfHeader} fehlt." |}
    else
        next.Invoke ctx

[<EntryPoint>]
let main args =
    let builder = WebApplication.CreateBuilder args
    let config = builder.Configuration

    let connectionString =
        match config.GetConnectionString "JuryVote" with
        | null
        | "" -> "Data Source=juryvote.db"
        | cs -> cs
        |> resolveSqlitePath builder.Environment.ContentRootPath

    addApp builder.Services connectionString

    // Cookies are encrypted with these keys; keep them across restarts so devices don't have to join again.
    match config["DataProtection:KeysPath"] with
    | null
    | "" -> ()
    | path -> builder.Services.AddDataProtection().PersistKeysToFileSystem(IO.DirectoryInfo path) |> ignore

    addAuth builder.Services (KeycloakSettings.Read config)
    addRateLimits builder.Services (config.GetValue("RateLimiting:RedeemRequestsPerMinute", 300))
    builder.Services.AddControllers() |> ignore

    let app = builder.Build()

    // Creates the database on first start and applies pending DDL scripts.
    Migrations.run (app.Services.GetRequiredService<SqliteConnectionFactory>()) (TimeProvider.System.GetUtcNow())
    |> _.GetAwaiter().GetResult()
    |> List.iter (fun v -> printfn $"Applied DDL script {v}.")

    if config.GetValue("ForwardedHeaders:Enabled", false) then
        // Only enable behind a reverse proxy that sets these headers.
        let options =
            ForwardedHeadersOptions(ForwardedHeaders = (ForwardedHeaders.XForwardedFor ||| ForwardedHeaders.XForwardedProto))

        options.KnownIPNetworks.Clear()
        options.KnownProxies.Clear()
        app.UseForwardedHeaders options |> ignore

    app.UseStaticFiles() |> ignore
    app.UseRateLimiter() |> ignore
    app.UseAuthentication() |> ignore
    app.UseAuthorization() |> ignore
    app.Use(Func<HttpContext, RequestDelegate, Task>(requireCsrfHeader)) |> ignore

    // Development only: random delays, errors and dropped connections on /api (see Chaos.fs, "Chaos" settings).
    if app.Environment.IsDevelopment() then
        let logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger "JuryVote.Chaos"

        if (Chaos.Settings.Read config).Enabled then
            logger.LogWarning "Chaos engineering is enabled: /api requests are randomly delayed and failed (Chaos:Enabled)."

        app.Use(Func<HttpContext, RequestDelegate, Task>(Chaos.middleware config logger Random.Shared)) |> ignore
    app.MapControllers() |> ignore

    (app :> IEndpointRouteBuilder)
        .Map("/api/{**rest}", RequestDelegate(fun ctx -> ctx.Response.StatusCode <- 404; Task.CompletedTask))
    |> ignore

    app.MapFallbackToFile "index.html" |> ignore
    app.Run()
    0
