using System.ComponentModel.DataAnnotations;

namespace SkillSnap.Shared.Models;

public sealed class ProjectManagementRequest
{
    [Required]
    [StringLength(100)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(1000)]
    public string Description { get; set; } = string.Empty;

    [Required]
    public string ImageUrl { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string ProjectOwnerName { get; set; } = string.Empty;

    [EmailAddress]
    [StringLength(256)]
    public string? OwnerEmail { get; set; }

    public bool ClearOwner { get; set; }
}
