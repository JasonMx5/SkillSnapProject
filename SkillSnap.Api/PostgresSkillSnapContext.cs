using Microsoft.EntityFrameworkCore;

namespace SkillSnap.Api;

public sealed class PostgresSkillSnapContext(DbContextOptions<PostgresSkillSnapContext> options)
    : SkillSnapContextBase<PostgresSkillSnapContext>(options);
