using Catalog.Api.Entity;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Data;

public class CatalogDbContext : DbContext
{
    // Karakter kodlarına göre karşılaştırır: C#'taki == gibi büyük/küçük harfi ayırır.
    private const string CodeCollation = "Latin1_General_100_BIN2";

    public CatalogDbContext(DbContextOptions<CatalogDbContext> options)
        : base(options)
    {
    }

    public DbSet<Product> Products { get; set; }
    public DbSet<ProductDescription> ProductDescriptions { get; set; }
    public DbSet<Variant> Variants { get; set; }
    public DbSet<ExchangeRate> ExchangeRates { get; set; }
    public DbSet<Import> Imports { get; set; }
    public DbSet<ImportError> ImportErrors { get; set; }
    public DbSet<Reservation> Reservations { get; set; }
    public DbSet<ReservationItem> ReservationItems { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // --- 1. ÜRÜN ---

        modelBuilder.Entity<Product>()
            .HasKey(p => p.Code);

        modelBuilder.Entity<Product>()
            .Property(p => p.Code).HasColumnType("varchar(32)").UseCollation(CodeCollation);

        modelBuilder.Entity<Product>()
            .Property(p => p.Name).HasMaxLength(200);

        modelBuilder.Entity<Product>()
            .Property(p => p.Category).HasColumnType("varchar(32)");

        modelBuilder.Entity<Product>()
            .Property(p => p.Brand).HasColumnType("varchar(32)");

        modelBuilder.Entity<Product>()
            .Property(p => p.PriceTry).HasPrecision(18, 2);

        // Listeleme index'leri. Dönen bütün sütunları içerirler, böylece ana tabloya gidilmez.
        // Code birincil anahtar olduğu için her index'in sonunda zaten bulunur.
        modelBuilder.Entity<Product>()
            .HasIndex(p => new { p.Category, p.PriceTry })
            .IncludeProperties(p => new { p.Name, p.Brand });

        modelBuilder.Entity<Product>()
            .HasIndex(p => new { p.Brand, p.PriceTry })
            .IncludeProperties(p => new { p.Name, p.Category });

        modelBuilder.Entity<Product>()
            .HasIndex(p => p.PriceTry)
            .IncludeProperties(p => new { p.Name, p.Category, p.Brand });


        // --- 2. ÜRÜN AÇIKLAMASI ---

        modelBuilder.Entity<ProductDescription>()
            .HasKey(d => d.ProductCode);

        modelBuilder.Entity<ProductDescription>()
            .Property(d => d.ProductCode).HasColumnType("varchar(32)").UseCollation(CodeCollation);

        modelBuilder.Entity<ProductDescription>()
            .HasOne<Product>()
            .WithOne()
            .HasForeignKey<ProductDescription>(d => d.ProductCode);


        // --- 3. VARYANT ---

        modelBuilder.Entity<Variant>()
            .HasKey(v => v.Sku);

        modelBuilder.Entity<Variant>()
            .Property(v => v.Sku).HasColumnType("varchar(40)").UseCollation(CodeCollation);

        modelBuilder.Entity<Variant>()
            .Property(v => v.ProductCode).HasColumnType("varchar(32)").UseCollation(CodeCollation);

        modelBuilder.Entity<Variant>()
            .Property(v => v.ListPrice).HasPrecision(18, 4);

        modelBuilder.Entity<Variant>()
            .Property(v => v.Currency).HasColumnType("char(3)");

        modelBuilder.Entity<Variant>()
            .HasOne<Product>()
            .WithMany()
            .HasForeignKey(v => v.ProductCode);

        modelBuilder.Entity<Variant>()
            .HasOne<ExchangeRate>()
            .WithMany()
            .HasForeignKey(v => v.Currency)
            .OnDelete(DeleteBehavior.Restrict);

        // Uygulamada hata olsa bile stok eksiye düşemez.
        modelBuilder.Entity<Variant>()
            .ToTable(t => t.HasCheckConstraint("CK_Variants_OnHand", "[OnHand] >= 0"));

        modelBuilder.Entity<Variant>()
            .ToTable(t => t.HasCheckConstraint("CK_Variants_Reserved", "[Reserved] >= 0 AND [Reserved] <= [OnHand]"));


        // --- 4. KUR (başlangıç verisiyle) ---

        modelBuilder.Entity<ExchangeRate>()
            .HasKey(r => r.Currency);

        modelBuilder.Entity<ExchangeRate>()
            .Property(r => r.Currency).HasColumnType("char(3)");

        modelBuilder.Entity<ExchangeRate>()
            .Property(r => r.Rate).HasPrecision(18, 6);

        modelBuilder.Entity<ExchangeRate>().HasData(
            new ExchangeRate { Currency = "TRY", Rate = 1 },
            new ExchangeRate { Currency = "USD", Rate = 40 },
            new ExchangeRate { Currency = "EUR", Rate = 45 });


        // --- 5. İÇE AKTARIM ---

        modelBuilder.Entity<Import>()
            .Property(i => i.FileName).HasMaxLength(260);

        modelBuilder.Entity<Import>()
            .Property(i => i.Status).HasConversion<string>().HasColumnType("varchar(16)");

        modelBuilder.Entity<ImportError>()
            .Property(x => x.ProductCode).HasMaxLength(64);

        modelBuilder.Entity<ImportError>()
            .Property(x => x.Reason).HasMaxLength(400);

        modelBuilder.Entity<ImportError>()
            .HasOne<Import>()
            .WithMany()
            .HasForeignKey(x => x.ImportId);


        // --- 6. REZERVASYON ---

        modelBuilder.Entity<Reservation>()
            .Property(r => r.Status).HasConversion<string>().HasColumnType("varchar(16)");

        modelBuilder.Entity<Reservation>()
            .HasMany(r => r.Items)
            .WithOne()
            .HasForeignKey(i => i.ReservationId);

        modelBuilder.Entity<ReservationItem>()
            .HasKey(i => new { i.ReservationId, i.Sku });

        modelBuilder.Entity<ReservationItem>()
            .Property(i => i.Sku).HasColumnType("varchar(40)").UseCollation(CodeCollation);

        modelBuilder.Entity<ReservationItem>()
            .HasOne<Variant>()
            .WithMany()
            .HasForeignKey(i => i.Sku)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ReservationItem>()
            .ToTable(t => t.HasCheckConstraint("CK_ReservationItems_Quantity", "[Quantity] > 0"));
    }
}
