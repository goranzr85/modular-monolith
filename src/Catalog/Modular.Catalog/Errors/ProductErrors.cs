using ErrorOr;

namespace Modular.Catalog.Errors;

public static class ProductErrors
{
    public static Error ProductNotFound(string sku) =>
        Error.NotFound("Product.NotFound", $"Product with SKU '{sku}' was not found.");

    public static Error ProductAlreadyExists(string sku) =>
        Error.Conflict("Product.AlreadyExists", $"Product with SKU '{sku}' already exists.");

    public static Error ProductChangedByOthers(string sku) =>
        Error.Conflict("Product.VersionConflict", $"Product with SKU '{sku}' was changed by somebody else. Load it again.");

    public static Error ImageNotFound(string sku) =>
        Error.NotFound("Product.ImageNotFound", $"Product with SKU '{sku}' has no image.");

    public static Error NotAnImage() => Error.Validation("Product.NotAnImage", "The file is not a JPEG, PNG or WebP image.");

    public static Error ImageTooLarge() => Error.Validation("Product.ImageTooLarge", "The image can be at most 1 MB.");

    public static Error ProductNotCreated(string sku) => Error.Failure("Product.Failure", $"Creating product with SKU '{sku}' failed.");

    public static Error InvalidSku() => Error.Validation("Product.InvalidSku", "SKU is not valid.");

    public static Error InvalidName() => Error.Validation("Product.InvalidName", "Name is not valid.");

    public static Error InvalidDescription() => Error.Validation("Product.InvalidDescription", "Description is not valid.");

    public static Error InvalidPrice() => Error.Validation("Product.InvalidPrice", "Price is not valid.");
}
