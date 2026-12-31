namespace ShippingErp.Shipments.Domain;

internal static class UtcDateTime
{
    /// <summary>Converts to UTC. A value sent without an offset is taken to be UTC already.</summary>
    public static DateTime AsUtc(this DateTime value) =>
        value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();
}
