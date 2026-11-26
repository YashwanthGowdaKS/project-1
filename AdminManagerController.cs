
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.ComponentModel.DataAnnotations;
using System.Net.Mail;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin")]
    public class AdminManagersController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public AdminManagersController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Database connection string is missing.");

        // GET: api/AdminManagers
        // Get Manager1 and Manager2 with department and team information.
        [HttpGet]
        public async Task<IActionResult> GetManagers()
        {
            var managers = new List<object>();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    u.user_id,
                    u.full_name,
                    u.email,
                    u.role,
                    u.department_id,
                    d.department_name,
                    u.is_active,
                    (
                        SELECT COUNT(*)
                        FROM Users e
                        WHERE e.manager_id = u.user_id
                          AND e.role = 'Employee'
                    ) AS team_size
                FROM Users u
                LEFT JOIN Departments d
                    ON u.department_id = d.department_id
                WHERE u.role IN ('Manager1', 'Manager2')
                ORDER BY u.user_id DESC";

            await using var command =
                new MySqlCommand(sql, connection);

            await using var reader =
                await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                managers.Add(new
                {
                    userId = reader.GetInt32("user_id"),
                    fullName = reader.GetString("full_name"),
                    email = reader.GetString("email"),
                    role = reader.GetString("role"),

                    departmentId = reader.IsDBNull(
                        reader.GetOrdinal("department_id"))
                        ? (int?)null
                        : reader.GetInt32("department_id"),

                    departmentName = reader.IsDBNull(
                        reader.GetOrdinal("department_name"))
                        ? "Not Assigned"
                        : reader.GetString("department_name"),

                    isActive = Convert.ToBoolean(reader["is_active"]),
                    teamSize = Convert.ToInt32(reader["team_size"])
                });
            }

            return Ok(managers);
        }

        // POST: api/AdminManagers
        // Create Manager1 or Manager2.
        [HttpPost]
        public async Task<IActionResult> AddManager(
            [FromBody] AdminAddManagerModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            string name = model.FullName.Trim();
            string email = model.Email.Trim();
            string role = model.Role.Trim();

            if (!IsValidEmail(email))
                return BadRequest(new
                {
                    message = "Enter a valid email address."
                });

            if (role != "Manager1" && role != "Manager2")
                return BadRequest(new
                {
                    message = "Select Manager1 or Manager2."
                });

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            if (!await DepartmentExists(connection, model.DepartmentId))
                return BadRequest(new
                {
                    message = "Selected department does not exist or is inactive."
                });

            string passwordHash =
                BCrypt.Net.BCrypt.HashPassword(model.Password);

            const string sql = @"
                INSERT INTO Users
                    (full_name, email, password_hash, role,
                     department_id, is_active)
                VALUES
                    (@Name, @Email, @Password, @Role,
                     @DepartmentId, TRUE)";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Name", name);
            command.Parameters.AddWithValue("@Email", email);
            command.Parameters.AddWithValue("@Password", passwordHash);
            command.Parameters.AddWithValue("@Role", role);

            command.Parameters.AddWithValue(
                "@DepartmentId",
                (object?)model.DepartmentId ?? DBNull.Value);

            try
            {
                await command.ExecuteNonQueryAsync();

                return Ok(new
                {
                    message = "Manager created successfully.",
                    userId = command.LastInsertedId
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new
                {
                    message = "Email address already exists."
                });
            }
        }

        // PUT: api/AdminManagers/5
        // Edit manager details and optionally change active status.
        [HttpPut("{id:int}")]
        public async Task<IActionResult> UpdateManager(
            int id,
            [FromBody] AdminUpdateManagerModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            string name = model.FullName.Trim();
            string email = model.Email.Trim();
            string role = model.Role.Trim();

            if (!IsValidEmail(email))
                return BadRequest(new
                {
                    message = "Enter a valid email address."
                });

            if (role != "Manager1" && role != "Manager2")
                return BadRequest(new
                {
                    message = "Select Manager1 or Manager2."
                });

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            if (!await DepartmentExists(connection, model.DepartmentId))
                return BadRequest(new
                {
                    message = "Selected department does not exist or is inactive."
                });

            const string sql = @"
                UPDATE Users
                SET
                    full_name = @Name,
                    email = @Email,
                    role = @Role,
                    department_id = @DepartmentId,
                    is_active = COALESCE(@IsActive, is_active)
                WHERE user_id = @Id
                  AND role IN ('Manager1', 'Manager2')";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Name", name);
            command.Parameters.AddWithValue("@Email", email);
            command.Parameters.AddWithValue("@Role", role);

            command.Parameters.AddWithValue(
                "@DepartmentId",
                (object?)model.DepartmentId ?? DBNull.Value);

            command.Parameters.AddWithValue(
                "@IsActive",
                (object?)model.IsActive ?? DBNull.Value);

            command.Parameters.AddWithValue("@Id", id);

            try
            {
                int rows = await command.ExecuteNonQueryAsync();

                if (rows == 0)
                {
                    if (!await ManagerExists(connection, id))
                        return NotFound(new
                        {
                            message = "Manager not found."
                        });
                }

                return Ok(new
                {
                    message = "Manager updated successfully."
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new
                {
                    message = "Email address already exists."
                });
            }
        }

        // DELETE: api/AdminManagers/5
        // Soft deactivate manager. Employees and historical logs remain.
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeactivateManager(int id)
        {
            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            const string sql = @"
                UPDATE Users
                SET is_active = FALSE
                WHERE user_id = @Id
                  AND role IN ('Manager1', 'Manager2')
                  AND is_active = TRUE";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Id", id);

            int rows = await command.ExecuteNonQueryAsync();

            if (rows == 0)
                return NotFound(new
                {
                    message = "Active manager not found."
                });

            return Ok(new
            {
                message = "Manager deactivated successfully."
            });
        }

        // GET: api/AdminManagers/5/team
        // View employees assigned to a particular manager.
        [HttpGet("{id:int}/team")]
        public async Task<IActionResult> GetManagerTeam(int id)
        {
            var employees = new List<object>();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            const string managerSql = @"
                SELECT COUNT(*)
                FROM Users
                WHERE user_id = @Id
                  AND role IN ('Manager1', 'Manager2')";

            await using var managerCommand =
                new MySqlCommand(managerSql, connection);

            managerCommand.Parameters.AddWithValue("@Id", id);

            int managerExists = Convert.ToInt32(
                await managerCommand.ExecuteScalarAsync());

            if (managerExists == 0)
                return NotFound(new
                {
                    message = "Manager not found."
                });

            const string sql = @"
                SELECT
                    e.user_id,
                    e.full_name,
                    e.email,
                    e.department_id,
                    d.department_name,
                    e.is_active
                FROM Users e
                LEFT JOIN Departments d
                    ON e.department_id = d.department_id
                WHERE e.manager_id = @ManagerId
                  AND e.role = 'Employee'
                ORDER BY e.full_name";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@ManagerId", id);

            await using var reader =
                await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                employees.Add(new
                {
                    userId = reader.GetInt32("user_id"),
                    fullName = reader.GetString("full_name"),
                    email = reader.GetString("email"),

                    departmentId = reader.IsDBNull(
                        reader.GetOrdinal("department_id"))
                        ? (int?)null
                        : reader.GetInt32("department_id"),

                    departmentName = reader.IsDBNull(
                        reader.GetOrdinal("department_name"))
                        ? "Not Assigned"
                        : reader.GetString("department_name"),

                    isActive = Convert.ToBoolean(reader["is_active"])
                });
            }

            return Ok(employees);
        }

        private static bool IsValidEmail(string email)
        {
            try
            {
                _ = new MailAddress(email);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static async Task<bool> DepartmentExists(
            MySqlConnection connection,
            int? departmentId)
        {
            if (!departmentId.HasValue)
                return true;

            const string sql = @"
                SELECT COUNT(*)
                FROM Departments
                WHERE department_id = @Id
                  AND is_active = TRUE";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Id", departmentId.Value);

            return Convert.ToInt32(
                await command.ExecuteScalarAsync()) > 0;
        }

        private static async Task<bool> ManagerExists(
            MySqlConnection connection,
            int id)
        {
            const string sql = @"
                SELECT COUNT(*)
                FROM Users
                WHERE user_id = @Id
                  AND role IN ('Manager1', 'Manager2')";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Id", id);

            return Convert.ToInt32(
                await command.ExecuteScalarAsync()) > 0;
        }
    }

    public class AdminAddManagerModel
    {
        [Required]
        [StringLength(100)]
        public string FullName { get; set; } = "";

        [Required]
        [EmailAddress]
        [StringLength(100)]
        public string Email { get; set; } = "";

        [Required]
        [MinLength(8)]
        public string Password { get; set; } = "";

        [Required]
        public string Role { get; set; } = "";

        public int? DepartmentId { get; set; }
    }

    public class AdminUpdateManagerModel
    {
        [Required]
        [StringLength(100)]
        public string FullName { get; set; } = "";

        [Required]
        [EmailAddress]
        [StringLength(100)]
        public string Email { get; set; } = "";

        [Required]
        public string Role { get; set; } = "";

        public int? DepartmentId { get; set; }

        public bool? IsActive { get; set; }
    }
}
