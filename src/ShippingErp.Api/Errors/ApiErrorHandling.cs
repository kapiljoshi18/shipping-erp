using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ShippingErp.Api.Errors;

/// <summary>Makes every failure an RFC 9457 problem document with a stable <c>code</c> and a <c>traceId</c>.</summary>
internal static class ApiErrorHandling
{
    public const string CodeKey = "code";

    public static IServiceCollection AddApiErrorHandling(this IServiceCollection services)
    {
        services.AddExceptionHandler<ApiExceptionHandler>();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            context.ProblemDetails.Extensions.TryAdd(CodeKey, "request_failed"));

        services.Configure<JsonOptions>(options =>
            options.AllowInputFormatterExceptionMessages = false); // These messages name internal .NET types.

        // PostConfigure, because AddControllers installs its own factory and would otherwise win.
        services.PostConfigure<ApiBehaviorOptions>(options =>
            options.InvalidModelStateResponseFactory = context =>
                ToValidationProblem(context.ModelState, context.HttpContext));

        return services;
    }

    private static BadRequestObjectResult ToValidationProblem(ModelStateDictionary modelState, HttpContext httpContext)
    {
        // JSON errors are keyed by path ("$.mode"), or by "" for an empty body. MVC then also reports the
        // body parameter itself as missing; drop that noise.
        var invalid = modelState.Where(entry => entry.Value is { Errors.Count: > 0 }).ToList();
        var jsonErrors = invalid.Where(entry => entry.Key.Length == 0 || entry.Key.StartsWith('$')).ToList();

        var errors = (jsonErrors.Count > 0 ? jsonErrors : invalid).ToDictionary(
            entry => FieldName(entry.Key),
            entry => entry.Value!.Errors
                .Select(e => string.IsNullOrEmpty(e.ErrorMessage) ? "The value is not valid." : e.ErrorMessage)
                .ToArray());

        var problem = httpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>()
            .CreateValidationProblemDetails(httpContext, new ModelStateDictionary(), StatusCodes.Status400BadRequest);
        problem.Errors = errors;
        problem.Extensions[CodeKey] = "validation_failed";

        return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    }

    private static string FieldName(string modelStateKey)
    {
        var name = modelStateKey.TrimStart('$', '.');
        return name.Length == 0 ? "body" : JsonNamingPolicy.CamelCase.ConvertName(name);
    }
}
