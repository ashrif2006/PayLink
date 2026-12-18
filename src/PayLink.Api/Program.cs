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
builder.Services.AddScoped<IUserDirectory, UserService>();
builder.Services.AddScoped<WalletService>();
builder.Services.AddScoped<IWalletLedger>(sp => sp.GetRequiredService<WalletService>());

// Biller Catalog and Biller Integration modules
builder.Services.AddScoped<IBillerCatalog, BillerCatalogRepository>();
builder.Services.AddSingleton<IBillerGateway, ElectroCoGateway>();
builder.Services.AddSingleton<IBillerGateway, AquaCoGateway>();
builder.Services.AddSingleton<IBillerGateway, TopUpNetGateway>();
builder.Services.AddSingleton<IBillerGateway, NetCoGateway>();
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

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
