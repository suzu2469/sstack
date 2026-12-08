// ブランド型（公称型）を作るための純粋なライブラリ。どの層から使ってもよい。
// Brand<string, "EmailAddress"> と Brand<string, "OrderId"> は別の型になり、取り違えるとコンパイルエラーになる。
// ブランド型の値を作る（as でキャストする）のは、その型を定義した simple-types.ts の create の中だけにする（ルール1）。

declare const brand: unique symbol;

export type Brand<T, Name extends string> = T & { readonly [brand]: Name };
