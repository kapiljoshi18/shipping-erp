namespace ShippingErp.Shipments.Domain;

public enum ShipmentStatus
{
    Draft = 1,
    Booked,
    InTransit,
    CustomsClearance,
    Delivered,
    Closed,
    Cancelled,
}
