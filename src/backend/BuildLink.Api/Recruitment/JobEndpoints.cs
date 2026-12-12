using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using BuildLink.Api.Discovery;

namespace BuildLink.Api.Recruitment;

public static class JobEndpoints
{
    private static readonly string[] EmploymentTypes = ["Full-time", "Part-time", "Internship", "Contract", "Freelance"];
    public static void MapJobEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/companies/{companyId:guid}/jobs", async (Guid companyId, JobInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            if (!Valid(input)) return Results.ValidationProblem(Invalid());
            if (input.CategoryId.HasValue && !await db.ProfessionalCategories.AnyAsync(x => x.Id == input.CategoryId && x.IsActive, ct)) return Results.BadRequest();
            var jobId = Guid.NewGuid();
            var job = new JobListing { Id = jobId, CompanyId = companyId, Title = input.Title.Trim(), Slug = Slug.Create(input.Title, jobId),
                Description = input.Description.Trim(), City = input.City.Trim(), EmploymentType = input.EmploymentType,
                WorkArrangement = input.WorkArrangement ?? "On-site", CategoryId = input.CategoryId, MinExperience = input.MinExperience,
                MaxExperience = input.MaxExperience, SalaryMin = input.SalaryMin, SalaryMax = input.SalaryMax,
                SalaryVisible = input.SalaryVisible, ApplicationDeadline = input.ApplicationDeadline,
                RequiredQualifications = input.RequiredQualifications?.Trim(), RequiredSkills = input.RequiredSkills?.Trim(), ApplicationInstructions = input.ApplicationInstructions?.Trim(), Openings = input.Openings, CountryCode = input.CountryCode?.Trim().ToUpperInvariant(),
                IsPublished = false, CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
            db.JobListings.Add(job);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/jobs/{job.Id}", ToResponse(job));
        }).RequireAuthorization().Produces<JobResponse>(StatusCodes.Status201Created);

        app.MapPut("/api/v1/companies/{companyId:guid}/jobs/{id:guid}", async (Guid companyId, Guid id, JobUpdate input,
            ClaimsPrincipal principal, HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            var job = await db.JobListings.SingleOrDefaultAsync(x => x.Id == id && x.CompanyId == companyId, ct);
            if (job is null) return Results.NotFound();
            if (!Valid(new JobInput(input.Title, input.Description, input.City, input.EmploymentType, input.WorkArrangement, input.CategoryId,
                input.MinExperience, input.MaxExperience, input.SalaryMin, input.SalaryMax, input.SalaryVisible, input.ApplicationDeadline, input.RequiredQualifications, input.RequiredSkills, input.ApplicationInstructions, input.Openings, input.CountryCode))) return Results.ValidationProblem(Invalid());
            if (input.CategoryId.HasValue && !await db.ProfessionalCategories.AnyAsync(x => x.Id == input.CategoryId && x.IsActive, ct)) return Results.BadRequest();
            if (job.Version != input.Version || (job.IsSuppressed && input.IsPublished)) return Results.Conflict();
            job.Title = input.Title.Trim(); job.Description = input.Description.Trim(); job.City = input.City.Trim();
            job.EmploymentType = input.EmploymentType;
            if (!job.IsPublished && input.IsPublished && job.PublishedAtUtc is null && !job.HasUnknownPublicationHistory &&
                await db.Companies.AnyAsync(x => x.Id == companyId && x.IsPublished && !x.IsSuppressed, ct)) job.PublishedAtUtc = DateTime.UtcNow;
            job.IsPublished = input.IsPublished; job.Version = Guid.NewGuid();
            job.WorkArrangement = input.WorkArrangement ?? "On-site"; job.CategoryId = input.CategoryId;
            job.MinExperience = input.MinExperience; job.MaxExperience = input.MaxExperience;
            job.SalaryMin = input.SalaryMin; job.SalaryMax = input.SalaryMax; job.SalaryVisible = input.SalaryVisible;
            job.ApplicationDeadline = input.ApplicationDeadline;
            job.RequiredQualifications = input.RequiredQualifications?.Trim(); job.RequiredSkills = input.RequiredSkills?.Trim(); job.ApplicationInstructions = input.ApplicationInstructions?.Trim(); job.Openings = input.Openings;
            job.CountryCode = input.CountryCode?.Trim().ToUpperInvariant();
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(ToResponse(job));
        }).RequireAuthorization().Produces<JobResponse>();

        app.MapGet("/api/v1/companies/{companyId:guid}/jobs", async (Guid companyId, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            var jobs = await db.JobListings.AsNoTracking().Where(x => x.CompanyId == companyId)
                .OrderByDescending(x => x.CreatedAtUtc).Select(x => new JobResponse(x.Id, x.CompanyId, x.Title, x.Description, x.City, x.EmploymentType, x.IsPublished, x.Version, x.CreatedAtUtc, x.WorkArrangement, x.CategoryId, x.MinExperience, x.MaxExperience, x.SalaryMin, x.SalaryMax, x.SalaryVisible, x.ApplicationDeadline, x.Slug, x.RequiredQualifications, x.RequiredSkills, x.ApplicationInstructions, x.Openings, x.CountryCode, x.PublishedAtUtc)).ToListAsync(ct);
            return Results.Ok(jobs);
        }).RequireAuthorization().Produces<List<JobResponse>>();

        app.MapGet("/api/v1/jobs/{key}", async (string key, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (key.Length > 100) return Results.NotFound();
            var id = Guid.TryParse(key, out var parsed) ? parsed : Guid.Empty;
            var job = await (from listing in db.JobListings.AsNoTracking()
                             join company in db.Companies.AsNoTracking() on listing.CompanyId equals company.Id
                             where (listing.Id == id || listing.Slug == key) && listing.IsPublished && !listing.IsSuppressed && company.IsPublished && !company.IsSuppressed
                             select new PublicJobResponse(listing.Id, listing.CompanyId, company.Name, listing.Title,
                                 listing.Description, listing.City, listing.EmploymentType, listing.CreatedAtUtc, listing.WorkArrangement, listing.CategoryId,
                                 listing.MinExperience, listing.MaxExperience, listing.SalaryVisible ? listing.SalaryMin : null, listing.SalaryVisible ? listing.SalaryMax : null, listing.ApplicationDeadline, listing.Slug, listing.RequiredQualifications, listing.RequiredSkills, listing.ApplicationInstructions, listing.Openings, listing.CountryCode, listing.PublishedAtUtc)).SingleOrDefaultAsync(ct);
            return job is null ? Results.NotFound() : Results.Ok(job);
        }).AllowAnonymous().Produces<PublicJobResponse>();

        app.MapGet("/api/v1/jobs", async (string? q, string? city, Guid? companyId, Guid? categoryId, Guid? skillId, string? employmentType, string? workArrangement, int? experience, bool? openOnly, string? sort, int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000 || q?.Length > 100 || city?.Length > 100 || experience is < 0 or > 80 ||
                (sort is not null && sort is not ("newest" or "deadline"))) return Results.BadRequest();
            if (employmentType is not null && !EmploymentTypes.Contains(employmentType) ||
                workArrangement is not null && !WorkArrangements.Contains(workArrangement)) return Results.BadRequest();
            var query = from job in db.JobListings.AsNoTracking()
                        join company in db.Companies.AsNoTracking() on job.CompanyId equals company.Id
                        where job.IsPublished && !job.IsSuppressed && company.IsPublished && !company.IsSuppressed
                        select new { job, company };
            if (!string.IsNullOrWhiteSpace(q))
            {
                var pattern = "%" + EscapeLike(q.Trim()) + "%";
                query = query.Where(x => EF.Functions.ILike(x.job.Title, pattern, "\\"));
            }
            if (!string.IsNullOrWhiteSpace(city))
            {
                var pattern = "%" + EscapeLike(city.Trim()) + "%";
                query = query.Where(x => EF.Functions.ILike(x.job.City, pattern, "\\"));
            }
            if (categoryId.HasValue) query = query.Where(x => x.job.CategoryId == categoryId);
            if (companyId.HasValue) query = query.Where(x => x.job.CompanyId == companyId);
            if (skillId.HasValue) query = query.Where(x => db.JobSkills.Any(link => link.JobId == x.job.Id && link.SkillId == skillId && db.Skills.Any(skill => skill.Id == link.SkillId && skill.IsActive)));
            if (employmentType is not null) query = query.Where(x => x.job.EmploymentType == employmentType);
            if (workArrangement is not null) query = query.Where(x => x.job.WorkArrangement == workArrangement);
            if (experience.HasValue) query = query.Where(x => (x.job.MinExperience == null || x.job.MinExperience <= experience) &&
                (x.job.MaxExperience == null || x.job.MaxExperience >= experience));
            if (openOnly == true)
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                query = query.Where(x => x.job.ApplicationDeadline == null || x.job.ApplicationDeadline >= today);
            }
            const int pageSize = 12;
            var total = await query.CountAsync(ct);
            var ordered = sort == "deadline" ? query.OrderBy(x => x.job.ApplicationDeadline == null).ThenBy(x => x.job.ApplicationDeadline).ThenByDescending(x => x.job.CreatedAtUtc).ThenBy(x => x.job.Id)
                : query.OrderByDescending(x => x.job.CreatedAtUtc).ThenBy(x => x.job.Id);
            var items = await ordered
                .Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new PublicJobResponse(x.job.Id, x.job.CompanyId, x.company.Name, x.job.Title,
                    x.job.Description, x.job.City, x.job.EmploymentType, x.job.CreatedAtUtc, x.job.WorkArrangement, x.job.CategoryId,
                    x.job.MinExperience, x.job.MaxExperience, x.job.SalaryVisible ? x.job.SalaryMin : null, x.job.SalaryVisible ? x.job.SalaryMax : null, x.job.ApplicationDeadline, x.job.Slug, x.job.RequiredQualifications, x.job.RequiredSkills, x.job.ApplicationInstructions, x.job.Openings, x.job.CountryCode, x.job.PublishedAtUtc)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).AllowAnonymous().Produces<PagedResponse<PublicJobResponse>>();
    }

    private static Task<bool> CanManage(BuildLinkDbContext db, Guid companyId, ClaimsPrincipal principal, CancellationToken ct)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return db.CompanyMembers.AnyAsync(x => x.CompanyId == companyId && x.UserId == userId &&
            (x.Role == "Owner" || x.Role == "Administrator" || x.Role == "Recruiter"), ct);
    }
    private static readonly string[] WorkArrangements = ["On-site", "Hybrid", "Remote"];
    private static bool Valid(JobInput input) =>
        !string.IsNullOrWhiteSpace(input.Title) && input.Title.Length <= 160 &&
        !string.IsNullOrWhiteSpace(input.Description) && input.Description.Length <= 10000 &&
        !string.IsNullOrWhiteSpace(input.City) && input.City.Length <= 100 &&
        EmploymentTypes.Contains(input.EmploymentType) && (input.WorkArrangement is null || WorkArrangements.Contains(input.WorkArrangement)) &&
        input.MinExperience is not (< 0 or > 80) && input.MaxExperience is not (< 0 or > 80) &&
        (!input.MinExperience.HasValue || !input.MaxExperience.HasValue || input.MinExperience <= input.MaxExperience) &&
        input.SalaryMin is not (< 0 or > 999999999999.99m) && input.SalaryMax is not (< 0 or > 999999999999.99m) &&
        (!input.SalaryMin.HasValue || !input.SalaryMax.HasValue || input.SalaryMin <= input.SalaryMax) &&
        (input.RequiredQualifications?.Length ?? 0) <= 3000 && (input.RequiredSkills?.Length ?? 0) <= 3000 &&
        (input.ApplicationInstructions?.Length ?? 0) <= 3000 && input.Openings is not (< 1 or > 10000) &&
        (string.IsNullOrWhiteSpace(input.CountryCode) || input.CountryCode.Trim().Length == 2 && input.CountryCode.Trim().All(char.IsAsciiLetter));
    private static Dictionary<string, string[]> Invalid() => new() { ["job"] = ["Provide a title, description, city and valid employment type."] };
    private static string EscapeLike(string value) => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
    private static JobResponse ToResponse(JobListing job) =>
        new(job.Id, job.CompanyId, job.Title, job.Description, job.City, job.EmploymentType, job.IsPublished, job.Version, job.CreatedAtUtc, job.WorkArrangement, job.CategoryId, job.MinExperience, job.MaxExperience, job.SalaryMin, job.SalaryMax, job.SalaryVisible, job.ApplicationDeadline, job.Slug, job.RequiredQualifications, job.RequiredSkills, job.ApplicationInstructions, job.Openings, job.CountryCode, job.PublishedAtUtc);
}

public sealed record JobInput(string Title, string Description, string City, string EmploymentType, string? WorkArrangement, Guid? CategoryId, int? MinExperience, int? MaxExperience, decimal? SalaryMin, decimal? SalaryMax, bool SalaryVisible, DateOnly? ApplicationDeadline, string? RequiredQualifications = null, string? RequiredSkills = null, string? ApplicationInstructions = null, int? Openings = null, string? CountryCode = null);
public sealed record JobUpdate(string Title, string Description, string City, string EmploymentType, bool IsPublished, Guid Version, string? WorkArrangement, Guid? CategoryId, int? MinExperience, int? MaxExperience, decimal? SalaryMin, decimal? SalaryMax, bool SalaryVisible, DateOnly? ApplicationDeadline, string? RequiredQualifications = null, string? RequiredSkills = null, string? ApplicationInstructions = null, int? Openings = null, string? CountryCode = null);
public sealed record JobResponse(Guid Id, Guid CompanyId, string Title, string Description, string City, string EmploymentType, bool IsPublished, Guid Version, DateTime CreatedAtUtc, string WorkArrangement, Guid? CategoryId, int? MinExperience, int? MaxExperience, decimal? SalaryMin, decimal? SalaryMax, bool SalaryVisible, DateOnly? ApplicationDeadline, string Slug, string? RequiredQualifications, string? RequiredSkills, string? ApplicationInstructions, int? Openings, string? CountryCode, DateTime? PublishedAtUtc);
public sealed record PublicJobResponse(Guid Id, Guid CompanyId, string CompanyName, string Title, string Description, string City, string EmploymentType, DateTime CreatedAtUtc, string WorkArrangement, Guid? CategoryId, int? MinExperience, int? MaxExperience, decimal? SalaryMin, decimal? SalaryMax, DateOnly? ApplicationDeadline, string Slug, string? RequiredQualifications, string? RequiredSkills, string? ApplicationInstructions, int? Openings, string? CountryCode, DateTime? PublishedAtUtc);
