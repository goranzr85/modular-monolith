namespace Modular.Catalog.UseCases.Change;

internal sealed record ChangeProductRequest(string Name, string Description, decimal Price, long Version)
{
}