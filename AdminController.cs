
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using BCrypt.Net;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin")]
    public class AdminController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public AdminController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private MySqlConnection GetConnection()
        {
            return new MySqlConnection(
                _configuration.GetConnectionString("DefaultConnection"));
        }

        // 1. GET ALL EMPLOYEES
        [HttpGet("employees")]
        public async Task<IActionResult> GetEmployees()
        {
            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT user_id, full_name, email,
                       department_id, manager_id, is_active
                FROM Users
                WHERE role = 'Employee'
                ORDER BY user_id";

            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();

            var employees = new List<object>();

            while (await reader.ReadAsync())
            {
                employees.Add(new
                {
                    userId = reader.GetInt32("user_id"),
                    fullName = reader.GetString("full_name"),
                    email = reader.GetString("email"),
                    departmentId = reader.IsDBNull(reader.GetOrdinal("department_id"))
                        ? (int?)null
                        : reader.GetInt32("department_id"),
                    managerId = reader.IsDBNull(reader.GetOrdinal("manager_id"))
                        ? (int?)null
                        : reader.GetInt32("manager_id"),
                    isActive = reader.GetBoolean("is_active")
                });
            }

            return Ok(employees);
        }

        // 2. ADD EMPLOYEE
        [HttpPost("employees")]
        public async Task<IActionResult> AddEmployee(
            [FromBody] EmployeeRequest model)
        {
            if (string.IsNullOrWhiteSpace(model.FullName) ||
                string.IsNullOrWhiteSpace(model.Email) ||
                string.IsNullOrWhiteSpace(model.Password))
            {
                return BadRequest(new
                {
                    message = "Name, email and password are required."
                });
            }

            string passwordHash =
                BCrypt.Net.BCrypt.HashPassword(model.Password);

            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                INSERT INTO Users
                    (full_name, email, password_hash, role,
                     department_id, manager_id, is_active)
                VALUES
                    (@Name, @Email, @Password, 'Employee',
                     @DepartmentId, @ManagerId, TRUE)";

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Name", model.FullName.Trim());
            command.Parameters.AddWithValue("@Email", model.Email.Trim());
            command.Parameters.AddWithValue("@Password", passwordHash);

            command.Parameters.AddWithValue(
                "@DepartmentId",
                model.DepartmentId.HasValue
                    ? model.DepartmentId.Value
                    : DBNull.Value);

            command.Parameters.AddWithValue(
                "@ManagerId",
                model.ManagerId.HasValue
                    ? model.ManagerId.Value
                    : DBNull.Value);

            try
            {
                await command.ExecuteNonQueryAsync();

                return Ok(new
                {
                    message = "Employee added successfully."
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new
                {
                    message = "This email already exists."
                });
            }
        }

        // 3. UPDATE EMPLOYEE
        [HttpPut("employees/{id}")]
        public async Task<IActionResult> UpdateEmployee(
            int id,
            [FromBody] EmployeeUpdateRequest model)
        {
            if (string.IsNullOrWhiteSpace(model.FullName) ||
                string.IsNullOrWhiteSpace(model.Email))
            {
                return BadRequest(new
                {
                    message = "Name and email are required."
                });
            }

            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                UPDATE Users
                SET full_name = @Name,
                    email = @Email,
                    department_id = @DepartmentId,
                    manager_id = @ManagerId
                WHERE user_id = @Id
                  AND role = 'Employee'";

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Name", model.FullName.Trim());
            command.Parameters.AddWithValue("@Email", model.Email.Trim());

            command.Parameters.AddWithValue(
                "@DepartmentId",
                model.DepartmentId.HasValue
                    ? model.DepartmentId.Value
                    : DBNull.Value);

            command.Parameters.AddWithValue(
                "@ManagerId",
                model.ManagerId.HasValue
                    ? model.ManagerId.Value
                    : DBNull.Value);

            command.Parameters.AddWithValue("@Id", id);

            try
            {
                int rows = await command.ExecuteNonQueryAsync();

                if (rows == 0)
                {
                    return NotFound(new
                    {
                        message = "Employee not found."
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
                    message = "This email already exists."
                });
            }
        }

        // 4. DEACTIVATE EMPLOYEE
        [HttpDelete("employees/{id}")]
        public async Task<IActionResult> DeleteEmployee(int id)
        {
            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                UPDATE Users
                SET is_active = FALSE
                WHERE user_id = @Id
                  AND role = 'Employee'";

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Id", id);

            int rows = await command.ExecuteNonQueryAsync();

            if (rows == 0)
            {
                return NotFound(new
                {
                    message = "Employee not found."
                });
            }

            return Ok(new
            {
                message = "Employee deactivated successfully."
            });
        }

        // 5. ORGANIZATION OVERVIEW
        [HttpGet("overview")]
        public async Task<IActionResult> GetOverview()
        {
            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    (SELECT COUNT(*)
                     FROM Users
                     WHERE role = 'Employee') AS totalEmployees,

                    (SELECT COUNT(*)
                     FROM Users
                     WHERE role = 'Employee'
                       AND is_active = TRUE) AS activeEmployees,

                    (SELECT COUNT(*)
                     FROM Users
                     WHERE role IN ('Manager1', 'Manager2')) AS totalManagers,

                    (SELECT COUNT(*)
                     FROM Departments) AS totalDepartments,

                    (SELECT COUNT(*)
                     FROM Tasks) AS totalTasks,

                    (SELECT COALESCE(SUM(HoursWorked), 0)
                     FROM TimeLogs
                     WHERE DATE(LogDate) = CURDATE()) AS todayHours,

                    (SELECT COALESCE(SUM(HoursWorked), 0)
                     FROM TimeLogs
                     WHERE YEAR(LogDate) = YEAR(CURDATE())
                       AND MONTH(LogDate) = MONTH(CURDATE())) AS monthlyHours;
            ";

            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                return Ok(new
                {
                    totalEmployees = reader.GetInt32("totalEmployees"),
                    activeEmployees = reader.GetInt32("activeEmployees"),
                    totalManagers = reader.GetInt32("totalManagers"),
                    totalDepartments = reader.GetInt32("totalDepartments"),
                    totalTasks = reader.GetInt32("totalTasks"),
                    todayHours = reader.GetDecimal("todayHours"),
                    monthlyHours = reader.GetDecimal("monthlyHours")
                });
            }

            return StatusCode(500, new
            {
                message = "Unable to load organization overview."
            });
        }
    }

    public class EmployeeRequest
    {
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Password { get; set; } = "";
        public int? DepartmentId { get; set; }
        public int? ManagerId { get; set; }
    }

    public class EmployeeUpdateRequest
    {
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public int? DepartmentId { get; set; }
        public int? ManagerId { get; set; }
    }
}
