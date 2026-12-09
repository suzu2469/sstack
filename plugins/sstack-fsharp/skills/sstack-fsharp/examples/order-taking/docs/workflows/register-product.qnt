// 製品を登録する（RegisterProduct）の形式仕様
//
// 流れの説明は register-product.md。型・ステップ・イベントの名前は、文書の括弧の中と実装の型にそろえる。
// 検査（このフォルダーで実行する）:
//   quint typecheck register-product.qnt
//   quint test register-product.qnt
//   quint run register-product.qnt --max-steps=5 --max-samples=3000
//
// 同時に進む登録について:
// - 1回の登録を2つの遷移に分ける。確かめる（ステップ1〜3。checkRegistration）と、保存する（ステップ4。saveRegistration）。
//   間に別の登録の遷移が入れるので、同じ製品コードの登録が同時に2つ進む場合を検査できる。
// - 保存（SaveProduct）は「製品コードがまだ登録されていないときだけ追加する」。実装では DB の主キー（一意制約）が守る。
//   上書きする保存にすると、2つの登録が入り交じったときに registeredProductIsNeverReplaced が破れる。
// - 検査では、同時に進む登録を2つまでにする（REQUEST_IDS）。上書きは2つで起きるので、それで足りる。
//
// 仕様に書いたこと / 書かなかったこと:
// - 文字列の形式・文字数（製品コードの「W + 数字4桁」、製品名の100文字以内など）は Quint では書けない。制約付きの型（文書の data）が
//   受け持つので、ここでは「形式が正しいか」だけを区別する（MalformedProductCode、MalformedName）。
// - 製品コードは、ウィジェットなら WidgetCode(数字4桁)、ギズモなら GizmoCode(数字3桁) で表す。
// - 単価は 0.01 単位の整数で表す（0〜1000 → 0〜100000）。
// - 前提: ProductRegistered は、製品の保存と同じ遷移で出す（events に残す）。受け取る側（検索インデックスの更新など）は
//   このお手本にはない。
// - 前提: 確かめた後、保存の前に落ちた登録は、実行中のまま残る。何も保存していないので、守る性質には関わらない。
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

  /// 製品を登録する（RegisterProduct）のステップ1〜3: 権限 → 検証 → 重複の確認。保存する製品か、失敗を返す
  pure def registerProduct(deps: Dependencies, command: RegisterProductCommand): Result[Product, RegisterProductError] =
    match authorize(command.actor) {
      | Err(error) => Err(error)
      | Ok(_) => match validateProduct(command.product) {
        | Err(error) => Err(error)
        | Ok(product) => ensureUnique(deps, product)
      }
    }

  /// ステップ4: 製品を保存する（SaveProduct）。製品コードがまだ登録されていないときだけ追加する。
  /// 登録済みなら（ステップ3の後で、同時に進んだ登録が先に保存した）、登録済みの製品コードで、何も変えない。
  /// 実装では DB の主キー（一意制約）がこの判定をする
  pure def saveProduct(
    saved: CatalogProductCode -> Product,
    product: Product,
  ): Result[CatalogProductCode -> Product, RegisterProductError] =
    if (saved.keys().contains(product.code)) Err(DuplicateProductCode)
    else Ok(saved.put(product.code, product))

  // =====================================================================
  // 保存される状態（ステップ4: SaveProduct が製品を書き込み、同じ遷移で ProductRegistered を出す）
  // =====================================================================

  /// 保存した製品（製品コードで引ける）
  var products: CatalogProductCode -> Product
  /// 出したイベント（ProductRegistered）
  var events: List[ProductRegistered]

  /// 実行中の登録の番号
  type RequestId = int

  /// 実行中の登録: ステップ1〜3を通り、まだ保存していない製品。
  /// 実装では保存先にはなく、リクエストを処理している途中の状態
  var inFlight: RequestId -> Product

  // 検査のための記録（実装にはない）: 直前の遷移（確かめたか、保存したか）とその結果、遷移する前の状態
  type LastStep =
    | NotRunYet
    | Checked({ requestId: RequestId, command: RegisterProductCommand, result: Result[Product, RegisterProductError] })
    | Saved({ requestId: RequestId, product: Product, result: Result[ProductRegistered, RegisterProductError] })
  var lastStep: LastStep
  var productsBefore: CatalogProductCode -> Product
  var eventsBefore: List[ProductRegistered]

  action init = all {
    products' = Map(),
    events' = [],
    inFlight' = Map(),
    lastStep' = NotRunYet,
    productsBefore' = Map(),
    eventsBefore' = [],
  }

  /// 1回の登録の前半（ステップ1〜3）。製品コードが登録済みかは保存先に聞く。何も保存しない。
  /// 通ったら、保存する製品を実行中の登録にする
  action checkRegistration(requestId: RequestId, command: RegisterProductCommand): bool =
    val result = registerProduct({ registeredCodes: products.keys() }, command)
    all {
      not(inFlight.keys().contains(requestId)),
      productsBefore' = products,
      eventsBefore' = events,
      products' = products,
      events' = events,
      lastStep' = Checked({ requestId: requestId, command: command, result: result }),
      inFlight' = match result {
        | Ok(product) => inFlight.put(requestId, product)
        | Err(_) => inFlight
      },
    }

  /// 1回の登録の後半（ステップ4）。製品コードがまだ登録されていなければ製品を保存し（SaveProduct）、同じ遷移で
  /// ProductRegistered を出す。登録済みなら、登録済みの製品コードで終わり、何も保存しない
  action saveRegistration(requestId: RequestId): bool = all {
    inFlight.keys().contains(requestId),
    val product = inFlight.get(requestId)
    all {
      productsBefore' = products,
      eventsBefore' = events,
      inFlight' = inFlight.keys().exclude(Set(requestId)).mapBy(id => inFlight.get(id)),
      match saveProduct(products, product) {
        | Ok(saved) => all {
          products' = saved,
          events' = events.append({ product: product }),
          lastStep' = Saved({ requestId: requestId, product: product, result: Ok({ product: product }) }),
        }
        | Err(error) => all {
          products' = products,
          events' = events,
          lastStep' = Saved({ requestId: requestId, product: product, result: Err(error) }),
        }
      },
    },
  }

  // =====================================================================
  // 検査で使う世界（操作する人、入力の候補、同時に進む登録）
  // =====================================================================

  pure val ACTORS: Set[Actor] = Set(Anonymous, Customer(1), CatalogAdmin(2))

  /// 入力の候補。正しい製品は、同じ製品コードで中身が違うものを2つずつ入れる（上書きされたら分かるように）
  pure val PRODUCTS: Set[UnvalidatedProduct] = Set(
    { productCode: ProductCodeText(WidgetCode(1234)), name: NameText("ウィジェット（小）"), unitPrice: 1000, publish: true },
    { productCode: ProductCodeText(WidgetCode(1234)), name: NameText("ウィジェット（改）"), unitPrice: 100000, publish: false },
    { productCode: ProductCodeText(GizmoCode(123)), name: NameText("ギズモ"), unitPrice: 0, publish: true },
    { productCode: ProductCodeText(GizmoCode(123)), name: NameText("ギズモ（改）"), unitPrice: 350, publish: false },
    { productCode: MalformedProductCode, name: NameText("ウィジェット（小）"), unitPrice: 1000, publish: true },
    { productCode: ProductCodeText(WidgetCode(5678)), name: MalformedName, unitPrice: 1000, publish: true },
    { productCode: ProductCodeText(WidgetCode(5678)), name: NameText("ウィジェット（大）"), unitPrice: -1, publish: true },
    { productCode: ProductCodeText(WidgetCode(5678)), name: NameText("ウィジェット（大）"), unitPrice: 100001, publish: true },
  )

  /// 同時に進む登録は2つまで
  pure val REQUEST_IDS: Set[RequestId] = Set(1, 2)

  /// 新しい登録を受け付けて、ステップ1〜3を行う
  action startSomeRegistration = {
    nondet requestId = REQUEST_IDS.exclude(inFlight.keys()).oneOf()
    nondet actor = ACTORS.oneOf()
    nondet product = PRODUCTS.oneOf()
    checkRegistration(requestId, { actor: actor, product: product })
  }

  /// 実行中の登録の1つを保存する（ステップ4）
  action saveSomeRegistration = {
    nondet requestId = inFlight.keys().oneOf()
    saveRegistration(requestId)
  }

  /// 1回の登録の「確かめる」と「保存する」の間に、別の登録の遷移が入ってよい
  action step = any {
    startSomeRegistration,
    saveSomeRegistration,
  }

  // =====================================================================
  // 守る性質（invariant）。業務ルールと「失敗したら何も保存しない」
  // =====================================================================

  /// 直前の遷移が確かめるステップで、その結果がこれだったか
  def lastCheckIs(expected: Result[Product, RegisterProductError]): bool =
    match lastStep {
      | Checked(check) => check.result == expected
      | Saved(_) => false
      | NotRunYet => false
    }

  /// 直前の遷移が保存で、その結果がこれだったか
  def lastSaveIs(expected: Result[ProductRegistered, RegisterProductError]): bool =
    match lastStep {
      | Saved(save) => save.result == expected
      | Checked(_) => false
      | NotRunYet => false
    }

  /// カタログ管理者でなければ、入力が何であっても「権限がない」で終わる（権限は最初のステップで確かめる）
  invariant onlyCatalogAdminsMayRegister =
    match lastStep {
      | Checked(check) => match check.command.actor {
        | CatalogAdmin(_) => true
        | Customer(_) => check.result == Err(NotAuthorized)
        | Anonymous => check.result == Err(NotAuthorized)
      }
      | Saved(_) => true
      | NotRunYet => true
    }

  /// 確かめるステップ（1〜3）では、製品もイベントも保存しない（保存はステップ4だけ）
  invariant checkingSavesNothing =
    match lastStep {
      | Checked(_) => products == productsBefore and events == eventsBefore
      | Saved(_) => true
      | NotRunYet => true
    }

  /// 権限がない・検証エラー・登録済みの製品コードなら、製品もイベントも保存しない
  invariant failureSavesNothing =
    match lastStep {
      | Checked(check) => match check.result {
        | Err(_) => products == productsBefore and events == eventsBefore
        | Ok(_) => true
      }
      | Saved(save) => match save.result {
        | Err(_) => products == productsBefore and events == eventsBefore
        | Ok(_) => true
      }
      | NotRunYet => true
    }

  /// 製品コードは重複しない: 登録済みの製品は、あとの登録で書き換わらない（同時に進んだ登録でも）
  invariant registeredProductIsNeverReplaced =
    productsBefore.keys().forall(code =>
      products.keys().contains(code) and products.get(code) == productsBefore.get(code)
    )

  /// 保存のときに製品コードが登録済みなら（同時に進んだ登録に先を越されたら）、登録済みの製品コードで終わる
  invariant takenCodeAtSaveIsDuplicate =
    match lastStep {
      | Saved(save) =>
        productsBefore.keys().contains(save.product.code) implies save.result == Err(DuplicateProductCode)
      | Checked(_) => true
      | NotRunYet => true
    }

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
  observation registered = match lastStep {
    | Saved(save) => match save.result {
      | Ok(_) => true
      | Err(_) => false
    }
    | Checked(_) => false
    | NotRunYet => false
  }
  observation rejectedAsNotAuthorized = lastCheckIs(Err(NotAuthorized))
  observation rejectedByValidation = lastCheckIs(Err(ValidationError))
  observation rejectedAsDuplicate = lastCheckIs(Err(DuplicateProductCode))
  /// ステップ3は通ったが、保存のときに、同時に進んだ登録に先を越された
  observation lostRaceAtSave = lastSaveIs(Err(DuplicateProductCode))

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
  /// 同じ製品コードで中身が違う製品
  pure val SAME_CODE_PRODUCT: UnvalidatedProduct = { ...NEW_PRODUCT, name: NameText("別のウィジェット"), publish: true }

  /// カタログ管理者なら登録できる。確かめた時点では何も保存せず、保存で製品を書き込み、ProductRegistered を1つ出す
  run catalogAdminRegistersProductTest =
    init
      .then(checkRegistration(1, { actor: ADMIN, product: NEW_PRODUCT }))
      .expect(and { lastCheckIs(Ok(NEW_PRODUCT_SAVED)), products == Map(), events == [] })
      .then(saveRegistration(1))
      .expect(and {
        lastSaveIs(Ok({ product: NEW_PRODUCT_SAVED })),
        products == Map(WidgetCode(9999) -> NEW_PRODUCT_SAVED),
        events == [{ product: NEW_PRODUCT_SAVED }],
        inFlight == Map(),
      })

  /// publish なら公開中で登録する
  run publishedProductIsRegisteredAsPublishedTest =
    init
      .then(checkRegistration(1, { actor: ADMIN, product: { ...NEW_PRODUCT, publish: true } }))
      .then(saveRegistration(1))
      .expect(lastSaveIs(Ok({ product: { ...NEW_PRODUCT_SAVED, visibility: Published } })))

  /// 顧客は登録できず、何も保存しない
  run customerIsNotAuthorizedTest =
    init
      .then(checkRegistration(1, { actor: Customer(1), product: NEW_PRODUCT }))
      .expect(and { lastCheckIs(Err(NotAuthorized)), products == Map(), events == [], inFlight == Map() })

  /// 匿名なら、入力が正しくなくても「権限がない」で終わる（権限が最初のステップ）
  run anonymousWithMalformedInputIsNotAuthorizedTest =
    init
      .then(checkRegistration(1, { actor: Anonymous, product: { ...NEW_PRODUCT, productCode: MalformedProductCode } }))
      .expect(lastCheckIs(Err(NotAuthorized)))

  /// 製品コードの形式が正しくなければ検証エラーで、何も保存しない
  run malformedProductCodeIsValidationErrorTest =
    init
      .then(checkRegistration(1, { actor: ADMIN, product: { ...NEW_PRODUCT, productCode: MalformedProductCode } }))
      .expect(and { lastCheckIs(Err(ValidationError)), products == Map(), events == [], inFlight == Map() })

  /// 製品名が空か100文字を超えたら検証エラー
  run malformedNameIsValidationErrorTest =
    init
      .then(checkRegistration(1, { actor: ADMIN, product: { ...NEW_PRODUCT, name: MalformedName } }))
      .expect(lastCheckIs(Err(ValidationError)))

  /// 単価が 1000 を超えたら検証エラー
  run unitPriceOverLimitIsValidationErrorTest =
    init
      .then(checkRegistration(1, { actor: ADMIN, product: { ...NEW_PRODUCT, unitPrice: 100001 } }))
      .expect(lastCheckIs(Err(ValidationError)))

  /// 登録済みの製品コードは、ステップ3で登録済みの製品コードになり、前の製品もイベントもそのまま
  run duplicateProductCodeIsRejectedTest =
    init
      .then(checkRegistration(1, { actor: ADMIN, product: NEW_PRODUCT }))
      .then(saveRegistration(1))
      .then(checkRegistration(1, { actor: ADMIN, product: SAME_CODE_PRODUCT }))
      .expect(and {
        lastCheckIs(Err(DuplicateProductCode)),
        products == Map(WidgetCode(9999) -> NEW_PRODUCT_SAVED),
        events == [{ product: NEW_PRODUCT_SAVED }],
        inFlight == Map(),
      })

  /// 同じ製品コードの登録が同時に2つ進み、どちらもステップ3を通っても、保存できるのは先の1つだけ。
  /// 後の登録は保存のときに登録済みの製品コードで終わり、先の製品を上書きせず、イベントも出さない
  run lostRaceAtSaveIsDuplicateTest =
    init
      .then(checkRegistration(1, { actor: ADMIN, product: NEW_PRODUCT }))
      .then(checkRegistration(2, { actor: ADMIN, product: SAME_CODE_PRODUCT }))
      .expect(inFlight.keys() == Set(1, 2))
      .then(saveRegistration(1))
      .then(saveRegistration(2))
      .expect(and {
        lastSaveIs(Err(DuplicateProductCode)),
        products == Map(WidgetCode(9999) -> NEW_PRODUCT_SAVED),
        events == [{ product: NEW_PRODUCT_SAVED }],
        inFlight == Map(),
      })
}
