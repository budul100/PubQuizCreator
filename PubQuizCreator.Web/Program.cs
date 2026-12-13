using System.IO.Compression;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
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
            });

        builder.Services.AddAuthorization();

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

        app.MapBlazorHub().RequireAuthorization();

        app.MapGet(
            pattern: "/logout",
            handler: LogOutAsync).AllowAnonymous();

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

    #endregion Private Methods
}
