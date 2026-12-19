using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Billers.Gateways;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;
using PayLink.Api.Modules.Fees;
using PayLink.Api.Modules.Fraud;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Notifications;
using PayLink.Api.Modules.Audit;
using PayLink.Api.Modules.Reconciliation;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Accounts and Wallet module
// UserService is registered concretely too, so the registration endpoint can use it while other
// modules keep seeing the IUserDirectory read model (same shape as WalletService/IWalletLedger).
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<IUserDirectory>(sp => sp.GetRequiredService<UserService>());
builder.Services.AddScoped<WalletService>();
builder.Services.AddScoped<IWalletLedger>(sp => sp.GetRequiredService<WalletService>());

// Biller Catalog and Biller Integration modules
builder.Services.AddScoped<IBillerCatalog, BillerCatalogRepository>();

// One HTTP client for every biller call. The 10 second timeout is US-13: when it fires, the call
// throws and PaymentService marks the payment Unknown and keeps the funds held.
builder.Services.AddHttpClient("biller", client => client.Timeout = TimeSpan.FromSeconds(10));

// Each gateway is an adapter for one biller protocol. It gets its own base URL from configuration.
builder.Services.AddSingleton<IBillerGateway>(sp => new ElectroCoGateway(
    BillerClient(sp), BillerBaseUrl(sp, BillerCodes.ElectroCo)));
builder.Services.AddSingleton<IBillerGateway>(sp => new AquaCoGateway(
    BillerClient(sp), BillerBaseUrl(sp, BillerCodes.AquaCo)));
builder.Services.AddSingleton<IBillerGateway>(sp => new TopUpNetGateway(
    BillerClient(sp), BillerBaseUrl(sp, BillerCodes.TopUpNet)));
builder.Services.AddSingleton<IBillerGateway>(sp => new NetCoGateway(
    BillerClient(sp), BillerBaseUrl(sp, BillerCodes.NetCo)));
builder.Services.AddSingleton<IBillerGatewayFactory, BillerGatewayFactory>();
// Fees and Commissions module
builder.Services.AddScoped<IFeeStrategy, FixedFeeStrategy>();
builder.Services.AddScoped<IFeeStrategy, PercentageFeeStrategy>();
builder.Services.AddScoped<IFeeStrategy, TieredFeeStrategy>();
builder.Services.AddScoped<IFeeStrategy, PromotionalFeeStrategy>();

builder.Services.AddScoped<IFeeCalculator, FeeCalculator>();
builder.Services.AddScoped<ICommissionService, CommissionService>();
builder.Services.AddScoped<IFraudCheckHandler, BlockedAccountCheck>();
builder.Services.AddScoped<IFraudCheckHandler, DailyLimitCheck>();
builder.Services.AddScoped<IFraudCheckHandler, VelocityCheck>();

builder.Services.AddScoped<IFraudChecker, FraudChecker>();

// Payment Processing module
builder.Services.AddScoped<IPaymentService, PaymentService>();

// Notifications module: durable payment-transition observation and asynchronous delivery.
builder.Services.AddSingleton<INotificationSender, SimulatedSmsNotificationSender>();
builder.Services.AddSingleton<INotificationSender, SimulatedPushNotificationSender>();
builder.Services.AddScoped<PaymentCompletedEventHandler>();
builder.Services.AddScoped<PaymentFailedEventHandler>();
builder.Services.AddScoped<PaymentEventPollingService>();
builder.Services.AddScoped<NotificationDeliveryService>();
builder.Services.AddHostedService<PaymentEventObserver>();
builder.Services.AddHostedService<NotificationDeliveryWorker>();

// Audit and reconciliation consume persisted financial records independently of payments.
builder.Services.AddScoped<AuditLogWriter>();
builder.Services.AddScoped<IAuditLogWriter>(sp => sp.GetRequiredService<AuditLogWriter>());
builder.Services.AddScoped<AuditEventPollingService>();
builder.Services.AddHostedService<AuditEventObserver>();
builder.Services.AddScoped<ReconciliationService>();
builder.Services.AddHostedService<DailyReconciliationWorker>();

// Configure Entity Framework Core with SQL Server
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

var app = builder.Build();

// Development only: apply pending migrations on startup, so a fresh clone plus `docker compose up`
// (which runs the API as Development) no longer comes up against an empty database.
// Production is deliberately left alone: there the schema is migrated on purpose, not by starting the app.
if (app.Environment.IsDevelopment())
{
    using (var scope = app.Services.CreateScope())
    {
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
    }

    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();

// The shared HTTP client the biller gateways use (handler pooling and the timeout live on it).
static HttpClient BillerClient(IServiceProvider services)
    => services.GetRequiredService<IHttpClientFactory>().CreateClient("biller");

// Billers:<Biller>:BaseUrl overrides one biller; Billers:BaseUrl is the fallback for all four,
// which is what the mock needs because it serves all four protocols on one host.
static string BillerBaseUrl(IServiceProvider services, string billerId)
{
    var configuration = services.GetRequiredService<IConfiguration>();

    return configuration[$"Billers:{billerId}:BaseUrl"]
        ?? configuration["Billers:BaseUrl"]
        ?? "http://localhost:5099";
}
