using GeocodingApi.Data;
using GeocodingApi.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ── Database ───────────────────────────────────────────────────────────────────
builder.Services.AddDbContext<GeocodingDbContext>(opts =>
    opts.UseSqlite(
        builder.Configuration.GetConnectionString("Default") ?? "Data Source=geocoding.db"));

// ── Nominatim HTTP client ──────────────────────────────────────────────────────
// IHttpClientFactory manages HttpMessageHandler lifetimes, avoiding socket exhaustion.
builder.Services.AddHttpClient<NominatimClient>(client =>
{
    client.BaseAddress = new Uri("https://nominatim.openstreetmap.org/");
    // Nominatim usage policy requires a descriptive User-Agent.
    client.DefaultRequestHeaders.Add(
        "User-Agent",
        builder.Configuration["Nominatim:UserAgent"]
            ?? "GeocodingApi/1.0 (contact: your-email@example.com)");
    client.Timeout = TimeSpan.FromSeconds(
        builder.Configuration.GetValue<int>("Nominatim:TimeoutSeconds", 10));
});

// ── Services ───────────────────────────────────────────────────────────────────

// Singleton: must span all requests so the 1-req/sec gate is global.
builder.Services.AddSingleton<NominatimRateLimiter>();

// Singleton: must span all requests so the in-flight dictionary is shared.
builder.Services.AddSingleton<InFlightDeduplicator>();

// Scoped: owns a scoped DbContext; singletons above are injected safely via constructor.
builder.Services.AddScoped<GeocodingService>();

// ── API infrastructure ─────────────────────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "Forward Geocoding API", Version = "v1",
        Description = "Geocodes Canadian street addresses via Nominatim OSM." });
    // Include XML comments in Swagger
    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath)) c.IncludeXmlComments(xmlPath);
});

var app = builder.Build();

// ── Database initialisation ────────────────────────────────────────────────────
// EnsureCreated() is sufficient here (no Migrations needed for a single-table SQLite schema).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<GeocodingDbContext>();
    db.Database.EnsureCreated();
}

// ── Middleware ─────────────────────────────────────────────────────────────────
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Geocoding API v1");
    c.RoutePrefix = string.Empty; // Swagger UI at root "/"
});

app.MapControllers();

app.Run();
