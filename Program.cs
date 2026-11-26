
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// 1. Register API controllers
builder.Services.AddControllers();

// 2. Register OpenAPI services
builder.Services.AddOpenApi();

// 3. Configure CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

// 4. Read JWT configuration
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "JWT key is missing in appsettings.json");

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException(
        "JWT issuer is missing in appsettings.json");

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException(
        "JWT audience is missing in appsettings.json");

// 5. Validate JWT key
if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException(
        "JWT key must be at least 32 bytes long.");
}

// 6. Configure JWT authentication
builder.Services.AddAuthentication(
    JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,

                ValidIssuer = jwtIssuer,
                ValidAudience = jwtAudience,

                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(jwtKey)),

                ClockSkew = TimeSpan.Zero
            };
    });

// 7. Configure authorization
builder.Services.AddAuthorization();

var app = builder.Build();

// 8. OpenAPI in Development
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// 9. Enable HTTPS redirection
app.UseHttpsRedirection();

// 10. Enable default HTML page
app.UseDefaultFiles();

// 11. Serve HTML, CSS, JS and images from wwwroot
app.UseStaticFiles();

// 12. Enable CORS
app.UseCors("AllowFrontend");

// 13. Enable authentication
app.UseAuthentication();

// 14. Enable authorization
app.UseAuthorization();

// 15. Map API controllers
app.MapControllers();

// 16. Run application
app.Run();
