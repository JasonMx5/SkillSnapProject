namespace SkillSnap.Shared.Models;

public sealed record ProjectDetailsResponse(
    int Id,
    string Title,
    string Description,
    string ImageUrl,
    string ProjectOwnerName,
    string? ProjectOwnerEmail,
    bool CanManageEnrollments);
