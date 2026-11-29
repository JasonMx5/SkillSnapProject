using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SkillSnap.Api.Models;
using SkillSnap.Api.Services;
using ProjectImageUploadResponse = SkillSnap.Shared.Models.ProjectImageUploadResponse;
using ProjectDetailsResponse = SkillSnap.Shared.Models.ProjectDetailsResponse;
using ManagedProject = SkillSnap.Shared.Models.ManagedProject;
using ProjectEnrollmentAdminSummary = SkillSnap.Shared.Models.ProjectEnrollmentAdminSummary;
using ProjectEnrollmentApplicationRequest = SkillSnap.Shared.Models.ProjectEnrollmentApplicationRequest;
using ProjectEnrollmentStatus = SkillSnap.Shared.Models.ProjectEnrollmentStatus;
using ProjectEnrollmentStatusUpdateRequest = SkillSnap.Shared.Models.ProjectEnrollmentStatusUpdateRequest;
using ProjectEnrollmentSummary = SkillSnap.Shared.Models.ProjectEnrollmentSummary;
using ProjectManagementRequest = SkillSnap.Shared.Models.ProjectManagementRequest;

namespace SkillSnap.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ProjectsController(
    SkillSnapContext context,
    IMemoryCache memoryCache,
    ProjectImageStorage imageStorage,
    UserManager<ApplicationUser> userManager,
    ILogger<ProjectsController> logger) : ControllerBase
{
    private const string ProjectsCacheKey = "Projects_All";
    private const long MaxProjectImageBytes = 5 * 1024 * 1024;

    [HttpGet]
    public async Task<ActionResult<List<ProjectResponse>>> GetProjects()
    {
        var stopwatch = Stopwatch.StartNew();
        var cacheHit = memoryCache.TryGetValue(ProjectsCacheKey, out List<ProjectResponse>? projects);

        try
        {
            if (!cacheHit)
            {
                projects = await memoryCache.GetOrCreateAsync(ProjectsCacheKey, async entry =>
                {
                    entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
                    var projectEntities = await context.Projects.AsNoTracking().ToListAsync();

                    return projectEntities.Select(project => new ProjectResponse(
                        project.Id,
                        project.Title,
                        project.Description,
                        project.ImageUrl,
                        project.ProjectOwnerName))
                        .ToList();
                });
            }

            return projects ?? throw new InvalidOperationException("The projects cache returned no result.");
        }
        finally
        {
            stopwatch.Stop();
            logger.LogInformation(
                "Projects GET cache {CacheResult}; completed in {ElapsedMilliseconds:F2} ms",
                cacheHit ? "hit" : "miss",
                stopwatch.Elapsed.TotalMilliseconds);
        }
    }

    [HttpGet("manage")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<List<ManagedProject>>> GetProjectsForManagement()
    {
        return await context.Projects
            .AsNoTracking()
            .Include(project => project.OwnerUser)
            .OrderBy(project => project.Title)
            .Select(project => new ManagedProject(
                project.Id,
                project.Title,
                project.Description,
                project.ImageUrl,
                project.ProjectOwnerName,
                project.OwnerUser == null
                    ? null
                    : project.OwnerUser.Email))
            .ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProjectDetailsResponse>> GetProjectDetails(int id)
    {
        var project = await context.Projects
            .AsNoTracking()
            .Include(project => project.OwnerUser)
            .FirstOrDefaultAsync(project => project.Id == id);

        if (project is null)
        {
            return NotFound();
        }

        return new ProjectDetailsResponse(
            project.Id,
            project.Title,
            project.Description,
            project.ImageUrl,
            project.ProjectOwnerName,
            project.OwnerUser?.Email,
            CanManageProjectEnrollments(project));
    }

    [HttpGet("enrollments")]
    [Authorize]
    public async Task<ActionResult<List<ProjectEnrollmentSummary>>> GetMyEnrollments()
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        return await context.ProjectEnrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.UserId == userId)
            .Select(enrollment => new ProjectEnrollmentSummary(
                enrollment.ProjectId,
                enrollment.Status,
                enrollment.EnrolledAtUtc))
            .ToListAsync();
    }

    [HttpGet("{projectId:int}/enrollments")]
    [Authorize]
    public async Task<ActionResult<List<ProjectEnrollmentAdminSummary>>> GetProjectEnrollments(int projectId)
    {
        var project = await context.Projects.FirstOrDefaultAsync(project => project.Id == projectId);
        if (project is null)
        {
            return NotFound();
        }

        if (!CanManageProjectEnrollments(project))
        {
            return Forbid();
        }

        return await context.ProjectEnrollments
            .AsNoTracking()
            .Where(enrollment => enrollment.ProjectId == projectId)
            .OrderBy(enrollment => enrollment.EnrolledAtUtc)
            .Select(enrollment => new ProjectEnrollmentAdminSummary(
                enrollment.UserId,
                enrollment.User == null
                    ? "Unknown user"
                    : enrollment.User.Email ?? enrollment.User.UserName ?? "Unknown user",
                enrollment.Status,
                enrollment.EnrolledAtUtc,
                enrollment.ContactEmail,
                enrollment.ExperienceSummary,
                enrollment.YearsExperience))
            .ToListAsync();
    }

    [HttpPut("{projectId:int}/enrollments/{userId}/status")]
    [Authorize]
    public async Task<IActionResult> UpdateProjectEnrollmentStatus(
        int projectId,
        string userId,
        [FromBody] ProjectEnrollmentStatusUpdateRequest request)
    {
        if (!Enum.IsDefined(typeof(ProjectEnrollmentStatus), request.Status))
        {
            return BadRequest(new { message = "Choose a valid enrollment status." });
        }

        var enrollment = await context.ProjectEnrollments
            .Include(enrollment => enrollment.Project)
            .FirstOrDefaultAsync(enrollment =>
                enrollment.ProjectId == projectId && enrollment.UserId == userId);
        if (enrollment is null)
        {
            return NotFound();
        }

        if (enrollment.Project is null || !CanManageProjectEnrollments(enrollment.Project))
        {
            return Forbid();
        }

        if (enrollment.Status == request.Status)
        {
            return NoContent();
        }

        var canTransition =
            enrollment.Status == ProjectEnrollmentStatus.Pending &&
            request.Status == ProjectEnrollmentStatus.Active ||
            enrollment.Status == ProjectEnrollmentStatus.Active &&
            request.Status == ProjectEnrollmentStatus.Completed;
        if (!canTransition)
        {
            return Conflict(new { message = "Enrollment status can only move from Pending to Active or Active to Completed." });
        }

        var wasApproved = enrollment.Status == ProjectEnrollmentStatus.Pending &&
            request.Status == ProjectEnrollmentStatus.Active;
        enrollment.Status = request.Status;

        if (wasApproved)
        {
            context.UserNotifications.Add(new UserNotification
            {
                UserId = enrollment.UserId,
                ProjectId = enrollment.ProjectId,
                Message = $"Your enrollment for \"{enrollment.Project?.Title ?? "this project"}\" was approved.",
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        await context.SaveChangesAsync();

        return NoContent();
    }

    [HttpPost("{id:int}/enroll")]
    [Authorize]
    public async Task<IActionResult> EnrollInProject(
        int id,
        [FromBody] ProjectEnrollmentApplicationRequest request)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        if (!await context.Projects.AnyAsync(project => project.Id == id))
        {
            return NotFound();
        }

        if (await context.ProjectEnrollments.AnyAsync(
                enrollment => enrollment.UserId == userId && enrollment.ProjectId == id))
        {
            return Conflict(new { message = "You are already enrolled in this project." });
        }

        context.ProjectEnrollments.Add(new ProjectEnrollment
        {
            UserId = userId,
            ProjectId = id,
            EnrolledAtUtc = DateTime.UtcNow,
            Status = ProjectEnrollmentStatus.Pending,
            ExperienceSummary = request.ExperienceSummary.Trim(),
            YearsExperience = request.YearsExperience,
            ContactEmail = request.ContactEmail.Trim()
        });

        try
        {
            await context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            if (await context.ProjectEnrollments.AnyAsync(
                    enrollment => enrollment.UserId == userId && enrollment.ProjectId == id))
            {
                return Conflict(new { message = "You are already enrolled in this project." });
            }

            throw;
        }

        return NoContent();
    }

    [HttpDelete("{id:int}/enroll")]
    [Authorize]
    public async Task<IActionResult> UnenrollFromProject(int id)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        var enrollment = await context.ProjectEnrollments
            .FirstOrDefaultAsync(enrollment => enrollment.UserId == userId && enrollment.ProjectId == id);
        if (enrollment is not null)
        {
            context.ProjectEnrollments.Remove(enrollment);
            await context.SaveChangesAsync();
        }

        return NoContent();
    }

    [HttpPost("images")]
    [Authorize(Roles = "Admin")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxProjectImageBytes + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxProjectImageBytes + 65536)]
    public async Task<ActionResult<ProjectImageUploadResponse>> UploadProjectImage([FromForm] IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { message = "Choose an image to upload." });
        }

        if (file.Length > MaxProjectImageBytes)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { message = "Images must be 5 MB or smaller." });
        }

        if (file.Length < 12)
        {
            return BadRequest(new { message = "The selected file is not a supported image." });
        }

        await using var imageStream = file.OpenReadStream();
        var header = new byte[12];
        await imageStream.ReadExactlyAsync(header, HttpContext.RequestAborted);
        var extension = GetProjectImageExtension(header);
        if (extension is null)
        {
            return BadRequest(new { message = "Upload a PNG, JPEG, or WebP image." });
        }

        var fileName = $"{Guid.NewGuid():N}{extension}";
        imageStream.Position = 0;
        await imageStorage.SaveAsync(
            fileName,
            imageStream,
            GetProjectImageContentType(extension),
            HttpContext.RequestAborted);

        return Ok(new ProjectImageUploadResponse($"/uploads/{fileName}"));
    }

    [HttpGet("/uploads/{fileName}")]
    public async Task<IActionResult> GetProjectImage(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "N", out _) ||
            !TryGetProjectImageContentType(extension, out var contentType))
        {
            return NotFound();
        }

        var image = await imageStorage.OpenReadAsync(fileName, HttpContext.RequestAborted);
        return image is null ? NotFound() : File(image, contentType);
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ProjectResponse>> CreateProject(ProjectManagementRequest request)
    {
        var project = new Project
        {
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            ImageUrl = request.ImageUrl.Trim(),
            ProjectOwnerName = request.ProjectOwnerName.Trim()
        };
        var ownerError = await UpdateProjectOwnerAsync(project, request);
        if (ownerError is not null)
        {
            return BadRequest(new { message = ownerError });
        }

        context.Projects.Add(project);
        await context.SaveChangesAsync();
        memoryCache.Remove(ProjectsCacheKey);

        return CreatedAtAction(
            nameof(GetProjectDetails),
            new { id = project.Id },
            new ProjectResponse(
                project.Id,
                project.Title,
                project.Description,
                project.ImageUrl,
                project.ProjectOwnerName));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateProject(int id, ProjectManagementRequest request)
    {
        var existingProject = await context.Projects.FindAsync(id);
        if (existingProject is null)
        {
            return NotFound();
        }

        var ownerError = await UpdateProjectOwnerAsync(existingProject, request);
        if (ownerError is not null)
        {
            return BadRequest(new { message = ownerError });
        }

        existingProject.Title = request.Title.Trim();
        existingProject.Description = request.Description.Trim();
        existingProject.ImageUrl = request.ImageUrl.Trim();
        existingProject.ProjectOwnerName = request.ProjectOwnerName.Trim();

        await context.SaveChangesAsync();
        memoryCache.Remove(ProjectsCacheKey);

        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteProject(int id)
    {
        var project = await context.Projects.FindAsync(id);
        if (project is null)
        {
            return NotFound();
        }

        context.Projects.Remove(project);
        await context.SaveChangesAsync();
        memoryCache.Remove(ProjectsCacheKey);

        return NoContent();
    }

    private static string? GetProjectImageExtension(byte[] header)
    {
        if (header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
            header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
        {
            return ".png";
        }

        if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return ".jpg";
        }

        if (header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
            header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50)
        {
            return ".webp";
        }

        return null;
    }

    private static string GetProjectImageContentType(string extension) => extension switch
    {
        ".png" => "image/png",
        ".jpg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => throw new ArgumentOutOfRangeException(nameof(extension), extension, "Unsupported image extension.")
    };

    private static bool TryGetProjectImageContentType(string extension, out string contentType)
    {
        contentType = extension.ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" => "image/jpeg",
            ".webp" => "image/webp",
            _ => string.Empty
        };
        return contentType.Length > 0;
    }

    private async Task<string?> UpdateProjectOwnerAsync(
        Project project,
        ProjectManagementRequest request)
    {
        if (request.ClearOwner && !string.IsNullOrWhiteSpace(request.OwnerEmail))
        {
            return "Choose an owner email or clear the owner, not both.";
        }

        if (request.ClearOwner)
        {
            project.OwnerUserId = null;
            return null;
        }

        if (string.IsNullOrWhiteSpace(request.OwnerEmail))
        {
            return null;
        }

        var owner = await userManager.FindByEmailAsync(request.OwnerEmail.Trim());
        if (owner is null)
        {
            return "No SkillSnap account matches the project owner email. Register that email first, or leave the optional field blank.";
        }

        project.OwnerUserId = owner.Id;
        return null;
    }

    private bool CanManageProjectEnrollments(Project project)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return User.IsInRole("Admin") ||
            (!string.IsNullOrWhiteSpace(userId) && project.OwnerUserId == userId);
    }
}
