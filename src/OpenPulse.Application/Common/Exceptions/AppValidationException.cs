namespace OpenPulse.Application.Common.Exceptions;

public sealed class AppValidationException : Exception
{
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public AppValidationException(IDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.")
    {
        Errors = new Dictionary<string, string[]>(errors);
    }

    public static AppValidationException FromFluentFailures(
        IEnumerable<FluentValidation.Results.ValidationFailure> failures)
    {
        var grouped = failures
            .GroupBy(f => ToCamelCase(f.PropertyName))
            .ToDictionary(
                group => group.Key,
                group => group.Select(f => f.ErrorMessage).Distinct().ToArray());

        return new AppValidationException(grouped);
    }

    private static string ToCamelCase(string propertyName)
    {
        if (string.IsNullOrEmpty(propertyName) || char.IsLower(propertyName[0]))
        {
            return propertyName;
        }

        return char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
    }
}
