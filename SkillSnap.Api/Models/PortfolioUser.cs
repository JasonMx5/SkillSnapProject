using System.ComponentModel.DataAnnotations;

namespace SkillSnap.Api.Models;

public class PortfolioUser
{
    [Key]
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Bio { get; set; } = string.Empty;

    public string ProfileImageUrl { get; set; } = string.Empty;

    public string? OwnerUserId { get; set; }

    public ApplicationUser? OwnerUser { get; set; }

    public List<Project> Projects { get; set; } = [];

    public List<Skill> Skills { get; set; } = [];
}
