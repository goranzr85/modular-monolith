namespace Modular.Common.Events;

public interface IOrderMessage
{
    Guid OrderId { get; }
}
