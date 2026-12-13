using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using BuildLink.Api.Discovery;

namespace BuildLink.Api.Companies;

public static class CompanyEndpoints
{
    public static void MapCompanyEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/companies", async (CompanyInput input, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!Valid(input)) return Results.ValidationProblem(Invalid());

            var companyId = Guid.NewGuid();
            var company = new Company { Id = companyId, Name = input.Name.Trim(), Slug = Slug.Create(input.Name, companyId), City = input.City.Trim(),
                Description = input.Description.Trim(), CompanyType = input.CompanyType?.Trim() ?? "", FoundedYear = input.FoundedYear,
                EmployeeRange = input.EmployeeRange?.Trim() ?? "", Services = input.Services?.Trim() ?? "", Website = input.Website?.Trim() ?? "",
                PublicEmail = string.IsNullOrWhiteSpace(input.PublicEmail) ? null : input.PublicEmail.Trim(), PublicPhone = string.IsNullOrWhiteSpace(input.PublicPhone) ? null : input.PublicPhone.Trim(),
                AcceptsEnquiries = input.AcceptsEnquiries ?? true,
                IsPublished = false, Version = Guid.NewGuid() };
            db.Companies.Add(company);
            db.CompanyMembers.Add(new CompanyMember { CompanyId = company.Id, UserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!, Role = "Owner" });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/companies/{company.Id}", ToResponse(company));
        }).RequireAuthorization().Produces<CompanyResponse>(StatusCodes.Status201Created);

        app.MapPut("/api/v1/companies/{id:guid}", async (Guid id, CompanyUpdate input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!await db.CompanyMembers.AnyAsync(x => x.CompanyId == id && x.UserId == userId && (x.Role == "Owner" || x.Role == "Administrator"), ct))
                return Results.NotFound();
            var company = await db.Companies.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (company is null) return Results.NotFound();
            if (!Valid(new CompanyInput(input.Name, input.City, input.Description, input.CompanyType, input.FoundedYear, input.EmployeeRange, input.Services, input.Website, input.PublicEmail, input.PublicPhone))) return Results.ValidationProblem(Invalid());
            if (company.Version != input.Version || (company.IsSuppressed && input.IsPublished)) return Results.Conflict();
            if (!company.IsPublished && input.IsPublished)
            {
                var newlyVisibleJobs = await db.JobListings.Where(x => x.CompanyId == id && x.IsPublished && !x.IsSuppressed && x.PublishedAtUtc == null && !x.HasUnknownPublicationHistory).ToListAsync(ct);
                foreach (var job in newlyVisibleJobs) { job.PublishedAtUtc = DateTime.UtcNow; job.Version = Guid.NewGuid(); }
            }
            company.Name = input.Name.Trim();
            company.City = input.City.Trim();
            company.Description = input.Description.Trim();
            company.CompanyType = input.CompanyType?.Trim() ?? ""; company.FoundedYear = input.FoundedYear;
            company.EmployeeRange = input.EmployeeRange?.Trim() ?? ""; company.Services = input.Services?.Trim() ?? ""; company.Website = input.Website?.Trim() ?? "";
            company.PublicEmail = string.IsNullOrWhiteSpace(input.PublicEmail) ? null : input.PublicEmail.Trim(); company.PublicPhone = string.IsNullOrWhiteSpace(input.PublicPhone) ? null : input.PublicPhone.Trim();
            company.AcceptsEnquiries = input.AcceptsEnquiries ?? company.AcceptsEnquiries;
            company.IsPublished = input.IsPublished;
            company.Version = Guid.NewGuid();
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(ToResponse(company));
        }).RequireAuthorization().Produces<CompanyResponse>();

        app.MapGet("/api/v1/companies/mine", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var companies = await (from company in db.Companies.AsNoTracking()
                                   join member in db.CompanyMembers.AsNoTracking() on company.Id equals member.CompanyId
                                   where member.UserId == userId
                                   orderby company.Name, company.Id
                                   select new CompanyResponse(company.Id, company.Name, company.City, company.Description, company.IsPublished, company.Version, company.Slug, company.CompanyType, company.FoundedYear, company.EmployeeRange, company.Services, company.Website, company.PublicEmail, company.PublicPhone, company.AcceptsEnquiries))
                .ToListAsync(ct);
            return Results.Ok(companies);
        }).RequireAuthorization().Produces<List<CompanyResponse>>();

        app.MapGet("/api/v1/companies/{key}", async (string key, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (key.Length > 100) return Results.NotFound();
            var id = Guid.TryParse(key, out var parsed) ? parsed : Guid.Empty;
            var company = await db.Companies.AsNoTracking().Where(x => (x.Id == id || x.Slug == key) && x.IsPublished && !x.IsSuppressed)
                .Select(x => new PublicCompanyResponse(x.Id, x.Name, x.City, x.Description, x.Slug, x.CompanyType, x.FoundedYear, x.EmployeeRange, x.Services, x.Website,
                    db.VerificationRequests.Any(v => v.CompanyId == x.Id && v.Type == "Company" && v.Status == "Approved"), x.PublicEmail, x.PublicPhone, x.AcceptsEnquiries)).SingleOrDefaultAsync(ct);
            return company is null ? Results.NotFound() : Results.Ok(company);
        }).AllowAnonymous().Produces<PublicCompanyResponse>();

        app.MapGet("/api/v1/companies", async (string? q, string? city, string? state, string? service, Guid? specialisationId, bool? reviewed, int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000 || q?.Length > 100 || city?.Length > 100 || state?.Length > 100 || service?.Length > 100) return Results.BadRequest();
            var query = db.Companies.AsNoTracking().Where(x => x.IsPublished && !x.IsSuppressed);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var pattern = "%" + EscapeLike(q.Trim()) + "%";
                query = query.Where(x => EF.Functions.ILike(x.Name, pattern, "\\"));
            }
            if (!string.IsNullOrWhiteSpace(city))
            {
                var pattern = "%" + EscapeLike(city.Trim()) + "%";
                query = query.Where(x => EF.Functions.ILike(x.City, pattern, "\\") ||
                    db.CompanyLocations.Any(location => location.CompanyId == x.Id && EF.Functions.ILike(location.City, pattern, "\\")));
            }
            if (!string.IsNullOrWhiteSpace(state))
            {
                var pattern = "%" + EscapeLike(state.Trim()) + "%";
                query = query.Where(x => db.CompanyLocations.Any(location => location.CompanyId == x.Id && EF.Functions.ILike(location.State, pattern, "\\")));
            }
            if (!string.IsNullOrWhiteSpace(service))
            {
                var pattern = "%" + EscapeLike(service.Trim()) + "%";
                query = query.Where(x => EF.Functions.ILike(x.Services, pattern, "\\"));
            }
            if (reviewed == true) query = query.Where(x => db.VerificationRequests.Any(v => v.CompanyId == x.Id && v.Type == "Company" && v.Status == "Approved"));
            if (specialisationId.HasValue) query = query.Where(x => db.CompanySpecialisations.Any(link => link.CompanyId == x.Id && link.SpecialisationId == specialisationId && db.Specialisations.Any(item => item.Id == link.SpecialisationId && item.IsActive)));
            const int pageSize = 12;
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new PublicCompanyResponse(x.Id, x.Name, x.City, x.Description, x.Slug, x.CompanyType, x.FoundedYear, x.EmployeeRange, x.Services, x.Website,
                    db.VerificationRequests.Any(v => v.CompanyId == x.Id && v.Type == "Company" && v.Status == "Approved"), x.PublicEmail, x.PublicPhone, x.AcceptsEnquiries)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).AllowAnonymous().Produces<PagedResponse<PublicCompanyResponse>>();
    }

    private static bool Valid(CompanyInput input) =>
        !string.IsNullOrWhiteSpace(input.Name) && input.Name.Length <= 160 &&
        !string.IsNullOrWhiteSpace(input.City) && input.City.Length <= 100 &&
        input.Description is not null && input.Description.Length <= 3000 &&
        (input.CompanyType?.Length ?? 0) <= 100 && (input.EmployeeRange?.Length ?? 0) <= 100 && (input.Services?.Length ?? 0) <= 1000 &&
        (input.Website?.Length ?? 0) <= 500 && input.FoundedYear is not (< 1800 or > 2100) &&
        (string.IsNullOrWhiteSpace(input.Website) || Uri.TryCreate(input.Website.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)) &&
        (input.PublicEmail?.Length ?? 0) <= 256 && (string.IsNullOrWhiteSpace(input.PublicEmail) || System.Net.Mail.MailAddress.TryCreate(input.PublicEmail.Trim(), out var email) && email.Address == input.PublicEmail.Trim()) &&
        (input.PublicPhone?.Length ?? 0) <= 30 && (string.IsNullOrWhiteSpace(input.PublicPhone) || input.PublicPhone.Count(char.IsAsciiDigit) >= 7 && input.PublicPhone.All(c => char.IsAsciiDigit(c) || c is '+' or '-' or ' ' or '(' or ')'));
    private static Dictionary<string, string[]> Invalid() => new() { ["company"] = ["Provide a valid name, city and description."] };
    private static string EscapeLike(string value) => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
    private static CompanyResponse ToResponse(Company company) =>
        new(company.Id, company.Name, company.City, company.Description, company.IsPublished, company.Version, company.Slug, company.CompanyType, company.FoundedYear, company.EmployeeRange, company.Services, company.Website, company.PublicEmail, company.PublicPhone, company.AcceptsEnquiries);
}

public sealed record CompanyInput(string Name, string City, string Description, string? CompanyType, int? FoundedYear, string? EmployeeRange, string? Services, string? Website, string? PublicEmail = null, string? PublicPhone = null, bool? AcceptsEnquiries = null);
public sealed record CompanyUpdate(string Name, string City, string Description, bool IsPublished, Guid Version, string? CompanyType, int? FoundedYear, string? EmployeeRange, string? Services, string? Website, string? PublicEmail = null, string? PublicPhone = null, bool? AcceptsEnquiries = null);
public sealed record CompanyResponse(Guid Id, string Name, string City, string Description, bool IsPublished, Guid Version, string Slug, string CompanyType, int? FoundedYear, string EmployeeRange, string Services, string Website, string? PublicEmail, string? PublicPhone, bool AcceptsEnquiries);
public sealed record PublicCompanyResponse(Guid Id, string Name, string City, string Description, string Slug, string CompanyType, int? FoundedYear, string EmployeeRange, string Services, string Website, bool IsCompanyReviewed, string? PublicEmail, string? PublicPhone, bool AcceptsEnquiries);
