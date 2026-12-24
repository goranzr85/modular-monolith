namespace Modular.Orders;

internal sealed class UnpublishedEvent
{
    public Guid Id { get; set; }
    public required string EventType { get; set; }
    public required string Error { get; set; }
}
