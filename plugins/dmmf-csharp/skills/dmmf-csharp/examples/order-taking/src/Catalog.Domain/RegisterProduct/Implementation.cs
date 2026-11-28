using Catalog.Domain.Common;
using SharedKernel;

namespace Catalog.Domain.RegisterProduct;

// Authorize → Validate → EnsureUnique → Save → ProductRegistered
public static class RegisterProductImplementation
{
    public static RegisterProductWorkflow Create(ProductCodeExists productCodeExists, SaveProduct saveProduct) =>
        async command =>
        {
            var registrable =
                from admin in Authorize(command.Actor)
                from product in ValidateProduct(command.Product).MapError(e => (RegisterProductError)e)
                from code in EnsureUnique(productCodeExists, product.Code)
                select product;

            return await registrable.MapAsync(async product =>
            {
                await saveProduct(product);
                return new ProductRegistered(product);
            });
        };

    // 権限の確認は業務ルールなので、ワークフローの最初のステップにする
    private static Result<Actor, RegisterProductError> Authorize(Actor actor) =>
        ProductAccessPolicy.CanManageProducts(actor)
            ? new Ok<Actor>(actor)
            : new Err<RegisterProductError>(new NotAuthorized("製品を登録できるのはカタログ管理者だけです"));

    private static Result<Product, ValidationError> ValidateProduct(UnvalidatedProduct input) =>
        from code in CatalogProductCode.Create("ProductCode", input.ProductCode)
        from name in ProductName.Create("Name", input.Name)
        from unitPrice in UnitPrice.Create("UnitPrice", input.UnitPrice)
        select new Product(code, name, unitPrice, ToVisibility(input.Publish));

    private static ProductVisibility ToVisibility(bool publish) =>
        publish ? new Published() : new Hidden();

    private static Result<CatalogProductCode, RegisterProductError> EnsureUnique(
        ProductCodeExists productCodeExists, CatalogProductCode code) =>
        productCodeExists(code)
            ? new Err<RegisterProductError>(new DuplicateProductCode(code.Value))
            : new Ok<CatalogProductCode>(code);
}
