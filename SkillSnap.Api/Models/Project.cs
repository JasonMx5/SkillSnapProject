using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SkillSnap.Api.Models;

public class Project
{
    [Key]
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string ImageUrl { get; set; } = string.Empty;

    public string ProjectOwnerName { get; set; } = string.Empty;

    public int? PortfolioUserId { get; set; }

    [ForeignKey(nameof(PortfolioUserId))]
    public PortfolioUser? PortfolioUser { get; set; }

    public string? OwnerUserId { get; set; }

    public ApplicationUser? OwnerUser { get; set; }
}
