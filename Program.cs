using Microsoft.EntityFrameworkCore;
using MiPulperiaDeBarrio.Data;
using MiPulperiaDeBarrio.Hubs;
using MiPulperiaDeBarrio.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddSignalR();

var connectionString = builder.Configuration.GetConnectionString("Pulperia")
    ?? throw new InvalidOperationException(
        "Configure la cadena de conexión ConnectionStrings:Pulperia antes de iniciar la aplicación.");
builder.Services.AddDbContext<PulperiaDbContext>(options =>
    options.UseNpgsql(connectionString));
builder.Services.AddSingleton<CircuitBreakerService>();
builder.Services.AddSingleton<ICircuitStatusPublisher, SignalRCircuitStatusPublisher>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ClientPenaltyService>();
builder.Services.AddScoped<InventoryService>();
builder.Services.AddHostedService<ReservationExpiryHostedService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapHub<CircuitHub>("/hubs/circuits");

app.Run();
