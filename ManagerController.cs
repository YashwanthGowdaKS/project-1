
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Net.Mail;
using System.Security.Claims;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Manager1,Manager2")]
    public class ManagerController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ManagerController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Database connection string is missing.");

        private int GetManagerId()
        {
            string? id = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(id, out int managerId))
                throw new UnauthorizedAccessException(
                    "Invalid manager identity.");

            return managerId;
        }

        // GET: api/Manager/departments
        [HttpGet("departments")]
        public async Task<IActionResult> GetDepartments()
        {
            var departments = new List<object>();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            const string sql = @"
                SELECT department_id, department_name
                FROM departments
                WHERE is_active = TRUE
                ORDER BY department_name";

            await using var command =
                new MySqlCommand(sql, connection);

            await using var reader =
                await command.ExecuteReaderAsync();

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

        // GET: api/Manager/employees
        // Includes active and inactive employees assigned to this manager.
        [HttpGet("employees")]
        public async Task<IActionResult> GetEmployees()
        {
            int managerId = GetManagerId();
            var employees = new List<object>();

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
                    u.manager_id,
                    u.is_active,
                    u.created_at
                FROM users u
                LEFT JOIN departments d
                    ON u.department_id = d.department_id
                WHERE u.manager_id = @ManagerId
                  AND u.role = 'Employee'
                ORDER BY u.full_name";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@ManagerId", managerId);

            await using var reader =
                await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                employees.Add(new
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
                        ? "Not assigned"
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

        // POST: api/Manager/employees
        [HttpPost("employees")]
        public async Task<IActionResult> AddEmployee(
            [FromBody] ManagerAddEmployeeModel model)
        {
            if (model == null ||
                string.IsNullOrWhiteSpace(model.FullName) ||
                string.IsNullOrWhiteSpace(model.Email) ||
                string.IsNullOrWhiteSpace(model.Password))
            {
                return BadRequest(new
                {
                    message = "Name, email and password are required."
                });
            }

            string fullName = model.FullName.Trim();
            string email = model.Email.Trim();

            if (fullName.Length > 100 ||
                email.Length > 100 ||
                model.Password.Length < 8)
            {
                return BadRequest(new
                {
                    message = "Name and email must not exceed 100 characters. Password must contain at least 8 characters."
                });
            }

            if (!IsValidEmail(email))
            {
                return BadRequest(new
                {
                    message = "Enter a valid email address."
                });
            }

            int managerId = GetManagerId();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            if (!await DepartmentExists(connection, model.DepartmentId))
            {
                return BadRequest(new
                {
                    message = "Selected department does not exist or is inactive."
                });
            }

            string passwordHash =
                BCrypt.Net.BCrypt.HashPassword(model.Password);

            const string sql = @"
                INSERT INTO users
                (
                    full_name,
                    email,
                    password_hash,
                    role,
                    department_id,
                    manager_id,
                    is_active
                )
                VALUES
                (
                    @FullName,
                    @Email,
                    @PasswordHash,
                    'Employee',
                    @DepartmentId,
                    @ManagerId,
                    TRUE
                )";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@FullName", fullName);
            command.Parameters.AddWithValue("@Email", email);
            command.Parameters.AddWithValue("@PasswordHash", passwordHash);
            command.Parameters.AddWithValue(
                "@DepartmentId",
                (object?)model.DepartmentId ?? DBNull.Value);
            command.Parameters.AddWithValue("@ManagerId", managerId);

            try
            {
                await command.ExecuteNonQueryAsync();

                return Ok(new
                {
                    message = "Employee added successfully.",
                    employeeId = command.LastInsertedId
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new
                {
                    message = "This email address is already registered."
                });
            }
        }

        // GET: api/Manager/employees/5
        [HttpGet("employees/{id:int}")]
        public async Task<IActionResult> GetEmployee(int id)
        {
            int managerId = GetManagerId();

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
                    u.manager_id,
                    u.is_active,
                    u.created_at
                FROM users u
                LEFT JOIN departments d
                    ON u.department_id = d.department_id
                WHERE u.user_id = @EmployeeId
                  AND u.manager_id = @ManagerId
                  AND u.role = 'Employee'
                LIMIT 1";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@EmployeeId", id);
            command.Parameters.AddWithValue("@ManagerId", managerId);

            await using var reader =
                await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
            {
                return NotFound(new
                {
                    message = "Employee not found in your team."
                });
            }

            return Ok(new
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
                    ? "Not assigned"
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

        // PUT: api/Manager/employees/5
        // Allows editing active and inactive employees.
        [HttpPut("employees/{id:int}")]
        public async Task<IActionResult> UpdateEmployee(
            int id,
            [FromBody] ManagerUpdateEmployeeModel model)
        {
            if (model == null ||
                string.IsNullOrWhiteSpace(model.FullName) ||
                string.IsNullOrWhiteSpace(model.Email))
            {
                return BadRequest(new
                {
                    message = "Name and email are required."
                });
            }

            string fullName = model.FullName.Trim();
            string email = model.Email.Trim();

            if (fullName.Length > 100 || email.Length > 100)
            {
                return BadRequest(new
                {
                    message = "Name and email must not exceed 100 characters."
                });
            }

            if (!IsValidEmail(email))
            {
                return BadRequest(new
                {
                    message = "Enter a valid email address."
                });
            }

            int managerId = GetManagerId();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            if (!await DepartmentExists(connection, model.DepartmentId))
            {
                return BadRequest(new
                {
                    message = "Selected department does not exist or is inactive."
                });
            }

            const string sql = @"
                UPDATE users
                SET
                    full_name = @FullName,
                    email = @Email,
                    department_id = @DepartmentId,
                    is_active = COALESCE(@IsActive, is_active)
                WHERE user_id = @EmployeeId
                  AND manager_id = @ManagerId
                  AND role = 'Employee'";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@FullName", fullName);
            command.Parameters.AddWithValue("@Email", email);
            command.Parameters.AddWithValue(
                "@DepartmentId",
                (object?)model.DepartmentId ?? DBNull.Value);
            command.Parameters.AddWithValue(
                "@IsActive",
                (object?)model.IsActive ?? DBNull.Value);
            command.Parameters.AddWithValue("@EmployeeId", id);
            command.Parameters.AddWithValue("@ManagerId", managerId);

            try
            {
                int rows = await command.ExecuteNonQueryAsync();

                if (rows == 0 &&
                    !await EmployeeBelongsToManager(
                        connection, id, managerId))
                {
                    return NotFound(new
                    {
                        message = "Employee not found in your team."
                    });
                }

                return Ok(new
                {
                    message = "Employee updated successfully."
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new
                {
                    message = "This email address is already registered."
                });
            }
        }

        // DELETE: api/Manager/employees/5
        // Soft delete.
        [HttpDelete("employees/{id:int}")]
        public async Task<IActionResult> DeleteEmployee(int id)
        {
            int managerId = GetManagerId();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            const string sql = @"
                UPDATE users
                SET is_active = FALSE
                WHERE user_id = @EmployeeId
                  AND manager_id = @ManagerId
                  AND role = 'Employee'
                  AND is_active = TRUE";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@EmployeeId", id);
            command.Parameters.AddWithValue("@ManagerId", managerId);

            int rows = await command.ExecuteNonQueryAsync();

            if (rows == 0)
            {
                return NotFound(new
                {
                    message = "Active employee not found in your team."
                });
            }

            return Ok(new
            {
                message = "Employee deactivated successfully."
            });
        }

        // POST: api/Manager/approve-timesheet/5
        [HttpPost("approve-timesheet/{logId:int}")]
        public async Task<IActionResult> ApproveTimesheet(int logId)
        {
            return await UpdateTimesheetStatus(logId, "Approved");
        }

        // POST: api/Manager/reject-timesheet/5
        [HttpPost("reject-timesheet/{logId:int}")]
        public async Task<IActionResult> RejectTimesheet(int logId)
        {
            return await UpdateTimesheetStatus(logId, "Rejected");
        }

        private async Task<IActionResult> UpdateTimesheetStatus(
            int logId, string status)
        {
            int managerId = GetManagerId();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            const string sql = @"
                UPDATE time_logs tl
                INNER JOIN users u
                    ON tl.user_id = u.user_id
                SET
                    tl.status = @Status,
                    tl.approved_by = @ManagerId,
                    tl.approved_at = UTC_TIMESTAMP()
                WHERE tl.log_id = @LogId
                  AND tl.status = 'Pending'
                  AND u.manager_id = @ManagerId
                  AND u.role = 'Employee'";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Status", status);
            command.Parameters.AddWithValue("@ManagerId", managerId);
            command.Parameters.AddWithValue("@LogId", logId);

            int rows = await command.ExecuteNonQueryAsync();

            if (rows == 0)
            {
                return NotFound(new
                {
                    message = "Pending timesheet not found or not assigned to you."
                });
            }

            return Ok(new
            {
                message = $"Timesheet {status.ToLower()} successfully.",
                logId
            });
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
                FROM departments
                WHERE department_id = @DepartmentId
                  AND is_active = TRUE";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue(
                "@DepartmentId", departmentId.Value);

            return Convert.ToInt32(
                await command.ExecuteScalarAsync()) > 0;
        }

        private static async Task<bool> EmployeeBelongsToManager(
            MySqlConnection connection, int employeeId, int managerId)
        {
            const string sql = @"
                SELECT COUNT(*)
                FROM users
                WHERE user_id = @EmployeeId
                  AND manager_id = @ManagerId
                  AND role = 'Employee'";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@EmployeeId", employeeId);
            command.Parameters.AddWithValue("@ManagerId", managerId);

            return Convert.ToInt32(
                await command.ExecuteScalarAsync()) > 0;
        }
    }

    public class ManagerAddEmployeeModel
    {
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Password { get; set; } = "";
        public int? DepartmentId { get; set; }
    }

    public class ManagerUpdateEmployeeModel
    {
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public int? DepartmentId { get; set; }

        // Nullable keeps older requests compatible.
        public bool? IsActive { get; set; }
    }
}