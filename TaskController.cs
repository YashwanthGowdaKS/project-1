
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TaskController : ControllerBase
    {
        // Admin: Create a task
        [Authorize(Roles = "Admin")]
        [HttpPost("create")]
        public IActionResult CreateTask()
        {
            return Ok("Task created successfully");
        }

        // Admin: Delete a task
        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        public IActionResult DeleteTask(int id)
        {
            return Ok($"Task {id} deleted successfully");
        }

        // Employee: View assigned tasks
        [Authorize(Roles = "Employee")]
        [HttpGet("my-tasks")]
        public IActionResult GetMyTasks()
        {
            return Ok("My assigned tasks");
        }
    }
}
