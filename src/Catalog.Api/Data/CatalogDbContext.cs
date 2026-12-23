using Catalog.Api.Entity;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Data;

public class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    // Karakter kodlarına göre karşılaştırır: C#'taki == gibi büyük/küçük harfi ayırır.
    private const string CodeCollation = "Latin1_General_100_BIN2";

    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductDescription> ProductDescriptions => Set<ProductDescription>();
    public DbSet<Variant> Variants => Set<Variant>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<Import> Imports => Set<Import>();
    public DbSet<ImportError> ImportErrors => Set<ImportError>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<ReservationItem> ReservationItems => Set<ReservationItem>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Product>(e =>
        {
            e.HasKey(p => p.Code);
            e.Property(p => p.Code).HasColumnType("varchar(32)").UseCollation(CodeCollation);
            e.Property(p => p.Name).HasMaxLength(200);
            e.Property(p => p.Category).HasColumnType("varchar(32)");
            e.Property(p => p.Brand).HasColumnType("varchar(32)");
            e.Property(p => p.PriceTry).HasPrecision(18, 2);

            // Listeleme index'leri. Dönen bütün sütunları içerirler, böylece ana tabloya gidilmez.
            // Code birincil anahtar olduğu için her index'in sonunda zaten bulunur.
            e.HasIndex(p => new { p.Category, p.PriceTry }).IncludeProperties(p => new { p.Name, p.Brand });
            e.HasIndex(p => new { p.Brand, p.PriceTry }).IncludeProperties(p => new { p.Name, p.Category });
            e.HasIndex(p => p.PriceTry).IncludeProperties(p => new { p.Name, p.Category, p.Brand });
        });

        model.Entity<ProductDescription>(e =>
        {
            e.HasKey(d => d.ProductCode);
            e.Property(d => d.ProductCode).HasColumnType("varchar(32)").UseCollation(CodeCollation);
            e.HasOne<Product>().WithOne().HasForeignKey<ProductDescription>(d => d.ProductCode);
        });

        model.Entity<Variant>(e =>
        {
            e.HasKey(v => v.Sku);
            e.Property(v => v.Sku).HasColumnType("varchar(40)").UseCollation(CodeCollation);
            e.Property(v => v.ProductCode).HasColumnType("varchar(32)").UseCollation(CodeCollation);
            e.Property(v => v.ListPrice).HasPrecision(18, 4);
            e.Property(v => v.Currency).HasColumnType("char(3)");
            e.HasOne<Product>().WithMany().HasForeignKey(v => v.ProductCode);
            e.HasOne<ExchangeRate>().WithMany().HasForeignKey(v => v.Currency)
                .OnDelete(DeleteBehavior.Restrict);

            // Uygulamada hata olsa bile stok eksiye düşemez.
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Variants_OnHand", "[OnHand] >= 0");
                t.HasCheckConstraint("CK_Variants_Reserved", "[Reserved] >= 0 AND [Reserved] <= [OnHand]");
            });
        });

        model.Entity<ExchangeRate>(e =>
        {
            e.HasKey(r => r.Currency);
            e.Property(r => r.Currency).HasColumnType("char(3)");
            e.Property(r => r.Rate).HasPrecision(18, 6);
            e.HasData(
                new ExchangeRate { Currency = "TRY", Rate = 1 },
                new ExchangeRate { Currency = "USD", Rate = 40 },
                new ExchangeRate { Currency = "EUR", Rate = 45 });
        });

        model.Entity<Import>(e =>
        {
            e.Property(i => i.FileName).HasMaxLength(260);
            e.Property(i => i.Status).HasConversion<string>().HasColumnType("varchar(16)");
        });

        model.Entity<ImportError>(e =>
        {
            e.Property(x => x.ProductCode).HasMaxLength(64);
            e.Property(x => x.Reason).HasMaxLength(400);
            e.HasOne<Import>().WithMany().HasForeignKey(x => x.ImportId);
        });

        model.Entity<Reservation>(e =>
        {
            e.Property(r => r.Status).HasConversion<string>().HasColumnType("varchar(16)");
            e.HasMany(r => r.Items).WithOne().HasForeignKey(i => i.ReservationId);
        });

        model.Entity<ReservationItem>(e =>
        {
            e.HasKey(i => new { i.ReservationId, i.Sku });
            e.Property(i => i.Sku).HasColumnType("varchar(40)").UseCollation(CodeCollation);
            e.HasOne<Variant>().WithMany().HasForeignKey(i => i.Sku).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_ReservationItems_Quantity", "[Quantity] > 0"));
        });
    }
}
