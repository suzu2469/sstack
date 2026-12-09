import { EmailAddress } from "../../domain/common/simple-types";
import type { SendOrderAcknowledgment } from "../../domain/acknowledge-order";
import type { CheckAddressExists } from "../../domain/place-order";
import { err, ok } from "../../../lib/result";

// 外部サービスの仮実装。本番では DB や外部 API を呼ぶ実装に差し替える。
// 製品の情報は別のコンテキスト（カタログ）から取るので、ここではなく catalog-adapter.ts にある。
// ドメイン側は関数の型しか知らないので、差し替えてもドメインは変わらない。

export const fakeCheckAddressExists: CheckAddressExists = (address) =>
  Promise.resolve(
    address.city.trim() === "" ? err("AddressNotFound") : ok({ kind: "CheckedAddress", address }),
  );

export const fakeSendOrderAcknowledgment =
  (log: (message: string) => void): SendOrderAcknowledgment =>
  (acknowledgment) => {
    log(`[メール送信] ${EmailAddress.value(acknowledgment.emailAddress)}: ${acknowledgment.letter.html}`);
    return Promise.resolve("Sent");
  };
