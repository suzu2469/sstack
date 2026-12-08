// 製品を登録する（RegisterProduct）の形式仕様
//
// 流れの説明は register-product.md。型・ステップ・イベントの名前は、文書の括弧の中と実装の型にそろえる。
// 検査（このフォルダーで実行する）:
//   quint typecheck register-product.qnt
//   quint test register-product.qnt
//   quint run register-product.qnt --max-steps=5 --max-samples=3000
//
// 仕様に書いたこと / 書かなかったこと:
// - 文字列の形式・文字数（製品コードの「W + 数字4桁」、製品名の100文字以内など）は Quint では書けない。制約付きの型（文書の data）が
//   受け持つので、ここでは「形式が正しいか」だけを区別する（MalformedProductCode、MalformedName）。
// - 製品コードは、ウィジェットなら WidgetCode(数字4桁)、ギズモなら GizmoCode(数字3桁) で表す。
// - 単価は 0.01 単位の整数で表す（0〜1000 → 0〜100000）。
// - 前提: 製品コードが登録済みかの確認（ProductCodeExists）と保存（SaveProduct）は、1つの遷移（1つのトランザクション）で行う。
//   同じ製品コードの登録が同時に2つ進む場合は、このお手本では書いていない。
// - 前提: ProductRegistered は、製品の保存と同じ遷移で出す（events に残す）。受け取る側（検索インデックスの更新など）は
//   このお手本にはない。
module registerProduct {

  type Result[ok, err] = Ok(ok) | Err(err)

  // =====================================================================
  // データ（data）
  // =====================================================================

  type UserId = int

  /// 操作する人（Actor）= 匿名 OR 顧客（ユーザー ID） OR カタログ管理者（ユーザー ID）
  type Actor = Anonymous | Customer(UserId) | CatalogAdmin(UserId)

  /// 製品コード（CatalogProductCode）= W + 数字4桁 OR G + 数字3桁（中身は数字の部分）
  type CatalogProductCode = WidgetCode(int) | GizmoCode(int)

  /// 外から来た製品コード。形式が正しければ製品コードとして読める
  type UnvalidatedProductCode = ProductCodeText(CatalogProductCode) | MalformedProductCode

  /// 製品名（ProductName。100文字以内）
  type ProductName = str

  /// 外から来た製品名。形式が正しければ（空でなく、100文字以内）製品名として読める
  type UnvalidatedProductName = NameText(ProductName) | MalformedName

  /// 公開範囲（ProductVisibility）= 公開中（Published）OR 非公開（Hidden）
  type ProductVisibility = Published | Hidden

  /// 未検証の製品（UnvalidatedProduct）。単価は 0.01 単位。publish が true なら公開中で登録する
  type UnvalidatedProduct = {
    productCode: UnvalidatedProductCode,
    name: UnvalidatedProductName,
    unitPrice: int,
    publish: bool,
  }

  /// 入力: 操作する人 AND 未検証の製品（RegisterProductCommand）
  type RegisterProductCommand = { actor: Actor, product: UnvalidatedProduct }

  /// 製品（Product）= 製品コード AND 製品名 AND 単価 AND 公開範囲
  type Product = { code: CatalogProductCode, name: ProductName, unitPrice: int, visibility: ProductVisibility }

  /// 成功: 製品を登録した（ProductRegistered）。登録した製品を持つ
  type ProductRegistered = { product: Product }

  /// 失敗: 権限がない（NotAuthorized）OR 検証エラー（ValidationError）OR 登録済みの製品コード（DuplicateProductCode）
  type RegisterProductError = NotAuthorized | ValidationError | DuplicateProductCode

  pure val MIN_UNIT_PRICE = 0
  pure val MAX_UNIT_PRICE = 100000

  // =====================================================================
  // 依存（I/O）。ワークフローの外の世界が答える
  // =====================================================================

  type Dependencies = {
    // 製品コードが登録済みか（ProductCodeExists。保存先の製品を見る）
    registeredCodes: Set[CatalogProductCode],
  }

  // =====================================================================
  // ステップ（substep）。文書と同じ名前・同じ順番
  // =====================================================================

  /// 製品を登録・変更できるのはカタログ管理者だけ（ProductAccessPolicy.canManageProducts）
  pure def canManageProducts(actor: Actor): bool =
    match actor {
      | CatalogAdmin(_) => true
      | Customer(_) => false
      | Anonymous => false
    }

  /// ステップ1: 権限を確かめる。カタログ管理者でなければ権限がない
  pure def authorize(actor: Actor): Result[Actor, RegisterProductError] =
    if (canManageProducts(actor)) Ok(actor) else Err(NotAuthorized)

  /// ステップ2: 製品を検証する。製品コード → 製品名 → 単価（0〜1000）の順に確かめる
  pure def validateProduct(input: UnvalidatedProduct): Result[Product, RegisterProductError] =
    match input.productCode {
      | MalformedProductCode => Err(ValidationError)
      | ProductCodeText(code) => match input.name {
        | MalformedName => Err(ValidationError)
        | NameText(name) =>
          if (MIN_UNIT_PRICE <= input.unitPrice and input.unitPrice <= MAX_UNIT_PRICE)
            Ok({ code: code, name: name, unitPrice: input.unitPrice, visibility: if (input.publish) Published else Hidden })
          else Err(ValidationError)
      }
    }

  /// ステップ3: 製品コードが登録済みでないかを確かめる（ProductCodeExists）
  pure def ensureUnique(deps: Dependencies, product: Product): Result[Product, RegisterProductError] =
    if (deps.registeredCodes.contains(product.code)) Err(DuplicateProductCode) else Ok(product)

  /// 製品を登録する（RegisterProduct）: 権限 → 検証 → 重複の確認。保存する製品を ProductRegistered にして返す
  pure def registerProduct(deps: Dependencies, command: RegisterProductCommand): Result[ProductRegistered, RegisterProductError] =
    match authorize(command.actor) {
      | Err(error) => Err(error)
      | Ok(_) => match validateProduct(command.product) {
        | Err(error) => Err(error)
        | Ok(product) => match ensureUnique(deps, product) {
          | Err(error) => Err(error)
          | Ok(unique) => Ok({ product: unique })
        }
      }
    }

  // =====================================================================
  // 保存される状態（ステップ4: SaveProduct が製品を書き込み、同じ遷移で ProductRegistered を出す）
  // =====================================================================

  /// 保存した製品（製品コードで引ける）
  var products: CatalogProductCode -> Product
  /// 出したイベント（ProductRegistered）
  var events: List[ProductRegistered]

  // 検査のための記録（実装にはない）: 直前の実行（入力と結果）と、実行する前の状態
  type LastRun =
    | NotRunYet
    | Ran({ command: RegisterProductCommand, result: Result[ProductRegistered, RegisterProductError] })
  var lastRun: LastRun
  var productsBefore: CatalogProductCode -> Product
  var eventsBefore: List[ProductRegistered]

  action init = all {
    products' = Map(),
    events' = [],
    lastRun' = NotRunYet,
    productsBefore' = Map(),
    eventsBefore' = [],
  }

  /// 1回の実行。製品コードが登録済みかは保存先に聞く。成功なら製品を保存し（SaveProduct）、ProductRegistered を出す。
  /// 失敗なら何も保存しない
  action runRegisterProduct(command: RegisterProductCommand): bool =
    val result = registerProduct({ registeredCodes: products.keys() }, command)
    all {
      productsBefore' = products,
      eventsBefore' = events,
      lastRun' = Ran({ command: command, result: result }),
      match result {
        | Ok(registered) => all {
          products' = products.put(registered.product.code, registered.product),
          events' = events.append(registered),
        }
        | Err(_) => all {
          products' = products,
          events' = events,
        }
      },
    }

  // =====================================================================
  // 検査で使う世界（操作する人、入力の候補）
  // =====================================================================

  pure val ACTORS: Set[Actor] = Set(Anonymous, Customer(1), CatalogAdmin(2))
  pure val PRODUCT_CODES: Set[UnvalidatedProductCode] = Set(
    ProductCodeText(WidgetCode(1234)),
    ProductCodeText(WidgetCode(5678)),
    ProductCodeText(GizmoCode(123)),
    MalformedProductCode,
  )
  pure val NAMES: Set[UnvalidatedProductName] = Set(NameText("ウィジェット（小）"), NameText("ギズモ"), MalformedName)
  pure val UNIT_PRICES: Set[int] = Set(-1, 0, 350, 100000, 100001)

  action step = {
    nondet actor = ACTORS.oneOf()
    nondet productCode = PRODUCT_CODES.oneOf()
    nondet name = NAMES.oneOf()
    nondet unitPrice = UNIT_PRICES.oneOf()
    nondet publish = Set(true, false).oneOf()
    runRegisterProduct({
      actor: actor,
      product: { productCode: productCode, name: name, unitPrice: unitPrice, publish: publish },
    })
  }

  // =====================================================================
  // 守る性質（invariant）。業務ルールと「失敗したら何も保存しない」
  // =====================================================================

  /// 直前の実行の結果が、これだったか
  def lastResultIs(expected: Result[ProductRegistered, RegisterProductError]): bool =
    match lastRun {
      | Ran(execution) => execution.result == expected
      | NotRunYet => false
    }

  /// カタログ管理者でなければ、入力が何であっても「権限がない」で終わる（権限は最初のステップで確かめる）
  invariant onlyCatalogAdminsMayRegister =
    match lastRun {
      | Ran(execution) => match execution.command.actor {
        | CatalogAdmin(_) => true
        | Customer(_) => execution.result == Err(NotAuthorized)
        | Anonymous => execution.result == Err(NotAuthorized)
      }
      | NotRunYet => true
    }

  /// 権限がない・検証エラー・登録済みの製品コードなら、製品もイベントも保存しない
  invariant failureSavesNothing =
    match lastRun {
      | Ran(execution) => match execution.result {
        | Err(_) => products == productsBefore and events == eventsBefore
        | Ok(_) => true
      }
      | NotRunYet => true
    }

  /// 製品コードは重複しない: 登録済みの製品は、あとの登録で書き換わらない
  invariant registeredProductIsNeverReplaced =
    productsBefore.keys().forall(code =>
      products.keys().contains(code) and products.get(code) == productsBefore.get(code)
    )

  /// 保存した製品の単価は 0〜1000
  invariant savedUnitPricesAreInRange =
    products.keys().forall(code =>
      MIN_UNIT_PRICE <= products.get(code).unitPrice and products.get(code).unitPrice <= MAX_UNIT_PRICE
    )

  /// 保存した製品ごとに ProductRegistered が1つだけ出ていて、中身は保存した製品と同じ
  invariant everySavedProductIsAnnouncedOnce =
    products.keys().forall(code =>
      events.select(event => event.product == products.get(code)).length() == 1
    )

  /// 保存していない製品の ProductRegistered は出さない
  invariant noEventWithoutSavedProduct =
    events.foldl(true, (ok, event) =>
      ok and products.keys().contains(event.product.code) and products.get(event.product.code) == event.product
    )

  // 検査で一度は通ってほしい結果（quint run が、それぞれに届いた実行の数を数える）
  observation registered = match lastRun {
    | Ran(execution) => match execution.result {
      | Ok(_) => true
      | Err(_) => false
    }
    | NotRunYet => false
  }
  observation rejectedAsNotAuthorized = lastResultIs(Err(NotAuthorized))
  observation rejectedByValidation = lastResultIs(Err(ValidationError))
  observation rejectedAsDuplicate = lastResultIs(Err(DuplicateProductCode))

  // =====================================================================
  // シナリオ（run）。文書の成功と失敗ごとに1つ。同じ場合を単体テストにも書く
  // =====================================================================

  pure val ADMIN: Actor = CatalogAdmin(2)
  pure val NEW_PRODUCT: UnvalidatedProduct = {
    productCode: ProductCodeText(WidgetCode(9999)),
    name: NameText("新しいウィジェット"),
    unitPrice: 1200,
    publish: false,
  }
  pure val NEW_PRODUCT_SAVED: Product = {
    code: WidgetCode(9999),
    name: "新しいウィジェット",
    unitPrice: 1200,
    visibility: Hidden,
  }

  /// カタログ管理者なら登録でき、製品が保存されて ProductRegistered を1つ出す
  run catalogAdminRegistersProductTest =
    init
      .then(runRegisterProduct({ actor: ADMIN, product: NEW_PRODUCT }))
      .expect(and {
        lastResultIs(Ok({ product: NEW_PRODUCT_SAVED })),
        products == Map(WidgetCode(9999) -> NEW_PRODUCT_SAVED),
        events == [{ product: NEW_PRODUCT_SAVED }],
      })

  /// publish なら公開中で登録する
  run publishedProductIsRegisteredAsPublishedTest =
    init
      .then(runRegisterProduct({ actor: ADMIN, product: { ...NEW_PRODUCT, publish: true } }))
      .expect(lastResultIs(Ok({ product: { ...NEW_PRODUCT_SAVED, visibility: Published } })))

  /// 顧客は登録できず、何も保存しない
  run customerIsNotAuthorizedTest =
    init
      .then(runRegisterProduct({ actor: Customer(1), product: NEW_PRODUCT }))
      .expect(and { lastResultIs(Err(NotAuthorized)), products == Map(), events == [] })

  /// 匿名なら、入力が正しくなくても「権限がない」で終わる（権限が最初のステップ）
  run anonymousWithMalformedInputIsNotAuthorizedTest =
    init
      .then(runRegisterProduct({ actor: Anonymous, product: { ...NEW_PRODUCT, productCode: MalformedProductCode } }))
      .expect(lastResultIs(Err(NotAuthorized)))

  /// 製品コードの形式が正しくなければ検証エラーで、何も保存しない
  run malformedProductCodeIsValidationErrorTest =
    init
      .then(runRegisterProduct({ actor: ADMIN, product: { ...NEW_PRODUCT, productCode: MalformedProductCode } }))
      .expect(and { lastResultIs(Err(ValidationError)), products == Map(), events == [] })

  /// 製品名が空か100文字を超えたら検証エラー
  run malformedNameIsValidationErrorTest =
    init
      .then(runRegisterProduct({ actor: ADMIN, product: { ...NEW_PRODUCT, name: MalformedName } }))
      .expect(lastResultIs(Err(ValidationError)))

  /// 単価が 1000 を超えたら検証エラー
  run unitPriceOverLimitIsValidationErrorTest =
    init
      .then(runRegisterProduct({ actor: ADMIN, product: { ...NEW_PRODUCT, unitPrice: 100001 } }))
      .expect(lastResultIs(Err(ValidationError)))

  /// 登録済みの製品コードは登録できず、前の製品もイベントもそのまま
  run duplicateProductCodeIsRejectedTest =
    init
      .then(runRegisterProduct({ actor: ADMIN, product: NEW_PRODUCT }))
      .then(runRegisterProduct({ actor: ADMIN, product: { ...NEW_PRODUCT, name: NameText("別のウィジェット"), publish: true } }))
      .expect(and {
        lastResultIs(Err(DuplicateProductCode)),
        products == Map(WidgetCode(9999) -> NEW_PRODUCT_SAVED),
        events == [{ product: NEW_PRODUCT_SAVED }],
      })
}
