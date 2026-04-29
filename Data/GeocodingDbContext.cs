using Microsoft.EntityFrameworkCore;

namespace GeocodingApi.Data;

public class GeocodingDbContext : DbContext
{
    public GeocodingDbContext(DbContextOptions<GeocodingDbContext> options) : base(options) { }

    public DbSet<CachedGeocode> CachedGeocodes => Set<CachedGeocode>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CachedGeocode>(entity =>
        {
            entity.HasKey(e => e.Id);
            // Unique index on CacheKey enables fast lookups and prevents duplicate inserts
            entity.HasIndex(e => e.CacheKey).IsUnique();
            entity.Property(e => e.CacheKey).IsRequired().HasMaxLength(500);
            entity.Property(e => e.DisplayName).HasMaxLength(1000);
            entity.Property(e => e.Strategy).HasMaxLength(50);
        });
    }
}
