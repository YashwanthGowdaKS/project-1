using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Employee")]
public class EmployeeController : ControllerBase
{
    [HttpGet("my-profile")]
    public IActionResult GetMyProfile()
    {
        return Ok("Employee profile");
    }

    [HttpGet("my-attendance")]
    public IActionResult GetMyAttendance()
    {
        return Ok("My attendance");
    }
}