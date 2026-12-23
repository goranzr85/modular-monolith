namespace Modular.Warehouse;

internal sealed class UnpublishedEvent
{
    public Guid Id { get; set; }
    public required string EventType { get; set; }
    public required string Error { get; set; }
}
