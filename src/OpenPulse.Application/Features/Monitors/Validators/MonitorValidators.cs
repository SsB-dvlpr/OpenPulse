using FluentValidation;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Application.Features.Monitors.DTOs;
using OpenPulse.Domain.Common;

namespace OpenPulse.Application.Features.Monitors.Validators;

public sealed class CreateMonitorRequestValidator : AbstractValidator<CreateMonitorRequest>
{
    public CreateMonitorRequestValidator(ISsrfUrlValidator ssrfValidator)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Monitor name is required.")
            .MaximumLength(MonitoringConstraints.MaxMonitorNameLength);

        RuleFor(x => x.Url)
            .NotEmpty().WithMessage("Monitor URL is required.")
            .MaximumLength(MonitoringConstraints.MaxUrlLength)
            .Custom((url, context) =>
            {
                if (string.IsNullOrWhiteSpace(url))
                {
                    return;
                }

                var result = ssrfValidator.Validate(url);
                if (!result.IsAllowed)
                {
                    context.AddFailure(result.Reason ?? "URL is blocked by SSRF security policy.");
                }
            });

        RuleFor(x => x.HttpMethod)
            .NotEmpty().WithMessage("HTTP method is required.")
            .Must(MonitorValidatorHelpers.IsSupportedHttpMethod)
            .WithMessage("Only GET and HEAD HTTP methods are supported.");

        RuleFor(x => x.IntervalSeconds)
            .InclusiveBetween(MonitoringConstraints.MinIntervalSeconds, MonitoringConstraints.MaxIntervalSeconds)
            .WithMessage($"Check interval must be between {MonitoringConstraints.MinIntervalSeconds} and {MonitoringConstraints.MaxIntervalSeconds} seconds.");

        When(x => x.TimeoutSeconds.HasValue, () =>
        {
            RuleFor(x => x.TimeoutSeconds!.Value)
                .InclusiveBetween(MonitoringConstraints.MinTimeoutSeconds, MonitoringConstraints.MaxTimeoutSeconds)
                .WithMessage($"Timeout must be between {MonitoringConstraints.MinTimeoutSeconds} and {MonitoringConstraints.MaxTimeoutSeconds} seconds.");
        });
    }
}

public sealed class UpdateMonitorRequestValidator : AbstractValidator<UpdateMonitorRequest>
{
    public UpdateMonitorRequestValidator(ISsrfUrlValidator ssrfValidator)
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Monitor name is required.")
            .MaximumLength(MonitoringConstraints.MaxMonitorNameLength);

        RuleFor(x => x.Url)
            .NotEmpty().WithMessage("Monitor URL is required.")
            .MaximumLength(MonitoringConstraints.MaxUrlLength)
            .Custom((url, context) =>
            {
                if (string.IsNullOrWhiteSpace(url))
                {
                    return;
                }

                var result = ssrfValidator.Validate(url);
                if (!result.IsAllowed)
                {
                    context.AddFailure(result.Reason ?? "URL is blocked by SSRF security policy.");
                }
            });

        RuleFor(x => x.HttpMethod)
            .NotEmpty().WithMessage("HTTP method is required.")
            .Must(MonitorValidatorHelpers.IsSupportedHttpMethod)
            .WithMessage("Only GET and HEAD HTTP methods are supported.");

        RuleFor(x => x.IntervalSeconds)
            .InclusiveBetween(MonitoringConstraints.MinIntervalSeconds, MonitoringConstraints.MaxIntervalSeconds)
            .WithMessage($"Check interval must be between {MonitoringConstraints.MinIntervalSeconds} and {MonitoringConstraints.MaxIntervalSeconds} seconds.");

        When(x => x.TimeoutSeconds.HasValue, () =>
        {
            RuleFor(x => x.TimeoutSeconds!.Value)
                .InclusiveBetween(MonitoringConstraints.MinTimeoutSeconds, MonitoringConstraints.MaxTimeoutSeconds)
                .WithMessage($"Timeout must be between {MonitoringConstraints.MinTimeoutSeconds} and {MonitoringConstraints.MaxTimeoutSeconds} seconds.");
        });
    }
}

internal static class MonitorValidatorHelpers
{
    public static bool IsSupportedHttpMethod(string? method) =>
        string.Equals(method?.Trim(), "GET", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(method?.Trim(), "HEAD", StringComparison.OrdinalIgnoreCase);
}
