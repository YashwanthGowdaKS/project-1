
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using MySqlConnector;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using TimeManagementSystem.Models;

namespace TimeManagementSystem.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public AuthController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login(
            [FromBody] LoginModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(new
                {
                    message = "Please enter a valid email and password."
                });

            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "Database connection string is missing.");

            int userId;
            string fullName;
            string email;
            string role;
            string passwordHash;
            bool isActive;
            int? departmentId;
            int? managerId;

            // 1. Find user in MySQL
            await using (var connection =
                new MySqlConnection(connectionString))
            {
                await connection.OpenAsync();

                const string sql = @"
                    SELECT user_id, full_name, email,
                           password_hash, role,
                           department_id, manager_id, is_active
                    FROM users
                    WHERE email = @Email
                    LIMIT 1";

                await using var command =
                    new MySqlCommand(sql, connection);

                command.Parameters.AddWithValue(
                    "@Email", model.Email.Trim());

                await using var reader =
                    await command.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return Unauthorized(new
                    {
                        message = "Invalid email or password."
                    });
                }

                userId = reader.GetInt32("user_id");
                fullName = reader.GetString("full_name");
                email = reader.GetString("email");
                passwordHash = reader.GetString("password_hash");

                role = reader.IsDBNull(reader.GetOrdinal("role"))
                    ? "Employee"
                    : reader.GetString("role");

                isActive = reader.GetBoolean("is_active");

                departmentId =
                    reader.IsDBNull(reader.GetOrdinal("department_id"))
                    ? null
                    : reader.GetInt32("department_id");

                managerId =
                    reader.IsDBNull(reader.GetOrdinal("manager_id"))
                    ? null
                    : reader.GetInt32("manager_id");
            }

            // 2. Check whether account is active
            if (!isActive)
            {
                return Unauthorized(new
                {
                    message = "Your account is inactive. Contact the administrator."
                });
            }

            // 3. Verify password
            bool isBCryptPassword =
                passwordHash.StartsWith("$2a$") ||
                passwordHash.StartsWith("$2b$") ||
                passwordHash.StartsWith("$2y$");

            bool passwordValid = false;

            if (isBCryptPassword)
            {
                try
                {
                    passwordValid = BCrypt.Net.BCrypt.Verify(
                        model.Password,
                        passwordHash);
                }
                catch
                {
                    passwordValid = false;
                }
            }
            else
            {
                // Temporary support for old plain-text passwords
                passwordValid =
                    CryptographicOperations.FixedTimeEquals(
                        Encoding.UTF8.GetBytes(model.Password),
                        Encoding.UTF8.GetBytes(passwordHash));
            }

            if (!passwordValid)
            {
                return Unauthorized(new
                {
                    message = "Invalid email or password."
                });
            }

            // 4. Convert old plain-text password into BCrypt hash
            if (!isBCryptPassword)
            {
                string newHash =
                    BCrypt.Net.BCrypt.HashPassword(model.Password);

                await using var connection =
                    new MySqlConnection(connectionString);

                await connection.OpenAsync();

                const string updateSql = @"
                    UPDATE users
                    SET password_hash = @NewHash
                    WHERE user_id = @UserId
                    AND password_hash = @OldHash";

                await using var updateCommand =
                    new MySqlCommand(updateSql, connection);

                updateCommand.Parameters.AddWithValue(
                    "@NewHash", newHash);

                updateCommand.Parameters.AddWithValue(
                    "@UserId", userId);

                updateCommand.Parameters.AddWithValue(
                    "@OldHash", passwordHash);

                await updateCommand.ExecuteNonQueryAsync();
            }

            // 5. Read JWT settings
            string? jwtKey = _configuration["Jwt:Key"];
            string? issuer = _configuration["Jwt:Issuer"];
            string? audience = _configuration["Jwt:Audience"];

            if (string.IsNullOrWhiteSpace(jwtKey) ||
                Encoding.UTF8.GetByteCount(jwtKey) < 32 ||
                string.IsNullOrWhiteSpace(issuer) ||
                string.IsNullOrWhiteSpace(audience))
            {
                return StatusCode(500, new
                {
                    message = "JWT configuration is missing or invalid."
                });
            }

            // 6. Create JWT claims
            var claims = new List<Claim>
            {
                new Claim(
                    ClaimTypes.NameIdentifier,
                    userId.ToString()),

                new Claim(
                    ClaimTypes.Name,
                    fullName),

                new Claim(
                    ClaimTypes.Email,
                    email),

                new Claim(
                    ClaimTypes.Role,
                    role)
            };

            if (departmentId.HasValue)
            {
                claims.Add(new Claim(
                    "DepartmentId",
                    departmentId.Value.ToString()));
            }

            if (managerId.HasValue)
            {
                claims.Add(new Claim(
                    "ManagerId",
                    managerId.Value.ToString()));
            }

            // 7. Generate JWT token
            var key = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtKey));

            var credentials = new SigningCredentials(
                key,
                SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                expires: DateTime.UtcNow.AddHours(8),
                signingCredentials: credentials);

            string tokenString =
                new JwtSecurityTokenHandler().WriteToken(token);

            // 8. Redirect according to user role
            string dashboard = role switch
            {
                "Admin" => "/admin/index.html",
                "Manager1" => "/manager1/index.html",
                "Manager2" => "/manager2/index.html",
                "Employee" => "/employee/index.html",
                _ => string.Empty
            };

            if (string.IsNullOrEmpty(dashboard))
            {
                return StatusCode(403, new
                {
                    message = "Your account has an unsupported role."
                });
            }

            // 9. Return login response
            return Ok(new
            {
                message = "Login successful",
                token = tokenString,
                role = role,
                dashboard = dashboard,
                userId = userId,
                fullName = fullName,
                email = email,
                departmentId = departmentId,
                managerId = managerId
            });
        }
    }
}
