
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ReportController : ControllerBase
    {
        [Authorize(Roles = "Admin")]
        [HttpGet("all")]
        public IActionResult GetAllReports()
        {
            return Ok("All employee reports");
        }

        [Authorize(Roles = "Manager1,Manager2")]
        [HttpGet("team")]
        public IActionResult GetTeamReports()
        {
            return Ok("Team reports");
        }

        [Authorize(Roles = "Employee")]
        [HttpGet("my-report")]
        public IActionResult GetMyReport()
        {
            return Ok("My working hours report");
        }
    }
}
