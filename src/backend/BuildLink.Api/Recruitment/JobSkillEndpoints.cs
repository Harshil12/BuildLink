using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Recruitment;

public static class JobSkillEndpoints
{
    public static void MapJobSkillEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/jobs/{id:guid}/skills", async (Guid id, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var visible = await (from job in db.JobListings join company in db.Companies on job.CompanyId equals company.Id
                where job.Id == id && job.IsPublished && !job.IsSuppressed && company.IsPublished && !company.IsSuppressed select job.Id).AnyAsync(ct);
            if (!visible) return Results.NotFound();
            return Results.Ok(await (from link in db.JobSkills.AsNoTracking() join skill in db.Skills.AsNoTracking() on link.SkillId equals skill.Id
                where link.JobId == id && skill.IsActive orderby skill.Name select new JobSkillResponse(skill.Id, skill.Name)).ToListAsync(ct));
        }).AllowAnonymous();
        app.MapGet("/api/v1/companies/{companyId:guid}/jobs/{id:guid}/skills", async (Guid companyId, Guid id, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            var job = await db.JobListings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.CompanyId == companyId, ct);
            if (job is null) return Results.NotFound();
            var skills = await db.JobSkills.AsNoTracking().Where(x => x.JobId == id).Select(x => x.SkillId).ToListAsync(ct);
            return Results.Ok(new JobSkillSelection(job.Version, skills));
        }).RequireAuthorization();
        app.MapPut("/api/v1/companies/{companyId:guid}/jobs/{id:guid}/skills", async (Guid companyId, Guid id, JobSkillUpdate input,
            ClaimsPrincipal principal, HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            if (input.Skills is null || input.Skills.Length > 100 || input.Skills.Distinct().Count() != input.Skills.Length) return Results.BadRequest();
            var job = await db.JobListings.SingleOrDefaultAsync(x => x.Id == id && x.CompanyId == companyId, ct);
            if (job is null) return Results.NotFound();
            if (job.Version != input.Version) return Results.Conflict();
            if (await db.Skills.CountAsync(x => input.Skills.Contains(x.Id) && x.IsActive, ct) != input.Skills.Length) return Results.BadRequest();
            var existing = await db.JobSkills.Where(x => x.JobId == id).ToListAsync(ct);
            db.JobSkills.RemoveRange(existing.Where(x => !input.Skills.Contains(x.SkillId)));
            db.JobSkills.AddRange(input.Skills.Except(existing.Select(x => x.SkillId)).Select(skillId => new JobSkill { JobId = id, SkillId = skillId }));
            job.Version = Guid.NewGuid();
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.Ok(new JobSkillSelection(job.Version, input.Skills.ToList()));
        }).RequireAuthorization();
    }
    private static Task<bool> CanManage(BuildLinkDbContext db, Guid companyId, ClaimsPrincipal principal, CancellationToken ct)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return db.CompanyMembers.AnyAsync(x => x.CompanyId == companyId && x.UserId == userId && (x.Role == "Owner" || x.Role == "Administrator" || x.Role == "Recruiter"), ct);
    }
}
public sealed record JobSkillResponse(Guid Id, string Name);
public sealed record JobSkillSelection(Guid Version, List<Guid> Skills);
public sealed record JobSkillUpdate(Guid Version, Guid[] Skills);
