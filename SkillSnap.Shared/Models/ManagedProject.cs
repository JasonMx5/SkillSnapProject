namespace SkillSnap.Shared.Models;

public sealed record ManagedProject(
    int Id,
    string Title,
    string Description,
    string ImageUrl,
    string ProjectOwnerName,
    string? OwnerEmail);
