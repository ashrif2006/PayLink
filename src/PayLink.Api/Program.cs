using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Options;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Billers.Gateways;
using PayLink.Api.Modules.Wallet;
using System;

var builder = WebApplication.CreateBuilder(args);


// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSingleton<IBillerGateway, ElectroCoGateway>();
builder.Services.AddSingleton<IBillerGateway, AquaCoGateway>();
builder.Services.AddSingleton<IBillerGateway, TopUpNetGateway>();
builder.Services.AddSingleton<IBillerGateway, NetCoGateway>();
builder.Services.AddSingleton<IBillerGatewayFactory, BillerGatewayFactory>();
builder.Services.AddScoped<WalletService>();

//Configure Entity Framework Core with SQL Server
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString)
       .EnableSensitiveDataLogging()
       .LogTo(Console.WriteLine, LogLevel.Information))
;

void connectionString(SqlServerDbContextOptionsBuilder builder)
{
    throw new NotImplementedException();
}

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
