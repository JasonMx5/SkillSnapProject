using System.ComponentModel.DataAnnotations;

namespace SkillSnap.Shared.Models;

public sealed class ProjectEnrollmentApplicationRequest
{
    [Required]
    [StringLength(2000, MinimumLength = 10)]
    public string ExperienceSummary { get; set; } = string.Empty;

    [Range(0, 100)]
    public int YearsExperience { get; set; }

    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string ContactEmail { get; set; } = string.Empty;
}
