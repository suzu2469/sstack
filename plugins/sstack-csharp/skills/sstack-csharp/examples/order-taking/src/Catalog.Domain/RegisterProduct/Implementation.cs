using System.Diagnostics;
using Catalog.Domain.Common;
using SharedKernel;

namespace Catalog.Domain.RegisterProduct;

// Authorize → Validate → EnsureUnique → Save（まだ登録されていないときだけ追加）→ ProductRegistered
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

            // ステップ4: 保存する。クエリ式の中では await できないので、BindAsync で続ける
            return await registrable.BindAsync(async product => ToRegistered(product, await saveProduct(product)));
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

    // ステップ3: ふつうの重複は、保存の前にここで分かる
    private static Result<CatalogProductCode, RegisterProductError> EnsureUnique(
        ProductCodeExists productCodeExists, CatalogProductCode code) =>
        productCodeExists(code)
            ? new Err<RegisterProductError>(new DuplicateProductCode(code.Value))
            : new Ok<CatalogProductCode>(code);

    // ステップ4の答え: 追加できたら登録した。ステップ3の後に、同時に進んだ登録が同じ製品コードを先に保存していたら、
    // ステップ3と同じ「登録済みの製品コード」で終わる（何も保存しておらず、イベントも出さない）
    private static Result<ProductRegistered, RegisterProductError> ToRegistered(Product product, SaveProductResult saved) =>
        saved switch
        {
            ProductAdded => new Ok<ProductRegistered>(new ProductRegistered(product)),
            ProductCodeTaken => new Err<RegisterProductError>(new DuplicateProductCode(product.Code.Value)),
            null => throw new UnreachableException(),
        };
}
