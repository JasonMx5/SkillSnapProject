using Microsoft.AspNetCore.Mvc;
using SkillSnap.Api.Models;

namespace SkillSnap.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class SeedController(SkillSnapContext context, IWebHostEnvironment environment) : ControllerBase
{
    [HttpPost]
    public IActionResult Seed()
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        if (context.PortfolioUsers.Any())
        {
            return BadRequest("Sample data already exists.");
        }

        var user = new PortfolioUser
        {
            Name = "Jordan Developer",
            Bio = "Full-stack developer passionate about learning new tech.",
            ProfileImageUrl = "https://example.com/images/jordan.png",
            Projects = new List<Project>
            {
                new() { Title = "Task Tracker", Description = "Manage tasks effectively", ImageUrl = "https://example.com/images/task.png" },
                new() { Title = "Weather App", Description = "Forecast weather using APIs", ImageUrl = "https://example.com/images/weather.png" }
            },
            Skills = new List<Skill>
            {
                new() { Name = "C#", Level = "Advanced" },
                new() { Name = "Blazor", Level = "Intermediate" }
            }
        };

        context.PortfolioUsers.Add(user);
        context.SaveChanges();
        return Ok("Sample data inserted.");
    }
}
