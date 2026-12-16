using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Player.Domain.Exceptions;
using ILogger = Serilog.ILogger;

namespace Player.Presentation.Middleware;

public sealed class ExceptionHandlingMiddleware(ILogger logger, IHostEnvironment environment)
    : IMiddleware
{
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (UnauthorizedException exception)
        {
            logger.Warning(exception, "Unauthorized request");
            await WriteProblemDetailsAsync(
                context,
                exception.Message,
                "Unauthorized",
                StatusCodes.Status401Unauthorized
            );
        }
        catch (ForbiddenException exception)
        {
            logger.Warning(exception, "Forbidden request");
            await WriteProblemDetailsAsync(
                context,
                exception.Message,
                "Forbidden",
                StatusCodes.Status403Forbidden
            );
        }
        catch (KeyNotFoundException exception)
        {
            logger.Warning(exception, "Resource not found");
            await HandleNotFoundExceptionAsync(context, exception);
        }
        catch (ValidationException exception)
        {
            logger.Warning(exception, "Validation error occurred");
            await HandleValidationExceptionAsync(context, exception);
        }
        catch (BadRequestException exception)
        {
            logger.Warning(exception, "Bad request");
            await HandleBadRequestExceptionAsync(context, exception);
        }
        catch (ResourceDeletedException exception)
        {
            logger.Information(exception, "Deleted resource requested");
            await HandleResourceDeletedExceptionAsync(context, exception);
        }
        catch (ConflictException exception)
        {
            logger.Warning(exception, "Conflict");
            await HandleConflictExceptionAsync(context, exception);
        }
        catch (Exception exception)
        {
            logger.Error(exception, "Unhandled exception occurred");
            await HandleExceptionAsync(context, exception);
        }
    }

    private static async Task HandleNotFoundExceptionAsync(
        HttpContext context,
        KeyNotFoundException exception
    )
    {
        var problemDetails = new ProblemDetails
        {
            Type = "https://httpstatuses.com/404",
            Title = "Resource not found",
            Detail = exception.Message,
            Status = StatusCodes.Status404NotFound,
            Instance = context.Request.Path,
        };

        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problemDetails, context.RequestAborted);
    }

    private static async Task HandleValidationExceptionAsync(
        HttpContext context,
        ValidationException exception
    )
    {
        var errors = exception
            .Errors.GroupBy(error => error.PropertyName)
            .ToDictionary(
                group => ToCamelCase(group.Key),
                group => group.Select(error => error.ErrorMessage).ToArray()
            );

        var problemDetails = new ValidationProblemDetails(errors)
        {
            Type = "https://httpstatuses.com/422",
            Title = "Validation error",
            Detail = "One or more validation errors occurred.",
            Status = StatusCodes.Status422UnprocessableEntity,
            Instance = context.Request.Path,
        };

        context.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problemDetails, context.RequestAborted);
    }

    private static async Task HandleBadRequestExceptionAsync(
        HttpContext context,
        BadRequestException exception
    ) =>
        await WriteProblemDetailsAsync(
            context,
            exception.Message,
            "Bad request",
            StatusCodes.Status400BadRequest
        );

    private static async Task HandleResourceDeletedExceptionAsync(
        HttpContext context,
        ResourceDeletedException exception
    )
    {
        var problemDetails = new ProblemDetails
        {
            Type = "https://httpstatuses.com/410",
            Title = "Resource deleted",
            Detail = exception.Message,
            Status = StatusCodes.Status410Gone,
            Instance = context.Request.Path,
        };
        problemDetails.Extensions["resourceId"] = exception.ResourceId;
        problemDetails.Extensions["deleted"] = true;
        problemDetails.Extensions["deletedAt"] = exception.DeletedAt;

        context.Response.StatusCode = StatusCodes.Status410Gone;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problemDetails, context.RequestAborted);
    }

    private static async Task HandleConflictExceptionAsync(
        HttpContext context,
        ConflictException exception
    )
    {
        var problemDetails = new ProblemDetails
        {
            Type = $"https://httpstatuses.com/{StatusCodes.Status409Conflict}",
            Title = "Conflict",
            Detail = exception.Message,
            Status = StatusCodes.Status409Conflict,
            Instance = context.Request.Path,
        };
        if (exception is HeroAlreadyInSessionException heroConflict)
            problemDetails.Extensions["activeSessionId"] = heroConflict.ActiveSessionId;

        context.Response.StatusCode = StatusCodes.Status409Conflict;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problemDetails, context.RequestAborted);
    }

    private static async Task WriteProblemDetailsAsync(
        HttpContext context,
        string detail,
        string title,
        int status
    )
    {
        var problemDetails = new ProblemDetails
        {
            Type = $"https://httpstatuses.com/{status}",
            Title = title,
            Detail = detail,
            Status = status,
            Instance = context.Request.Path,
        };

        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problemDetails, context.RequestAborted);
    }

    private static string ToCamelCase(string propertyName)
    {
        if (string.IsNullOrEmpty(propertyName) || char.IsLower(propertyName[0]))
        {
            return propertyName;
        }

        return char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        var problemDetails = new ProblemDetails
        {
            Type = "https://httpstatuses.com/500",
            Title = "Internal server error",
            Detail = environment.IsDevelopment() ? exception.Message : null,
            Status = StatusCodes.Status500InternalServerError,
            Instance = context.Request.Path,
        };

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problemDetails, context.RequestAborted);
    }
}
