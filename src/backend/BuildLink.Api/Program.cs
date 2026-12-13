using BuildLink.Api.Data;
using BuildLink.Api.Identity;
using BuildLink.Api.Companies;
using BuildLink.Api.Recruitment;
using BuildLink.Api.Enquiries;
using BuildLink.Api.Administration;
using BuildLink.Api.Portfolios;
using BuildLink.Api.Verification;
using BuildLink.Api.Professionals;
using BuildLink.Api.Discovery;
using BuildLink.Api.Notifications;
using BuildLink.Api.Media;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using System.Threading.RateLimiting;
using System.Security.Claims;
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;

if (args.Contains("--healthcheck", StringComparer.Ordinal))
{
    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    try
    {
        using var response = await client.GetAsync("http://127.0.0.1:8080/health");
        Environment.ExitCode = response.IsSuccessStatusCode ? 0 : 1;
    }
    catch (HttpRequestException) { Environment.ExitCode = 1; }
    catch (TaskCanceledException) { Environment.ExitCode = 1; }
    return;
}

var builder = WebApplication.CreateBuilder(args.Where(arg => arg is not ("--grant-administrator" or "--revoke-administrator")).ToArray());

var trustedProxySetting = builder.Configuration["ReverseProxy:KnownProxies"];
if (!string.IsNullOrWhiteSpace(trustedProxySetting))
{
    var proxies = trustedProxySetting.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    if (proxies.Length == 0 || proxies.Any(value => !IPAddress.TryParse(value, out _))) throw new InvalidOperationException("ReverseProxy:KnownProxies must contain valid comma-separated IP addresses.");
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        foreach (var value in proxies) options.KnownProxies.Add(IPAddress.Parse(value));
    });
}
var keyDirectory = builder.Configuration["DataProtection:KeyDirectory"];
var keyCertificate = builder.Configuration["DataProtection:CertificatePath"];
if (!string.IsNullOrWhiteSpace(keyDirectory) || !string.IsNullOrWhiteSpace(keyCertificate))
{
    if (string.IsNullOrWhiteSpace(keyDirectory) || string.IsNullOrWhiteSpace(keyCertificate))
        throw new InvalidOperationException("Data protection requires both a shared key directory and a certificate path.");
    var certificate = X509CertificateLoader.LoadPkcs12FromFile(keyCertificate, builder.Configuration["DataProtection:CertificatePassword"]);
    if (!certificate.HasPrivateKey) throw new InvalidOperationException("The data protection certificate must include a private key.");
    builder.Services.AddDataProtection().SetApplicationName("BuildLink").PersistKeysToFileSystem(new DirectoryInfo(keyDirectory)).ProtectKeysWithCertificate(certificate);
}

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["session"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Cookie, Name = ".AspNetCore.Identity.Application",
            Description = "Sign in to obtain the secure application session cookie. Mutations also require an antiforgery token."
        };
        return Task.CompletedTask;
    });
    options.AddOperationTransformer((operation, context, _) =>
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var auth = metadata.OfType<IAuthorizeData>().ToArray();
        if (auth.Length > 0 && !metadata.OfType<IAllowAnonymous>().Any())
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("session", context.Document)] = [] });
            var administrator = auth.Any(item => item.Policy == "PlatformAdministrator" || item.Roles?.Contains("Administrator", StringComparison.Ordinal) == true);
            operation.Description = (operation.Description ?? "") + (administrator ? " Requires an authenticated platform administrator." : " Requires an authenticated user.");
            operation.Responses ??= new OpenApiResponses();
            operation.Responses.TryAdd("401", new OpenApiResponse { Description = "Authentication required." });
            if (administrator) operation.Responses.TryAdd("403", new OpenApiResponse { Description = "Administrator access required." });
        }
        if (context.Description.RelativePath?.StartsWith("api/v1/", StringComparison.Ordinal) == true && context.Description.HttpMethod is "POST" or "PUT" or "PATCH" or "DELETE")
            operation.Description = (operation.Description ?? "") + " State-changing requests generally require an antiforgery token in X-CSRF-TOKEN; obtain it from /api/v1/auth/csrf.";
        return Task.CompletedTask;
    });
});
var healthChecks = builder.Services.AddHealthChecks();
if (builder.Configuration["ObjectStorage:Provider"] == "LocalDevelopment")
{
    if (!builder.Environment.IsDevelopment()) throw new InvalidOperationException("Local object storage is only available in Development.");
    builder.Services.AddScoped<IObjectStorage, LocalDevelopmentObjectStorage>();
}
else builder.Services.AddScoped<IObjectStorage, S3ObjectStorage>();
builder.Services.AddSingleton<IFileScanner, ClamAvFileScanner>();
var connectionString = builder.Configuration.GetConnectionString("BuildLink");
if (string.IsNullOrWhiteSpace(connectionString) && !builder.Environment.IsDevelopment())
    throw new InvalidOperationException("A database connection must be configured before starting the API.");
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDbContext<BuildLinkDbContext>(options => options.UseNpgsql(connectionString));
    healthChecks.AddCheck<DatabaseHealthCheck>("database");
    builder.Services.AddHostedService<StorageCleanupService>();
    builder.Services.AddHostedService<VerificationEvidenceRetentionService>();
    builder.Services.AddHostedService<SharedRecordRetentionService>();
    builder.Services.AddSingleton<IDeletionJournal, PostgresDeletionJournal>();
    builder.Services.AddHostedService<DeletionJournalReconciliationService>();
    builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = true;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Password.RequiredLength = 12;
    })
    .AddEntityFrameworkStores<BuildLinkDbContext>()
    .AddDefaultTokenProviders();
    builder.Services.AddAuthorization(options =>
    {
        options.DefaultPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser().RequireClaim(ClaimTypes.NameIdentifier).Build();
        options.AddPolicy("PlatformAdministrator", policy => policy.RequireAuthenticatedUser().RequireClaim(ClaimTypes.NameIdentifier).RequireRole("Administrator"));
    });
    builder.Services.Configure<SecurityStampValidatorOptions>(options =>
        options.ValidationInterval = TimeSpan.Zero);
    if (builder.Environment.IsDevelopment())
        builder.Services.AddScoped<IAccountEmailSender, DevelopmentEmailSender>();
    else
        builder.Services.AddScoped<IAccountEmailSender, SmtpAccountEmailSender>();
    builder.Services.AddAntiforgery(options =>
    {
        options.HeaderName = "X-CSRF-TOKEN";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
    });
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy("authentication", context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        // Token retrieval has its own bounded budget so normal editing does not
        // consume the stricter budget for login and account recovery attempts.
        options.AddPolicy("antiforgery-token", context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        options.AddPolicy("enquiries", context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
        options.AddPolicy("uploads", context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));
    });
    builder.Services.ConfigureApplicationCookie(options =>
    {
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Events.OnValidatePrincipal = async context =>
        {
            await SecurityStampValidator.ValidatePrincipalAsync(context);
            var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId is not null && await context.HttpContext.RequestServices.GetRequiredService<BuildLinkDbContext>()
                .AccountModerations.AsNoTracking().AnyAsync(x => x.UserId == userId && x.IsSuspended, context.HttpContext.RequestAborted))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            }
        };
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
}

var app = builder.Build();

if (args.Contains("--grant-administrator", StringComparer.Ordinal) || args.Contains("--revoke-administrator", StringComparer.Ordinal))
{
    var revoke = args.Contains("--revoke-administrator", StringComparer.Ordinal);
    if (revoke && args.Contains("--grant-administrator", StringComparer.Ordinal)) throw new InvalidOperationException("Choose one administrator action.");
    if (string.IsNullOrWhiteSpace(connectionString)) throw new InvalidOperationException("Database connection required.");
    var targetId = Environment.GetEnvironmentVariable("BUILDLINK_ADMIN_USER_ID");
    var operatorName = Environment.GetEnvironmentVariable("BUILDLINK_ADMIN_OPERATOR");
    var reason = Environment.GetEnvironmentVariable("BUILDLINK_ADMIN_REASON");
    if (string.IsNullOrWhiteSpace(targetId) || targetId.Length > 100 || string.IsNullOrWhiteSpace(operatorName) || operatorName.Length > 430 || string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
        throw new InvalidOperationException("Set BUILDLINK_ADMIN_USER_ID, BUILDLINK_ADMIN_OPERATOR and BUILDLINK_ADMIN_REASON before provisioning.");
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
    var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var user = await users.FindByIdAsync(targetId);
    if (user is null || (!revoke && (!user.EmailConfirmed || await db.AccountModerations.AnyAsync(x => x.UserId == targetId && x.IsSuspended))))
        throw new InvalidOperationException("The account must exist, have a confirmed email and not be suspended.");
    await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
    if (!await roles.RoleExistsAsync("Administrator"))
    {
        if (revoke) throw new InvalidOperationException("The administrator role does not exist.");
        var created = await roles.CreateAsync(new IdentityRole("Administrator"));
        if (!created.Succeeded) throw new InvalidOperationException("Unable to create the administrator role.");
    }
    var isAdministrator = await users.IsInRoleAsync(user, "Administrator");
    if (isAdministrator != revoke)
    {
        Console.WriteLine(revoke ? "The account is not an administrator; no changes were made." : "The account is already an administrator; no changes were made.");
        return;
    }
    if (revoke && (await users.GetUsersInRoleAsync("Administrator")).Count <= 1)
        throw new InvalidOperationException("Cannot remove the last administrator.");
    var changed = revoke ? await users.RemoveFromRoleAsync(user, "Administrator") : await users.AddToRoleAsync(user, "Administrator");
    if (!changed.Succeeded) throw new InvalidOperationException("Unable to update administrator role.");
    var stamp = await users.UpdateSecurityStampAsync(user);
    if (!stamp.Succeeded) throw new InvalidOperationException("Unable to invalidate existing sessions.");
    db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = "operator:" + operatorName.Trim(), Action = revoke ? "administrator.revoked" : "administrator.granted",
        ResourceType = "User", ResourceId = targetId, Detail = reason.Trim(), CreatedAtUtc = DateTime.UtcNow });
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    Console.WriteLine(revoke ? "Administrator access revoked and existing sessions invalidated." : "Administrator access granted. The account must sign in again to receive the role.");
    return;
}

if (!string.IsNullOrWhiteSpace(trustedProxySetting)) app.UseForwardedHeaders();
app.UseExceptionHandler();
app.MapOpenApi("/api/v1/openapi/{documentName}.json");
app.UseStatusCodePages(async statusContext =>
{
    var context = statusContext.HttpContext;
    if (!context.Request.Path.StartsWithSegments("/api/v1")) return;
    var problem = context.RequestServices.GetRequiredService<IProblemDetailsService>();
    await problem.TryWriteAsync(new ProblemDetailsContext { HttpContext = context });
});
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});
app.UseHttpsRedirection();
if (!string.IsNullOrWhiteSpace(connectionString))
{
        app.MapPost("/api/v1/auth/register", async (RegisterRequest request, HttpContext context,
            IAntiforgery antiforgery, UserManager<IdentityUser> userManager, IAccountEmailSender emailSender,
            ILoggerFactory loggerFactory, CancellationToken ct) =>
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.BadRequest();
            }
            if (!emailSender.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            if (string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 256 ||
                string.IsNullOrEmpty(request.Password) || request.Password.Length > 256)
                return Results.BadRequest();

            var email = request.Email.Trim();
            if (!System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email)
                return Results.BadRequest();
            // Validate independently of account existence so weak passwords do not
            // reveal whether an address is already registered.
            var candidate = new IdentityUser { UserName = email, Email = email };
            var errors = new List<IdentityError>();
            foreach (var validator in userManager.PasswordValidators)
            {
                var validation = await validator.ValidateAsync(userManager, candidate, request.Password);
                errors.AddRange(validation.Errors);
            }
            if (errors.Count > 0)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["registration"] = errors.Select(error => error.Description).ToArray()
                });

            var user = await userManager.FindByEmailAsync(email);
            if (user is null)
            {
                user = new IdentityUser { UserName = email, Email = email };
                var result = await userManager.CreateAsync(user, request.Password);
                if (!result.Succeeded)
                    return Results.Accepted();
            }

            if (!user.EmailConfirmed)
            {
                var token = VerificationLink.EncodeToken(await userManager.GenerateEmailConfirmationTokenAsync(user));
                try
                {
                    await emailSender.SendAsync(email, "Confirm your BuildLink email",
                        $"Use the BuildLink email verification screen with these values:\n\nUser ID: {user.Id}\nVerification code: {token}\n", ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    loggerFactory.CreateLogger("AccountEmail").LogWarning("Verification email delivery failed.");
                }
            }
            return Results.Accepted();
        }).RequireRateLimiting("authentication");

    app.UseAuthentication();
    app.Use(async (context, next) =>
    {
        if (context.User.Identity?.IsAuthenticated == true) context.Response.Headers.CacheControl = "no-store";
        await next();
    });
    app.UseRateLimiter();
    app.UseAuthorization();
}

app.MapHealthChecks("/health").AllowAnonymous();
app.MapGet("/api/v1", () => Results.Ok(new { service = "BuildLink API", version = "v1" }))
    .AllowAnonymous();

if (!string.IsNullOrWhiteSpace(connectionString))
{
    app.MapCompanyEndpoints();
    app.MapCompanyMembershipEndpoints();
    app.MapCollaboratorEndpoints();
    app.MapJobSkillEndpoints();
    app.MapCompanySpecialisationEndpoints();
    app.MapSitemapEndpoints();
    app.MapAccountSummaryEndpoints();
    app.MapCompanyOwnershipEndpoints();
    app.MapCompanyLocationEndpoints();
    app.MapJobEndpoints();
    app.MapResumeEndpoints();
    app.MapApplicationEndpoints();
    app.MapEnquiryEndpoints();
    app.MapAdministrationEndpoints();
    app.MapSharedRetentionEndpoints();
    app.MapReportEndpoints();
    app.MapPortfolioEndpoints();
    app.MapVerificationEndpoints();
    app.MapVerificationDocumentEndpoints();
    app.MapProfileEntryEndpoints();
    app.MapTaxonomyEndpoints();
    app.MapSavedEndpoints();
    app.MapNotificationEndpoints();
    app.MapDeletionRequestEndpoints();
    app.MapPortfolioMediaEndpoints();
    app.MapBrandImageEndpoints();
    app.MapOnboardingEndpoints();
    app.MapGet("/api/v1/auth/csrf", (HttpContext context, IAntiforgery antiforgery) =>
    {
        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { token = antiforgery.GetAndStoreTokens(context).RequestToken });
    }).RequireRateLimiting("antiforgery-token");

    app.MapGet("/api/v1/auth/me", async (ClaimsPrincipal principal, UserManager<IdentityUser> userManager) =>
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null) return Results.Unauthorized();
        var roles = await userManager.GetRolesAsync(user);
        return Results.Ok(new { email = user.Email, roles });
    }).RequireAuthorization();

    app.MapPost("/api/v1/auth/verify-email", async (VerifyEmailRequest request, HttpContext context,
        IAntiforgery antiforgery, UserManager<IdentityUser> userManager) =>
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.BadRequest();
        }

        if (string.IsNullOrWhiteSpace(request.UserId) || request.UserId.Length > 256 ||
            !VerificationLink.TryDecodeToken(request.Token, out var token))
            return Results.BadRequest();

        var user = await userManager.FindByIdAsync(request.UserId);
        if (user is null)
            return Results.BadRequest();

        var result = await userManager.ConfirmEmailAsync(user, token);
        return result.Succeeded ? Results.NoContent() : Results.BadRequest();
    }).RequireRateLimiting("authentication");

    app.MapPost("/api/v1/auth/forgot-password", async (ForgotPasswordRequest request, HttpContext context,
        IAntiforgery antiforgery, UserManager<IdentityUser> userManager, IAccountEmailSender emailSender,
        ILoggerFactory loggerFactory, CancellationToken ct) =>
    {
        try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
        if (!emailSender.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 256 ||
            !System.Net.Mail.MailAddress.TryCreate(request.Email.Trim(), out var address) || address.Address != request.Email.Trim())
            return Results.BadRequest();
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is not null && user.EmailConfirmed)
        {
            var token = VerificationLink.EncodeToken(await userManager.GeneratePasswordResetTokenAsync(user));
            try
            {
                await emailSender.SendAsync(user.Email!, "Reset your BuildLink password",
                    $"Use the BuildLink password reset screen with these values:\n\nUser ID: {user.Id}\nReset code: {token}\n", ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                loggerFactory.CreateLogger("AccountEmail").LogWarning("Password reset email delivery failed.");
            }
        }
        return Results.Accepted();
    }).RequireRateLimiting("authentication");

    app.MapPost("/api/v1/auth/reset-password", async (ResetPasswordRequest request, HttpContext context,
        IAntiforgery antiforgery, UserManager<IdentityUser> userManager) =>
    {
        try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
        if (string.IsNullOrWhiteSpace(request.UserId) || request.UserId.Length > 256 ||
            string.IsNullOrEmpty(request.Password) || request.Password.Length > 256 ||
            !VerificationLink.TryDecodeToken(request.Token, out var token)) return Results.BadRequest();
        var user = await userManager.FindByIdAsync(request.UserId);
        if (user is null || !user.EmailConfirmed) return Results.BadRequest();
        var result = await userManager.ResetPasswordAsync(user, token, request.Password);
        return result.Succeeded ? Results.NoContent() : Results.BadRequest();
    }).RequireRateLimiting("authentication");

    app.MapPost("/api/v1/auth/login", async (LoginRequest request, HttpContext context,
        IAntiforgery antiforgery, SignInManager<IdentityUser> signInManager, UserManager<IdentityUser> userManager, BuildLinkDbContext db, CancellationToken ct) =>
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.BadRequest();
        }

        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            return Results.BadRequest();

        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null || await db.AccountModerations.AsNoTracking().AnyAsync(x => x.UserId == user.Id && x.IsSuspended, ct))
            return Results.Unauthorized();

        var result = await signInManager.PasswordSignInAsync(user, request.Password, false, lockoutOnFailure: true);
        return result.Succeeded ? Results.NoContent() : Results.Unauthorized();
    }).RequireRateLimiting("authentication");

    app.MapPost("/api/v1/account/change-password", async (ChangePasswordRequest request, ClaimsPrincipal principal, HttpContext context,
        IAntiforgery antiforgery, UserManager<IdentityUser> userManager, SignInManager<IdentityUser> signInManager) =>
    {
        try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
        if (string.IsNullOrEmpty(request.CurrentPassword) || request.CurrentPassword.Length > 256 ||
            string.IsNullOrEmpty(request.NewPassword) || request.NewPassword.Length > 256) return Results.BadRequest();
        var user = await userManager.GetUserAsync(principal);
        if (user is null) return Results.Unauthorized();
        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded) return Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = ["Check your current password and use a new password that meets the password requirements."] });
        await signInManager.SignOutAsync();
        return Results.NoContent();
    }).RequireAuthorization().RequireRateLimiting("authentication");

    app.MapPost("/api/v1/auth/logout", async (HttpContext context, IAntiforgery antiforgery,
        SignInManager<IdentityUser> signInManager) =>
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.BadRequest();
        }
        await signInManager.SignOutAsync();
        return Results.NoContent();
    }).RequireAuthorization().RequireRateLimiting("authentication");

    app.MapGet("/api/v1/professional-categories", async (BuildLinkDbContext db, CancellationToken cancellationToken) =>
        await db.ProfessionalCategories.AsNoTracking()
            .Where(category => category.IsActive)
            .OrderBy(category => category.Name)
            .Select(category => new CategoryResponse(category.Id, category.Name, category.Slug))
            .ToListAsync(cancellationToken))
        .AllowAnonymous();

    app.MapGet("/api/v1/professional-profile/me", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var profile = await db.ProfessionalProfiles.AsNoTracking().Where(x => x.UserId == userId)
            .Select(x => new ProfileResponse(x.Id, x.CategoryId, x.FullName, x.Headline, x.City, x.Biography, x.IsPublished, x.Version, x.State, x.Country, x.YearsExperience, x.EmploymentAvailable, x.FreelanceAvailable, x.ProjectAvailable, x.Slug, x.Website, x.AcceptsEnquiries, x.PreferredEnquiryContact))
            .SingleOrDefaultAsync(ct);
        return profile is null ? Results.NotFound() : Results.Ok(profile);
    }).RequireAuthorization().Produces<ProfileResponse>();

    app.MapPut("/api/v1/professional-profile/me", async (ProfileRequest request, ClaimsPrincipal principal,
        HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
    {
        try { await antiforgery.ValidateRequestAsync(context); }
        catch (AntiforgeryValidationException) { return Results.BadRequest(); }

        if (string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Length > 120 ||
            string.IsNullOrWhiteSpace(request.Headline) || request.Headline.Length > 160 ||
            string.IsNullOrWhiteSpace(request.City) || request.City.Length > 100 ||
            request.Biography is null || request.Biography.Length > 3000 ||
            request.State?.Length > 100 || request.Country?.Length > 100 ||
            request.Website?.Length > 500 || (!string.IsNullOrWhiteSpace(request.Website) && (!Uri.TryCreate(request.Website.Trim(), UriKind.Absolute, out var website) || website.Scheme is not ("http" or "https"))) ||
            request.YearsExperience is < 0 or > 80 ||
            request.PreferredEnquiryContact is not (null or "Any" or "Email" or "Phone") ||
            !await db.ProfessionalCategories.AnyAsync(x => x.Id == request.CategoryId && x.IsActive, ct))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["profile"] = ["Provide a valid name, headline, city, biography and active category."] });

        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var profile = await db.ProfessionalProfiles.SingleOrDefaultAsync(x => x.UserId == userId, ct);
        if (profile is null)
        {
            if (request.Version is not null) return Results.Conflict();
            var profileId = Guid.NewGuid();
            profile = new ProfessionalProfile { Id = profileId, UserId = userId, Slug = Slug.Create(request.FullName, profileId), FullName = "", Headline = "", City = "", State = "", Country = "", Biography = "", Version = Guid.NewGuid() };
            db.ProfessionalProfiles.Add(profile);
        }
        else if (request.Version != profile.Version || (profile.IsSuppressed && request.IsPublished))
            return Results.Conflict();

        if (profile.CategoryId != Guid.Empty && profile.CategoryId != request.CategoryId)
        {
            var oldSpecialisations = await db.ProfileSpecialisations.Where(x => x.ProfileId == profile.Id).ToListAsync(ct);
            db.ProfileSpecialisations.RemoveRange(oldSpecialisations);
            var newPrimary = await db.ProfileCategories.SingleOrDefaultAsync(x => x.ProfileId == profile.Id && x.CategoryId == request.CategoryId, ct);
            if (newPrimary is not null) db.ProfileCategories.Remove(newPrimary);
        }
        profile.CategoryId = request.CategoryId;
        profile.FullName = request.FullName.Trim();
        profile.Headline = request.Headline.Trim();
        profile.City = request.City.Trim();
        profile.Biography = request.Biography.Trim();
        profile.Website = string.IsNullOrWhiteSpace(request.Website) ? null : request.Website.Trim();
        profile.State = request.State?.Trim() ?? "";
        profile.Country = request.Country?.Trim() ?? "";
        profile.YearsExperience = request.YearsExperience;
        profile.EmploymentAvailable = request.EmploymentAvailable;
        profile.FreelanceAvailable = request.FreelanceAvailable;
        profile.ProjectAvailable = request.ProjectAvailable;
        profile.AcceptsEnquiries = request.AcceptsEnquiries ?? profile.AcceptsEnquiries;
        profile.PreferredEnquiryContact = request.PreferredEnquiryContact ?? profile.PreferredEnquiryContact;
        profile.IsPublished = request.IsPublished;
        profile.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            return Results.Conflict();
        }
        return Results.Ok(new ProfileResponse(profile.Id, profile.CategoryId, profile.FullName, profile.Headline, profile.City, profile.Biography, profile.IsPublished, profile.Version, profile.State, profile.Country, profile.YearsExperience, profile.EmploymentAvailable, profile.FreelanceAvailable, profile.ProjectAvailable, profile.Slug, profile.Website, profile.AcceptsEnquiries, profile.PreferredEnquiryContact));
    }).RequireAuthorization().Produces<ProfileResponse>();

    app.MapGet("/api/v1/professionals/{key}", async (string key, BuildLinkDbContext db, CancellationToken ct) =>
    {
        if (key.Length > 100) return Results.NotFound();
        var id = Guid.TryParse(key, out var parsed) ? parsed : Guid.Empty;
        var profile = await db.ProfessionalProfiles.AsNoTracking().Where(x => (x.Id == id || x.Slug == key) && x.IsPublished && !x.IsSuppressed)
            .Select(x => new PublicProfileResponse(x.Id, x.CategoryId, x.FullName, x.Headline, x.City, x.Biography, x.State, x.Country, x.YearsExperience, x.EmploymentAvailable, x.FreelanceAvailable, x.ProjectAvailable, x.Slug,
                db.VerificationRequests.Any(v => v.UserId == x.UserId && v.Type == "Professional" && v.Status == "Approved"), x.Website, x.AcceptsEnquiries, x.PreferredEnquiryContact))
            .SingleOrDefaultAsync(ct);
        return profile is null ? Results.NotFound() : Results.Ok(profile);
    }).AllowAnonymous().Produces<PublicProfileResponse>();

    app.MapGet("/api/v1/professionals", async (string? q, Guid? categoryId, Guid? specialisationId, Guid? skillId, string? city, string? state, bool? reviewed, string? sort, int? minExperience, int? maxExperience, string? availability, int? page,
        BuildLinkDbContext db, CancellationToken ct) =>
    {
        var pageNumber = page ?? 1;
        if (pageNumber is < 1 or > 10000 || q?.Length > 100 || city?.Length > 100 || state?.Length > 100 ||
            (sort is not null && sort is not ("name" or "experience")) ||
            minExperience is < 0 or > 80 || maxExperience is < 0 or > 80 ||
            (minExperience.HasValue && maxExperience.HasValue && minExperience > maxExperience) ||
            (availability is not null && availability is not ("employment" or "freelance" or "project")))
            return Results.BadRequest();
        var query = db.ProfessionalProfiles.AsNoTracking().Where(x => x.IsPublished && !x.IsSuppressed);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = "%" + EscapeLike(q.Trim()) + "%";
            query = query.Where(x => EF.Functions.ILike(x.FullName, pattern, "\\") || EF.Functions.ILike(x.Headline, pattern, "\\"));
        }
        if (!string.IsNullOrWhiteSpace(city))
        {
            var pattern = "%" + EscapeLike(city.Trim()) + "%";
            query = query.Where(x => EF.Functions.ILike(x.City, pattern, "\\"));
        }
        if (!string.IsNullOrWhiteSpace(state))
        {
            var pattern = "%" + EscapeLike(state.Trim()) + "%";
            query = query.Where(x => EF.Functions.ILike(x.State, pattern, "\\"));
        }
        if (reviewed == true) query = query.Where(x => db.VerificationRequests.Any(v => v.UserId == x.UserId && v.Type == "Professional" && v.Status == "Approved"));
        if (categoryId.HasValue) query = query.Where(x => x.CategoryId == categoryId || db.ProfileCategories.Any(link => link.ProfileId == x.Id && link.CategoryId == categoryId && db.ProfessionalCategories.Any(category => category.Id == link.CategoryId && category.IsActive)));
        if (specialisationId.HasValue) query = query.Where(x => db.ProfileSpecialisations.Any(link => link.ProfileId == x.Id && link.SpecialisationId == specialisationId &&
            db.Specialisations.Any(item => item.Id == link.SpecialisationId && item.IsActive)));
        if (skillId.HasValue) query = query.Where(x => db.ProfileSkills.Any(link => link.ProfileId == x.Id && link.SkillId == skillId &&
            db.Skills.Any(item => item.Id == link.SkillId && item.IsActive)));
        if (minExperience.HasValue) query = query.Where(x => x.YearsExperience >= minExperience);
        if (maxExperience.HasValue) query = query.Where(x => x.YearsExperience <= maxExperience);
        if (availability == "employment") query = query.Where(x => x.EmploymentAvailable);
        if (availability == "freelance") query = query.Where(x => x.FreelanceAvailable);
        if (availability == "project") query = query.Where(x => x.ProjectAvailable);
        const int pageSize = 12;
        var total = await query.CountAsync(ct);
        var ordered = sort == "experience" ? query.OrderByDescending(x => x.YearsExperience.HasValue).ThenByDescending(x => x.YearsExperience).ThenBy(x => x.FullName).ThenBy(x => x.Id)
            : query.OrderBy(x => x.FullName).ThenBy(x => x.Id);
        var items = await ordered
            .Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(x => new PublicProfileResponse(x.Id, x.CategoryId, x.FullName, x.Headline, x.City, x.Biography, x.State, x.Country, x.YearsExperience, x.EmploymentAvailable, x.FreelanceAvailable, x.ProjectAvailable, x.Slug,
                db.VerificationRequests.Any(v => v.UserId == x.UserId && v.Type == "Professional" && v.Status == "Approved"), x.Website, x.AcceptsEnquiries, x.PreferredEnquiryContact))
            .ToListAsync(ct);
        return Results.Ok(new { items, page = pageNumber, pageSize, total });
    }).AllowAnonymous();
}

app.Run();

static string EscapeLike(string value) => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

public sealed record CategoryResponse(Guid Id, string Name, string Slug);
public sealed record LoginRequest(string Email, string Password);
public sealed record VerifyEmailRequest(string UserId, string Token);
public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(string UserId, string Token, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record RegisterRequest(string Email, string Password);
public sealed record ProfileRequest(Guid CategoryId, string FullName, string Headline, string City, string Biography, bool IsPublished, Guid? Version, string? State, string? Country, int? YearsExperience, bool EmploymentAvailable, bool FreelanceAvailable, bool ProjectAvailable, string? Website = null, bool? AcceptsEnquiries = null, string? PreferredEnquiryContact = null);
public sealed record ProfileResponse(Guid Id, Guid CategoryId, string FullName, string Headline, string City, string Biography, bool IsPublished, Guid Version, string State, string Country, int? YearsExperience, bool EmploymentAvailable, bool FreelanceAvailable, bool ProjectAvailable, string Slug, string? Website, bool AcceptsEnquiries, string PreferredEnquiryContact);
public sealed record PublicProfileResponse(Guid Id, Guid CategoryId, string FullName, string Headline, string City, string Biography, string State, string Country, int? YearsExperience, bool EmploymentAvailable, bool FreelanceAvailable, bool ProjectAvailable, string Slug, bool IsProfessionallyReviewed, string? Website, bool AcceptsEnquiries, string PreferredEnquiryContact);
public partial class Program;
