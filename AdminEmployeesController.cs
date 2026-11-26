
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
    public class AdminEmployeesController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public AdminEmployeesController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Database connection string is missing.");

        // GET: api/AdminEmployees
        // Returns both active and inactive employees.
        [HttpGet]
        public async Task<IActionResult> GetEmployees()
        {
            var employees = new List<object>();

            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    u.user_id,
                    u.full_name,
                    u.email,
                    u.department_id,
                    d.department_name,
                    u.manager_id,
                    u.is_active,
                    u.created_at
                FROM Users u
                LEFT JOIN Departments d
                    ON u.department_id = d.department_id
                WHERE u.role = 'Employee'
                ORDER BY u.user_id DESC";

            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();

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
                    managerId = reader.IsDBNull(
                        reader.GetOrdinal("manager_id"))
                        ? (int?)null
                        : reader.GetInt32("manager_id"),
                    isActive = Convert.ToBoolean(reader["is_active"]),
                    createdAt = reader.IsDBNull(
                        reader.GetOrdinal("created_at"))
                        ? (DateTime?)null
                        : reader.GetDateTime("created_at")
                });
            }

            return Ok(employees);
        }

        // GET: api/AdminEmployees/departments
        [HttpGet("departments")]
        public async Task<IActionResult> GetDepartments()
        {
            var departments = new List<object>();

            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();

            const string sql = @"
                SELECT department_id, department_name
                FROM Departments
                WHERE is_active = TRUE
                ORDER BY department_name";

            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                departments.Add(new
                {
                    departmentId = reader.GetInt32("department_id"),
                    departmentName = reader.GetString("department_name")
                });
            }

            return Ok(departments);
        }

        // GET: api/AdminEmployees/5
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetEmployee(int id)
        {
            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    u.user_id,
                    u.full_name,
                    u.email,
                    u.department_id,
                    d.department_name,
                    u.manager_id,
                    u.is_active,
                    u.created_at
                FROM Users u
                LEFT JOIN Departments d
                    ON u.department_id = d.department_id
                WHERE u.user_id = @Id
                  AND u.role = 'Employee'";

            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@Id", id);

            await using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
                return NotFound(new { message = "Employee not found." });

            return Ok(new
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
                managerId = reader.IsDBNull(
                    reader.GetOrdinal("manager_id"))
                    ? (int?)null
                    : reader.GetInt32("manager_id"),
                isActive = Convert.ToBoolean(reader["is_active"]),
                createdAt = reader.IsDBNull(
                    reader.GetOrdinal("created_at"))
                    ? (DateTime?)null
                    : reader.GetDateTime("created_at")
            });
        }

        // POST: api/AdminEmployees
        [HttpPost]
        public async Task<IActionResult> AddEmployee(
            [FromBody] AdminAddEmployeeModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            string fullName = model.FullName.Trim();
            string email = model.Email.Trim();

            if (!IsValidEmail(email))
                return BadRequest(new { message = "Enter a valid email address." });

            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();

            if (!await DepartmentExists(connection, model.DepartmentId))
                return BadRequest(new { message = "Selected department does not exist or is inactive." });

            const string sql = @"
                INSERT INTO Users
                    (full_name, email, password_hash, role, department_id, is_active)
                VALUES
                    (@Name, @Email, @Password, 'Employee', @DepartmentId, TRUE)";

            string passwordHash =
                BCrypt.Net.BCrypt.HashPassword(model.Password);

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Name", fullName);
            command.Parameters.AddWithValue("@Email", email);
            command.Parameters.AddWithValue("@Password", passwordHash);
            command.Parameters.AddWithValue(
                "@DepartmentId",
                (object?)model.DepartmentId ?? DBNull.Value);

            try
            {
                await command.ExecuteNonQueryAsync();

                return Ok(new
                {
                    message = "Employee added successfully.",
                    userId = command.LastInsertedId
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new { message = "Email address already exists." });
            }
        }

        // PUT: api/AdminEmployees/5
        // IsActive is optional, so the existing admin edit form
        // can continue sending only name, email and department.
        [HttpPut("{id:int}")]
        public async Task<IActionResult> UpdateEmployee(
            int id,
            [FromBody] AdminUpdateEmployeeModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            string fullName = model.FullName.Trim();
            string email = model.Email.Trim();

            if (!IsValidEmail(email))
                return BadRequest(new { message = "Enter a valid email address." });

            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();

            if (!await DepartmentExists(connection, model.DepartmentId))
                return BadRequest(new { message = "Selected department does not exist or is inactive." });

            const string sql = @"
                UPDATE Users
                SET
                    full_name = @Name,
                    email = @Email,
                    department_id = @DepartmentId,
                    is_active = COALESCE(@IsActive, is_active)
                WHERE user_id = @Id
                  AND role = 'Employee'";

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Name", fullName);
            command.Parameters.AddWithValue("@Email", email);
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
                    // Distinguish a missing employee from an unchanged update.
                    if (!await EmployeeExists(connection, id))
                        return NotFound(new { message = "Employee not found." });
                }

                return Ok(new { message = "Employee updated successfully." });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new { message = "Email address already exists." });
            }
        }

        // DELETE: api/AdminEmployees/5
        // Soft delete: employee records and historical logs are retained.
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeleteEmployee(int id)
        {
            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync();

            const string sql = @"
                UPDATE Users
                SET is_active = FALSE
                WHERE user_id = @Id
                  AND role = 'Employee'
                  AND is_active = TRUE";

            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@Id", id);

            int rows = await command.ExecuteNonQueryAsync();

            if (rows == 0)
                return NotFound(new { message = "Active employee not found." });

            return Ok(new { message = "Employee deactivated successfully." });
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
            MySqlConnection connection, int? departmentId)
        {
            if (!departmentId.HasValue)
                return true;

            const string sql = @"
                SELECT COUNT(*)
                FROM Departments
                WHERE department_id = @Id
                  AND is_active = TRUE";

            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@Id", departmentId.Value);

            return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
        }

        private static async Task<bool> EmployeeExists(
            MySqlConnection connection, int id)
        {
            const string sql = @"
                SELECT COUNT(*)
                FROM Users
                WHERE user_id = @Id AND role = 'Employee'";

            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@Id", id);

            return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
        }
    }

    public class AdminAddEmployeeModel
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

        public int? DepartmentId { get; set; }
    }

    public class AdminUpdateEmployeeModel
    {
        [Required]
        [StringLength(100)]
        public string FullName { get; set; } = "";

        [Required]
        [EmailAddress]
        [StringLength(100)]
        public string Email { get; set; } = "";

        public int? DepartmentId { get; set; }

        // Nullable preserves the existing admin edit form.
        public bool? IsActive { get; set; }
    }
}
