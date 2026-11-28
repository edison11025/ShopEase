using Microsoft.EntityFrameworkCore;
using ShopEase.Server.Data;
using Microsoft.AspNetCore.Identity;
using ShopEase.Shared.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using ShopEase.Server.Services;
using Microsoft.Extensions.Caching.Distributed;
using ShopEase.Shared.Events;
using ShopEase.Server.Handlers;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container
builder.Services.AddOpenApi();
builder.Services.AddDbContext<ShopDbContext>(options =>
    options.UseMySql(builder.Configuration.GetConnectionString("DefaultConnection"),
        new MySqlServerVersion(new Version(8, 0, 36))));
builder.Services.AddControllers();
builder.Services.AddScoped<IProductService, ProductService>();
// Add in-memory cache
builder.Services.AddMemoryCache();

builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("Redis");
});

// Register PasswordHasher<User> for DI
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

// Configure JWT authentication
var jwtSettings = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSettings["Key"];

if (string.IsNullOrEmpty(jwtKey))
{
    throw new InvalidOperationException("JWT Key is missing in configuration.");
}

var key = Encoding.UTF8.GetBytes(jwtKey);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings["Issuer"],
        ValidAudience = jwtSettings["Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(key)
    };
});

builder.Services.AddAuthorization();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddScoped<RabbitMqPublisher>();
//builder.Services.AddHostedService<RabbitMqConsumer>();
builder.Services.AddHostedService<EmailConsumer>();
builder.Services.AddHostedService<AnalyticsConsumer>();
builder.Services.AddHostedService<RewardConsumer>();
builder.Services.AddScoped<IMessageHandler<UserRegisteredEvent>, UserRegisteredHandler>();
// IMessageHandler<UserRegisteredEvent>

builder.Services.AddSingleton<
    RabbitMqTopologyInitializer>();


var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider
        .GetRequiredService<ShopDbContext>();

    Console.WriteLine("=== STARTING MIGRATION ===");

    db.Database.Migrate();

    Console.WriteLine("=== MIGRATION FINISHED ===");

    var topology = scope.ServiceProvider
        .GetRequiredService<RabbitMqTopologyInitializer>();

    await topology.InitializeAsync(
        CancellationToken.None);
}



// Configure the HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseHsts();
app.UseStaticFiles();
app.UseBlazorFrameworkFiles();
app.UseRouting();

// 🔑 Add these lines
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapFallbackToFile("index.html");

app.Run();
