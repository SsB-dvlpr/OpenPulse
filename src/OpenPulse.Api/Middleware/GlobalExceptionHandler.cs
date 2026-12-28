using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OpenPulse.Application.Common.Exceptions;
using OpenPulse.Domain.Common;

namespace OpenPulse.Api.Middleware;

/// <summary>
/// Centralized exception handler converting domain, validation, auth, and unexpected exceptions
/// into standardized RFC 7807 ProblemDetails (`application/problem+json`) responses.
/// </summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        var problemDetails = exception switch
        {
            AppValidationException validationEx => CreateValidationProblem(httpContext, validationEx, traceId),
            DomainException domainEx => CreateProblem(
                httpContext,
                StatusCodes.Status400BadRequest,
                "https://openpulse.dev/errors/domain-rule-violation",
                "Domain rule violation.",
                domainEx.Message,
                traceId),
            BadHttpRequestException badRequestEx => CreateProblem(
                httpContext,
                StatusCodes.Status400BadRequest,
                "https://openpulse.dev/errors/bad-request",
                "Malformed request payload.",
                badRequestEx.Message,
                traceId),
            UnauthorizedException unauthorizedEx => CreateProblem(
                httpContext,
                StatusCodes.Status401Unauthorized,
                "https://openpulse.dev/errors/unauthorized",
                "Unauthorized.",
                unauthorizedEx.Message,
                traceId),
            NotFoundException notFoundEx => CreateProblem(
                httpContext,
                StatusCodes.Status404NotFound,
                "https://openpulse.dev/errors/not-found",
                "Resource not found.",
                notFoundEx.Message,
                traceId),
            DbUpdateConcurrencyException => CreateProblem(
                httpContext,
                StatusCodes.Status409Conflict,
                "https://openpulse.dev/errors/conflict",
                "Resource conflict.",
                "The resource changed during this request. Refresh and try again.",
                traceId),
            ConflictException conflictEx => CreateProblem(
                httpContext,
                StatusCodes.Status409Conflict,
                "https://openpulse.dev/errors/conflict",
                "Resource conflict.",
                conflictEx.Message,
                traceId),
            _ => HandleUnexpectedException(httpContext, exception, traceId)
        };

        httpContext.Response.StatusCode = problemDetails.Status ?? StatusCodes.Status500InternalServerError;

        await httpContext.Response.WriteAsJsonAsync(
            problemDetails,
            options: null,
            contentType: "application/problem+json; charset=utf-8",
            cancellationToken: cancellationToken);
        return true;
    }

    private static ProblemDetails CreateValidationProblem(
        HttpContext httpContext,
        AppValidationException exception,
        string traceId)
    {
        var problem = new ProblemDetails
        {
            Type = "https://openpulse.dev/errors/validation-failed",
            Title = "One or more validation errors occurred.",
            Status = StatusCodes.Status400BadRequest,
            Instance = httpContext.Request.Path
        };

        problem.Extensions["traceId"] = traceId;
        problem.Extensions["errors"] = exception.Errors;
        return problem;
    }

    private static ProblemDetails CreateProblem(
        HttpContext httpContext,
        int statusCode,
        string type,
        string title,
        string detail,
        string traceId)
    {
        var problem = new ProblemDetails
        {
            Type = type,
            Title = title,
            Status = statusCode,
            Detail = detail,
            Instance = httpContext.Request.Path
        };

        problem.Extensions["traceId"] = traceId;
        return problem;
    }

    private ProblemDetails HandleUnexpectedException(
        HttpContext httpContext,
        Exception exception,
        string traceId)
    {
        logger.LogError(
            exception,
            "Unhandled exception on {Method} {Path} (TraceId: {TraceId})",
            httpContext.Request.Method,
            httpContext.Request.Path,
            traceId);

        return CreateProblem(
            httpContext,
            StatusCodes.Status500InternalServerError,
            "https://openpulse.dev/errors/internal-server-error",
            "An unexpected error occurred.",
            "Please try again later or inspect server logs using the traceId.",
            traceId);
    }
}
