using Catalog.Api.Data;
using Catalog.Api.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddDbContext<CatalogDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Catalog")));

builder.Services.AddScoped<ReservationService>();
builder.Services.AddScoped<RateService>();
builder.Services.AddHostedService<ImportWorker>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await DatabaseInitializer.MigrateAsync(scope.ServiceProvider.GetRequiredService<CatalogDbContext>());
}

app.MapControllers();

app.Run();

// Testlerin uygulamayı başlatabilmesi için (WebApplicationFactory).
public partial class Program;
