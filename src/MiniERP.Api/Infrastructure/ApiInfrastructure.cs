using System.Reflection;
using Asp.Versioning.ApiExplorer;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
using MiniERP.Application.Abstractions;
using MiniERP.Domain.Exceptions;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace MiniERP.Api.Infrastructure;

/// <summary>Resolves the signed-in user's name for the audit trail ("system" when there is none).</summary>
public sealed class HttpContextCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;
    public HttpContextCurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    public string UserName
    {
        get
        {
            var identity = _accessor.HttpContext?.User?.Identity;
            return identity is { IsAuthenticated: true } ? identity.Name ?? "unknown" : "system";
        }
    }
}

/// <summary>Runs the FluentValidation validator (if any) for every action argument before the action executes.</summary>
public sealed class ValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var failures = new List<ValidationFailure>();
        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null) continue;
            var type = argument.GetType();
            var validatorType = typeof(IValidator<>).MakeGenericType(type);
            if (context.HttpContext.RequestServices.GetService(validatorType) is not IValidator validator) continue;

            var contextType = typeof(ValidationContext<>).MakeGenericType(type);
            var validationContext = (IValidationContext)Activator.CreateInstance(contextType, argument)!;
            var result = await validator.ValidateAsync(validationContext, context.HttpContext.RequestAborted);
            failures.AddRange(result.Errors);
        }

        if (failures.Count > 0) throw new FluentValidation.ValidationException(failures);
        await next();
    }
}

/// <summary>Converts exceptions into RFC 7807 problem details responses.</summary>
public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            await WriteProblemAsync(context, ex);
        }
    }

    private async Task WriteProblemAsync(HttpContext context, Exception ex)
    {
        ProblemDetails problem;
        switch (ex)
        {
            case FluentValidation.ValidationException v:
                var errors = v.Errors.GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());
                problem = new ValidationProblemDetails(errors)
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "One or more validation errors occurred."
                };
                break;
            case UnbalancedJournalEntryException u:
                problem = Build(StatusCodes.Status422UnprocessableEntity, "Journal entry is not balanced.", u.Message);
                problem.Extensions["totalDebit"] = u.TotalDebit;
                problem.Extensions["totalCredit"] = u.TotalCredit;
                break;
            case DomainException d:
                problem = Build(StatusCodes.Status422UnprocessableEntity, "A business rule was violated.", d.Message);
                break;
            case NotFoundException n:
                problem = Build(StatusCodes.Status404NotFound, "The resource was not found.", n.Message);
                break;
            case ConflictException c:
                problem = Build(StatusCodes.Status409Conflict, "The request conflicts with the current state.", c.Message);
                break;
            case AuthenticationFailedException a:
                problem = Build(StatusCodes.Status401Unauthorized, "Authentication failed.", a.Message);
                break;
            default:
                _logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
                problem = Build(StatusCodes.Status500InternalServerError, "An unexpected error occurred.", null);
                break;
        }

        problem.Type = $"https://httpstatuses.io/{problem.Status}";
        problem.Instance = context.Request.Path;
        problem.Extensions["traceId"] = context.TraceIdentifier;

        context.Response.Clear();
        context.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(problem, problem.GetType(), (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json");
    }

    private static ProblemDetails Build(int status, string title, string? detail) =>
        new() { Status = status, Title = title, Detail = detail };
}

public sealed class ConfigureSwaggerOptions : IConfigureOptions<SwaggerGenOptions>
{
    private readonly IApiVersionDescriptionProvider _provider;
    public ConfigureSwaggerOptions(IApiVersionDescriptionProvider provider) => _provider = provider;

    public void Configure(SwaggerGenOptions options)
    {
        foreach (var description in _provider.ApiVersionDescriptions)
        {
            options.SwaggerDoc(description.GroupName, new OpenApiInfo
            {
                Title = "MiniERP API",
                Version = description.ApiVersion.ToString(),
                Description = "Portfolio mini ERP: chart of accounts, general ledger, payables and receivables. Demo data only.",
                License = new OpenApiLicense { Name = "MIT" }
            });
        }

        options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Description = "Paste the access token from POST /auth/login (without the 'Bearer ' prefix).",
            In = ParameterLocation.Header,
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT"
        });
        options.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
                Array.Empty<string>()
            }
        });

        options.ResolveConflictingActions(a => a.First());
        var xml = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
        if (File.Exists(xml)) options.IncludeXmlComments(xml);
    }
}
