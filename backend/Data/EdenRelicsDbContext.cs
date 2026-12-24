using System.Text.Json;
using Eden_Relics_BE.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Eden_Relics_BE.Data;

public class EdenRelicsDbContext : DbContext
{
    private readonly bool _isRelational;

    public EdenRelicsDbContext(DbContextOptions<EdenRelicsDbContext> options) : base(options)
    {
        _isRelational = options.Extensions.Any(e =>
            e.GetType().FullName?.Contains("Relational") == true ||
            e.GetType().FullName?.Contains("Npgsql") == true);
    }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Seller> Sellers => Set<Seller>();
    public DbSet<SellerPayout> SellerPayouts => Set<SellerPayout>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<UserCredential> UserCredentials => Set<UserCredential>();
    public DbSet<TrackedKeyword> TrackedKeywords => Set<TrackedKeyword>();
    public DbSet<SiteBranding> SiteBranding => Set<SiteBranding>();
    public DbSet<SiteContent> SiteContent => Set<SiteContent>();
    public DbSet<ProductListing> ProductListings => Set<ProductListing>();
    public DbSet<MailingListSubscriber> MailingListSubscribers => Set<MailingListSubscriber>();
    public DbSet<BlogPost> BlogPosts => Set<BlogPost>();
    public DbSet<Favourite> Favourites => Set<Favourite>();
    public DbSet<ProductView> ProductViews => Set<ProductView>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<MonzoTransaction> MonzoTransactions => Set<MonzoTransaction>();
    public DbSet<MonzoToken> MonzoTokens => Set<MonzoToken>();
    public DbSet<EtsyToken> EtsyTokens => Set<EtsyToken>();
    public DbSet<OffsiteSale> OffsiteSales => Set<OffsiteSale>();
    public DbSet<SeoHealthSnapshot> SeoHealthSnapshots => Set<SeoHealthSnapshot>();
    public DbSet<SearchConsoleDailyTotal> SearchConsoleDailyTotals => Set<SearchConsoleDailyTotal>();
    public DbSet<SearchConsoleDailyQuery> SearchConsoleDailyQueries => Set<SearchConsoleDailyQuery>();
    public DbSet<SearchConsoleDailyPage> SearchConsoleDailyPages => Set<SearchConsoleDailyPage>();
    public DbSet<AnalyticsDailyTotal> AnalyticsDailyTotals => Set<AnalyticsDailyTotal>();
    public DbSet<AnalyticsDailySource> AnalyticsDailySources => Set<AnalyticsDailySource>();
    public DbSet<AnalyticsDailyLandingPage> AnalyticsDailyLandingPages => Set<AnalyticsDailyLandingPage>();
    public DbSet<PageViewDaily> PageViewDailies => Set<PageViewDaily>();
    public DbSet<CareFabric> CareFabrics => Set<CareFabric>();
    public DbSet<CareIssue> CareIssues => Set<CareIssue>();
    public DbSet<CareGuidance> CareGuidances => Set<CareGuidance>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<LiabilityObligation> LiabilityObligations => Set<LiabilityObligation>();
    public DbSet<OperatorReminder> OperatorReminders => Set<OperatorReminder>();
    public DbSet<TopPick> TopPicks => Set<TopPick>();
    public DbSet<TopPicksSetting> TopPicksSettings => Set<TopPicksSetting>();
    public DbSet<HomeSection> HomeSections => Set<HomeSection>();
    public DbSet<CategoryHub> CategoryHubs => Set<CategoryHub>();
    public DbSet<SubCategory> SubCategories => Set<SubCategory>();
    public DbSet<SubCategoryProduct> SubCategoryProducts => Set<SubCategoryProduct>();
    public DbSet<FeedImage> FeedImages => Set<FeedImage>();
    public DbSet<CategoryRedirect> CategoryRedirects => Set<CategoryRedirect>();
    public DbSet<Newsletter> Newsletters => Set<Newsletter>();
    public DbSet<NewsletterDelivery> NewsletterDeliveries => Set<NewsletterDelivery>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<DiscountCode> DiscountCodes => Set<DiscountCode>();
    public DbSet<SharedStateEntry> SharedState => Set<SharedStateEntry>();


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Global query filter for soft deletes on all BaseEntity types
        modelBuilder.Entity<Product>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<User>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<Order>().HasQueryFilter(e => !e.IsDeleted);

        modelBuilder.Entity<User>(entity =>
        {
            entity.Property(u => u.Email).HasMaxLength(256);
            entity.HasIndex(u => u.Email).IsUnique();
            entity.Property(u => u.FirstName).HasMaxLength(100);
            entity.Property(u => u.LastName).HasMaxLength(100);
            entity.Property(u => u.Role).HasMaxLength(20);
            entity.Property(u => u.PasswordHash).HasMaxLength(500);
            entity.Property(u => u.ExternalProvider).HasMaxLength(20);
            entity.Property(u => u.ExternalProviderId).HasMaxLength(256);
            entity.Property(u => u.MfaSecret).HasMaxLength(256);
            entity.Property(u => u.EmailVerificationToken).HasMaxLength(64);

            entity.Property(u => u.DeliveryAddressLine1).HasMaxLength(200);
            entity.Property(u => u.DeliveryAddressLine2).HasMaxLength(200);
            entity.Property(u => u.DeliveryCity).HasMaxLength(100);
            entity.Property(u => u.DeliveryCounty).HasMaxLength(100);
            entity.Property(u => u.DeliveryPostcode).HasMaxLength(20);
            entity.Property(u => u.DeliveryCountry).HasMaxLength(100);

            entity.Property(u => u.BillingAddressLine1).HasMaxLength(200);
            entity.Property(u => u.BillingAddressLine2).HasMaxLength(200);
            entity.Property(u => u.BillingCity).HasMaxLength(100);
            entity.Property(u => u.BillingCounty).HasMaxLength(100);
            entity.Property(u => u.BillingPostcode).HasMaxLength(20);
            entity.Property(u => u.BillingCountry).HasMaxLength(100);

            entity.Property(u => u.PaymentCardholderName).HasMaxLength(200);
            entity.Property(u => u.PaymentCardLast4).HasMaxLength(4);
            entity.Property(u => u.PaymentCardBrand).HasMaxLength(20);
        });

        modelBuilder.Entity<UserCredential>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.HasOne(c => c.User).WithMany().HasForeignKey(c => c.UserId);
            entity.Property(c => c.CredentialId).HasMaxLength(1024);
            entity.Property(c => c.PublicKey).HasMaxLength(2048);
            entity.Property(c => c.UserHandle).HasMaxLength(128);
            entity.Property(c => c.CredType).HasMaxLength(32);
            entity.Property(c => c.Nickname).HasMaxLength(100);
            entity.HasIndex(c => c.CredentialId);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.Property(o => o.Status).HasMaxLength(20);
            entity.Property(o => o.Total).HasPrecision(10, 2);
            entity.Property(o => o.GuestEmail).HasMaxLength(256);
            entity.Property(o => o.StripeSessionId).HasMaxLength(256);
            entity.HasOne(o => o.User).WithMany().HasForeignKey(o => o.UserId).IsRequired(false);
            entity.HasMany(o => o.Items).WithOne(i => i.Order).HasForeignKey(i => i.OrderId);
            entity.Property(o => o.ShippingMethod).HasMaxLength(20);
            entity.Property(o => o.ShippingCost).HasPrecision(10, 2);
            entity.Property(o => o.DiscountAmount).HasPrecision(10, 2);
            entity.Property(o => o.ShipName).HasMaxLength(200);
            entity.Property(o => o.ShipAddressLine1).HasMaxLength(200);
            entity.Property(o => o.ShipAddressLine2).HasMaxLength(200);
            entity.Property(o => o.ShipCity).HasMaxLength(100);
            entity.Property(o => o.ShipCounty).HasMaxLength(100);
            entity.Property(o => o.ShipPostcode).HasMaxLength(20);
            entity.Property(o => o.ShipCountry).HasMaxLength(100);
            entity.Property(o => o.BillAddressLine1).HasMaxLength(200);
            entity.Property(o => o.BillAddressLine2).HasMaxLength(200);
            entity.Property(o => o.BillCity).HasMaxLength(100);
            entity.Property(o => o.BillCounty).HasMaxLength(100);
            entity.Property(o => o.BillPostcode).HasMaxLength(20);
            entity.Property(o => o.BillCountry).HasMaxLength(100);
            entity.Property(o => o.GiftMessage).HasMaxLength(Order.GiftMessageMaxLength);
            entity.Property(o => o.GiftTo).HasMaxLength(Order.GiftToMaxLength);
            entity.Property(o => o.ReviewToken).HasMaxLength(64);
            entity.Property(o => o.DiscountCode).HasMaxLength(32);
            entity.HasIndex(o => o.ReviewToken).IsUnique().HasFilter("\"ReviewToken\" IS NOT NULL");
            entity.HasIndex(o => o.DispatchedAtUtc);
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.Property(i => i.ProductName).HasMaxLength(200);
            entity.Property(i => i.UnitPrice).HasPrecision(10, 2);
            // Denormalised seller reference for per-seller subtotals/transfers; no cascade.
            entity.HasOne<Seller>().WithMany().HasForeignKey(i => i.SellerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(i => i.SellerId);
        });

        modelBuilder.Entity<SiteContent>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(c => c.Key).HasMaxLength(100);
            entity.Property(c => c.Value).HasMaxLength(10000);
            entity.HasIndex(c => c.Key).IsUnique();
        });

        modelBuilder.Entity<TrackedKeyword>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(k => k.Keyword).HasMaxLength(200);
            entity.Property(k => k.PageUrl).HasMaxLength(500);
            entity.Property(k => k.Notes).HasMaxLength(500);
        });

        modelBuilder.Entity<SiteBranding>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(b => b.LogoUrl).HasMaxLength(500);
            entity.Property(b => b.BgPrimary).HasMaxLength(20);
            entity.Property(b => b.BgSecondary).HasMaxLength(20);
            entity.Property(b => b.BgCard).HasMaxLength(20);
            entity.Property(b => b.BgDark).HasMaxLength(20);
            entity.Property(b => b.TextPrimary).HasMaxLength(20);
            entity.Property(b => b.TextSecondary).HasMaxLength(20);
            entity.Property(b => b.TextMuted).HasMaxLength(20);
            entity.Property(b => b.TextInverse).HasMaxLength(20);
            entity.Property(b => b.Accent).HasMaxLength(20);
            entity.Property(b => b.AccentHover).HasMaxLength(20);
            entity.Property(b => b.FontDisplay).HasMaxLength(100);
            entity.Property(b => b.FontBody).HasMaxLength(100);
        });

        modelBuilder.Entity<BlogPost>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(b => b.Title).HasMaxLength(300);
            entity.Property(b => b.Slug).HasMaxLength(300);
            entity.HasIndex(b => b.Slug).IsUnique();
            entity.Property(b => b.Excerpt).HasMaxLength(500);
            entity.Property(b => b.FeaturedImageUrl).HasMaxLength(500);
            entity.Property(b => b.Author).HasMaxLength(100);
            ConfigureJsonProperty(entity.Property(b => b.TitleTranslations));
            ConfigureJsonProperty(entity.Property(b => b.ContentTranslations));
            ConfigureJsonProperty(entity.Property(b => b.ExcerptTranslations));
        });

        modelBuilder.Entity<MailingListSubscriber>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(m => m.Email).HasMaxLength(256);
            entity.HasIndex(m => m.Email).IsUnique();
            entity.Property(m => m.FirstName).HasMaxLength(100);
            entity.Property(m => m.Source).HasMaxLength(30);
            entity.Property(m => m.UnsubscribeToken).HasMaxLength(64);
            entity.HasIndex(m => m.UnsubscribeToken).IsUnique().HasFilter("\"UnsubscribeToken\" IS NOT NULL");
        });

        modelBuilder.Entity<Newsletter>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(n => n.Subject).HasMaxLength(200);
            entity.Property(n => n.PreviewText).HasMaxLength(200);
            entity.Property(n => n.EditorMode).HasMaxLength(10);
            entity.Property(n => n.LastError).HasMaxLength(1000);
            entity.HasIndex(n => n.Status);
        });

        modelBuilder.Entity<NewsletterDelivery>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(d => d.Email).HasMaxLength(256);
            entity.Property(d => d.Error).HasMaxLength(500);
            entity.HasIndex(d => new { d.NewsletterId, d.SubscriberId }).IsUnique();
            entity.HasIndex(d => new { d.NewsletterId, d.Status });
            entity.Property(d => d.ProviderId).HasMaxLength(100);
            entity.HasIndex(d => d.ProviderId).HasFilter("\"ProviderId\" IS NOT NULL");
        });

        modelBuilder.Entity<DiscountCode>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(c => c.Code).HasMaxLength(32);
            entity.Property(c => c.Email).HasMaxLength(256);
            entity.Property(c => c.Source).HasMaxLength(32);
            entity.Property(c => c.Amount).HasPrecision(10, 2);
            entity.Property(c => c.MinOrder).HasPrecision(10, 2);
            entity.HasIndex(c => c.Code).IsUnique();
            entity.HasIndex(c => c.Email);
        });

        modelBuilder.Entity<SharedStateEntry>(entity =>
        {
            entity.HasKey(e => e.Key);
            entity.Property(e => e.Key).HasMaxLength(128);
            entity.HasIndex(e => e.ExpiresAtUtc);
        });

        modelBuilder.Entity<AppSetting>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(a => a.Key).HasMaxLength(100);
            entity.Property(a => a.Value).HasMaxLength(4000);
            entity.HasIndex(a => a.Key).IsUnique();
        });

        modelBuilder.Entity<SeoHealthSnapshot>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.HasIndex(s => s.TakenAtUtc);
        });

        modelBuilder.Entity<SearchConsoleDailyTotal>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.HasIndex(s => s.Date).IsUnique();
        });

        modelBuilder.Entity<SearchConsoleDailyQuery>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(s => s.Query).HasMaxLength(500);
            entity.HasIndex(s => new { s.Date, s.Query }).IsUnique();
            entity.HasIndex(s => s.Query);
        });

        modelBuilder.Entity<SearchConsoleDailyPage>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(s => s.Page).HasMaxLength(1000);
            entity.HasIndex(s => new { s.Date, s.Page }).IsUnique();
        });

        modelBuilder.Entity<AnalyticsDailyTotal>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.HasIndex(a => a.Date).IsUnique();
        });

        modelBuilder.Entity<AnalyticsDailySource>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(a => a.Source).HasMaxLength(200);
            entity.Property(a => a.Medium).HasMaxLength(100);
            entity.HasIndex(a => new { a.Date, a.Source, a.Medium }).IsUnique();
        });

        modelBuilder.Entity<AnalyticsDailyLandingPage>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(a => a.LandingPage).HasMaxLength(1000);
            entity.HasIndex(a => new { a.Date, a.LandingPage }).IsUnique();
        });

        modelBuilder.Entity<PageViewDaily>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(p => p.Path).HasMaxLength(1000);
            entity.Property(p => p.Country).HasMaxLength(8);
            entity.HasIndex(p => new { p.Date, p.Path, p.IsBot, p.Country }).IsUnique();
            entity.HasIndex(p => p.Date);
        });

        modelBuilder.Entity<CareFabric>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(c => c.Slug).HasMaxLength(160);
            entity.Property(c => c.Name).HasMaxLength(160);
            entity.Property(c => c.MetaTitle).HasMaxLength(200);
            entity.Property(c => c.MetaDescription).HasMaxLength(400);
            entity.HasIndex(c => c.Slug).IsUnique();
            ConfigureJsonListProperty(entity.Property(c => c.AlsoKnownAs));
            ConfigureJsonListProperty(entity.Property(c => c.TargetKeywords));
            ConfigureJsonListProperty(entity.Property(c => c.Dos));
            ConfigureJsonListProperty(entity.Property(c => c.Donts));
        });

        modelBuilder.Entity<CareIssue>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(c => c.Slug).HasMaxLength(160);
            entity.Property(c => c.Name).HasMaxLength(160);
            entity.Property(c => c.MetaTitle).HasMaxLength(200);
            entity.Property(c => c.MetaDescription).HasMaxLength(400);
            entity.HasIndex(c => c.Slug).IsUnique();
            ConfigureJsonListProperty(entity.Property(c => c.AlsoKnownAs));
            ConfigureJsonListProperty(entity.Property(c => c.TargetKeywords));
        });

        modelBuilder.Entity<CareGuidance>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.HasIndex(c => new { c.FabricId, c.IssueId }).IsUnique();
        });

        modelBuilder.Entity<Review>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(r => r.Comment).HasMaxLength(2000);
            entity.Property(r => r.AuthorDisplayName).HasMaxLength(100);
            entity.Property(r => r.ModerationNote).HasMaxLength(500);
            entity.Property(r => r.PhotoUrl).HasMaxLength(500);
            entity.Property(r => r.Reply).HasMaxLength(2000);
            entity.Property(r => r.HoldReason).HasMaxLength(200);
            entity.Property(r => r.HiddenReason).HasMaxLength(30);
            entity.HasOne(r => r.Order).WithMany().HasForeignKey(r => r.OrderId);
            entity.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).IsRequired(false);
            entity.HasIndex(r => r.OrderId).IsUnique();
            entity.HasIndex(r => r.Status);
        });

        modelBuilder.Entity<OffsiteSale>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(s => s.DressName).HasMaxLength(200);
            entity.Property(s => s.Era).HasMaxLength(50);
            entity.Property(s => s.Category).HasMaxLength(20);
            entity.Property(s => s.Size).HasMaxLength(20);
            entity.Property(s => s.Condition).HasMaxLength(20);
            entity.Property(s => s.Platform).HasMaxLength(50);
            entity.Property(s => s.SalePrice).HasPrecision(10, 2);
            entity.Property(s => s.CostPrice).HasPrecision(10, 2);
            entity.Property(s => s.Notes).HasMaxLength(1000);
        });

        modelBuilder.Entity<ProductListing>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(l => l.Platform).HasMaxLength(20);
            entity.Property(l => l.ExternalListingId).HasMaxLength(200);
            entity.Property(l => l.ExternalUrl).HasMaxLength(500);
            entity.Property(l => l.Status).HasMaxLength(20);
            entity.HasOne(l => l.Product).WithMany(p => p.Listings).HasForeignKey(l => l.ProductId);
        });

        modelBuilder.Entity<Favourite>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.HasOne(f => f.User).WithMany().HasForeignKey(f => f.UserId);
            entity.HasOne(f => f.Product).WithMany().HasForeignKey(f => f.ProductId);
            entity.HasIndex(f => new { f.UserId, f.ProductId }).IsUnique();
        });

        modelBuilder.Entity<ProductView>(entity =>
        {
            entity.HasOne(v => v.Product).WithMany().HasForeignKey(v => v.ProductId);
            entity.Property(v => v.IpAddress).HasMaxLength(45);
            entity.Property(v => v.ReferrerUrl).HasMaxLength(2000);
            entity.Property(v => v.UtmSource).HasMaxLength(200);
            entity.Property(v => v.UtmMedium).HasMaxLength(200);
            entity.Property(v => v.UtmCampaign).HasMaxLength(200);
            entity.Property(v => v.Channel).HasMaxLength(20);
            entity.Property(v => v.Country).HasMaxLength(100);
            entity.Property(v => v.UserAgent).HasMaxLength(500);
            entity.Property(v => v.DeviceType).HasMaxLength(20);
            entity.Property(v => v.OperatingSystem).HasMaxLength(50);
            entity.Property(v => v.ScreenResolution).HasMaxLength(20);
        });

        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(t => t.Description).HasMaxLength(300);
            entity.Property(t => t.Amount).HasPrecision(10, 2);
            entity.Property(t => t.Category).HasMaxLength(30);
            entity.Property(t => t.Platform).HasMaxLength(30);
            entity.Property(t => t.Reference).HasMaxLength(100);
            entity.Property(t => t.ReceiptUrl).HasMaxLength(500);
            entity.Property(t => t.Notes).HasMaxLength(500);
            // Nullable: platform-level rows (commission, expenses) have no seller.
            entity.HasOne<Seller>().WithMany().HasForeignKey(t => t.SellerId)
                .IsRequired(false).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(t => t.SellerId);
        });

        modelBuilder.Entity<LiabilityObligation>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(o => o.Title).HasMaxLength(200);
            entity.Property(o => o.Currency).HasMaxLength(3);
            entity.Property(o => o.SubmissionReference).HasMaxLength(120);
            entity.Property(o => o.PaymentReference).HasMaxLength(120);
            entity.Property(o => o.Notes).HasMaxLength(2000);
            entity.HasIndex(o => o.DueDate);
            entity.HasIndex(o => o.ScheduledFor);
            // Idempotency key for auto-generation: at most one statutory row per (Kind, PeriodEnd).
            // Free-form Other events repeat PeriodEnd freely, so they're excluded from the
            // uniqueness constraint via a partial filter.
            entity.HasIndex(o => new { o.Kind, o.PeriodEnd })
                .IsUnique()
                .HasFilter("\"Kind\" <> 99");
        });

        modelBuilder.Entity<OperatorReminder>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(r => r.Title).HasMaxLength(200);
            entity.Property(r => r.Body).HasMaxLength(2000);
            entity.Property(r => r.NotifyEmail).HasMaxLength(254);
            entity.HasIndex(r => new { r.IsActive, r.DueAt });
            entity.HasIndex(r => r.LinkedObligationId);
        });

        modelBuilder.Entity<TopPick>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.HasIndex(p => p.Position);
        });

        modelBuilder.Entity<TopPicksSetting>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
        });

        modelBuilder.Entity<HomeSection>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(s => s.Kind).HasMaxLength(30);
            entity.Property(s => s.Eyebrow).HasMaxLength(80);
            entity.Property(s => s.Title).HasMaxLength(120);
            entity.Property(s => s.Description).HasMaxLength(500);
            entity.Property(s => s.ButtonText).HasMaxLength(60);
            entity.Property(s => s.ButtonLink).HasMaxLength(200);
            entity.HasIndex(s => s.Position);
            ConfigureJsonListProperty(entity.Property(s => s.ProductIds));
        });

        modelBuilder.Entity<CategoryHub>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(h => h.Key).HasMaxLength(40);
            entity.Property(h => h.Name).HasMaxLength(120);
            entity.HasIndex(h => h.Key).IsUnique().HasFilter("\"IsDeleted\" = false");
        });

        modelBuilder.Entity<SubCategory>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(s => s.HubKey).HasMaxLength(40);
            entity.Property(s => s.Slug).HasMaxLength(80);
            entity.Property(s => s.Name).HasMaxLength(120);
            entity.Property(s => s.Tagline).HasMaxLength(300);
            entity.Property(s => s.Intro).HasMaxLength(2000);
            entity.Property(s => s.Body).HasMaxLength(20000);
            entity.Property(s => s.MetaTitle).HasMaxLength(200);
            entity.Property(s => s.MetaDescription).HasMaxLength(400);
            entity.Property(s => s.ContentKey).HasMaxLength(80);
            // Deleted pages keep their row (with a redirect), so only live ones must be unique.
            entity.HasIndex(s => new { s.HubKey, s.Slug }).IsUnique().HasFilter("\"IsDeleted\" = false");
            ConfigureJsonListProperty(entity.Property(s => s.IncludeKeywords));
            ConfigureJsonListProperty(entity.Property(s => s.ExcludeKeywords));
        });

        modelBuilder.Entity<FeedImage>(entity =>
        {
            entity.Property(f => f.SourceUrl).HasMaxLength(1000);
            entity.Property(f => f.JpegUrl).HasMaxLength(1000);
            entity.HasIndex(f => f.SourceUrl).IsUnique();
        });

        modelBuilder.Entity<SubCategoryProduct>(entity =>
        {
            entity.HasIndex(p => new { p.SubCategoryId, p.ProductId }).IsUnique();
            entity.HasIndex(p => p.ProductId);
        });

        modelBuilder.Entity<CategoryRedirect>(entity =>
        {
            entity.Property(r => r.HubKey).HasMaxLength(40);
            entity.Property(r => r.FromSlug).HasMaxLength(80);
            entity.Property(r => r.ToPath).HasMaxLength(200);
            entity.HasIndex(r => new { r.HubKey, r.FromSlug }).IsUnique();
        });

        modelBuilder.Entity<MonzoToken>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(t => t.AccessToken).HasMaxLength(500);
            entity.Property(t => t.RefreshToken).HasMaxLength(500);
            entity.Property(t => t.AccountId).HasMaxLength(100);
        });

        modelBuilder.Entity<MonzoTransaction>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(t => t.MonzoId).HasMaxLength(100);
            entity.HasIndex(t => t.MonzoId).IsUnique();
            entity.Property(t => t.Description).HasMaxLength(500);
            entity.Property(t => t.Amount).HasPrecision(10, 2);
            entity.Property(t => t.Currency).HasMaxLength(10);
            entity.Property(t => t.Category).HasMaxLength(50);
            entity.Property(t => t.MerchantName).HasMaxLength(200);
            entity.Property(t => t.MerchantLogo).HasMaxLength(2000);
            entity.Property(t => t.Notes).HasMaxLength(1000);
            entity.Property(t => t.Tags).HasMaxLength(500);
            entity.Property(t => t.DeclineReason).HasMaxLength(100);
            entity.Property(t => t.UserCategory).HasMaxLength(30);
            entity.Property(t => t.Platform).HasMaxLength(30);
            entity.Property(t => t.ReceiptUrl).HasMaxLength(500);
        });

        modelBuilder.Entity<Seller>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(s => s.BusinessName).HasMaxLength(200);
            entity.Property(s => s.Slug).HasMaxLength(200);
            entity.HasIndex(s => s.Slug).IsUnique().HasFilter("\"Slug\" <> ''");
            entity.Property(s => s.Bio).HasMaxLength(4000);
            entity.Property(s => s.LogoUrl).HasMaxLength(500);
            entity.Property(s => s.ContactEmail).HasMaxLength(256);
            entity.Property(s => s.StripeConnectedAccountId).HasMaxLength(64);
            entity.Property(s => s.CommissionRate).HasPrecision(5, 4);
            entity.HasOne(s => s.OwnerUser).WithMany().HasForeignKey(s => s.OwnerUserId)
                .IsRequired(false).OnDelete(DeleteBehavior.SetNull);

            // The house seller (Eden Relics' own first-party stock). Seeded so every
            // pre-marketplace product/order/transaction has a real owner from day one.
            DateTime seededAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            entity.HasData(new Seller
            {
                Id = HouseSeller.Id,
                BusinessName = HouseSeller.BusinessName,
                Slug = HouseSeller.Slug,
                IsHouse = true,
                ApprovalStatus = SellerApprovalStatus.Approved,
                CreatedAtUtc = seededAt,
                UpdatedAtUtc = seededAt,
            });
        });

        modelBuilder.Entity<SellerPayout>(entity =>
        {
            entity.HasQueryFilter(e => !e.IsDeleted);
            entity.Property(p => p.GrossAmount).HasPrecision(10, 2);
            entity.Property(p => p.Commission).HasPrecision(10, 2);
            entity.Property(p => p.NetAmount).HasPrecision(10, 2);
            entity.Property(p => p.StripeTransferId).HasMaxLength(64);
            entity.HasIndex(p => new { p.OrderId, p.SellerId }).IsUnique();
            entity.HasIndex(p => new { p.Status, p.ReleaseAfterUtc });
            entity.HasOne(p => p.Seller).WithMany().HasForeignKey(p => p.SellerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.Order).WithMany().HasForeignKey(p => p.OrderId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.Property(p => p.HeldForEmail).HasMaxLength(256);
            entity.Property(p => p.Price).HasPrecision(10, 2);
            entity.Property(p => p.SalePrice).HasPrecision(10, 2);
            entity.Property(p => p.CostPrice).HasPrecision(10, 2);
            entity.Property(p => p.Supplier).HasMaxLength(200);
            entity.Property(p => p.Name).HasMaxLength(200);
            entity.Property(p => p.Slug).HasMaxLength(200);
            entity.HasIndex(p => p.Slug).IsUnique().HasFilter("\"Slug\" <> ''");
            entity.Property(p => p.Sku).HasMaxLength(50).IsRequired();
            // SKU is unique per seller (each seller owns its own ER-#### space), not globally.
            entity.HasIndex(p => new { p.SellerId, p.Sku }).IsUnique().HasFilter("\"Sku\" <> ''");
            entity.HasOne(p => p.Seller).WithMany(s => s.Products).HasForeignKey(p => p.SellerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(p => p.SellerId);
            entity.Property(p => p.Era).HasMaxLength(50);
            entity.Property(p => p.Category).HasMaxLength(20);
            entity.Property(p => p.Size).HasMaxLength(20);
            entity.Property(p => p.Condition).HasMaxLength(20);
            entity.Property(p => p.Material).HasMaxLength(100);
            // Default Approved so existing/admin-created stock needs no moderation; the SQL default
            // also backfills every existing row to Approved when the column is added.
            entity.Property(p => p.ModerationStatus).HasDefaultValue(ProductModerationStatus.Approved);
            entity.Property(p => p.ModerationNote).HasMaxLength(500);
            entity.HasIndex(p => p.ModerationStatus);
            entity.Property(p => p.ImageUrl).HasMaxLength(500);
            ConfigureJsonListProperty(entity.Property(p => p.AdditionalImageUrls));
            ConfigureJsonListProperty(entity.Property(p => p.VideoUrls));
            ConfigureJsonProperty(entity.Property(p => p.NameTranslations));
            ConfigureJsonProperty(entity.Property(p => p.DescriptionTranslations));

            DateTime seededAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            entity.HasData(
                new Product
                {
                    Id = Guid.Parse("a1b2c3d4-0001-0000-0000-000000000001"),
                    Name = "Bohemian Maxi Dress",
                    Slug = "bohemian-maxi-dress",
                    Sku = "ER-00001",
                    Description = "Flowing 1970s bohemian maxi dress with earthy floral print. Empire waist and angel sleeves in lightweight cotton gauze.",
                    Price = 195m,
                    Era = "1970s",
                    Category = "70s",
                    Size = "10",
                    Condition = "good",
                    ImageUrl = "https://placehold.co/400x500/FF6347/FFF?text=Boho+Maxi+Dress",
                    Status = ProductStatus.Live,
                    SellerId = HouseSeller.Id,
                    CreatedAtUtc = seededAt,
                    UpdatedAtUtc = seededAt
                },
                new Product
                {
                    Id = Guid.Parse("a1b2c3d4-0002-0000-0000-000000000002"),
                    Name = "Wrap Dress",
                    Slug = "wrap-dress",
                    Sku = "ER-00002",
                    Description = "Iconic 1970s wrap dress in a bold geometric print. Flattering silhouette with tie waist and flutter sleeves.",
                    Price = 275m,
                    Era = "1970s",
                    Category = "70s",
                    Size = "12",
                    Condition = "excellent",
                    ImageUrl = "https://placehold.co/400x500/556B2F/FFF?text=Wrap+Dress",
                    Status = ProductStatus.Live,
                    SellerId = HouseSeller.Id,
                    CreatedAtUtc = seededAt,
                    UpdatedAtUtc = seededAt
                },
                new Product
                {
                    Id = Guid.Parse("a1b2c3d4-0003-0000-0000-000000000003"),
                    Name = "Power Shoulder Dress",
                    Slug = "power-shoulder-dress",
                    Sku = "ER-00003",
                    Description = "Bold 1980s power dress in electric blue with structured shoulders and nipped waist. Gold button details down the front.",
                    Price = 185m,
                    Era = "1980s",
                    Category = "80s",
                    Size = "8",
                    Condition = "excellent",
                    ImageUrl = "https://placehold.co/400x500/191970/FFF?text=Power+Dress",
                    Status = ProductStatus.Live,
                    SellerId = HouseSeller.Id,
                    CreatedAtUtc = seededAt,
                    UpdatedAtUtc = seededAt
                },
                new Product
                {
                    Id = Guid.Parse("a1b2c3d4-0004-0000-0000-000000000004"),
                    Name = "Sequin Party Dress",
                    Slug = "sequin-party-dress",
                    Sku = "ER-00004",
                    Description = "Dazzling 1980s sequin mini dress in hot pink. All-over sequin embellishment with dramatic puff sleeves.",
                    Price = 220m,
                    Era = "1980s",
                    Category = "80s",
                    Size = "6",
                    Condition = "good",
                    ImageUrl = "https://placehold.co/400x500/8B0000/FFF?text=Sequin+Dress",
                    Status = ProductStatus.Live,
                    SellerId = HouseSeller.Id,
                    CreatedAtUtc = seededAt,
                    UpdatedAtUtc = seededAt
                },
                new Product
                {
                    Id = Guid.Parse("a1b2c3d4-0005-0000-0000-000000000005"),
                    Name = "Silk Slip Dress",
                    Slug = "silk-slip-dress",
                    Sku = "ER-00005",
                    Description = "Minimalist 1990s silk slip dress in champagne. Bias-cut with delicate spaghetti straps and lace trim at the hem.",
                    Price = 210m,
                    Era = "1990s",
                    Category = "90s",
                    Size = "8",
                    Condition = "mint",
                    ImageUrl = "https://placehold.co/400x500/DAA520/FFF?text=Silk+Slip+Dress",
                    Status = ProductStatus.Live,
                    SellerId = HouseSeller.Id,
                    CreatedAtUtc = seededAt,
                    UpdatedAtUtc = seededAt
                },
                new Product
                {
                    Id = Guid.Parse("a1b2c3d4-0006-0000-0000-000000000006"),
                    Name = "Grunge Babydoll Dress",
                    Slug = "grunge-babydoll-dress",
                    Sku = "ER-00006",
                    Description = "Classic 1990s babydoll dress in dark floral. Oversized fit with empire waist and velvet ribbon trim.",
                    Price = 145m,
                    Era = "1990s",
                    Category = "90s",
                    Size = "14",
                    Condition = "good",
                    ImageUrl = "https://placehold.co/400x500/2F4F4F/FFF?text=Babydoll+Dress",
                    Status = ProductStatus.Live,
                    SellerId = HouseSeller.Id,
                    CreatedAtUtc = seededAt,
                    UpdatedAtUtc = seededAt
                },
                new Product
                {
                    Id = Guid.Parse("a1b2c3d4-0007-0000-0000-000000000007"),
                    Name = "Butterfly Halter Dress",
                    Slug = "butterfly-halter-dress",
                    Sku = "ER-00007",
                    Description = "Early 2000s halter dress with butterfly print. Low-rise fit with handkerchief hem and rhinestone buckle detail.",
                    Price = 165m,
                    Era = "2000s",
                    Category = "y2k",
                    Size = "6",
                    Condition = "excellent",
                    ImageUrl = "https://placehold.co/400x500/FF69B4/FFF?text=Y2K+Halter",
                    Status = ProductStatus.Live,
                    SellerId = HouseSeller.Id,
                    CreatedAtUtc = seededAt,
                    UpdatedAtUtc = seededAt
                },
                new Product
                {
                    Id = Guid.Parse("a1b2c3d4-0008-0000-0000-000000000008"),
                    Name = "Velvet Mini Dress",
                    Slug = "velvet-mini-dress",
                    Sku = "ER-00008",
                    Description = "Y2K velvet mini dress in deep plum. Scooped neckline with ruched sides and subtle stretch for a perfect fit.",
                    Price = 135m,
                    Era = "2000s",
                    Category = "y2k",
                    Size = "10",
                    Condition = "excellent",
                    ImageUrl = "https://placehold.co/400x500/8B4513/FFF?text=Velvet+Mini",
                    Status = ProductStatus.Live,
                    SellerId = HouseSeller.Id,
                    CreatedAtUtc = seededAt,
                    UpdatedAtUtc = seededAt
                },
                new Product
                {
                    Id = Guid.Parse("a1b2c3d4-0009-0000-0000-000000000009"),
                    Name = "Asymmetric Midi Dress",
                    Slug = "asymmetric-midi-dress",
                    Sku = "ER-00009",
                    Description = "Contemporary asymmetric midi dress in sage green. One-shoulder design with pleated skirt and clean modern lines.",
                    Price = 285m,
                    Era = "2020s",
                    Category = "y2k",
                    Size = "12",
                    Condition = "mint",
                    ImageUrl = "https://placehold.co/400x500/556B2F/FFF?text=Asymmetric+Midi",
                    Status = ProductStatus.Live,
                    SellerId = HouseSeller.Id,
                    CreatedAtUtc = seededAt,
                    UpdatedAtUtc = seededAt
                },
                new Product
                {
                    Id = Guid.Parse("a1b2c3d4-0010-0000-0000-000000000010"),
                    Name = "Cut-Out Maxi Dress",
                    Slug = "cut-out-maxi-dress",
                    Sku = "ER-00010",
                    Description = "Modern cut-out maxi dress in black. Strategic side cut-outs with a high neck and flowing skirt.",
                    Price = 320m,
                    Era = "2020s",
                    Category = "y2k",
                    Size = "16",
                    Condition = "mint",
                    ImageUrl = "https://placehold.co/400x500/1C1C1C/FFF?text=Cut-Out+Maxi",
                    Status = ProductStatus.Live,
                    SellerId = HouseSeller.Id,
                    CreatedAtUtc = seededAt,
                    UpdatedAtUtc = seededAt
                }
            );
        });
    }

    public override int SaveChanges()
    {
        SetTimestamps();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SetTimestamps();
        return base.SaveChangesAsync(cancellationToken);
    }

    private void ConfigureJsonProperty(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<Dictionary<string, string>> prop)
    {
        var converter = new ValueConverter<Dictionary<string, string>, string>(
            v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
            v => JsonSerializer.Deserialize<Dictionary<string, string>>(v, (JsonSerializerOptions?)null) ?? new Dictionary<string, string>());
        prop.HasConversion(converter);
        prop.Metadata.SetValueComparer(new ValueComparer<Dictionary<string, string>>(
            (a, b) => JsonSerializer.Serialize(a, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(b, (JsonSerializerOptions?)null),
            v => v.GetHashCode(), v => new Dictionary<string, string>(v)));
    }

    private void ConfigureJsonListProperty(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<List<string>> prop)
    {
        var converter = new ValueConverter<List<string>, string>(
            v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
            v => JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>());
        prop.HasConversion(converter);
        prop.Metadata.SetValueComparer(new ValueComparer<List<string>>(
            (a, b) => JsonSerializer.Serialize(a, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(b, (JsonSerializerOptions?)null),
            v => v.GetHashCode(), v => new List<string>(v)));
    }

    private void SetTimestamps()
    {
        IEnumerable<EntityEntry<BaseEntity>> entries = ChangeTracker.Entries<BaseEntity>();
        DateTime utcNow = DateTime.UtcNow;

        foreach (EntityEntry<BaseEntity> entry in entries)
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAtUtc = utcNow;
                entry.Entity.UpdatedAtUtc = utcNow;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAtUtc = utcNow;
            }
        }
    }
}
