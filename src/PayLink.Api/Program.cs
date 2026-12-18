using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Billers.Gateways;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;
using PayLink.Api.Modules.Fees;
using PayLink.Api.Modules.Fraud;
using PayLink.Api.Modules.Payments;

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
