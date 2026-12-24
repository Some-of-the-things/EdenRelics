using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Eden_Relics_BE.Data;
using Eden_Relics_BE.Data.Entities;
using Eden_Relics_BE.Data.Interceptors;
using Npgsql;
using Eden_Relics_BE.Repositories;
using Eden_Relics_BE.Services;
using Eden_Relics_BE.Services.CrossListing;
using Fido2NetLib;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Serialize enums (e.g. ProductStatus) as kebab-case strings rather than ints
        // so frontend payloads stay readable.
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.KebabCaseLower));
        options.JsonSerializerOptions.Converters.Add(new NulRejectingStringConverter());
    });
builder.Services.AddOpenApi();

// Small by default so an anonymous caller can't post huge bodies. Upload routes raise it with
// [RequestSizeLimit]; the big admin ones are capped by UploadLimits.MaxUploadBytes (4GB, under
// R2's 5GB single-part PUT limit).
builder.Services.Configure<KestrelServerOptions>(options =>
{
    options.Limits.MaxRequestBodySize = UploadLimits.DefaultRequestBytes;
});
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = long.MaxValue;
    options.ValueLengthLimit = int.MaxValue;
});
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = ctx =>
    {
        ctx.ProblemDetails.Extensions.Remove("traceId");
    };
});

// Rate limiting (disabled in Testing environment)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    bool isTesting = builder.Environment.EnvironmentName is "Testing" or "Development";
    options.AddPolicy("auth", httpContext =>
        isTesting
            ? RateLimitPartition.GetNoLimiter("none")
            : RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Request.Headers["Fly-Client-IP"].FirstOrDefault()
                    ?? httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
                    ?? httpContext.Connection.RemoteIpAddress?.ToString()
                    ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
    options.AddPolicy("contact", httpContext =>
        isTesting
            ? RateLimitPartition.GetNoLimiter("none")
            : RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Request.Headers["Fly-Client-IP"].FirstOrDefault()
                    ?? httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
                    ?? httpContext.Connection.RemoteIpAddress?.ToString()
                    ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 3,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
    // Generous cap for abuse-prone but legitimately repeatable public endpoints
    // (checkout retries, calendar clients polling the iCal feed).
    options.AddPolicy("public-write", httpContext =>
        isTesting
            ? RateLimitPartition.GetNoLimiter("none")
            : RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Request.Headers["Fly-Client-IP"].FirstOrDefault()
                    ?? httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
                    ?? httpContext.Connection.RemoteIpAddress?.ToString()
                    ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
    // Product view and "in baskets" counters. Separate from public-write so that browsing
    // quickly never uses up someone's allowance for checking out.
    options.AddPolicy("counter", httpContext =>
        isTesting
            ? RateLimitPartition.GetNoLimiter("none")
            : RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Request.Headers["Fly-Client-IP"].FirstOrDefault()
                    ?? httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
                    ?? httpContext.Connection.RemoteIpAddress?.ToString()
                    ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 60,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
});
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
});
// /healthz = liveness (no checks -> always healthy while the process is up; Fly uses this so a DB
// fault can't make it restart healthy machines). /readyz = readiness, runs the DB probe (tag "ready").
builder.Services.AddHealthChecks()
    .AddCheck<Eden_Relics_BE.HealthChecks.DatabaseReadinessCheck>("database", tags: ["ready"]);

// Database — prefer DATABASE_URL (Fly Postgres), fall back to ConnectionStrings:DefaultConnection
string connectionString = Environment.GetEnvironmentVariable("DATABASE_URL") is { Length: > 0 } databaseUrl
    ? ConvertPostgresUrl(databaseUrl)
    : builder.Configuration.GetConnectionString("DefaultConnection")!;
// Connection resilience: the prod DB is a single node reached over Fly's private network, so a
// momentary hiccup can hand out (or fail to open) a half-dead pooled connection. Keepalive keeps
// connections warm and detects broken ones, and idle pruning retires stale ones rather than reusing
// a connection the network may have dropped. This cuts the transient blips that were tripping /readyz.
NpgsqlConnectionStringBuilder csb = new(connectionString)
{
    KeepAlive = 30,       // seconds between protocol keepalives (detects broken connections)
    TcpKeepAlive = true,
    ConnectionIdleLifetime = 120,
};
NpgsqlDataSourceBuilder dataSourceBuilder = new(csb.ConnectionString);
dataSourceBuilder.EnableDynamicJson();
NpgsqlDataSource dataSource = dataSourceBuilder.Build();

builder.Services.AddDbContext<EdenRelicsDbContext>(options =>
    options.UseNpgsql(dataSource, npgsql =>
            // Transparently retry transient failures (connection blips, etc.) so a momentary DB
            // hiccup retries instead of surfacing as a 500. Safe here: the codebase uses no explicit
            // transactions, so the retrying execution strategy has nothing to conflict with.
            npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(2), errorCodesToAdd: null))
        .AddInterceptors(new SoftDeleteInterceptor())
        .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning)));

// Repositories
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));

// Domain services (controllers stay thin; persistence goes through repositories)
builder.Services.AddScoped<IBlogService, BlogService>();
builder.Services.AddScoped<IOffsiteSaleService, OffsiteSaleService>();
builder.Services.AddScoped<IMailingListService, MailingListService>();
builder.Services.AddScoped<IBrandingService, BrandingService>();
builder.Services.AddScoped<IReviewService, ReviewService>();
builder.Services.AddScoped<IAdminUserService, AdminUserService>();
builder.Services.AddScoped<IContentService, ContentService>();
builder.Services.AddScoped<ICalendarFeedService, CalendarFeedService>();
builder.Services.AddScoped<ISitemapService, SitemapService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<IMerchantFeedService, MerchantFeedService>();
builder.Services.AddScoped<IFeedImageService, FeedImageService>();
builder.Services.AddScoped<ISalesLedgerService, SalesLedgerService>();
builder.Services.AddScoped<IMarketplaceService, MarketplaceService>();

// Cross-listing. Each platform is an adapter registered into the same collection, so adding a
// platform is one class and one line here — and Teodora's §6 field research lands as edits to one
// small adapter rather than anywhere else.
builder.Services.AddScoped<ICrossListingService, Eden_Relics_BE.Services.CrossListing.CrossListingService>();
builder.Services.AddScoped<IMarketplaceAdapter, EtsyAdapter>();
builder.Services.AddScoped<IMarketplaceAdapter, EbayAdapter>();
builder.Services.AddScoped<IMarketplaceAdapter, VintedAdapter>();
builder.Services.AddScoped<IMarketplaceAdapter, DepopAdapter>();

builder.Services.AddScoped<ITopPicksService, TopPicksService>();
builder.Services.AddScoped<IHomeSectionsService, HomeSectionsService>();
builder.Services.AddScoped<ICalendarService, CalendarService>();
builder.Services.AddScoped<IAccountsService, AccountsService>();
builder.Services.AddScoped<IFinanceService, FinanceService>();
builder.Services.AddScoped<ISeoService, SeoService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<ICheckoutHoldService, CheckoutHoldService>();
builder.Services.AddScoped<IPasskeyService, PasskeyService>();
builder.Services.AddScoped<ISellerService, SellerService>();
builder.Services.AddScoped<ISellerListingService, SellerListingService>();
builder.Services.AddScoped<IStripeConnectService, StripeConnectService>();
builder.Services.AddScoped<ISellerPayoutService, SellerPayoutService>();

// Image optimization & storage
builder.Services.AddSingleton<ImageOptimizationService>();
builder.Services.AddSingleton<ImageStorageService>();

// Cart interest tracking
builder.Services.AddSingleton<CartInterestService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ISharedStateStore, DatabaseSharedStateStore>();
builder.Services.AddSingleton<MfaAttemptLimiter>();
builder.Services.AddSingleton<IGoogleTokenVerifier, GoogleTokenVerifier>();

// Scheduled/singleton background jobs must run on exactly ONE instance when scaled out,
// or they double-fire: duplicate reminder emails, duplicate SEO snapshots, and racing
// Monzo/liability/traffic writes. Gate them behind a flag and set BackgroundJobs__Enabled
// to false on every machine except one. (TranslationBackgroundService is deliberately NOT
// gated — it drains a per-process in-memory queue fed by requests on its own instance, so
// it must run everywhere and never duplicates work across instances.)
bool runScheduledJobs = builder.Configuration.GetValue("BackgroundJobs:Enabled", true);

// Translation
builder.Services.AddScoped<TranslationService>();
builder.Services.AddHostedService<TranslationBackgroundService>();

// Sale notifications to favouriters. Ungated for the same reason as translation: it drains a
// per-process in-memory queue fed by requests handled on this instance.
builder.Services.AddHostedService<SaleNotificationBackgroundService>();

// SEO rank checking (now backed by GSC position data instead of Custom Search API)
builder.Services.AddScoped<RankCheckerService>();
if (runScheduledJobs)
{
    builder.Services.AddHostedService<RankCheckBackgroundService>();
}

// Sitemap static-route list, sourced from the frontend's deployed assets
// so the backend can't advertise URLs the frontend hasn't shipped.
builder.Services.AddSingleton<SitemapRoutesService>();

// SEO health snapshots (catalog quality, sitemap counts, keyword positions)
builder.Services.AddSingleton<SeoHealthService>();
if (runScheduledJobs)
{
    builder.Services.AddHostedService<SeoHealthBackgroundService>();
}

// Google Search Console + GA4 daily ingest
builder.Services.AddSingleton<GoogleSearchConsoleService>();
builder.Services.AddSingleton<GoogleAnalyticsService>();
if (runScheduledJobs)
{
    builder.Services.AddHostedService<TrafficIngestBackgroundService>();
}

// First-party cookieless page-view analytics (beacon ingest from the CF Worker)
builder.Services.AddScoped<IAnalyticsIngestService, AnalyticsIngestService>();

// First-party vintage-care content (fabric + problem guides; expert-reviewed before publish)
builder.Services.AddScoped<ICareDraftService, CareDraftService>();
builder.Services.AddScoped<ICareService, CareService>();

// Seller tool: deterministic dating validation over the garment evidence archive

// Monzo bank integration
builder.Services.AddHttpClient<MonzoApiClient>();
builder.Services.AddScoped<IMonzoService, MonzoService>();
if (runScheduledJobs)
{
    builder.Services.AddHostedService<MonzoSyncBackgroundService>();
}

// Regulatory-obligations calendar + operator reminders
builder.Services.Configure<LiabilityOptions>(builder.Configuration.GetSection(LiabilityOptions.SectionName));
builder.Services.Configure<MarketplaceOptions>(builder.Configuration.GetSection(MarketplaceOptions.SectionName));
builder.Services.Configure<TopPicksOptions>(builder.Configuration.GetSection(TopPicksOptions.SectionName));
builder.Services.Configure<IndexNowOptions>(builder.Configuration.GetSection(IndexNowOptions.SectionName));
builder.Services.AddScoped<IIndexNowService, IndexNowService>();
builder.Services.AddScoped<ILiabilityScheduleService, LiabilityScheduleService>();
builder.Services.AddScoped<IObligationReminderSync, ObligationReminderSync>();
if (runScheduledJobs)
{
    builder.Services.AddHostedService<LiabilityScheduleHostedService>();
    builder.Services.AddHostedService<ReminderDispatcher>();
}

// Marketplace seller payouts (held transfers). Runs on the worker only, and is a no-op while the
// marketplace is gated (Marketplace:Enabled = false) — dormant until launch AND until the checkout
// webhook starts creating payout rows (a separate, deferred change).
if (runScheduledJobs)
{
    builder.Services.AddHostedService<SellerPayoutReleaseService>();
}

// HttpClient for external OAuth token verification
builder.Services.AddHttpClient();

// Email (Resend)
builder.Services.AddOptions();
builder.Services.AddHttpClient<Resend.ResendClient>();
builder.Services.Configure<Resend.ResendClientOptions>(o =>
{
    o.ApiToken = builder.Configuration["Email:ResendApiKey"] ?? "";
});
builder.Services.AddTransient<Resend.IResend, Resend.ResendClient>();
builder.Services.AddTransient<IEmailService, EmailService>();
builder.Services.AddTransient<INewsletterMailer, ResendNewsletterMailer>();

// Newsletters sent from the admin, and review requests a set number of days after dispatch.
// The queue lives in the database, so the worker is gated like the other scheduled jobs; a
// "send now" on a web machine is picked up by the worker's next 30-second pass.
builder.Services.AddScoped<IAppSettingsService, AppSettingsService>();
builder.Services.AddScoped<INewsletterService, NewsletterService>();
builder.Services.AddScoped<IReviewRequestService, ReviewRequestService>();
builder.Services.AddScoped<ISignupOfferService, SignupOfferService>();
builder.Services.AddScoped<IEarlyAccessService, EarlyAccessService>();
builder.Services.AddScoped<IEmailImageService, EmailImageService>();

// JPEG copies of product images for shopping feeds (Pinterest takes only JPEG/PNG).
if (runScheduledJobs)
{
    builder.Services.AddHostedService<FeedImageBackgroundService>();
}
builder.Services.AddScoped<INewsletterTrackingService, NewsletterTrackingService>();
builder.Services.AddHttpContextAccessor();
if (runScheduledJobs)
{
    builder.Services.AddHostedService<NewsletterBackgroundService>();
}
builder.Services.AddHttpClient<GeoIpService>();

// FIDO2 / Passkeys
builder.Services.AddFido2(options =>
{
    options.ServerDomain = builder.Configuration["Fido2:ServerDomain"] ?? "localhost";
    options.ServerName = "Eden Relics";
    options.Origins = builder.Configuration.GetSection("Fido2:Origins").Get<HashSet<string>>()
        ?? ["http://localhost:4200", "http://localhost:4000"];
});

// JWT Authentication
string jwtKey = builder.Configuration["Jwt:Key"]!;
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
        // Revoke tokens whose version no longer matches the user's (e.g. after a
        // password change), and reject legacy tokens minted before token_version existed.
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async ctx =>
            {
                string? versionClaim = ctx.Principal?.FindFirst("token_version")?.Value;
                string? userIdStr = ctx.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (versionClaim is null || !int.TryParse(versionClaim, out int tokenVersion)
                    || userIdStr is null || !Guid.TryParse(userIdStr, out Guid userId))
                {
                    ctx.Fail("Invalid token.");
                    return;
                }

                EdenRelicsDbContext db = ctx.HttpContext.RequestServices.GetRequiredService<EdenRelicsDbContext>();
                User? user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
                if (user is null || user.TokenVersion != tokenVersion)
                {
                    ctx.Fail("Token has been revoked.");
                }
            }
        };
    });

// CORS
string[] allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["https://edenrelics.co.uk"];
// Ensure production origin is always included (but not in staging, which has its own origins)
if (builder.Environment.IsProduction() && !allowedOrigins.Contains("https://edenrelics.co.uk"))
{
    allowedOrigins = [..allowedOrigins, "https://edenrelics.co.uk"];
}
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

WebApplication app = builder.Build();

// Surfaces per-machine which role this instance is running as. On a multi-machine
// (process-group) deploy exactly one machine — the `worker` — should log this true;
// every `web` machine should log false. Greppable in `fly logs`.
app.Logger.LogInformation("Scheduled background jobs enabled on this instance: {Enabled}", runScheduledJobs);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Auto-apply migrations (skip for InMemory/test databases)
using (IServiceScope scope = app.Services.CreateScope())
{
    EdenRelicsDbContext db = scope.ServiceProvider.GetRequiredService<EdenRelicsDbContext>();
    if (db.Database.IsRelational())
    {
        db.Database.Migrate();
    }
    else
    {
        db.Database.EnsureCreated();
    }

    // Backfill product slugs for any rows missing one (one-time, idempotent)
    List<Eden_Relics_BE.Data.Entities.Product> missing = db.Products
        .Where(p => p.Slug == "" || p.Slug == null!)
        .ToList();
    if (missing.Count > 0)
    {
        HashSet<string> taken = new(
            db.Products.Where(p => p.Slug != "" && p.Slug != null!).Select(p => p.Slug),
            StringComparer.OrdinalIgnoreCase);
        foreach (Eden_Relics_BE.Data.Entities.Product product in missing)
        {
            string baseSlug = Eden_Relics_BE.Services.SlugHelper.Generate(product.Name);
            if (string.IsNullOrEmpty(baseSlug))
            {
                baseSlug = product.Id.ToString();
            }
            string unique = Eden_Relics_BE.Services.SlugHelper.MakeUnique(baseSlug, taken);
            product.Slug = unique;
            taken.Add(unique);
        }
        db.SaveChanges();
    }

    // Seed the launch vintage-care entries (idempotent — skips any slug that already exists)
    Eden_Relics_BE.Data.CareSeed.EnsureSeedDataAsync(db).GetAwaiter().GetResult();

    // Seed the category hubs and the 15 launch sub-categories (only into empty tables).
    Eden_Relics_BE.Data.CategorySeed.EnsureSeedDataAsync(db).GetAwaiter().GetResult();

    // Seed the dating rules (idempotent — skips any Code that already exists, never
    // overwrites an edited rule). Unverified seeds are inert until researched.
}

app.UseResponseCompression();
app.UseCors("AllowFrontend");

// Security headers (after CORS so preflight responses aren't blocked)
app.Use(async (context, next) =>
{
    context.Response.Headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=(), serial=()";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Content-Security-Policy"] = "frame-ancestors 'none'";
    await next();
});
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
    }
});
// PostgreSQL text can't hold a NUL character, so one in a search would be a server error.
app.Use(async (context, next) =>
{
    if (context.Request.QueryString.Value?.Contains("%00", StringComparison.Ordinal) == true)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }
    await next();
});
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// In staging, restrict all non-auth endpoints to Admin users only
if (app.Environment.IsEnvironment("Staging"))
{
    app.UseMiddleware<Eden_Relics_BE.Middleware.StagingAccessMiddleware>();
}

app.MapControllers();
// Liveness: exclude the readiness-tagged checks so /healthz never touches the DB.
app.MapHealthChecks("/healthz", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => !check.Tags.Contains("ready"),
});
// Readiness: DB reachability. 200 when reachable, 503 when not — what the uptime monitor polls.
app.MapHealthChecks("/readyz", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
});

// Optimize images and backfill responsive variants in the background after the app starts.
// Gated to the worker (runScheduledJobs) so the HTTP-serving `web` machines never run the
// bulk ImageSharp decode on boot — decoding full-resolution source images is memory-hungry
// and previously OOM-killed the (then 512 MB) instance mid-startup, taking the site down.
// Both calls are idempotent (they skip already-converted images).
if (runScheduledJobs)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        _ = Task.Run(async () =>
        {
            ImageOptimizationService optimizer = app.Services.GetRequiredService<ImageOptimizationService>();
            await optimizer.OptimizeExistingImagesAsync();
            await optimizer.BackfillImageVariantsAsync();
        });
    });
}

app.Run();

static string ConvertPostgresUrl(string url)
{
    Uri uri = new(url);
    string[] userInfo = uri.UserInfo.Split(':');
    string query = uri.Query?.TrimStart('?') ?? "";
    bool isFlyInternal = uri.Host.EndsWith(".flycast") || uri.Host.EndsWith(".internal");
    string sslMode = isFlyInternal ? "SSL Mode=Disable" : "SSL Mode=Require;Trust Server Certificate=true";
    string baseConn = $"Host={uri.Host};Port={(uri.Port > 0 ? uri.Port : 5432)};Database={uri.AbsolutePath.TrimStart('/')};Username={userInfo[0]};Password={userInfo[1]};{sslMode}";
    // Strip any sslmode from the query params to avoid conflicts
    string extraParams = string.Join("&", (query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        .Where(p => !p.StartsWith("sslmode", StringComparison.OrdinalIgnoreCase)));
    return string.IsNullOrEmpty(extraParams) ? baseConn : $"{baseConn};{extraParams}";
}

public partial class Program { }
