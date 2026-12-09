// 純粋なライブラリ（F# の Result と FsToolkit.ErrorHandling に当たるもの）。
// 業務の概念は置かない。どの層から使ってもよい。

import type { NonEmptyArray } from "./non-empty-array";

export type Result<T, E> =
  | { readonly ok: true; readonly value: T }
  | { readonly ok: false; readonly error: E };

export const ok = <T>(value: T): Result<T, never> => ({ ok: true, value });

export const err = <E>(error: E): Result<never, E> => ({ ok: false, error });

export const map =
  <T, U>(f: (value: T) => U) =>
  <E>(result: Result<T, E>): Result<U, E> =>
    result.ok ? ok(f(result.value)) : result;

export const mapError =
  <E, F>(f: (error: E) => F) =>
  <T>(result: Result<T, E>): Result<T, F> =>
    result.ok ? result : err(f(result.error));

export const bind =
  <T, U, E>(f: (value: T) => Result<U, E>) =>
  (result: Result<T, E>): Result<U, E> =>
    result.ok ? f(result.value) : result;

/**
 * 配列の各要素に f を適用し、すべて成功したら結果の配列を返す。最初のエラーで止まる。
 * （FsToolkit の List.traverseResultM に当たる）
 */
export const traverse = <T, U, E>(
  items: readonly T[],
  f: (item: T) => Result<U, E>,
): Result<readonly U[], E> =>
  items.reduce<Result<readonly U[], E>>(
    (acc, item) => {
      if (!acc.ok) return acc;
      const next = f(item);
      return next.ok ? ok([...acc.value, next.value]) : next;
    },
    ok([]),
  );

/** 1つ以上の要素を持つ配列の traverse。結果も1つ以上の要素を持つ配列になる。最初のエラーで止まる */
export const traverseNonEmpty = <T, U, E>(
  items: NonEmptyArray<T>,
  f: (item: T) => Result<U, E>,
): Result<NonEmptyArray<U>, E> => {
  const [first, ...rest] = items;
  const head = f(first);
  if (!head.ok) return head;
  const tail = traverse(rest, f);
  if (!tail.ok) return tail;
  const all: NonEmptyArray<U> = [head.value, ...tail.value];
  return ok(all);
};

/** Promise<Result> を返す関数版の traverse。前から順に実行し、最初のエラーで止まる */
export const traverseAsync = async <T, U, E>(
  items: readonly T[],
  f: (item: T) => Promise<Result<U, E>>,
): Promise<Result<readonly U[], E>> =>
  items.reduce<Promise<Result<readonly U[], E>>>(async (accPromise, item) => {
    const acc = await accPromise;
    if (!acc.ok) return acc;
    const next = await f(item);
    return next.ok ? ok([...acc.value, next.value]) : next;
  }, Promise.resolve(ok([])));
