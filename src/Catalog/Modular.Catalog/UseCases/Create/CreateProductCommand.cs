using ErrorOr;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Modular.Catalog.Errors;
using Modular.Common;
using Npgsql;

namespace Modular.Catalog.UseCases.Create;

internal sealed class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator()
    {
        RuleFor(x => x.Sku).ValidSku();
        RuleFor(x => x.Name).ValidName();
        RuleFor(x => x.Description).NotEmpty();
        RuleFor(x => x.Price).ValidPrice();
    }
}

internal sealed record CreateProductCommand(string Sku, string Name, string Description, decimal Price)
{
}

internal sealed class CreateProductCommandHandler
{
    private readonly CatalogDbContext _catalogDbContext;
    private readonly ILogger<CreateProductCommandHandler> _logger;

    private readonly IValidator<CreateProductCommand> _validator;

    public CreateProductCommandHandler(CatalogDbContext catalogDbContext, ILogger<CreateProductCommandHandler> logger,
        IValidator<CreateProductCommand> validator)
    {
        _validator = validator;
        _catalogDbContext = catalogDbContext;
        _logger = logger;
    }

    public async Task<ErrorOr<Unit>> Handle(CreateProductCommand request, CancellationToken cancellationToken)
    {
        List<Error> validationErrors = await _validator.GetValidationErrorsAsync(request, cancellationToken);

        if (validationErrors.Count > 0)
        {
            return validationErrors;
        }

        try
        {
            Product? product = await _catalogDbContext.Products
                .FirstOrDefaultAsync(p => p.Sku == request.Sku, cancellationToken);

            if (product is not null)
            {
                return ProductErrors.ProductAlreadyExists(request.Sku);
            }

            ErrorOr<Price> priceResult = Price.Create(request.Price);

            if (priceResult.IsError)
            {
                return priceResult.FirstError;
            }

            ErrorOr<Product> productResult = Product.Create(request.Sku, request.Name, request.Description, priceResult.Value);

            if (productResult.IsError)
            {
                return productResult.FirstError;
            }

            product = productResult.Value;

            await _catalogDbContext.Products.AddAsync(product, cancellationToken);
            await _catalogDbContext.SaveChangesAsync(cancellationToken);

            return Unit.Value;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return ProductErrors.ProductAlreadyExists(request.Sku);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Creating product {@Product} failed.", request);
            return ProductErrors.ProductNotCreated(request.Sku);
        }
    }
}