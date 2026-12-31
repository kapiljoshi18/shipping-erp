namespace ShippingErp.Shipments.Domain;

/// <summary>Collects every field error so a caller can fix them all in one round trip.</summary>
internal sealed class ValidationErrors
{
    private readonly Dictionary<string, List<string>> _errors = [];

    public void Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var messages))
        {
            _errors[field] = messages = [];
        }

        messages.Add(message);
    }

    public void AddIf(bool condition, string field, string message)
    {
        if (condition)
        {
            Add(field, message);
        }
    }

    /// <summary>Trims <paramref name="value"/> and checks that it is present and not too long.</summary>
    public string RequiredText(string? value, string field, int maxLength)
    {
        var text = value?.Trim() ?? string.Empty;
        AddIf(text.Length == 0, field, "This field is required.");
        AddIf(text.Length > maxLength, field, $"Must be {maxLength} characters or fewer.");
        return text;
    }

    public void ThrowIfAny()
    {
        if (_errors.Count > 0)
        {
            throw new ShipmentValidationException(_errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }
    }
}
