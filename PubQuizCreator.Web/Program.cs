using System.IO.Compression;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Interfaces;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Data;
using PubQuizCreator.Services.App;
using PubQuizCreator.Services.Content;
using PubQuizCreator.Services.Data;
using PubQuizCreator.Services.Export;
using PubQuizCreator.Web.Helpers;
using PubQuizCreator.Web.Pages;
using QuestPDF.Infrastructure;

internal sealed class Program
{
    #region Private Fields

    private const int InviteAttemptsPerMinute = 10;

    private const string InvitePolicy = "invite";

    private const int LoginAttemptsPerMinute = 5;

    private static readonly FileExtensionContentTypeProvider contentTypeProvider = new();

    #endregion Private Fields

    #region Private Methods

    private static async Task<IResult> CreateJsonAsync([FromRoute] Guid quizId,
        [FromQuery(Name = "rounds")] string? query, QuizService quizService, CancellationToken ct)
    {
        var quiz = await quizService.GetDetailAsync(
            quizId: quizId,
            ct: ct);
        if (quiz == default)
        {
            return Results.NotFound();
        }

        var rounds = GetRounds(
            rounds: quiz.Rounds,
            query: query);

        var jsonBytes = quiz.CreateJson(rounds);
        var filename = $"{quiz.Date:yyyy-MM-dd}_data.json";

        return Results.File(
            fileContents: jsonBytes,
            contentType: "application/json",
            fileDownloadName: filename);
    }

    private static async Task<IResult> CreatePptxAsync([FromRoute] Guid quizId,
        [FromQuery(Name = "rounds")] string? query, [FromQuery] string? template, QuizService quizService,
        FileService exportService, SettingsService settingsService, CancellationToken ct)
    {
        var quiz = await quizService.GetDetailAsync(quizId: quizId, ct: ct);
        if (quiz == default)
        {
            return Results.NotFound();
        }

        var rounds = GetRounds(
            rounds: quiz.Rounds,
            query: query).ToArray();
        if (rounds.Length == 0)
        {
            return Results.BadRequest("No rounds with slots found for the given selection.");
        }

        if (string.IsNullOrWhiteSpace(template))
        {
            return Results.BadRequest("Query parameter 'template' is required.");
        }

        var templatePath = settingsService.GetPptxTemplatePath(template);
        if (templatePath == null)
        {
            return Results.NotFound($"Template '{template}' not found.");
        }

        var date = quiz.Date;
        var templateName = Path.GetFileNameWithoutExtension(templatePath).ToLower();

        if (rounds.Length == 1)
        {
            var round = rounds[0];
            var pptx = await exportService.ExportAsync(
                round: round,
                templatePath: templatePath,
                ct: ct);

            var filename = $"{date:yyyy-MM-dd}_r{round.Position:D1}_{templateName}.pptx";

            return Results.File(
                fileContents: pptx,
                contentType: "application/vnd.openxmlformats-officedocument.presentationml.presentation",
                fileDownloadName: filename);
        }
        else
        {
            byte[] zipBytes;

            using (var zipStream = new MemoryStream())
            {
                using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: false))
                {
                    foreach (var round in rounds)
                    {
                        var pptx = await exportService.ExportAsync(
                            round: round,
                            templatePath: templatePath,
                            ct: ct);

                        var entryName = $"{date:yyyy-MM-dd}_r{round.Position:D1}_{templateName}.pptx";

                        using var entryStream = zip.CreateEntry(
                            entryName: entryName,
                            compressionLevel: CompressionLevel.Fastest).Open();

                        entryStream.Write(pptx);
                    }
                }

                zipBytes = zipStream.ToArray();
            }

            var zipFilename = $"{date:yyyy-MM-dd}_{templateName}.zip";

            return Results.File(
                fileContents: zipBytes,
                contentType: "application/zip",
                fileDownloadName: zipFilename);
        }
    }

    private static async Task<IResult> CreatePrintAsync([FromRoute] Guid quizId,
        [FromQuery(Name = "rounds")] string? query, QuizService quizService, PrintService printService,
        CancellationToken ct)
    {
        var quiz = await quizService.GetDetailAsync(
            quizId: quizId,
            ct: ct);
        if (quiz == default)
        {
            return Results.NotFound();
        }

        var roundIds = GetGuids(query);

        if (roundIds.Count > 0)
        {
            quiz.Rounds = quiz.Rounds
                .Where(r => roundIds.Contains(r.Id)).ToList();
        }

        var contents = printService.Print(quiz);
        var filename = $"{quiz.Date:yyyy-MM-dd}_quiz.pdf";

        return Results.File(
            fileContents: contents,
            contentType: "application/pdf",
            fileDownloadName: filename);
    }

    private static IResult DownloadMedia(string fileName, SettingsService settingsService)
    {
        var safeFileName = Path.GetFileName(fileName);
        var filePath = Path.Combine(settingsService.GetPathMedia(), safeFileName);

        if (!File.Exists(filePath))
        {
            return Results.NotFound();
        }

        return Results.File(
            path: filePath,
            fileDownloadName: safeFileName);
    }

    private static HashSet<Guid> GetGuids(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        return query
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty)
            .Where(g => g != Guid.Empty).ToHashSet();
    }

    private static IResult GetMedia(string fileName, SettingsService settingsService)
    {
        var safeFileName = Path.GetFileName(fileName);
        var filePath = Path.Combine(settingsService.GetPathMedia(), safeFileName);

        // Only whitelisted types are served, so an uploaded .html or .svg can never run on the app origin
        if (!MediaService.IsExtensionAllowed(safeFileName)
            || !File.Exists(filePath))
        {
            return Results.NotFound();
        }

        if (!contentTypeProvider.TryGetContentType(safeFileName, out var contentType))
        {
            contentType = "application/octet-stream";
        }

        return Results.File(
            path: filePath,
            contentType: contentType,
            lastModified: File.GetLastWriteTimeUtc(filePath),
            enableRangeProcessing: true);
    }

    private static IEnumerable<Round> GetRounds(IEnumerable<Round> rounds, string? query)
    {
        var roundIds = GetGuids(query);

        return rounds
            .Where(r => r.Slots.Count > 0
                && (roundIds.Count == 0 || roundIds.Contains(r.Id)))
            .OrderBy(r => r.Position).ToArray();
    }

    private static bool IsAllowed(AuthorizationHandlerContext context)
    {
        // Everybody without the contributor role is an admin, contributors only get routes that opt in
        if (!context.User.IsInRole(AuthNames.RoleContributor))
        {
            return true;
        }

        return context.Resource is Microsoft.AspNetCore.Components.RouteData routeData
            && routeData.PageType.IsDefined(
                attributeType: typeof(AllowContributorAttribute),
                inherit: false);
    }

    private static async Task<IResult> LogOutAsync(HttpContext ctx)
    {
        await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.Redirect("/login");
    }

    private static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        var overridePath = SettingsService.GetPathOverride(builder.Configuration);

        builder.Configuration.AddJsonFile(
            path: overridePath,
            optional: true,
            reloadOnChange: true);

        builder.Services
            .AddSingleton<SettingsService>();
        builder.Services
            .AddSingleton<ExportNotifier>();

        builder.Services
            .AddScoped<ToastService>();
        builder.Services
            .AddScoped<QuizService>();
        builder.Services
            .AddScoped<CategoryService>();
        builder.Services
            .AddScoped<TemplateService>();
        builder.Services
            .AddScoped<QuestionService>();
        builder.Services
            .AddScoped<IdeaService>();
        builder.Services
            .AddScoped<ContributorService>();
        builder.Services
            .AddScoped<SearchService>();
        builder.Services
            .AddScoped<MediaService>();
        builder.Services
            .AddScoped<MediaCleanupService>();
        builder.Services
            .AddScoped<StateService>();
        builder.Services
            .AddScoped<PrintService>();
        builder.Services
            .AddScoped<FileService>();

        var connectionString = builder.Configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");

        var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
        dataSourceBuilder.UseVector();

        var dataSource = dataSourceBuilder.Build();

        builder.Services.AddDbContextFactory<AppDbContext>(options =>
            options.UseNpgsql(dataSource, o => o.UseVector()));

        builder.Services
            .AddRazorPages();

        builder.Services.AddServerSideBlazor(options =>
        {
            options.DetailedErrors = builder.Environment.IsDevelopment();
            options.DisconnectedCircuitMaxRetained = 100;
            options.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(3);
            options.MaxBufferedUnacknowledgedRenderBatches = 10;
        });

        builder.Services.AddSignalR(options =>
        {
            options.MaximumReceiveMessageSize = Constants.MaxHubMessageSizeBytes;
            options.KeepAliveInterval = TimeSpan.FromSeconds(10);
            options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
            options.HandshakeTimeout = TimeSpan.FromSeconds(15);
        });

        var uriString = builder.Configuration["Ollama:BaseUrl"]
            ?? throw new InvalidOperationException("Ollama:BaseUrl is not configured.");

        builder.Services.AddHttpClient<IEmbeddingService, OllamaService>(client =>
        {
            client.BaseAddress = new Uri(uriString);
            client.Timeout = TimeSpan.FromSeconds(Constants.OllamaEmbeddingTimeoutSeconds);
        });

        builder.Services.AddHttpClient("OllamaHealth", client =>
        {
            client.BaseAddress = new Uri(uriString);
            client.Timeout = TimeSpan.FromSeconds(Constants.OllamaHealthTimeoutSeconds);
        });

        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.LoginPath = "/login";
                options.LogoutPath = "/logout";
                options.ExpireTimeSpan = TimeSpan.FromDays(30);
                options.SlidingExpiration = true;
                options.Events.OnValidatePrincipal = ValidateContributorAsync;
            });

        builder.Services.AddAuthorizationBuilder()
            .SetDefaultPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireAssertion(IsAllowed)
                .Build())
            .AddPolicy(
                name: AuthNames.PolicyMember,
                configurePolicy: policy => policy.RequireAuthenticatedUser());

        // Optional: keep the keys outside the container, otherwise every deployment signs all users out
        var keysPath = builder.Configuration["DataProtection:KeyPath"];

        if (!string.IsNullOrWhiteSpace(keysPath))
        {
            Directory.CreateDirectory(keysPath);

            builder.Services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
                .SetApplicationName("PubQuizCreator");
        }

        // Brute force protection: only login attempts (POST) are limited, per client address
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(LoginModel.RateLimitPolicy, context =>
            {
                if (!HttpMethods.IsPost(context.Request.Method))
                {
                    return RateLimitPartition.GetNoLimiter("login-page");
                }

                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = LoginAttemptsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    });
            });

            options.AddPolicy(InvitePolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = InviteAttemptsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
        });

        QuestPDF.Settings.License = LicenseType.Community;

        var app = builder.Build();

        if (builder.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            using var db = app.Services
                .GetRequiredService<IDbContextFactory<AppDbContext>>()
                .CreateDbContext();

            db.Database.Migrate();
        }

        if (!builder.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/Error");
            app.UseHsts();
        }

        if (!builder.Environment.IsDevelopment()
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISABLE_HTTPS_REDIRECT")))
        {
            app.UseHttpsRedirection();
        }

        app.UseStaticFiles();
        app.UseRouting();

        app.UseRateLimiter();

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapBlazorHub().RequireAuthorization(AuthNames.PolicyMember);

        app.MapGet(
            pattern: "/logout",
            handler: LogOutAsync).AllowAnonymous();

        app.MapGet(
            pattern: "/invite/{token}",
            handler: RedeemInviteAsync).AllowAnonymous().RequireRateLimiting(InvitePolicy);

        app.MapGet(
            pattern: "/export/quiz/{quizId:guid}/pdf",
            handler: CreatePrintAsync).RequireAuthorization();

        app.MapGet(
            pattern: "/export/quiz/{quizId:guid}/json",
            handler: CreateJsonAsync).RequireAuthorization();

        app.MapGet(
            pattern: "/export/quiz/{quizId:guid}/pptx",
            handler: CreatePptxAsync).RequireAuthorization();

        app.MapGet(
            pattern: "/media/download/{fileName}",
            handler: DownloadMedia).RequireAuthorization();

        app.MapGet(
            pattern: "/media/{fileName}",
            handler: GetMedia).RequireAuthorization();

        app.MapFallbackToPage("/_Host");

        app.Run();
    }

    private static async Task<IResult> RedeemInviteAsync(string token, ContributorService contributorService,
        HttpContext ctx, CancellationToken ct)
    {
        // An admin session is never replaced by a contributor session, use another browser to test a link
        if (ctx.User.Identity?.IsAuthenticated == true
            && !ctx.User.IsInRole(AuthNames.RoleContributor))
        {
            return Results.Redirect("/");
        }

        var contributor = await contributorService.RedeemAsync(
            token: token,
            ct: ct);
        if (contributor is null)
        {
            return Results.Text(
                content: "This invite link is invalid or has been revoked.",
                statusCode: StatusCodes.Status404NotFound);
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, contributor.Name),
            new(ClaimTypes.NameIdentifier, contributor.Id.ToString()),
            new(ClaimTypes.Role, AuthNames.RoleContributor),
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

        await ctx.SignInAsync(
            scheme: CookieAuthenticationDefaults.AuthenticationScheme,
            principal: new ClaimsPrincipal(identity),
            properties: new AuthenticationProperties { IsPersistent = true });

        return Results.Redirect("/ideas/new");
    }

    private static async Task ValidateContributorAsync(CookieValidatePrincipalContext context)
    {
        var user = context.Principal;
        if (user is null
            || !user.IsInRole(AuthNames.RoleContributor))
        {
            return;
        }

        // Deleting a contributor ends the session with the next request
        var isValid = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            && await context.HttpContext.RequestServices
                .GetRequiredService<ContributorService>()
                .ExistsAsync(
                    id: id,
                    ct: context.HttpContext.RequestAborted);

        if (!isValid)
        {
            context.RejectPrincipal();

            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }

    #endregion Private Methods
}
