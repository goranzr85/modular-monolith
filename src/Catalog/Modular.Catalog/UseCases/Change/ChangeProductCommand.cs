using ErrorOr;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Modular.Catalog.Errors;
using Modular.Common;

namespace Modular.Catalog.UseCases.Change;

internal sealed class ChangeProductCommandValidator : AbstractValidator<ChangeProductCommand>
{
    public ChangeProductCommandValidator()
    {
        RuleFor(x => x.Sku).NotEmpty();
        RuleFor(x => x.Name).ValidName();
        RuleFor(x => x.Description).NotEmpty();
        RuleFor(x => x.Price).ValidPrice();
    }
}

internal sealed record ChangeProductCommand(string Sku, string Name, string Description, decimal Price, long Version)
{
}

internal sealed class ChangeProductCommandHandler
{
    private readonly CatalogDbContext _catalogDbContext;
    private readonly IValidator<ChangeProductCommand> _validator;

    public ChangeProductCommandHandler(CatalogDbContext catalogDbContext, IValidator<ChangeProductCommand> validator)
    {
        _catalogDbContext = catalogDbContext;
        _validator = validator;
    }

    public async Task<ErrorOr<Unit>> Handle(ChangeProductCommand request, CancellationToken cancellationToken)
    {
        List<Error> validationErrors = await _validator.GetValidationErrorsAsync(request, cancellationToken);

        if (validationErrors.Count > 0)
        {
            return validationErrors;
        }

        Product? product = await _catalogDbContext.Products
            .FirstOrDefaultAsync(p => p.Sku == request.Sku, cancellationToken);

        if (product is null)
        {
            return ProductErrors.ProductNotFound(request.Sku);
        }

        if (product.Version != request.Version)
        {
            return ProductErrors.ProductChangedByOthers(request.Sku);
        }

        ErrorOr<Price> priceResult = Price.Create(request.Price);

        if (priceResult.IsError)
        {
            return priceResult.FirstError;
        }

        product.Change(request.Name, request.Description, priceResult.Value);

        try
        {
            await _catalogDbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ProductErrors.ProductChangedByOthers(request.Sku);
        }

        return Unit.Value;
    }
}